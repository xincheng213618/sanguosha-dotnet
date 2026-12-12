using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal bool PendingDonglai { get; set; }
    internal HashSet<int>? PendingQinzhou { get; set; }
    internal HashSet<int>? BaxiHand { get; set; }
    internal (int Turn, bool Slash, bool Trick) JingzhaoTargets { get; set; }
}

internal sealed record MapUsePermission(int Actor, bool UnlimitedDistance, bool UnlimitedCount,
    IReadOnlyList<int> ProtectedSeats);

public sealed partial record CardUseFrame
{
    internal MapUsePermission? MapPermission { get; init; }
    internal IReadOnlyList<int>? JingzhaoRecorded { get; init; }
}

[ProgramRuntimeModule]
internal sealed class PeiXiuUsePermissions(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    IProgramContentQueries content, IProgramTurnQueries turn, IProgramRuntimeEvents events,
    INativeCardUseAdmission admission, CoreGameEngineNationalSkillsEntries skills,
    CoreGameEngineProgramCardTargetEffectsEntries effects, CoreMatchLogEntries log)
{
    private const int Order = 925700;
    private const string Jingzhao = "ol:map-jingzhao";

    private bool Distance(CharacterState actor, long? useId) => useId is { } id
        ? frames.Find(id) is CardUseFrame { MapPermission: { UnlimitedDistance: true } grant } && grant.Actor == actor.Seat
        : actor.PendingDonglai;

    [ProgramDistanceRule(ProgramDistanceStage.CardUseExemption, Order)]
    internal bool Distance(ProgramCardDistanceQuery query) => Distance(query.Actor, query.CardUseFrameId);

    [ProgramDistanceRule(ProgramDistanceStage.PhysicalSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.VirtualSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.ProvidedSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedPhysicalSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedPaidWeaponSlash, Order)]
    [ProgramDistanceRule(ProgramDistanceStage.SpecificSlashExemption, Order)]
    internal bool SlashDistance(ProgramSlashDistanceQuery query) => Distance(query.Actor, query.ExistingUseFrameId);

    [ProgramTargetRule(ProgramTargetRulePoint.PotentialSlashQuota, Order)]
    internal bool Potential(int seat) =>
        players.At(seat) is { PendingDonglai: true } or { BaxiHand.Count: > 0 };

    private static bool Unlimited(CharacterState actor, IReadOnlyList<int>? ids) =>
        actor.PendingDonglai || actor.BaxiHand is { Count: > 0 } held && ids is { Count: > 0 } && ids.All(held.Contains);

    [ProgramTargetRule(ProgramTargetRulePoint.SlashQuotaAfterLimit, Order)]
    internal bool Slash(ProgramSlashQuotaQuery query) =>
        Unlimited(query.Actor, query.PhysicalCardIds ?? (query.PhysicalCard is { } card ? [card.Id] : null));

    [ProgramTargetRule(ProgramTargetRulePoint.MaterialPrivilegeAllowance, Order)]
    internal bool Wine(ProgramNativeUseMaterialQuery query) =>
        query.Kind is CardKind.Alcohol or CardKind.RealgarWine && Unlimited(players.At(query.ActorSeat), query.PhysicalCardIds);

    // On the native payment path a card may already be in processing when the
    // use is declared. Keep that identity only until it leaves processing.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order)]
    internal void Moved(CardMovedEvent moved)
    {
        if (moved.To == moved.From || !content.HasSkill(PeiXiuSupportRewards.Baxi)) return;
        if (moved.From == CardLocation.Processing)
        {
            foreach (var player in players.Players) player.BaxiHand?.Remove(moved.CardId);
        }
        else if (moved.From is { Zone: CardZoneKind.Hand, OwnerSeat: { } seat } && moved.To != CardLocation.Processing)
            players.At(seat).BaxiHand?.Remove(moved.CardId);
    }

    // Spending a card in response is not generally a use. Only the engine's
    // accepted response uses (e.g. Dodge) consume a next-use permission.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order + 1)]
    internal void Respond(ActualCardActionRecordedEvent recorded)
    {
        if (!recorded.IsSelfNativeResponseUse) return;
        var actor = players.At(recorded.Action.ActorSeat);
        actor.PendingDonglai = false;
        actor.PendingQinzhou = null;
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Declare(CardUseDeclaredEvent declaration)
    {
        var actor = players.At(declaration.SourceSeat);
        if (!actor.PendingDonglai && actor.PendingQinzhou is null && actor.BaxiHand is not { Count: > 0 } ||
            frames.Find(declaration.ResolutionId) is not CardUseFrame use || !admission.IsDeclaredUse(use, declaration)) return;
        var unlimited = Unlimited(actor, use.PhysicalCardIds ?? [use.CardId]);
        if (!unlimited && actor.PendingQinzhou is null) return;
        var permission = new MapUsePermission(actor.Seat, actor.PendingDonglai, unlimited,
            Array.AsReadOnly(actor.PendingQinzhou?.Order().ToArray() ?? []));
        actor.PendingDonglai = false;
        actor.PendingQinzhou = null;
        frames.Replace(use.Id, use with { MapPermission = permission });
    }

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.SlashCountExemption, Order)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.AfterSlashDebitIdentity, Order)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeAlcoholDebit, Order)]
    internal bool Free(long useId, int actor) =>
        frames.Find(useId) is CardUseFrame { MapPermission: { UnlimitedCount: true } grant } && grant.Actor == actor;

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order + 2)]
    internal void Confirm(TargetsConfirmedEvent confirmed)
    {
        if (frames.Find(confirmed.ResolutionId) is not CardUseFrame use ||
            use.MapPermission is null && !content.HasSkill(Jingzhao)) return;
        Apply(use, use.Action is { } action ? ActualCardUseTargets.PrincipalTargets(action) :
            ActualCardUseTargets.PrincipalTargets(use.CardKind, use.SourceSeat, confirmed.TargetSeats, confirmed.TargetSeats));
    }

    // A redirected Slash can acquire a new target between native confirmation
    // and the first finalized action, without a later role-update event.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order + 4)]
    internal void Finalized(ActualCardUseTargetsFinalizedEvent finalized)
    {
        if (frames.Find(finalized.NativeUseId) is CardUseFrame use &&
            use.Action?.ActionId == finalized.Action.ActionId &&
            (use.MapPermission is not null || content.HasSkill(Jingzhao)))
            Apply(use, finalized.PrimaryTargets);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order + 3)]
    internal void Additional(ActualCardUseActionUpdatedEvent update)
    {
        if (frames.Find(update.NativeUseId) is not CardUseFrame use ||
            use.MapPermission is null && !content.HasSkill(Jingzhao) ||
            frames.ChildOf(use.Id) is not ProgramCardTriggerWindowFrame window ||
            window.Action.ActionId != update.Action.ActionId) return;
        Apply(use, ActualCardUseTargets.PrincipalTargets(update.Action).Except(ActualCardUseTargets.PrincipalTargets(window.Action)));
    }

    private void Apply(CardUseFrame use, IEnumerable<int> seats)
    {
        bool slash = CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind);
        bool trick = RuntimeSkills.RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(use.CardKind);
        foreach (var seat in seats)
        {
            var owner = players.At(seat);
            if (!owner.IsAlive) continue;
            string? protection = use.MapPermission?.ProtectedSeats.Contains(seat) == true ? PeiXiuSupportRewards.Qinzhou : null;
            if ((slash || trick) && use.JingzhaoRecorded?.Contains(seat) != true &&
                content.HasSkill(Jingzhao) && skills.HasRuntimeSkill(owner, Jingzhao))
            {
                // Preserve the first designation even if nested actions occur before finalization.
                var current = (CardUseFrame)frames.Find(use.Id)!;
                frames.Replace(use.Id, current with
                {
                    JingzhaoRecorded = Array.AsReadOnly<int>([.. current.JingzhaoRecorded ?? [], seat])
                });
                var seen = owner.JingzhaoTargets;
                if (seen.Turn != turn.TurnNumber) seen = (turn.TurnNumber, false, false);
                if (slash && seen.Trick || trick && seen.Slash) protection ??= Jingzhao;
                owner.JingzhaoTargets = (seen.Turn, seen.Slash || slash, seen.Trick || trick);
            }
            if (protection is null || use.IneffectiveTargetSeats?.Contains(seat) == true) continue;
            effects.MarkCardEffectIneffective(use.Id, seat);
            events.AdvanceFact(new CardEffectSkippedEvent(use.Id, use.SourceSeat, seat, use.CardKind, CardEffectSkipReason.SkillNullified));
            log.AddLog("SkillTriggered", $"【{content.SkillName(protection)}】令【{CardCatalog.Get(use.CardKind).DisplayName}】对{owner.Name}无效。", seat, use.SourceSeat);
        }
    }
}
