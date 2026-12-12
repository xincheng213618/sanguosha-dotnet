using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class XingtuCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => Xingtu.Skill;

    public void ValidateTrigger(SkillProgramTrigger trigger) => ValidateDraw(trigger);

    private static void ValidateDraw(SkillProgramTrigger trigger)
    {
        if (trigger is not { Id: "draw-on-divisor", Window: SkillProgramTriggerWindow.CardUseCommitted,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
                Optional: false, IsSkillInvocation: true, EvaluateConditionAtResolution: false,
                Subject: null, SourceSkillId: null, SourceViewAsId: null, CardKinds.Count: 0, CardCategories.Count: 0,
                RequireNoCardConversion: null, UsageScope: null, UsageLimit: null, DynamicUsageLimit: null,
                NamedUsageGroup: null, MarkerCost: null,
                Condition.Kind: SkillProgramTriggerConditionKind.CardActionRankDividesPreviousActualUse,
                Effects: [{ Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                    NumberExpression: null, AmountExpression: null, SourceBind: null, ResultBind: null,
                    TargetReference: null, ReplacementSuits.Count: 0, AwaitMovementTriggers: true,
                    Condition.Kind: SkillProgramConditionKind.Always }] })
            throw new InvalidOperationException("Xingtu requires an uncapped draw for every divisor, including genuine response uses.");
    }

    [ProgramCatalogValidation(924340)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Xingtu.Skill) return;
        if (program.Activations.Count != 0 || program.Triggers is not [var trigger])
            throw new InvalidOperationException($"{path}: Xingtu requires one locked use trigger.");
        ValidateDraw(trigger);
    }
}

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? XingtuQuotaOwner { get; init; }
}

[ProgramRuntimeModule]
internal sealed class Xingtu(IActualCardUseHistoryQueries history, IProgramSkillGrantQueries skills,
    IProgramContentQueries content, IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    ICardZoneQueries zones, CoreGameEnginePlayCardHistoryEntries appearance,
    CoreGameEngineAlcoholIdentityPoliciesEntries ranks)
{
    internal const string Skill = "mobile:xingtu";
    private const int Order = 924340;

    private bool Active(int seat) => content.HasSkill(Skill) && players.At(seat).IsAlive &&
        skills.ActiveGrants(seat).Any(grant => grant.SkillId == Skill);

    private static bool Multiple(int? rank, int? previous) =>
        rank is > 0 && previous is > 0 && rank.Value % previous.Value == 0;

    // Exhausting the ordinary allowance should not hide converted or supplied
    // candidates before the engine knows their materials and effective rank.
    [ProgramTargetRule(ProgramTargetRulePoint.PotentialSlashQuota, Order)]
    internal bool Potential(int seat) => Active(seat) && history.FindPreviousActualUseRank(seat) is > 0;

    [ProgramTargetRule(ProgramTargetRulePoint.SlashQuotaAfterLimit, Order)]
    internal bool Slash(ProgramSlashQuotaQuery query)
    {
        var actor = query.Actor;
        if (!Active(actor.Seat)) return false;
        var rank = query.EffectiveRank ?? MaterialRank(actor, query.PhysicalCard, query.PhysicalCardIds, query.Source);
        return Multiple(rank, history.FindPreviousActualUseRank(actor.Seat));
    }

    [ProgramTargetRule(ProgramTargetRulePoint.MaterialPrivilegeAllowance, Order)]
    internal bool Wine(ProgramNativeUseMaterialQuery query)
    {
        if (query.Kind != CardKind.Alcohol || !Active(query.ActorSeat)) return false;
        return Multiple(MaterialRank(players.At(query.ActorSeat), null, query.PhysicalCardIds, query.Source),
            history.FindPreviousActualUseRank(query.ActorSeat));
    }

    private int? MaterialRank(CharacterState actor, Card? card, IReadOnlyList<int>? ids, CardConversionSource? source)
    {
        if (ids is { Count: > 1 }) return null;
        if (card is null && ids is [var id] && id > 0)
            card = zones.CardsAt(zones.GetLocation(id)).SingleOrDefault(item => item.Id == id);
        if (card is not { Id: > 0 }) return null;
        var provider = zones.GetLocation(card.Id).OwnerSeat is { } seat ? players.At(seat) : actor;
        var face = appearance.ApplyProgramUseAppearance(provider, card, source);
        return face.Rank > 0 ? ranks.EffectiveOwnedCardRank(provider, face) : null;
    }

    // The declaration index is already populated here. Freeze the allowance
    // on this use only, before later effects can change skills or use another card.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Declare(CardUseDeclaredEvent declared)
    {
        if (!(CoreNativeCardClassificationsRuntime.IsSlashCard(declared.CardKind) ||
                declared.CardKind is CardKind.Alcohol or CardKind.RealgarWine) ||
            !Active(declared.SourceSeat) ||
            frames.Find(declared.ResolutionId) is not CardUseFrame { Action: { Type: CardActionType.Use } action } use ||
            action.ActorSeat != declared.SourceSeat || use.SourceSeat != action.ActorSeat ||
            !Multiple(action.EffectiveRank, history.FindPreviousActualUseRank(action.ActorSeat, action.ActionId))) return;
        frames.Replace(use.Id, use with { XingtuQuotaOwner = action.ActorSeat });
    }

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.SlashCountExemption, Order)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.AfterSlashDebitIdentity, Order)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeAlcoholDebit, Order)]
    internal bool ExemptsDebit(long useId, int actor) =>
        frames.Find(useId) is CardUseFrame { XingtuQuotaOwner: { } seat } && seat == actor;
}
