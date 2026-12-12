using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class DiscardReceivedOrGiveOtherCategoryDescriptor
    : ProgramOwnerChoiceDescriptor<DiscardReceivedOrGiveOtherCategoryDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DiscardReceivedOrGiveOtherCategory;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.MovementTiming | ProgramTrackedFact.NativeGive | ProgramTrackedFact.NativeLogicalDiscard);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(8));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsMoved)];

    [ProgramCatalogValidation(924500)]
    internal static void Validate(string path, SkillProgram program)
    {
        foreach (var trigger in program.Triggers)
            if (trigger.Effects.Any(e => e.Op == SkillProgramEffectOp.DiscardReceivedOrGiveOtherCategory) &&
                trigger.MovementOccurrence != SkillProgramMovementOccurrence.PerOwnerCardsReceived)
                throw new InvalidOperationException($"{path}: the payment requires the recipient's original delivery.");
    }
}

internal sealed record ReceivedCardPayment(int InstructionIndex, long BatchId, int Recipient);
public sealed partial record ProgramSkillFrame
{
    internal ReceivedCardPayment? ReceivedPayment { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ReceivedCardPayments(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    ICurrentHandEntryQueries entries, IOwnedCardMoveQueries restrictions, INativeLogicalDiscardOperations discards,
    CoreGameEngineProgramCardPaymentsEntries payments, IProgramBoundCardMovementOperations moves,
    IProgramChildWindows children)
    : IProgramFrameOperation<DiscardReceivedOrGiveOtherCategoryDescriptor>
{
    private const int Order = 924500;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.DiscardReceivedOrGiveOtherCategory;
    private const string Discard = "received-discard", Give = "received-give";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool HasDelivery(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext is { SourceSeat: { } source, TargetSeat: { } recipient, ReceivedCards.Count: > 0 } &&
        source == gate.OwnerSeat && recipient != source && players.At(recipient).IsAlive;

    private ProgramSkillWindowContext Delivery(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.CardsMoved,
                MovementBatch: { } batch, ReceivedCards.Count: > 0, TargetSeat: { } recipient } context ||
            frames.ParentOf(frame.Id) is not CardsMovedTriggerWindowFrame window ||
            window.Id != context.ParentFrameId || window.Batch != batch || context.SourceSeat != frame.OwnerSeat ||
            recipient == frame.OwnerSeat || context.ReceivedCards.Any(m =>
                batch.OwnedAcquisitionSource(m).OwnerSeat != frame.OwnerSeat || m.To != CardLocation.Hand(recipient)) ||
            ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect.Op != Op)
            throw new InvalidOperationException("The recipient choice lost its owned delivery or movement window.");
        return context;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        var context = Delivery(frame);
        var actor = context.TargetSeat!.Value;
        var options = Options(frame, context);
        if (options.Length == 0) return SkillProgramStepOutcome.Continue;
        if (options is [var only])
        {
            Pay(frame, context, only);
            return SkillProgramStepOutcome.AwaitChild;
        }

        var skill = content.Skill(frame.SkillId);
        var give = $"交给{players.At(frame.OwnerSeat).Name}一张与所获牌类别均不同的牌。";
        var message = options[0].Parameters["program-action"] == Discard ? "弃置本次获得的牌，或" + give : give;
        prompts.Set(new(DecisionKind.ProgramTrigger, actor, message,
            options.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, players.At(actor).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, ProgramSkillWindowContext context)
    {
        var actor = context.TargetSeat!.Value;
        if (!players.At(actor).IsAlive || !players.At(frame.OwnerSeat).IsAlive) return [];
        var incoming = context.ReceivedCards!;
        var hand = CardLocation.Hand(actor);
        var options = new List<PromptChoice>();
        PromptChoice Option(string action, string label, IReadOnlyList<int> ids) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{frame.InstructionIndex}.{ids[0]}")), label, ids, [],
                new Dictionary<string, string> { ["program-action"] = action });

        // Discard requires the whole original delivery in the same stay in hand.
        // The forbidden categories for a return gift remain the original ones.
        if (incoming.All(m => entries.CurrentHandEntry(actor, m.CardId) == m.Sequence &&
            !restrictions.IsSelfHandCategoryDiscardForbidden(actor,
                zones.CardsAt(hand).Single(card => card.Id == m.CardId), hand, OwnedCardMoveIntent.Discard)))
            options.Add(Option(Discard, $"弃置本次获得的{incoming.Count}张牌", incoming.Select(m => m.CardId).ToArray()));
        var categories = incoming.Select(m => CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(m.CardKind)).ToHashSet();
        var gifts = payments.BuildOwnedCardPaymentChoices(frame.Id, actor, actor,
            [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Transfer,
            canSelect: (_, card) => !card.IsGeneralWeapon &&
                !categories.Contains(CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(card.Kind)),
            destination: SkillProgramCardDestination.OwnerHand, destinationSeat: frame.OwnerSeat);
        foreach (var gift in gifts)
            options.Add(Option(Give, gift.Description, gift.Cards));
        return options.ToArray();
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision decision)
    {
        var actor = players.At(decision.PlayerSeat);
        var owned = zones.CardsAt(CardLocation.Hand(actor.Seat)).Concat(zones.CardsAt(CardLocation.Equipment(actor.Seat)))
            .ToDictionary(card => card.Id);
        return decision.Choices.OrderBy(choice =>
            choice.Cards.Sum(id => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[id], actor))).First();
    }

    [ProgramAnswer(Discard, Give)]
    internal void Answer(PromptChoice answer)
    {
        if (frames.Top is not ProgramSkillFrame { ReceivedPayment: null, PendingMovementContinuation: null } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } prompt ||
            prompt.SkillPrompt?.SkillId != frame.SkillId || Delivery(frame) is not { } context ||
            prompt.PlayerSeat != context.TargetSeat ||
            Options(frame, context).SingleOrDefault(c => c.Id == answer.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(answer.Cards) || answer.Targets.Count != 0 ||
            accepted.Parameters["program-action"] != answer.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("A recipient must pay using the current private delivery choice.");
        prompts.Clear();
        Pay(frame, context, accepted);
    }

    private void Pay(ProgramSkillFrame frame, ProgramSkillWindowContext context, PromptChoice choice)
    {
        var actor = context.TargetSeat!.Value;
        var payment = new ReceivedCardPayment(frame.InstructionIndex, context.MovementBatch!.Id, actor);
        ProgramStageRuntime.Issue(frames, frame with
        {
            ReceivedPayment = payment, PendingMovementContinuation = new(actor, 0, null)
        }, committed =>
        {
            if (choice.Parameters["program-action"] == Discard)
            {
                discards.MoveProgram(committed, actor, choice.Cards, new($"skill-program.{frame.SkillId}.discard"));
                return;
            }
            var id = choice.Cards.Single();
            var from = zones.GetLocation(id);
            var card = zones.CardsAt(from).Single(c => c.Id == id);
            moves.Move(card, from, CardLocation.Hand(frame.OwnerSeat), new($"skill-program.{frame.SkillId}.give"),
                new(frame.Id, actor, frame.OwnerSeat, [id], moves.Sequence),
                from.Zone == CardZoneKind.Hand ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.FaceUp);
        });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { ReceivedPayment: { } payment } frame || frame.Id != id) return false;
        if (payment.InstructionIndex != frame.InstructionIndex || payment.BatchId != frame.WindowContext?.MovementBatch?.Id ||
            frame.PendingMovementContinuation?.SubjectSeat != payment.Recipient)
            throw new InvalidOperationException("The delivered-card payment lost its original child return.");
        if (children.Begin(frame.Id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frames.ActiveProgram(id) with { ReceivedPayment = null, PendingMovementContinuation = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnPayment(ProgramSkillFrame frame) => frame.ReceivedPayment is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Paid(ProgramSkillFrame frame) => frame.ReceivedPayment is not null;
}
