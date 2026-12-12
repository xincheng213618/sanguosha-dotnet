using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class ResolveSoleTargetContestDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveSoleTargetContest;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(14));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind", "amount", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader),
            DrawProgramOperationDescriptor.Amount(reader, 20), reader.Condition(),
            sourceBind: reader.RequiredIdentifier("sourceBind"));
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized),
            new ReadPindianResult(effect.SourceBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) =>
        host.GetCapability<ISoleTargetContest>().Resolve(frame, effect.SourceBind!, effect.Amount);
}

internal interface ISoleTargetContest : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Resolve(ProgramSkillFrame frame, string bind, int draw);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Fuyu(IProgramRuntimeFrames frames, IProgramContentQueries content, INativeCardEffectEpisodes episodes,
    INativeCardActionInvalidations invalidations, IKernelSkillRuntimeStateAccess state,
    IProgramOperationDraws draws, IProgramRuntimeEvents events, IProgramChildWindows children) : ISoleTargetContest
{
    private const int Order = 924390;
    private static CardMoveReason Reward => new("skill-program.mobile-star-fuyu.repeat");
    private const string Skill = "mobile:star-fuyu";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t =>
            t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveSoleTargetContest))) return;
        if (program.Id != Skill || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Activations.Count != 0 || program.Triggers.Count != 2 ||
            !program.Triggers.Any(t => Direction(t, "incoming", SkillProgramCardActionOwnerRelation.Target,
                ProgramParticipantRef.Actor)) ||
            !program.Triggers.Any(t => Direction(t, "outgoing", SkillProgramCardActionOwnerRelation.Actor,
                ProgramParticipantRef.EventTarget)))
            throw new InvalidOperationException($"{path}: Fuyu requires separate targeted and targeting contests.");

        static bool Direction(SkillProgramTrigger t, string id, SkillProgramCardActionOwnerRelation relation,
            ProgramParticipantRef opponent) =>
            t.Id == id && t.OwnerRelation == relation && t is
            { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, Optional: true, IsSkillInvocation: true,
              UsageScope: SkillUsageScope.Turn, UsageLimit: 1, DynamicUsageLimit: null, NamedUsageGroup: null,
              MarkerCost: null, RequireNoCardConversion: null, CardKinds.Count: 0,
              CardCategories: [SkillProgramCardCategory.Basic, SkillProgramCardCategory.InstantTrick],
              Condition.Kind: SkillProgramTriggerConditionKind.Always, EvaluateConditionAtResolution: false,
              Effects: [
                  { Op: SkillProgramEffectOp.StartCardActionPindian, Target: SkillProgramEffectTarget.Owner,
                    Visibility: SkillProgramCardSetVisibility.Public, ResultBind: "contest",
                    OpponentReference.Kind: var other, Condition.Kind: SkillProgramConditionKind.Always },
                  { Op: SkillProgramEffectOp.ResolveSoleTargetContest, Target: SkillProgramEffectTarget.Owner,
                    SourceBind: "contest", Amount: 2, Condition.Kind: SkillProgramConditionKind.Always }
              ] } && other == opponent;
    }

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedInstantTrickRequirement, Order)]
    internal bool NeedsOrdinaryTricks(ProgramTargetCardWindowQuery query) =>
        content.HasTriggerOperation(SkillProgramEffectOp.ResolveSoleTargetContest);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order,
        SkillProgramEffectOp.ResolveSoleTargetContest)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) =>
        TryIdentify(gate.OwnerSeat, gate.Trigger.Id, gate.Context, out _, out _);

    private bool TryIdentify(int owner, string? direction, ProgramSkillWindowContext? context,
        out CardUseFrame use, out int opponent)
    {
        use = null!;
        opponent = -1;
        if (context is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, CardUse: { } info } ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.ParentFrameId != info.ParentCardUseFrameId || window.Action.ActionId != info.CardActionId ||
            frames.Find(window.ParentFrameId) is not CardUseFrame { Action: { Type: CardActionType.Use } action } card ||
            card.SourceSeat != info.ActorSeat || action.ActionId != info.CardActionId ||
            action.EffectiveKind != info.EffectiveKind || action.ActorSeat != info.ActorSeat ||
            ActualCardUseTargets.PrincipalTargets(action) is not [var recipient] || recipient == action.ActorSeat ||
            (CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(action.EffectiveKind) != SkillProgramCardCategory.Basic &&
                !CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(action.EffectiveKind))) return false;

        use = card;
        opponent = owner == action.ActorSeat ? recipient : action.ActorSeat;
        return direction == "incoming" ? owner == recipient :
            direction == "outgoing" && owner == action.ActorSeat;
    }

    public SkillProgramStepOutcome Resolve(ProgramSkillFrame frame, string bind, int draw)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.SkillId != Skill || frame.InstructionIndex != 2 ||
            !TryIdentify(frame.OwnerSeat, frame.TriggerId, frame.WindowContext, out var use, out var opponent) ||
            frame.PindianResultBindings is not [{ NativePindianFrameId: > 0 } result] ||
            result.Name != bind || result.SourceSeat != frame.OwnerSeat || result.OpponentSeat != opponent ||
            result.SourceWon != (result.SourceRank > result.OpponentRank))
            throw new InvalidOperationException("Fuyu lost the accepted contest or its original use.");

        // Wang Lang initiates in both directions, but the card user must win outright.
        var userWon = use.SourceSeat == result.SourceSeat ? result.SourceWon : result.OpponentRank > result.SourceRank;
        if (userWon)
        {
            episodes.IssueCurrent(frame, new(new(60)));
        }
        else
        {
            invalidations.IssueUse(use.Id, use.Action, new(SuppressRemainingCardDamage: true,
                SimpleCancellation: new(NativeSimpleCardCancellationBoundary.EarlySimple,
                    Enum.GetValues<SimpleCardUseEffect>(), new("skill-program.mobile-star-fuyu.cancelled"))));
            foreach (var target in use.TargetSeats.Distinct())
                events.AdvanceFact(new CardEffectSkippedEvent(use.Id, use.SourceSeat, target, use.CardKind,
                    CardEffectSkipReason.SkillNullified));
        }

        return state._skillRuntimeState.RecordContestResult(frame, result)
            ? draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, draw, Reward)
            : SkillProgramStepOutcome.Continue;
    }

    [ProgramNativeDrawReturn(SkillProgramEffectOp.ResolveSoleTargetContest)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.SkillId != Skill || frame.InstructionIndex != 2 || frame.NativeDraw is not null ||
            outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 2 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex,
                SkillProgramEffectOp.ResolveSoleTargetContest, Reward) != outcome)
            throw new InvalidOperationException("The contest reward lost its original draw.");
        if (!children.Begin(frame.Id, PostEventContinuation.Program))
            frames.AdvanceProgram(frame.Id);
    }
}
