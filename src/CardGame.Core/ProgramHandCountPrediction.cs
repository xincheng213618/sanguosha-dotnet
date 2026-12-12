using System.Globalization;
using CardGame.Core.EngineOwners;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_ProgramCardPayments;

namespace CardGame.Core;

// A prediction produces two numbers on the original binding. Follow-up rewards
// and penalties are ordinary effects and have no access to the private hand.
internal sealed class GuessMatchingHandCountDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GuessMatchingHandCount;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.ChooseOption, static (_, context) => context.PublicControlValue(2));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "maxStreak", "resultBind", "outcomeBind");
        var limit = reader.RequiredInt("maxStreak");
        if (limit is < 1 or > 20)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}.maxStreak: expected 1 to 20.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), limit, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind")) { OutcomeBind = reader.RequiredIdentifier("outcomeBind") };
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted),
         new CreateNumberBinding(effect.ResultBind!), new CreateNumberBinding(effect.OutcomeBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IHandCountPredictions>().Offer(frame);
}

internal interface IHandCountPredictions : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Offer(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class HandCountPredictions(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramBindingFacts bindings, ICardZoneQueries zones, IProgramRuntimeEvents events,
    IKernelSkillRuntimeStateAccess state, IMatchParticipantStateAccess participants) : IHandCountPredictions
{
    private const string Action = "guess-matching-hand-count";

    private (CardActionContext Action, SkillProgramEffect Effect) Read(ProgramSkillFrame frame)
    {
        var action = CommittedUseWindow.Require(frames, frame).Action;
        var plan = ProgramInstructionResolver.Default.Resolve(frame, bindings.Skill(frame.SkillId).Program!);
        var effect = plan.GetPausedInstruction(frame.InstructionIndex).Effect;
        if (effect.Op != SkillProgramEffectOp.GuessMatchingHandCount || frame.OwnerSeat == action.ActorSeat ||
            !participants.At(frame.OwnerSeat).IsAlive || !participants.At(action.ActorSeat).IsAlive ||
            ProgramExpressionCapturedNumbers.Read(frame, effect.ResultBind!) is not null ||
            ProgramExpressionCapturedNumbers.Read(frame, effect.OutcomeBind!) is not null)
            throw new InvalidOperationException("A hand count prediction needs its original observer and unpaid bindings.");
        return (action, effect);
    }

    private static ChoiceId Id(ProgramSkillFrame frame, string value) =>
        new($"{Action}.{frame.Id}.{frame.InstructionIndex}.{value}");

    public SkillProgramStepOutcome Offer(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        var (action, _) = Read(frame);
        var skill = bindings.Skill(frame.SkillId);
        var category = GetProgramCardCategory(action.EffectiveKind) switch
        {
            SkillProgramCardCategory.Basic => "基本牌",
            SkillProgramCardCategory.Equipment => "装备牌",
            _ => "锦囊牌"
        };
        var count = zones.Count(CardLocation.Hand(action.ActorSeat));
        var question = $"【{skill.Name}】{bindings.Name(action.ActorSeat)}剩余的{count}张手牌中有几张{category}？";
        var choices = Enumerable.Range(0, count + 1).Select(n =>
        {
            var value = n.ToString(CultureInfo.InvariantCulture);
            return new PromptChoice(Id(frame, value), $"{value}张", [], [],
                new Dictionary<string, string> { ["program-action"] = Action, ["option-id"] = value });
        }).ToArray();
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, question, [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = action.ActorSeat,
            SkillPrompt = new(frame.SkillId, skill.Name, question, skill.Description),
            Choices = Array.AsReadOnly(choices)
        }, bindings.IsHuman(frame.OwnerSeat));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(SkillProgramEffectOp.GuessMatchingHandCount)]
    internal PromptChoice Guess(PendingDecision decision, ProgramSkillFrame frame)
    {
        // Estimate from the public hand size and card class only, before looking at any hidden cards.
        var size = decision.Choices.Count - 1;
        var predicted = GetProgramCardCategory(frame.WindowContext!.CardUse!.EffectiveKind) switch
        {
            SkillProgramCardCategory.Basic => (size + 1) / 2,
            SkillProgramCardCategory.Trick => (size + 1) / 3,
            _ => (size + 1) / 6
        };
        return decision.Choices[predicted];
    }

    [ProgramAnswer(Action)]
    internal void Accept(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } pending ||
            pending.PlayerSeat != frame.OwnerSeat || pending.SkillPrompt?.SkillId != frame.SkillId)
            throw new InvalidOperationException("The prediction lost its original private question.");
        var (action, effect) = Read(frame);
        var value = selected.Parameters.GetValueOrDefault("option-id");
        var hand = zones.CardsAt(CardLocation.Hand(action.ActorSeat));
        if (pending.TargetSeat != action.ActorSeat || selected.Cards.Count != 0 || selected.Targets.Count != 0 ||
            selected.Parameters.GetValueOrDefault("program-action") != Action || pending.Choices.Count != hand.Count + 1 ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var prediction) ||
            (uint)prediction > (uint)hand.Count || value != prediction.ToString(CultureInfo.InvariantCulture) ||
            selected.Id != Id(frame, value) || pending.Choices[prediction].Id != selected.Id)
            throw new InvalidOperationException("The prediction does not belong to the offered range.");

        var category = GetProgramCardCategory(action.EffectiveKind);
        var error = Math.Abs(prediction - hand.Count(card => GetProgramCardCategory(card.Kind) == category));
        var key = $"prediction:{frame.TriggerId}:{effect.ResultBind}@{frame.SkillInstanceId}";
        var usage = state._skillRuntimeState;
        var streak = usage.GetUsage(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Game);
        prompts.Clear();
        if (error != 0)
        {
            usage.ClearUsage(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Game);
            streak = 0;
        }
        else if (usage.TryConsumeUsage(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Game, effect.Amount))
            ++streak;
        var resolved = ProgramExpressionCapturedNumbers.Bind(frame, effect.ResultBind!, streak);
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(resolved, effect.OutcomeBind!, error));
        events.AdvanceFact(new ProgramOptionChosenEvent(frame.Id, frame.SkillId, frame.TriggerId!,
            frame.OwnerSeat, effect.ResultBind!, value, frame.OwnerSeat, selected.Label));
        frames.AdvanceProgram(frame.Id);
    }
}
