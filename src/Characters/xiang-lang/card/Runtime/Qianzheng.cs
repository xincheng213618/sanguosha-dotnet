using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class RecordRecastClaimDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler,
    IBoundRecastSource
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RecordRecastClaim;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            sourceBind: reader.RequiredIdentifier("sourceBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized),
         new RequireOwnedCardSet(effect.SourceBind!, SkillProgramEffectTarget.Owner, 2,
             [CardZoneKind.Hand, CardZoneKind.Equipment], MinimumCount: 2),
         new ReadCardSet(effect.SourceBind!), new MoveCardSet(effect.SourceBind!, null, SkillProgramCardDestination.DiscardPile)];

    public int MaximumMaterials => 2;
    public bool Accepts(ProgramSkillFrame frame, ProgramSkillCardSetBinding source) =>
        frame is { SkillId: Qianzheng.Skill, TriggerId: "recast", InstructionIndex: 2 } &&
        source is { Name: Qianzheng.Materials, CardIds.Count: 2, IsReadOnlySnapshot: false } &&
        source.SourceLocations.All(location =>
            location.OwnerSeat == frame.OwnerSeat && location.Zone is CardZoneKind.Hand or CardZoneKind.Equipment);

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<RecordRecastClaimDescriptor>>().Begin(frame);
}

internal sealed class ObtainFinishedUseMaterialsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ObtainFinishedUseMaterials;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(5));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ObtainFinishedUseMaterialsDescriptor>>().Begin(frame);
}

internal sealed record QianzhengClaim(int Seat, string Instance, string Hash);

