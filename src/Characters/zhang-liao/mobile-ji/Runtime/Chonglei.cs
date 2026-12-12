using System.Globalization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveChongleiDescriptor : ProgramOwnerChoiceDescriptor<ResolveChongleiDescriptor>, IProgramPhaseTriggerLimit
{
    public int PhaseLimit(CharacterState owner, int alivePlayerCount) => Math.Max(0, alivePlayerCount - 1);
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveChonglei;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualPlayPhase);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(6));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardResponseCompleted)];
}

internal sealed record ChongleiPair(long PhaseToken, long UseId, long ResponseId, int Other);

public sealed partial record ProgramSkillFrame
{
    internal ChongleiPair? Chonglei { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Chonglei(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, IActualDiscardRecoveryPhaseQueries phases,
    ICardZoneQueries cards, CoreGameEngineProgramCardPaymentsEntries payments, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost continuations) : IProgramFrameOperation<ResolveChongleiDescriptor>
{
    internal const string Skill = "mobile:chonglei";
    private const string Binding = "response", Take = "chonglei-take";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveChonglei;
    private const int Order = 924660;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.CardResponseCompleted,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Observer, Optional: false, IncludeResponseUses: false,
               IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: SkillUsageScope.Phase,
               PhaseLimitProvider: ResolveChongleiDescriptor, CardCategories.Count: 0, CardKinds.Count: 0,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Chonglei requires both directions of an actual completed response.");
    }

    private ChongleiPair? Pair(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardResponseCompleted, CardUse: { } card } ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } play || play.ActorSeat != owner ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame
                { ResponseCompletion: { CostsDrained: true } completion, Action: { Type: CardActionType.Response } reply } window ||
            completion.ActionId != reply.ActionId || card.CardActionId != reply.ActionId ||
            completion.CompletionActorSeat != card.ActorSeat || completion.ParentFrameId != window.ParentFrameId)
            return null;

        // A Slash played in a Duel answers the Duel itself. Only a counterspell
        // is a new use which can become the directly answered card in its chain.
        var parent = frames.Find(window.ParentFrameId);
        CardActionContext? answered;
        if (parent is NullificationWindowFrame { ChainDepth: > 1 } chain)
            answered = chain.DirectlyAnsweredCounterspell(reply.ActionId);
        else
        {
            if (parent is NullificationWindowFrame counter) parent = frames.Find(counter.ParentFrameId);
            if (parent is not CardUseFrame { Action: { Type: CardActionType.Use } original } ||
                reply.ParentActionId != original.ActionId) return null;
            answered = original;
        }
        var responder = completion.CompletionActorSeat;
        if (answered is null || answered.ActorSeat == responder ||
            (answered.ActorSeat != owner && responder != owner)) return null;
        var other = responder == owner ? answered.ActorSeat : responder;
        return participants.At(other).IsAlive && cards.Count(CardLocation.Hand(other)) > 0
            ? new(play.Token, answered.ActionId, reply.ActionId, other) : null;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Pair(gate.OwnerSeat, gate.Context) is not null;

    private PromptChoice[] Options(ProgramSkillFrame frame, ChongleiPair pair) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, pair.Other, [CardZoneKind.Hand],
            OwnedCardMoveIntent.Obtain, destination: SkillProgramCardDestination.OwnerHand)
        .Select(choice => choice with
        {
            Id = new($"{Take}.{choice.Id.Value}"),
            Parameters = new Dictionary<string, string>(choice.Parameters) { ["program-action"] = Take }
        }).ToArray();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.SkillId != Skill || frame.TriggerId != Binding || frame.InstructionIndex != 1 ||
            frame.Chonglei is not null || Pair(frame.OwnerSeat, frame.WindowContext) is not { } pair)
            throw new InvalidOperationException("Chonglei lost the original response or its play phase.");
        var choices = Options(frame, pair);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { Chonglei = pair });
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"获得{participants.At(pair.Other).Name}的一张手牌。",
            [], [pair.Other], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = pair.Other, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    // All slots are equally unknown to the chooser, including the AI.
    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => prompt.Choices[0];

    [ProgramAnswer(Take)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Chonglei: { } pair } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.TargetSeat != pair.Other ||
            Pair(frame.OwnerSeat, frame.WindowContext) != pair ||
            Options(frame, pair).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || supplied.Targets.Count != 0 ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Chonglei requires the original private hand slot.");
        var from = CardLocation.Hand(pair.Other);
        var card = cards.CardsAt(from)[int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture)];
        prompts.Clear();
        ProgramStageRuntime.Issue(frames, frame with { Chonglei = null }, active =>
            moves.Move(card, from, CardLocation.Hand(active.OwnerSeat), new("skill-program.mobile:chonglei.obtain"),
                disclosure: CardMovementDisclosure.FaceDown));
        if (continuations.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
