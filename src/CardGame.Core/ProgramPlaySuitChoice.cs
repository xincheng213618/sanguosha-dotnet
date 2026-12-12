using System.Globalization;
using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

public sealed partial class SkillProgramEffect
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OncePerPhase { get; internal init; }
}

internal sealed class ChoosePlaySuitDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler,
    IActualPlayPhaseUseLedgerOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChoosePlaySuit;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Activated: ProgramTrackedFact.ActualCardUseSuit);
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.ChooseOption, static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "resultBind", "oncePerPhase");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind"))
            { OncePerPhase = reader.Has("oncePerPhase") && reader.RequiredBool("oncePerPhase") };
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new CreateChoiceResult(effect.ResultBind!, Suits.Select(s => s.Id).ToArray()),
         new CreateNumberBinding("choice-number:" + effect.ResultBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IPlaySuitChoices>().Offer(frame);

    internal static readonly (Suit Suit, string Id, string Name)[] Suits =
        [(Suit.Spade, "spade", "黑桃"), (Suit.Heart, "heart", "红桃"),
         (Suit.Club, "club", "梅花"), (Suit.Diamond, "diamond", "方片")];

    internal static string Key(string activation, SkillProgramEffect effect, string suit) =>
        $"play-suit:{activation}:{effect.ResultBind}:{suit}";
}

internal interface IPlaySuitChoices : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Offer(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PlaySuitChoices(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramBindingFacts bindings, IActualPlaySuitCounts counts, IProgramRuntimeEvents events,
    IKernelSkillRuntimeStateAccess state, IProgramPaidCardFacts cards) : IPlaySuitChoices
{
    private const string Action = "choose-play-suit";

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, 924282, SkillProgramEffectOp.ChoosePlaySuit)]
    internal bool CanStart(ProgramActivationLegalityContext context)
    {
        var seat = context.OwnerSeat;
        if (context.Features.InitialDiscardPayments is [{ Amount: 1, CountExpression: null,
            ChooserRef.Kind: ProgramParticipantRef.Owner, Zones: [CardZoneKind.Hand, CardZoneKind.Equipment] }] &&
            !cards.Hand(seat).Concat(cards.Equipment(seat)).Any(card =>
                !cards.SelfDiscardForbidden(seat, card, cards.Location(card.Id), OwnedCardMoveIntent.Discard)))
            return false;

        return context.Features.ForOperation(SkillProgramEffectOp.ChoosePlaySuit).All(effect =>
            ChoosePlaySuitDescriptor.Suits.Any(suit => Available(seat, context.SkillId, context.Activation.Id, effect, suit.Id)));
    }

    private bool Available(int seat, string skill, string activation, SkillProgramEffect effect, string suit) =>
        !effect.OncePerPhase || state._skillRuntimeState.GetUsage(seat, skill,
            ChoosePlaySuitDescriptor.Key(activation, effect, suit), SkillUsageScope.Phase) == 0;

    private SkillProgramEffect Read(ProgramSkillFrame frame)
    {
        var plan = ProgramInstructionResolver.Default.Resolve(frame, bindings.Skill(frame.SkillId).Program!);
        var effect = plan.GetPausedInstruction(frame.InstructionIndex).Effect;
        if (plan.Activation is null || effect.Op != SkillProgramEffectOp.ChoosePlaySuit ||
            !cards.IsAlive(frame.OwnerSeat) || frame.ChoiceBindings.Any(b => b.Name == effect.ResultBind))
            throw new InvalidOperationException("A suit choice needs the original unresolved activation.");
        return effect;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, SkillProgramEffect effect) =>
        ChoosePlaySuitDescriptor.Suits.Where(s => Available(frame.OwnerSeat, frame.SkillId, frame.ActivationId, effect, s.Id))
            .Select(s =>
            {
                var count = counts.CountUses(frame.OwnerSeat, s.Suit).ToString(CultureInfo.InvariantCulture);
                return new PromptChoice(new($"{Action}.{frame.Id}.{frame.InstructionIndex}.{s.Id}"), $"{s.Name}（已使用{count}张）",
                    [], [], new Dictionary<string, string>
                    { ["program-action"] = Action, ["option-id"] = s.Id, ["count"] = count });
            }).ToArray();

    public SkillProgramStepOutcome Offer(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        var choices = Options(frame, Read(frame));
        if (choices.Length == 0) throw new InvalidOperationException("No suit remains for the active choice.");
        var skill = bindings.Skill(frame.SkillId);
        var question = $"【{skill.Name}】请选择一种花色";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, question, [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = frame.OwnerSeat,
            SkillPrompt = new(frame.SkillId, skill.Name, question, skill.Description),
            Choices = Array.AsReadOnly(choices)
        }, bindings.IsHuman(frame.OwnerSeat));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(SkillProgramEffectOp.ChoosePlaySuit)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        var paid = frame.CardSetBindings.LastOrDefault(b => b.FrozenRevealedSuit.HasValue)?.FrozenRevealedSuit;
        return decision.Choices.OrderByDescending(c => int.Parse(c.Parameters["count"], CultureInfo.InvariantCulture))
            .ThenByDescending(c => string.Equals(c.Parameters["option-id"], paid?.ToString(), StringComparison.OrdinalIgnoreCase))
            .First();
    }

    [ProgramAnswer(Action)]
    internal void Accept(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } pending ||
            pending.PlayerSeat != frame.OwnerSeat || pending.TargetSeat != frame.OwnerSeat ||
            pending.SkillPrompt?.SkillId != frame.SkillId)
            throw new InvalidOperationException("The suit choice lost its original question.");
        var effect = Read(frame);
        var offered = Options(frame, effect);
        var choice = offered.SingleOrDefault(c => c.Id == selected.Id);
        if (choice is null || !pending.Choices.Select(c => c.Id).SequenceEqual(offered.Select(c => c.Id)) ||
            selected.Cards.Count != 0 || selected.Targets.Count != 0 || selected.Parameters.Count != choice.Parameters.Count ||
            choice.Parameters.Any(p => selected.Parameters.GetValueOrDefault(p.Key) != p.Value))
            throw new InvalidOperationException("The selected suit or its phase count is unavailable.");

        var suit = choice.Parameters["option-id"];
        var key = ChoosePlaySuitDescriptor.Key(frame.ActivationId, effect, suit);
        if (effect.OncePerPhase && !state._skillRuntimeState.TryConsumeUsage(
                frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Phase, 1))
            throw new InvalidOperationException("The suit was already chosen in this phase.");
        var result = new ProgramChoiceResultBinding(effect.ResultBind!, suit, frame.OwnerSeat)
            { Number = int.Parse(choice.Parameters["count"], CultureInfo.InvariantCulture) };
        prompts.Clear();
        frames.ReplaceTop(frame with { ChoiceBindings = Array.AsReadOnly(frame.ChoiceBindings.Append(result).ToArray()) });
        if (effect.OncePerPhase)
            events.AdvanceFact(new SkillUsageConsumedEvent(frame.OwnerSeat, frame.SkillId, key, SkillUsageScope.Phase, 1));
        events.AdvanceFact(new ProgramOptionChosenEvent(frame.Id, frame.SkillId, frame.ActivationId,
            frame.OwnerSeat, effect.ResultBind!, suit, frame.OwnerSeat, choice.Label));
        frames.AdvanceProgram(frame.Id);
    }
}

