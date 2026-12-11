using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class CardOverseasShiCaoZhenChecks
{
    private const string MobileTaiShiCi = "mobile:shi-tai-shi-ci", MobileHanzhan = "mobile:shi-hanzhan";

    public static void MobileHanzhanCompletesOneSifengUseCold()
    {
        const int startingHandSize = 1;
        var stock = Enumerable.Range(0, 52).Select(index =>
            new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(Overseas, stock, MobileTaiShiCi, startingHandSize);
        var holderSlash = View(probe, Holder, Holder).Hand.Single().Id;
        var peerSlash = View(probe, Peer, Peer).Hand.Single().Id;
        stock[holderSlash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[peerSlash - 1] = new("standard:slash", Suit.Club, 8);

        var (game, registry) = Start(Overseas, stock, MobileTaiShiCi, startingHandSize);
        var (ready, order) = PlaceQueue(game, registry, OverseasSkill);
        Require(ready.GetLegalActions(Holder).Any(action => action is { Kind: LegalActionKind.UseProgramSkill,
                    ProgramSkillId: MobileHanzhan, ProgramActivationId: "rally", MinTargetCount: 1, MaxTargetCount: 1 } &&
                action.SelectableTargetSeats.Contains(Peer) && !action.SelectableTargetSeats.Contains(Holder)),
            "Mobile Hanzhan advertises the normal other-seat target.");
        foreach (int[] invalid in new[] { new[] { Holder }, new[] { Peer, Owner } })
        {
            var revision = ready.Revision;
            var accepted = ready.AcceptedCommands.Count;
            Require(!ready.Submit(new UseProgramSkillCommand(Holder, MobileHanzhan, "rally", [], invalid,
                    revision, P(ready)!.PromptId)).Accepted && ready.Revision == revision && ready.AcceptedCommands.Count == accepted,
                "Invalid Hanzhan targets do not enter the journal or mutate the match.");
        }

        CheckHanzhan(Cold(ready, registry), registry, order, holderSlash, peerSlash, [Peer]);
        CheckHanzhan(Cold(ready, registry), registry, order, holderSlash, peerSlash, [Holder, Peer]);
    }

    private static void CheckHanzhan(GameEngine game, ContentRegistry registry, int[] order, int holderSlash,
        int peerSlash, int[] targets)
    {
        var turn = game.State.TurnNumber;
        var expectedDraws = new[] { Holder, Peer }.Select(seat =>
        {
            var player = View(game, seat, seat);
            var count = Math.Clamp(player.MaxHp - player.HandCount, 0, 3);
            return (Seat: seat, Requested: count, Actual: count);
        }).ToArray();
        Require(expectedDraws is [(_, > 0, _), (_, 3, _)],
            $"Hanzhan fixture must draw for both seats, with the peer hitting the three-card cap. Computed {string.Join(", ", expectedDraws)}.");
        Accept(game, new UseProgramSkillCommand(Holder, MobileHanzhan, "rally", [], targets, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Peer });
        var draws = Facts<ShiTzHanzhanRallyDrawnEvent>(game).Select(draw => (draw.Seat, draw.Requested, draw.ActualCount)).ToArray();
        Require(draws.SequenceEqual(expectedDraws),
            $"Hanzhan must draw for both participants before Duel responses. Expected {string.Join(", ", expectedDraws)}, received {string.Join(", ", draws)}.");
        var payment = View(game, Holder, Holder).Hand.First(card => card.Id != holderSlash).Id;
        var frame = game.ResolutionStack.OfType<CardUseFrame>().Single(use => use.CardKind == CardKind.Duel);
        var action = frame.Action;
        Require(frame is { CardId: 0, SourceSeat: Holder, NativeRepresentation.Suit: Suit.None } &&
                action is { PhysicalCards.Count: 0 } && (action.EffectiveSuit ?? Suit.None) == Suit.None &&
                action.EffectiveDesignatedTargetSeats.SequenceEqual([Peer]) && action.ConversionChain is
                    [{ SkillId: MobileHanzhan, BindingId: "rally", OwnerSeat: Holder }],
            $"Hanzhan opens a suitless native Duel on seat {Peer}. Card {frame.CardId}, source {frame.SourceSeat}, " +
            $"suit {action?.EffectiveSuit}, physical count {action?.PhysicalCards.Count}, targets [{string.Join(", ", frame.TargetSeats)}], " +
            $"designated [{string.Join(", ", action?.EffectiveDesignatedTargetSeats ?? [])}], conversion [{string.Join(", ", action?.ConversionChain ?? [])}].");
        Require(!Facts<ShiCaoZUseIssuedEvent>(game).Any(), "Declaring the Duel leaves Sifeng pending until the use completes.");
        AssertQueue(game, OverseasSkill, order);
        var actionId = frame.Action!.ActionId;
        game = Cold(game, registry);

        Answer(game, choice => choice.Cards.SequenceEqual([peerSlash]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Holder });
        Require(!Facts<ShiCaoZUseIssuedEvent>(game).Any(), "A played Slash does not consume a forecast during Hanzhan.");
        Answer(game, choice => choice.Cards.SequenceEqual([holderSlash]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Peer } ||
            BranchIs(prompt, OverseasSkill, Holder, "discard"));
        if (P(game)!.Kind == DecisionKind.RespondSlash)
            Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, prompt => BranchIs(prompt, OverseasSkill, Holder, "discard"));
        Require(Facts<CardUseDeclaredEvent>(game).Where(use => use is { CardKind: CardKind.Duel, CardId: 0, SourceSeat: Holder })
                    .Select(use => use.ResolutionId).SequenceEqual([frame.Id]) &&
                Facts<CardUseFinishedEvent>(game).Where(use => use is { CardKind: CardKind.Duel, CardId: 0 })
                    .Select(use => use.ResolutionId).SequenceEqual([frame.Id]) &&
                Facts<ShiCaoZUseIssuedEvent>(game).Single() is { UsedSuit: Suit.None, UseId: var useId, ActionId: var id } &&
                useId == frame.Id && id == actionId && game.CardMovements.Any(move => move.CardId == holderSlash &&
                    move.From == CardLocation.Hand(Holder) && move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond),
            "Only the completed suitless Duel consumes a forecast, even though the current player physically plays a Slash during it.");
        AssertQueue(game, OverseasSkill, order[1..]);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([payment]));
        ReachPlay(game, Holder);
        Require(game.State.TurnNumber == turn && game.GetLegalActions(Holder).All(action => action.ProgramSkillId != MobileHanzhan) &&
                game.ResolutionStack.All(frame => frame.NativeProgramDuelChild is null) &&
                Facts<ShiCaoZDiscardPaidEvent>(game).Select(entry => entry.CardId).SequenceEqual([payment]) &&
                game.CardMovements.Count(move => move.CardId == payment && move.From == CardLocation.Hand(Holder) &&
                    move.To == CardLocation.DiscardPile && move.Reason.Value == DiscardReason) == 1,
            "The mismatched Heart forecast requires one physical hand discard before the same Play phase resumes with Hanzhan spent.");
        AssertUse(game, OverseasSkill, order[0], physical: 0, suit: Suit.None);
        AssertQueue(game, OverseasSkill, order[1..]);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }
}
