using System.Globalization;
using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HistoricalTrickResponseChoice? HistoricalTrickResponse { get; init; }
}

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HistoricalTrickResponseReturn? HistoricalTrickResponseReturn { get; init; }
}

public sealed record HistoricalTrickResponseChoice(CardKind Kind, long? ChildUseId = null, bool AwaitingAttackCleanup = false);
public sealed record HistoricalTrickResponseReturn(long ProgramId, int InstructionIndex, CardConversionSource Source,
    string GameplayHash, long UseId, long? ActionId);

internal interface IHistoricalTrickResponsePrograms
{
    SkillProgramStepOutcome Execute(ProgramSkillFrame frame, SkillProgramEffectOp operation);
}

internal abstract class HistoricalTrickResponseDescriptor : ProgramOperationDescriptorBase
{
    public override ISkillProgramEffectHandler Handler => new HistoricalTrickResponseHandler(Op);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "condition");
        return new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition());
    }
}

internal sealed class SuppressOwnIncomingResponseDescriptor : HistoricalTrickResponseDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SuppressOwnIncomingResponse;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ProhibitCurrentResponse, static (_, _) => { });
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized)];
}

internal sealed class OfferLastTrickOrDrawDescriptor : HistoricalTrickResponseDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.OfferLastTrickOrDraw;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards, static (_, _) => { });
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualCardUseHistory);
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
}

internal sealed class HistoricalTrickResponseHandler(SkillProgramEffectOp op) : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => op;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IHistoricalTrickResponsePrograms>().Execute(frame, op);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class HistoricalTrickResponses(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramContentQueries content,
    IActualCardUseHistoryQueries useHistory, IProgramOperationDraws draws, IAppliedResponseRules responseRules,
    IRecordedTrickUses tricks,
    IProgramDrawOperations drawResults, IBoundCardMovementContinuationHost drawMovements) : IHistoricalTrickResponsePrograms
{
    private const string PromptAction = "historical-trick-response-reward";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 78210)]
    internal bool AllowsResponseReward(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger,
        ProgramSkillWindowContext context)
    {
        if (!trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.OfferLastTrickOrDraw)) return true;
        var use = IncomingUse(context);
        return use?.ResponseRules?.Any(rule => rule.Forbid && rule.TargetSeat == candidate.OwnerSeat &&
            rule.Source is { } source && source.SkillId == candidate.SkillId &&
            source.OwnerSeat == candidate.OwnerSeat && source.SkillInstanceId == candidate.SkillInstanceId &&
            IsSuppressionBinding(source)) == true;
    }

    public SkillProgramStepOutcome Execute(ProgramSkillFrame frame, SkillProgramEffectOp operation)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (operation == SkillProgramEffectOp.SuppressOwnIncomingResponse)
        {
            if (IncomingUse(frame.WindowContext) is not { } incoming || frame.WindowContext?.TargetSeat != frame.OwnerSeat)
                throw new InvalidOperationException("A response waiver requires the original finalized target and incoming use.");
            responseRules.IssueResponseRule(incoming.Id, new(forbid: true, targetSeat: frame.OwnerSeat,
                source: Source(frame)));
            return SkillProgramStepOutcome.Continue;
        }

        var lastTrick = useHistory.FindLatestActualUseKind(frame.OwnerSeat,
            EngineOwners.CoreNativeCardClassificationsRuntime.IsOrdinaryTrick);
        if (lastTrick is null || tricks.Options(frame.OwnerSeat, lastTrick.Value).Count == 0) return Draw(frame);

        frame = frame with { HistoricalTrickResponse = new(lastTrick.Value) };
        frames.ReplaceTop(frame);
        var choices = Choices(frame);
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, $"【{skill.Name}】选择复用锦囊或摸牌。", [],
            choices.SelectMany(choice => choice.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private CardUseFrame? IncomingUse(ProgramSkillWindowContext? context) => context?.CardUse is { } incoming &&
        frames.Find(incoming.ParentCardUseFrameId) is CardUseFrame { Action: { Type: CardActionType.Use } action } use &&
        action.ActionId == incoming.CardActionId && EngineOwners.CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind)
            ? use : null;

    private bool IsSuppressionBinding(CardConversionSource source) => content.Skill(source.SkillId).Program!.Triggers.Any(trigger =>
        trigger.Id == source.BindingId && trigger.Effects.Any(effect => effect.Op == SkillProgramEffectOp.SuppressOwnIncomingResponse));

    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(frame.SkillId, frame.TriggerId!, frame.OwnerSeat, frame.SkillInstanceId);

    private IReadOnlyList<PromptChoice> Choices(ProgramSkillFrame frame)
    {
        var options = tricks.Options(frame.OwnerSeat, frame.HistoricalTrickResponse!.Kind);
        return Array.AsReadOnly(options.Select((option, index) => Choice(frame, index, option.Description, option.TargetSeats))
            .Append(Choice(frame, -1, "摸一张牌", [])).ToArray());
    }

    private static PromptChoice Choice(ProgramSkillFrame frame, int index, string text, IReadOnlyList<int> targets) =>
        new(new($"{PromptAction}.{frame.Id}.{index}"), text, [], targets,
            new Dictionary<string, string> { ["program-action"] = PromptAction, ["index"] = index.ToString(CultureInfo.InvariantCulture) });

    [ProgramAiChoice(SkillProgramEffectOp.OfferLastTrickOrDraw)]
    internal static PromptChoice ChooseResponseReward(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.Choices.Last();

    [ProgramAnswer(PromptAction)]
    internal void AnswerResponseReward(PromptChoice answer)
    {
        if (frames.Top is not ProgramSkillFrame { HistoricalTrickResponse: { ChildUseId: null } pending } frame ||
            prompts.Current?.PlayerSeat != frame.OwnerSeat || Choices(frame).SingleOrDefault(choice =>
                choice.Id == answer.Id && choice.Targets.SequenceEqual(answer.Targets)) is not { } accepted)
            throw new InvalidOperationException("The trick reward lost its original option or target list.");
        var index = int.Parse(accepted.Parameters["index"], CultureInfo.InvariantCulture);
        prompts.Clear();
        if (index < 0)
        {
            Draw(frame);
            return;
        }

        var option = tricks.Options(frame.OwnerSeat, pending.Kind)[index];
        var incoming = IncomingUse(frame.WindowContext) ??
            throw new InvalidOperationException("The trick reward lost its original completed card use.");
        tricks.Issue(frame, option, incoming.Id);
    }

    private SkillProgramStepOutcome Draw(ProgramSkillFrame frame) =>
        draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 1, new("skill-program.historical-trick-reward"));

    [ProgramNativeDrawReturn(SkillProgramEffectOp.OfferLastTrickOrDraw)]
    internal void CompleteDraw(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        if (outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 1)
            throw new InvalidOperationException("The response reward draw lost its original owner or quantity.");
        drawResults.PublishDrawCompleted(new(frame.Id, frame.InstructionIndex, outcome.RecipientSeat,
            outcome.RequestedCount, outcome.ActualDrawIds.Count));
        if (drawMovements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