[ProgramSelectionModule(ProgramSelectionStage.AiHint, 924282, SkillProgramEffectOp.ChoosePlaySuit)]
internal sealed class PlaySuitDrawHint : IProgramSelectionAiDecorator
{
    public SkillProgramAiHint Decorate(ProgramSelectionContext context, SkillProgramAiHint hint, IProgramSelectionQueries queries)
    {
        var effect = context.Features.ForOperation(SkillProgramEffectOp.ChoosePlaySuit).First();
        if (!context.Activation.Effects.Any(e => e is { Op: SkillProgramEffectOp.Draw,
                Target: SkillProgramEffectTarget.Owner, AmountExpression: { Op: "choiceNumber" } amount } &&
                amount.Name == effect.ResultBind))
            return hint;
        var state = queries.Get<IProgramSelectionPhaseLimitState>();
        var counts = queries.Get<IActualPlaySuitCounts>();
        var draw = ChoosePlaySuitDescriptor.Suits.Where(s => !effect.OncePerPhase ||
                state.PhaseUsage(context.OwnerSeat, context.SkillId,
                    ChoosePlaySuitDescriptor.Key(context.Activation.Id, effect, s.Id)) == 0)
            .Select(s => counts.CountUses(context.OwnerSeat, s.Suit)).DefaultIfEmpty().Max();
        // A zero-count suit is legal but spending a card for no draw is unprofitable.
        return hint with
        {
            OwnerDraw = hint.OwnerDraw + draw,
            ValueAdjustment = hint.ValueAdjustment - (draw == 0 && context.Features.InitialDiscardPayments.Count > 0 ? 20d : 0d)
        };
    }
}
