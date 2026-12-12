using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class SelectTurnDiscardsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SelectTurnDiscards;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(
        Triggered: ProgramTrackedFact.ActualTurnDiscardEntries, Activated: ProgramTrackedFact.ActualTurnDiscardEntries);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (effect, context) => context.Draw(effect));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "condition");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.SelectedTarget)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: selectTurnDiscards requires selectedTarget.");
        return new(Op, target, DrawProgramOperationDescriptor.Amount(reader, 20), reader.Condition());
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new ReadSelectedTarget()];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<ISelectTurnDiscards>().Begin(frame, targetSeat, effect.Amount);
}

internal interface ISelectTurnDiscards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int recipientSeat, int amount);
}

internal sealed record TurnDiscardSelection(int InstructionIndex, int TurnNumber, int RecipientSeat, int Amount,
    IReadOnlyList<ActualTurnDiscardEntry> Offered, IReadOnlyList<int> Selected);

public sealed partial record ProgramSkillFrame
{
    internal TurnDiscardSelection? TurnDiscards { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class SelectTurnDiscardsRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramTurnQueries turn, IActualTurnDiscardEntries discards,
    IMatchParticipantStateAccess participants, ICardZoneQueries zones, CoreGameEngineProgramAtomicCardMovesEntries moves,
    IBoundCardMovementContinuationHost movement) : ISelectTurnDiscards
{
    private const string Action = "select-turn-discards";

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int recipientSeat, int amount)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.TurnDiscards is not null || frame.PendingMovementContinuation is not null || frames.Top?.Id != frame.Id ||
            frame.SelectedTargetSeats is not [var target] || target != recipientSeat)
            throw new InvalidOperationException("Discard selection requires a single current recipient.");

        // Preserve physical entries, not just ids. Leaving and re-entering the pile ends this offer.
        var offered = discards.Current();
        if (offered.Count < amount) return SkillProgramStepOutcome.Continue;
        Publish(frame, new(frame.InstructionIndex, turn.TurnNumber, recipientSeat, amount,
            Array.AsReadOnly(offered.ToArray()), []));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private static ChoiceId Id(ProgramSkillFrame frame, TurnDiscardSelection state, ActualTurnDiscardEntry entry) =>
        new(FormattableString.Invariant($"{Action}.{frame.Id}.{state.InstructionIndex}.{state.Selected.Count + 1}.{entry.Sequence}.{entry.CardId}"));

    private void Publish(ProgramSkillFrame frame, TurnDiscardSelection state)
    {
        var skill = content.Skill(frame.SkillId);
        var recipient = participants.At(state.RecipientSeat);
        var pick = state.Selected.Count + 1;
        var cards = zones.CardsAt(CardLocation.DiscardPile).ToDictionary(card => card.Id);
        var choices = state.Offered.Where(entry => !state.Selected.Contains(entry.CardId) &&
            discards.IsCurrent(entry.CardId, entry.Sequence)).Select(entry =>
        {
            var card = cards[entry.CardId];
            return new PromptChoice(Id(frame, state, entry),
                $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                [card.Id], [], new Dictionary<string, string>
                {
                    ["program-action"] = Action, ["card-id"] = card.Id.ToString(CultureInfo.InvariantCulture),
                    ["pick"] = pick.ToString(CultureInfo.InvariantCulture)
                });
        }).ToArray();
        if (choices.Length < state.Amount - state.Selected.Count)
            throw new InvalidOperationException("Discard selection lost its original candidates.");

        frames.ReplaceTop(frame with { TurnDiscards = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"从本回合进入弃牌堆的牌中为{recipient.Name}选择第{pick}/{state.Amount}张牌。",
            choices.Select(choice => choice.Cards[0]).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = recipient.Seat,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description), Choices = choices
        }, participants.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(SkillProgramEffectOp.SelectTurnDiscards)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        var recipient = participants.At(frame.SelectedTargetSeats.Single());
        var cards = zones.CardsAt(CardLocation.DiscardPile).ToDictionary(card => card.Id);
        return decision.Choices.OrderByDescending(choice =>
            CoreNativeAiDecisionsRuntime.GetKeepValue(cards[choice.Cards.Single()], recipient)).First();
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { TurnDiscards: { } state } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger } pending || pending.PlayerSeat != frame.OwnerSeat ||
            pending.TargetSeat != state.RecipientSeat || frame.SelectedTargetSeats is not [var recipient] ||
            recipient != state.RecipientSeat || !participants.At(frame.OwnerSeat).IsAlive || !participants.At(recipient).IsAlive ||
            frame.InstructionIndex != state.InstructionIndex || turn.TurnNumber != state.TurnNumber ||
            frame.PendingMovementContinuation is not null || state.Selected.Count >= state.Amount ||
            ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect is not { Op: SkillProgramEffectOp.SelectTurnDiscards } effect ||
            effect.Amount != state.Amount ||
            choice.Cards is not [var id] || choice.Targets.Count != 0 || state.Selected.Contains(id) ||
            !state.Offered.Any(entry => entry.CardId == id && Id(frame, state, entry) == choice.Id))
            throw new InvalidOperationException("Discard selection lost its active frame, recipient or current choice.");

        var selected = state.Selected.Append(id).ToArray();
        if (selected.Any(cardId => !state.Offered.Any(entry =>
                entry.CardId == cardId && discards.IsCurrent(cardId, entry.Sequence))))
            throw new InvalidOperationException("A chosen discard no longer occupies its original pile entry.");
        prompts.Clear();
        if (selected.Length < state.Amount)
        {
            Publish(frame, state with { Selected = Array.AsReadOnly(selected) });
            return;
        }

        // One native gain for the entire selection. The ordinary movement continuation owns all child windows.
        frames.ReplaceTop(frame with { TurnDiscards = null });
        moves.MoveProgramCardsFromMultipleSources(selected, CardLocation.Hand(recipient), new("skill-program.select-turn-discards"),
            disclosure: CardMovementDisclosure.FaceUp, producerFrameId: frame.Id);
        if (movement.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
