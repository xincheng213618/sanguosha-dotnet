using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial record CardMovementBatchContext
{
    internal IReadOnlyList<int>? JuluLossSeats { get; init; }
}

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Wenxi, ProgramTrackedFact.ActualCardUseSuit)]
internal sealed class PeiXiuMapPassives(CoreGameEngineProgramAttackAttemptEntries attacks,
    IActualCardUseHistoryQueries history, IProgramRuntimeFrames frames, IProgramTurnQueries turn,
    CoreActiveNativeAttackQueriesEntries native, DeferredRuntime<CoreGameEngineSlashSuitDiscardRuntime> cancellation,
    IMatchParticipantStateAccess players, CoreGameEngineNationalSkillsEntries skills, IProgramBoundCardFacts cards,
    IProgramContentQueries content, ICardZoneQueries zones)
{
    private const string Anding = "ol:map-anding", Rencheng = "ol:map-rencheng";
    private const string Wenxi = "ol:map-wenxi";
    private const string Julu = "ol:map-julu";

    // Freeze the rank test before a movement reaction can move or alter the
    // card. The same physical loss must qualify by zone, suit and rank.
    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, 925484)]
    internal CardMovementBatchContext CaptureJulu(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        if (batch.TurnNumber < 1 || !content.HasSkill(Julu)) return batch;
        List<int>? seats = null;
        foreach (var move in batch.Movements)
        {
            if (move.From is not { Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: { } seat } ||
                move.To.OwnerSeat == seat && move.To.Zone is CardZoneKind.Hand or CardZoneKind.Equipment ||
                move.PrintedSuit != Suit.Spade || seats?.Contains(seat) == true) continue;
            if (zones.TryGetLocation(move.CardId, out var location) &&
                zones.CardsAt(location).Any(c => c.Id == move.CardId && c.Rank is >= 2 and <= 9))
                (seats ??= []).Add(seat);
        }
        return seats is null ? batch : batch with { JuluLossSeats = seats.AsReadOnly() };
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925484, SkillProgramEffectOp.Draw)]
    internal bool IsJuluLoss(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != Julu || gate.Context?.MovementBatch?.JuluLossSeats?.Contains(gate.OwnerSeat) == true;

    // A response use can finish before the trick that prompted it.
    // The actual-use index preserves declaration order for both.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925480, SkillProgramEffectOp.Draw)]
    internal bool FirstSuit(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Wenxi) return true;
        if (gate.Context is not { Window: SkillProgramTriggerWindow.CardUseCompleted,
                CardUse: { } use, Facts.CardActionSuit: { } suit } context || suit == Suit.None ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Action: { } action } window ||
            action.ActorSeat != gate.OwnerSeat || action.ActionId != use.CardActionId) return false;

        var point = new CardUseHistoryPoint(turn.TurnNumber, turn.TurnOwnerSeat, history.CardUseHistoryCursor,
            CurrentActionId: action.ActionId);
        var first = history.ReadCardUseFacts(point, CardUseHistoryView.ActualUses).FirstOrDefault(item =>
            item.DeclarerSeat == gate.OwnerSeat && item.DeclaredSuit == suit);
        return first?.ActionId == action.ActionId ||
            action.Type == CardActionType.Use && first?.NativeUseId == window.ParentFrameId;
    }

    // The elemental hit that starts a chain is still direct damage.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925481, SkillProgramEffectOp.PreventCurrentDamage)]
    internal bool IsPropagation(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != Anding || gate.Context is { Window: SkillProgramTriggerWindow.BeforeDamageApplied } &&
        attacks.CurrentDamageAttempt is { IsChainPropagation: true } hit && hit.TargetSeat == gate.OwnerSeat;

    // Supplying every required Dodge does not cancel an uncancelable Slash.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925483, SkillProgramEffectOp.Draw)]
    internal bool IsCancelled(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != "ol:map-dunhuang" || gate.Context is { Window: SkillProgramTriggerWindow.SlashFullyDodged,
            CardUse: { } use } && native.ActiveCardAttack is { } attack && attack.ResolutionId == use.ParentCardUseFrameId &&
        !cancellation.Value.IsSlashDodgeCancellationPrevented(attack);

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, 925482)]
    internal void CountSlashes(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.HandLimit) return;
        var owner = players.At(seat);
        if (!owner.IsAlive || !skills.HasRuntimeSkill(owner, Rencheng)) return;
        var count = cards.Hand(seat).Count(card => CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind));
        if (count > 0)
            contributions.Add(new FiniteRuleQueryContribution($"skill:{Rencheng}:{seat}", SkillRuleOperation.Add, count));
    }
}