public sealed partial record CardUseFrame
{
    internal IReadOnlyList<QianzhengClaim> QianzhengClaims { get; init; } = [];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Qianzheng(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players, IProgramBoundCardFacts cards,
    IBoundCardsRecastHost recast, ICardZoneEntryQueries entries, CoreGameEngineCardActionsEntries actions,
    IProgramTriggerQueries triggers, CoreGameEngineProgramAtomicCardMovesEntries atomic,
    IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<RecordRecastClaimDescriptor>, IProgramFrameOperation<ObtainFinishedUseMaterialsDescriptor>
{
    internal const string Skill = "card:qianzheng", Materials = "materials";
    private const int Order = 928101;
    private const SkillProgramEffectOp Recast = SkillProgramEffectOp.RecordRecastClaim;
    private const SkillProgramEffectOp Obtain = SkillProgramEffectOp.ObtainFinishedUseMaterials;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Recast or Obtain)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Recast or Obtain))) return;
        if (program.Id != Skill || program.Activations.Count != 0 ||
            program.Triggers.Any(t => t.OwnerRelation != SkillProgramCardActionOwnerRelation.Target ||
                !t.Optional || t.IncludeResponseUses || t.CardKinds.Count != 0 || t.CardCategories.Count != 0 ||
                t.MarkerCost is not null || t.DynamicUsageLimit is not null ||
                t.Condition.Kind != SkillProgramTriggerConditionKind.Always) ||
            program.Triggers is not [
                { Id: "recast", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                  IsSkillInvocation: true, UsageScope: SkillUsageScope.Turn, UsageLimit: 2, NamedUsageGroup: null,
                  Effects: [
                      { Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                        MinimumCards: 2, MaximumCards: 2, AllowDecline: false, ResultBind: Materials,
                        Zones: [CardZoneKind.Hand, CardZoneKind.Equipment], CardKinds.Count: 0, Suits.Count: 0 },
                      { Op: Recast, SourceBind: Materials }] },
                { Id: "obtain", Window: SkillProgramTriggerWindow.CardUseCompleted,
                  IsSkillInvocation: false, UsageScope: null, UsageLimit: null,
                  Effects: [{ Op: Obtain, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Qianzheng requires a two-card recast and an optional claim on the original use.");
    }

    private CardUseFrame? Original(ProgramSkillWindowContext context, int owner) =>
        context is { CardUse: { } card } && context.OwnerSeat == owner && context.TargetSeat == owner &&
        frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
        window.ParentFrameId == card.ParentCardUseFrameId && window.Action.ActionId == card.CardActionId &&
        CoreGameEngineCardActionsRuntime.GetCardActionWindow(window) == context.Window &&
        frames.Find(window.ParentFrameId) is CardUseFrame { Action: { Type: CardActionType.Use } action } use &&
        action.ActionId == card.CardActionId && action.ActorSeat == card.ActorSeat &&
        action.EffectiveKind == card.EffectiveKind ? use : null;

    private bool CanRecast(int owner, CardUseFrame use) =>
        use.Action is { } action && action.ActorSeat != owner &&
        (CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind) ||
         CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(action.EffectiveKind)) &&
        ActualCardUseTargets.PrincipalTargets(action).Contains(owner) &&
        !use.QianzhengClaims.Any(c => c.Seat == owner) &&
        cards.Hand(owner).Count + cards.Equipment(owner).Count >= 2;

    // A later return to Discard is a different entry, even for the same physical card.
    private int[] Available(CardUseFrame use) =>
        use is { Action: { } action, NativeUseDiscardEntries: { } finished }
            ? finished.Where(entry => action.PhysicalCards.Any(c => c.CardId == entry.CardId) &&
                entries.CurrentEntry(CardLocation.DiscardPile, entry.CardId) == entry.Sequence)
                .Select(entry => entry.CardId).ToArray() : [];

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Recast, Obtain)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Skill && gate.Owner.IsAlive && Original(gate.Context, gate.OwnerSeat) is { } use &&
        (gate.Trigger.Id == "recast" ? CanRecast(gate.OwnerSeat, use) :
            Retain(gate.Candidate, gate.Context) && Available(use).Length != 0);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            Original(context, frame.OwnerSeat) is not { } use || !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("Qianzheng lost the original incoming use.");

        var claim = new QianzhengClaim(frame.OwnerSeat, frame.SkillInstanceId, frame.GameplayHash);
        if (frame.TriggerId == "recast" && frame.InstructionIndex == 2 && CanRecast(frame.OwnerSeat, use))
        {
            var category = CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(use.Action!.EffectiveKind);
            return recast.RecastBoundCards(frame, Materials, () =>
            {
                var paid = frames.ActiveProgram(frame.Id).BoundCardsRecast!.Materials;
                if (paid.Any(card => CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(card.PrintedKind) == category))
                    return;
                var current = (CardUseFrame)frames.Find(use.Id)!;
                frames.Replace(use.Id, current with { QianzhengClaims = current.QianzhengClaims.Append(claim).ToArray() });
            });
        }

        if (frame.TriggerId != "obtain" || frame.InstructionIndex != 1 || !use.QianzhengClaims.Contains(claim))
            throw new InvalidOperationException("Qianzheng has no remaining claim on this use.");
        frames.Replace(use.Id, use with { QianzhengClaims = use.QianzhengClaims.Where(c => c != claim).ToArray() });
        var ids = Available(use);
        if (ids.Length == 0) return SkillProgramStepOutcome.Continue;
        atomic.MoveProgramCardsFromMultipleSources(ids, CardLocation.Hand(frame.OwnerSeat),
            new("skill-program.card:qianzheng.obtain"), disclosure: CardMovementDisclosure.FaceUp, producerFrameId: frame.Id);
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }

    // Completion is the optional second half of the paid invocation. It has no independent use quota.
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, Order)]
    internal void Collect(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseCompleted) return;
        candidates.RemoveAll(c => c.SkillId == Skill && c.TriggerId == "obtain");
        if (frames.Top is not CardUseFrame { QianzhengClaims.Count: > 0 } use ||
            use.Action?.ActionId != action.ActionId || Available(use).Length == 0) return;
        foreach (var claim in use.QianzhengClaims)
        {
            if (!players.At(claim.Seat).IsAlive) continue;
            var context = actions.CreateCardActionProgramContext(action, window, 0, claim.Seat, claim.Seat,
                triggers.CaptureProgramTriggerFacts(claim.Seat) with { CardUseCausedDamage = use.CausedDamage });
            candidates.Add(new(claim.Seat, claim.Seat, Skill, "obtain", claim.Hash, claim.Instance, 0, context));
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.InstanceException, Order)]
    internal bool Retain(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate is { SkillId: Skill, BindingId: "obtain" } && context.Window == SkillProgramTriggerWindow.CardUseCompleted &&
        Original(context, candidate.OwnerSeat) is { } use &&
        use.QianzhengClaims.Contains(new(candidate.OwnerSeat, candidate.SkillInstanceId, candidate.GameplayHash));

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal static bool ContinueIssued(ProgramSkillFrame frame) => frame is { SkillId: Skill, TriggerId: "obtain" };
}
