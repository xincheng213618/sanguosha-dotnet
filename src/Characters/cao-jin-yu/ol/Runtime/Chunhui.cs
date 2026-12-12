using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveChunhuiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveChunhui;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindows([SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, SkillProgramTriggerWindow.AfterDamageApplied])];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IChunhui>().Begin(frame, targetSeat, Op);

    [ProgramCatalogValidation(924300)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "ol:chunhui" && !program.Triggers.Any(t => t.Effects.Any(e =>
            e.Op is SkillProgramEffectOp.ResolveChunhui or SkillProgramEffectOp.CollectChunhuiDiscards))) return;
        if (program.Id != "ol:chunhui" || program.Triggers.Count != 3 ||
            program.BooleanStates is not [{ Id: QiumuRuntime.Black, InitialValue: false, Visibility: SkillProgramStateVisibility.Public,
                ResetScope: SkillProgramStateResetScope.Game, ReacquirePolicy: SkillProgramStateReacquirePolicy.PreserveUntilGameEnd }] ||
            program.Triggers.Any(t => t.Optional || t.UsageScope is not null || t.Condition.Kind != SkillProgramTriggerConditionKind.Always) ||
            !program.Triggers.Any(t => t is { Id: "prepare", Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
                Subject: SkillProgramTriggerSubject.Owner, Effects: [{ Op: SkillProgramEffectOp.ResolveChunhui }] }) ||
            !program.Triggers.Any(t => t is { Id: "damaged", Window: SkillProgramTriggerWindow.AfterDamageApplied,
                Subject: SkillProgramTriggerSubject.Owner, DamageOccurrence: SkillProgramDamageOccurrence.PerDamage,
                Effects: [{ Op: SkillProgramEffectOp.ResolveChunhui }] }) ||
            !program.Triggers.Any(t => t is { Id: "targeted", Priority: < 0, Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Observer, CardKinds.Count: 0, CardCategories.Count: 0,
                Effects: [{ Op: SkillProgramEffectOp.CollectChunhuiDiscards }] }))
            throw new InvalidOperationException($"{path}: Chunhui requires mandatory preparation, damage and target windows.");
    }
}

internal sealed class CollectChunhuiDiscardsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectChunhuiDiscards;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.CaptureSelectedCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeLogicalDiscard |
        ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.NativeActionAppearance);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IChunhui>().Begin(frame, targetSeat, Op);
}

internal interface IChunhui : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner, SkillProgramEffectOp op);
}

internal sealed record ChunhuiObligation(int Turn, int Giver, bool Black, long? ActionId = null);

public sealed partial class CharacterState
{
    internal IReadOnlyList<ChunhuiObligation>? ChunhuiObligations { get; set; }
}

