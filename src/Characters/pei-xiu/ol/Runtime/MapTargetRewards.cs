using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class AddDamageCardTargetDescriptor : ProgramOwnerChoiceDescriptor<AddDamageCardTargetDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AddDamageCardTarget;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectTargets,
        static (_, context) => context.PublicControlValue(8));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized), new RequireCardActionActor()];
}

internal sealed class DistributeCompletedTrickDescriptor : ProgramOwnerChoiceDescriptor<DistributeCompletedTrickDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DistributeCompletedTrick;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(8));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted), new RequireCardActionActor()];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuMapTargetRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    CoreGameEngineDesignatedExtraTargetsEntries extra, CoreGameEngineProgramCardUseRolesEntries roles,
    CoreGameEngineCurrentUseTargetCandidateRefreshEntries refresh, IProgramRuntimeEvents events,
    ICardZoneEntryQueries entries, CoreGameEngineResponseCompletionEntries responses,
    CoreGameEngineProgramAtomicCardMovesEntries atomic, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<AddDamageCardTargetDescriptor>, IProgramFrameOperation<DistributeCompletedTrickDescriptor>
{
    private const string Wuwei = "ol:map-wuwei", Handan = "ol:map-handan", Select = "map-card-use-target";
    private const SkillProgramEffectOp Add = SkillProgramEffectOp.AddDamageCardTarget;
    private const SkillProgramEffectOp Obtain = SkillProgramEffectOp.DistributeCompletedTrick;

    [ProgramCatalogValidation(925690)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id is not (Wuwei or Handan) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Add or Obtain)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Add or Obtain))) return;
        if (program.Activations.Count != 0 || program.Triggers is not
            [{ OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, SingleActionInstance: true,
               IsSkillInvocation: true, MarkerCost: null, UsageLimit: 1,
               UsageScope: SkillUsageScope.Turn, DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: var op, Target: SkillProgramEffectTarget.Owner }] } trigger] ||
            (program.Id, trigger.Id, trigger.Window, trigger.Optional, trigger.IncludeResponseUses, op) is not
                ((Wuwei, "add", SkillProgramTriggerWindow.CardUseTargetsFinalized, true, false, Add) or
                 (Handan, "obtain", SkillProgramTriggerWindow.CardUseCompleted, false, true, Obtain)))
            throw new InvalidOperationException($"{path}: map target rewards require the exact card action once per turn.");
    }

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedInstantTrickRequirement, 925690)]
    internal bool NeedsTrickWindow(ProgramTargetCardWindowQuery query) =>
        RuntimeSkills.RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(query.Kind) && content.HasTriggerOperation(Add);

    // A completed use has already left Processing. Only its own finish entries
    // are available, even if another skill puts the same card back in Discard.
    private int[] Available(ProgramCardTriggerWindowFrame window)
    {
        var action = window.Action;
        if (action.PhysicalCards.Count == 0 || !CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(action.EffectiveKind) ||
            RuntimeSkills.RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(action.EffectiveKind)) return [];
        if (window.CompletedResponseReturn is { Kind: ProgramCompletedResponseKind.Nullification, IsCommitted: false } &&
            action is { Type: CardActionType.Response, EffectiveKind: CardKind.Nullification })
            return responses.CaptureResponseCompletionCosts(action, ProgramCardContinuation.NullificationResponse, window.ParentFrameId)
                .Where(m => m.From == CardLocation.Processing && m.To == CardLocation.DiscardPile &&
                    entries.CurrentEntry(CardLocation.DiscardPile, m.CardId) == m.Sequence)
                .Select(m => m.CardId).ToArray();

        if (action.Type != CardActionType.Use || window.Continuation != ProgramCardContinuation.CompletedCard ||
            frames.Find(window.ParentFrameId) is not CardUseFrame { Step: ResolutionFrameStep.Completed,
                Action: { } original, NativeUseDiscardEntries: { } finished } ||
            original.ActionId != action.ActionId || original.ActorSeat != action.ActorSeat) return [];
        return finished.Where(e => action.PhysicalCards.Any(c => c.CardId == e.CardId) &&
            entries.CurrentEntry(CardLocation.DiscardPile, e.CardId) == e.Sequence).Select(e => e.CardId).ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925690, Add, Obtain)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        Candidates(gate.Candidate, gate.Context, out _, out _).Length != 0;

    private CharacterState[] Candidates(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context,
        out CardUseFrame? use, out int[] materials)
    {
        use = null;
        materials = [];
        var owner = candidate.OwnerSeat;
        if (!players.At(owner).IsAlive || context.OwnerSeat != owner ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.Action.ActorSeat != owner || !extra.DesignatedExtraTargetCandidateMatches(candidate, context, window))
            return [];
        if (candidate.SkillId == Wuwei && candidate.BindingId == "add" &&
            ChangeParticipantMarkerDescriptor.IsDamageCard(window.Action.EffectiveKind) &&
            extra.TryGetDesignatedExtraTargetUse(owner, context, out var current, out _))
        {
            use = current;
            return players.Players.Where(p => extra.CanBeAdditionalDamageCardTarget(current, p)).ToArray();
        }
        if (candidate.SkillId != Handan || candidate.BindingId != "obtain" ||
            context.Window != SkillProgramTriggerWindow.CardUseCompleted) return [];
        materials = Available(window);
        return materials.Length == 0 ? [] : players.Players.Where(p => p.IsAlive).ToArray();
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, out CardUseFrame? use, out int[] materials)
    {
        if (frame.InstructionIndex != 1 || frame.TriggerId is not { } binding ||
            frame.WindowContext is not { } context || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            frames.Top?.Id != frame.Id || frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("A map target choice lost its card action.");
        return Candidates(new(frame.OwnerSeat, frame.SkillId, binding, frame.SkillInstanceId, frame.GameplayHash, 0),
            context, out use, out materials).Select(p => new PromptChoice(new($"{Select}.{frame.Id}.{p.Seat}"),
                p.Name, [], [p.Seat], new Dictionary<string, string> { ["program-action"] = Select })).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        var choices = Choices(frame, out _, out _);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            frame.SkillId == Wuwei ? "选择一个额外目标。" : "选择一名角色获得此锦囊牌。",
            [], choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Add, Obtain)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => frame.SkillId == Handan
        ? prompt.Choices.Single(c => c.Targets.Single() == frame.OwnerSeat)
        : prompt.Choices.OrderBy(c => facts.SamePublicTeam(players.At(frame.OwnerSeat),
            players.At(c.Targets.Single()))).ThenBy(c => c.Targets.Single() == frame.OwnerSeat).First();

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current is not { IsPrivate: true } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.SkillPrompt?.SkillId != frame.SkillId ||
            Choices(frame, out var use, out var materials).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("The map reward requires a current legal target of this action.");
        prompts.Clear();
        var target = choice.Targets.Single();
        if (use is not null)
        {
            var targets = Array.AsReadOnly(use.TargetSeats.Append(target).ToArray());
            var action = extra.CloneDesignatedExtraTargetAction(use.Action!, targets);
            var updated = use with { TargetSeats = targets, Action = action, TargetsAdjusted = true,
                Enhancements = use.Enhancements | CurrentCardEnhancement.ExtraTarget };
            roles.UpdateProgramRoleCardUse(updated, action);
            events.AdvanceFact(new ProgramCardUseTargetAddedEvent(frame.Id, frame.SkillId, frame.OwnerSeat, use.Id, target));
            refresh.RefreshCurrentUseAddedTargetCandidates(updated, [target]);
        }
        else
        {
            atomic.MoveProgramCardsFromMultipleSources(materials, CardLocation.Hand(target),
                new("skill-program.ol:map-handan.obtain"), disclosure: CardMovementDisclosure.FaceUp, producerFrameId: frame.Id);
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        frames.AdvanceProgram(frame.Id);
    }
}
