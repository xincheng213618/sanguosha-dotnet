using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed partial class ChunhuiRuntime
{
    private const string TargetAction = "chunhui-target", GiveAction = "chunhui-give", DiscardAction = "chunhui-discard";

    private static int Chooser(ProgramSkillFrame frame, ChunhuiResolution state) =>
        state.Payers.Count == 0 ? state.Giver ?? frame.OwnerSeat : state.Payers[state.Cursor];

    private void Check(ProgramSkillFrame frame, ChunhuiResolution state)
    {
        if (state.Turn != turn.TurnNumber || !Current(frame, state.Payers.Count == 0 ? Collect : Discard) ||
            (state.Payers.Count == 0
                ? state.Cursor != 0 || state.Giver is { } giver && (giver == frame.OwnerSeat || (uint)giver >= participants.Players.Count)
                : state.Giver is not null || state.Payers.Count % 2 != 0 || (uint)state.Cursor >= state.Payers.Count ||
                  state.Payers.Where((seat, index) => (uint)seat >= participants.Players.Count || (index % 2 == 0) != (seat == frame.OwnerSeat)).Any()))
            throw new InvalidOperationException("Chunhui lost its current turn, giver or payment order.");
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Chunhui: { } state } frame || frame.Id != id) return false;
        Check(frame, state);
        if (frame.PendingMovementContinuation is { } payment)
        {
            if (payment.SubjectSeat != Chooser(frame, state))
                throw new InvalidOperationException("Chunhui requires the original hand movement.");
            if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
            frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
            if (state.Payers.Count == 0) return Finish(frame);
            state = state with { Cursor = state.Cursor + 1 };
        }

        while (outcome._winner == Winner.None && (state.Payers.Count == 0 || state.Cursor < state.Payers.Count))
        {
            var chooser = Chooser(frame, state);
            if (participants.At(chooser).IsAlive && Choices(frame, state, chooser) is { Length: > 0 } choices)
            {
                frames.ReplaceTop(frame with { Chunhui = state });
                Publish(frame, chooser, choices);
                return true;
            }
            if (state.Payers.Count == 0) break;
            state = state with { Cursor = state.Cursor + 1 };
        }
        return Finish(frame);
    }

    private bool Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { Chunhui = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame) => frame.Chunhui is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool ContinueIssued(ProgramSkillFrame frame) => frame.Chunhui is not null;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainIssued(ProgramSkillFrame frame) =>
        frame.Chunhui is { Payers.Count: > 0 } || frame.Chunhui is not null && frame.PendingMovementContinuation is not null;

    private PromptChoice[] Choices(ProgramSkillFrame frame, ChunhuiResolution state, int actor)
    {
        PromptChoice Choice(string action, int value, string label) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{state.Cursor}.{value}")), label,
                action == TargetAction ? [] : [value], action == TargetAction ? [value] : [],
                new Dictionary<string, string> { ["program-action"] = action });
        if (state.Payers.Count == 0 && state.Giver is null)
            return participants.Players.Where(player => CanGive(frame.OwnerSeat, player))
                .Select(player => Choice(TargetAction, player.Seat, player.Name)).ToArray();
        var hand = CardLocation.Hand(actor);
        var giving = state.Giver is not null;
        return zones.CardsAt(hand).Where(card => giving ||
                !owned.IsSelfHandCategoryDiscardForbidden(actor, card, hand, OwnedCardMoveIntent.Discard))
            .Select(card => Choice(giving ? GiveAction : DiscardAction, card.Id,
                $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}"))
            .ToArray();
    }

    private void Publish(ProgramSkillFrame frame, int actor, PromptChoice[] choices)
    {
        var skill = content.Skill(Skill);
        var message = choices[0].Parameters["program-action"] switch
        {
            TargetAction => "春晖：选择一名有手牌的其他角色。",
            GiveAction => $"春晖：交给{participants.At(frame.OwnerSeat).Name}一张手牌。",
            _ => "春晖：弃置一张手牌。"
        };
        prompts.Set(new(DecisionKind.ProgramTrigger, actor, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(actor).IsHuman);
    }

    [ProgramAiChoice(Collect, Discard)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (decision.Choices[0].Targets.Count > 0)
            return decision.Choices.OrderByDescending(choice => zones.Count(CardLocation.Hand(choice.Targets[0]))).First();
        var hand = zones.CardsAt(CardLocation.Hand(decision.PlayerSeat));
        return decision.Choices.OrderBy(choice => hand.Single(card => card.Id == choice.Cards[0]).Kind switch
        {
            CardKind.Peach => 3, CardKind.Dodge or CardKind.Nullification => 2, _ => 1
        }).First();
    }

    [ProgramAnswer(TargetAction, GiveAction, DiscardAction)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Chunhui: { } state, PendingMovementContinuation: null } frame)
            throw new InvalidOperationException("Chunhui requires an open choice.");
        Check(frame, state);
        var actor = Chooser(frame, state);
        if (prompts.Current?.PlayerSeat != actor || !participants.At(actor).IsAlive ||
            Choices(frame, state, actor).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets))
            throw new InvalidOperationException("Chunhui requires a current target or the chooser's own hand card.");

        prompts.Clear();
        if (choice.Targets is [var giver])
            frames.ReplaceTop(frame with { Chunhui = state with { Giver = giver } });
        else if (state.Giver is not null)
            Give(frame, state, actor, choice.Cards[0]);
        else
            ProgramStageRuntime.Issue(frames, frame with { PendingMovementContinuation = new(actor, 0, null) },
                committed => discards.MoveProgram(committed, actor, choice.Cards, new("skill-program.ol:chunhui.discard")));
        Resume(frame.Id);
    }

    private void Give(ProgramSkillFrame frame, ChunhuiResolution state, int giver, int id)
    {
        var source = CardLocation.Hand(giver);
        var destination = CardLocation.Hand(frame.OwnerSeat);
        var card = zones.CardsAt(source).Single(card => card.Id == id);
        var black = appearance.EffectiveSuit(participants.At(giver), card, source) is Suit.Spade or Suit.Club;
        var before = movements.Last()?.Sequence ?? 0;
        moves.MoveProgramCardsFromMultipleSources([id], destination, new("skill-program.ol:chunhui.give"),
            disclosure: CardMovementDisclosure.FaceDown, producerFrameId: frame.Id,
            afterRequestSettled: gifts.RequestCompletion(frame.Id, giver, frame.OwnerSeat, [id], before, result =>
            {
                var current = frames.ActiveProgram(frame.Id);
                if (black && result.Movements is [var move] && move.CardId == id && move.From == source && move.To == destination)
                {
                    var owner = participants.At(frame.OwnerSeat);
                    owner.ChunhuiObligations = Array.AsReadOnly<ChunhuiObligation>(
                        [.. owner.ChunhuiObligations ?? [], new(state.Turn, giver, state.Black)]);
                }
                frames.Replace(current.Id, current with { PendingMovementContinuation = new(giver, 0, null) });
            }));
    }
}