public sealed record ChunhuiResolution(int Turn, bool Black, IReadOnlyList<int> Payers, int Cursor = 0, int? Giver = null);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChunhuiResolution? Chunhui { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class ChunhuiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, IProgramTurnQueries turn,
    ICardZoneQueries zones, CoreGameEngineProgramPersistentStateEntries states, CoreNativeCardAppearanceEntries appearance,
    IOwnedCardMoveQueries owned, CoreGameEngineProgramAtomicCardMovesEntries moves,
    INativeGivenCardOperations gifts, ICardMovementHistoryQueries movements, INativeLogicalDiscardOperations discards,
    IProgramChildWindows children, ICoreMatchOutcomeWinnerAccess outcome) : IChunhui
{
    private const string Skill = "ol:chunhui";
    private const SkillProgramEffectOp Collect = SkillProgramEffectOp.ResolveChunhui;
    private const SkillProgramEffectOp Discard = SkillProgramEffectOp.CollectChunhuiDiscards;
    private const int Order = 924300;

    private bool CanGive(int owner, CharacterState player) =>
        player.Seat != owner && player.IsAlive && zones.Count(CardLocation.Hand(player.Seat)) > 0;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Collect)]
    internal bool CanCollect(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Skill && participants.Players.Any(player => CanGive(gate.OwnerSeat, player));

    // Reserve both participants' payment on the first finalized matching action. Its other
    // targets and any nested use cannot claim the same gift while earlier triggers resolve.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924301)]
    internal void MarkDue(ActualCardUseTargetsFinalizedEvent use) =>
        Reserve(use.Action, use.ActualTurn, use.PrimaryTargets);

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924303)]
    internal void MarkAddedTargets(ActualCardUseActionUpdatedEvent update)
    {
        // A role update publishes the new action before replacing the original target window.
        if (!content.HasTriggerOperation(Discard) ||
            frames.ChildOf(update.NativeUseId) is not ProgramCardTriggerWindowFrame window ||
            window.Action.ActionId != update.Action.ActionId ||
            RuntimeSkills.RuntimeRules_Core_CardActions.GetCardActionWindow(window) != SkillProgramTriggerWindow.CardUseTargetsFinalized)
            return;
        var added = ActualCardUseTargets.PrincipalTargets(update.Action)
            .Except(ActualCardUseTargets.PrincipalTargets(window.Action)).ToArray();
        if (added.Length > 0) Reserve(update.Action, update.ActualTurn, added);
    }

    private void Reserve(CardActionContext action, int actualTurn, IReadOnlyList<int> targets)
    {
        if (action.EffectiveIsRed is not { } red || !content.HasTriggerOperation(Discard)) return;
        foreach (var owner in participants.Players)
        {
            if (owner.ChunhuiObligations is not { Count: > 0 } debts) continue;
            var targeted = targets.Contains(owner.Seat);
            ChunhuiObligation[]? updated = null;
            for (var i = 0; i < debts.Count; i++)
            {
                var debt = debts[i];
                if (debt.Turn != actualTurn || debt.ActionId is not null || debt.Black == red ||
                    !targeted && !targets.Contains(debt.Giver)) continue;
                (updated ??= debts.ToArray())[i] = debt with { ActionId = action.ActionId };
            }
            if (updated is not null) owner.ChunhuiObligations = Array.AsReadOnly(updated);
        }
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924302)]
    internal void Expire(TurnEndedEvent ended)
    {
        if (!content.HasTriggerOperation(Discard)) return;
        foreach (var owner in participants.Players)
            if (owner.ChunhuiObligations is [{ Turn: var number }, ..] && number <= ended.TurnNumber)
                owner.ChunhuiObligations = null;
    }

    private bool Due(ChunhuiObligation debt, long action) => debt.Turn == turn.TurnNumber && debt.ActionId == action;

    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, Order)]
    internal void Filter(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseTargetsFinalized || !content.HasTriggerOperation(Discard)) return;
        // Keep a matching-color candidate until target-adding skills have taken their turn.
        candidates.RemoveAll(candidate => candidate is { SkillId: Skill, TriggerId: "targeted" } &&
            participants.At(candidate.OwnerSeat).ChunhuiObligations?.Any(debt => debt.Turn == turn.TurnNumber &&
                (debt.ActionId == action.ActionId || debt.ActionId is null && action.EffectiveIsRed == !debt.Black)) != true);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924301, Discard)]
    internal bool CanDiscard(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Skill && gate.WindowContext?.CardUse is { } card &&
        gate.Owner.ChunhuiObligations?.Any(debt => Due(debt, card.CardActionId)) == true;

    private bool Current(ProgramSkillFrame frame, SkillProgramEffectOp operation) =>
        frame.SkillId == Skill && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        frame.InstructionIndex == 1 && frame.WindowContext is { } context && context.OwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId && (frame.TriggerId, context.Window, operation) switch
        {
            ("prepare", SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, Collect) => true,
            ("damaged", SkillProgramTriggerWindow.AfterDamageApplied, Collect) => context.TargetSeat == frame.OwnerSeat && context.Amount > 0,
            ("targeted", SkillProgramTriggerWindow.CardUseTargetsFinalized, Discard) =>
                frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
                window.Action.ActionId == context.CardUse?.CardActionId,
            _ => false
        };

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner, SkillProgramEffectOp op)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != owner || frame.Chunhui is not null || !Current(frame, op))
            throw new InvalidOperationException("Chunhui requires its original mandatory window.");
        ChunhuiResolution resolution;
        if (op == Collect)
            resolution = new(turn.TurnNumber, states.GetProgramBooleanState(frame, QiumuRuntime.Black), []);
        else
        {
            var issuer = participants.At(owner);
            var action = frame.WindowContext!.CardUse!.CardActionId;
            var debts = issuer.ChunhuiObligations ?? [];
            var payers = debts.Where(debt => Due(debt, action)).SelectMany(debt => new[] { owner, debt.Giver }).ToArray();
            if (payers.Length == 0) throw new InvalidOperationException("Chunhui lost its issued payment.");
            var remaining = debts.Where(debt => !Due(debt, action)).ToArray();
            issuer.ChunhuiObligations = remaining.Length == 0 ? null : Array.AsReadOnly(remaining);
            resolution = new(turn.TurnNumber, false, Array.AsReadOnly(payers));
        }
        frames.ReplaceTop(frame with { Chunhui = resolution });
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChoice;
    }
}
