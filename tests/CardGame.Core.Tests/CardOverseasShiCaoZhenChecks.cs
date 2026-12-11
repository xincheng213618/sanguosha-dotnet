using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static partial class CardOverseasShiCaoZhenChecks
{
    private const string Overseas = "card:overseas-shi-cao-zhen", OverseasSkill = "card:overseas-shi-sifeng";
    private const string Mobile = "mobile:shi-cao-zhen", MobileSkill = "mobile:shi-sifeng";
    private const string Deck = "fixture:shi-cao-zhen-deck", Mode = "identity:fixture-shi-cao-zhen";
    private const string DiscardReason = "skill.mobile-shi-cao-zhen.discard", RemoveReason = "skill.mobile-shi-cao-zhen.remove";
    private const string ObtainReason = "skill.mobile-shi-cao-zhen.obtain", PlaceReason = "skill.mobile-shi-cao-zhen.place";
    private const int Owner = 0, Holder = 1, Peer = 2;
    private static readonly string[] Peers = ["fixture:shi-cao-zhen-holder", "fixture:shi-cao-zhen-peer", "fixture:shi-cao-zhen-last"];

    public static void SifengUsesNativeSuitAndSettlesPrivateQueueCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(Overseas) &&
            classic.Generals[Overseas] is { CharacterId: "character:cao-zhen", FactionId: "wei", BaseHp: 4 } edition &&
            edition.SkillIds.SequenceEqual([OverseasSkill]) && classic.Generals[Mobile].SkillIds.SequenceEqual([MobileSkill]),
            "The overseas edition has its own Sifeng and is selectable in classic eight-seat identity.");

        foreach (var (general, skill) in new[] { (Mobile, MobileSkill), (Overseas, OverseasSkill) })
        {
            var stock = Enumerable.Range(0, 52).Select(index =>
                new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
            var (probe, _) = Start(general, stock);
            var hand = View(probe, Holder, Holder).Hand.Select(card => card.Id).ToArray();
            var (crossbow, armor, duel, counterspell, payment) = (hand[0], hand[1], hand[2], hand[3], hand[4]);
            var peerSlash = View(probe, Peer, Peer).Hand[0].Id;
            stock[crossbow - 1] = new("standard:crossbow", Suit.Diamond, 1);
            stock[armor - 1] = new("standard:bagua", Suit.Heart, 2);
            stock[duel - 1] = new("standard:duel", Suit.Heart, 1);
            stock[counterspell - 1] = new("standard:nullification", Suit.Diamond, 12);
            stock[payment - 1] = new("standard:slash", Suit.Spade, 7);
            stock[peerSlash - 1] = new("standard:slash", Suit.Club, 8);

            var (game, registry) = Start(general, stock);
            var placement = PlaceQueue(game, registry, skill);
            game = placement.Game;
            var order = placement.Order;
            var turn = game.State.TurnNumber;
            if (general == Overseas)
            {
                CheckOwnTurnCounterspell(Cold(game, registry), registry, skill, order, duel, counterspell, payment, turn);
                CheckPlayedDuelResponses(Cold(game, registry), registry, skill, order, duel, peerSlash, payment);
            }

            Play(game, Holder, crossbow, LegalActionKind.Equip);
            if (general == Overseas)
            {
                Reach(game, prompt => BranchIs(prompt, skill, Holder, "discard"));
                Require(P(game)!.Choices.All(choice => choice.Cards.Count == 1 && choice.Targets.Count == 0) &&
                    game.CreateSnapshot(Peer).PendingDecision is null && game.CreateSnapshot(Owner).PendingDecision is null,
                    "Only the marked player receives the mandatory hand discard after the same-color but different-suit use.");
                game = Cold(game, registry);
                Answer(game, choice => choice.Cards.SequenceEqual([payment]));
            }
            ReachPlay(game, Holder);
            AssertUse(game, skill, order[0], crossbow, Suit.Diamond);
            Require(Facts<ShiCaoZDiscardPaidEvent>(game).Select(entry => entry.CardId)
                .SequenceEqual(general == Overseas ? [payment] : Array.Empty<int>()),
                "The mobile color rule and overseas suit rule differ on the same red crossbow.");
            AssertQueue(game, skill, order[1..]);

            Play(game, Holder, armor, LegalActionKind.Equip);
            ReachPlay(game, Holder);
            AssertUse(game, skill, order[1], armor, Suit.Heart);
            Require(Facts<ShiCaoZDiscardPaidEvent>(game).Count() == (general == Overseas ? 1 : 0),
                "A matching-suit ordinary use consumes the next head without paying any additional card.");
            AssertQueue(game, skill, order[2..]);

            EndPlay(game, Holder);
            Reach(game, prompt => BranchIs(prompt, skill, Owner, "obtain") && BranchIs(prompt, skill, Owner, "damage"));
            Require(Facts<TurnEndedEvent>(game).Any(entry => entry.TurnNumber == turn && entry.ActorSeat == Holder) &&
                Facts<ShiCaoZEndIssuedEvent>(game).Single() is { Holder: Holder, Count: 1, Source.SkillId: var source } && source == skill &&
                Facts<TurnStartedEvent>(game).All(entry => entry.TurnNumber <= turn),
                "The exact remaining queue settles after the holder's actual turn end and before the next turn.");

            foreach (var obtain in new[] { true, false })
            {
                var branch = Cold(game, registry);
                Answer(branch, choice => Branch(choice) == (obtain ? "obtain" : "damage"));
                ReachPlay(branch, Peer);
                AssertEnded(branch, skill, order[2], obtain);
                AssertSame(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
            }
        }
    }

    private static (GameEngine Game, int[] Order) PlaceQueue(GameEngine game, ContentRegistry registry, string skill)
    {
        EndPlay(game, Owner);
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        Reach(game, prompt => BranchIs(prompt, skill, Owner, "assign"));
        var taken = Facts<ShiCaoZTopTakenEvent>(game).OrderBy(entry => entry.Index).Select(entry => entry.CardId).ToArray();
        Require(taken.Length == 3 && game.CreateSnapshot(Owner).PrivateRevealedCards!.Select(card => card.Id).ToHashSet().SetEquals(taken) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat) is { PendingDecision: null } snapshot &&
                !(snapshot.PrivateRevealedCards ?? []).Any(card => taken.Contains(card.Id)) &&
                !snapshot.PublicRevealedCards.Any(card => taken.Contains(card.Id))),
            "Only the issuer sees the three privately taken top cards or assignment choices.");
        game = Cold(game, registry);

        var order = new[] { taken[2], taken[0], taken[1] };
        foreach (var cardId in order)
        {
            Reach(game, prompt => BranchIs(prompt, skill, Owner, "assign"));
            Answer(game, choice => Branch(choice) == "assign" && choice.Cards.SequenceEqual([cardId]) &&
                choice.Targets.SequenceEqual([Holder]));
        }
        ReachPlay(game, Holder);
        var placed = Facts<ShiCaoZPlacedEvent>(game).Select(entry => entry.Material).ToArray();
        Require(placed.Select(material => material.CardId).SequenceEqual(order),
            $"The private assignment must follow the selected order {string.Join(',', order)}, received {string.Join(',', placed.Select(material => material.CardId))}.");
        foreach (var material in placed)
            Require(material is { Holder: Holder, Suit: Suit.Heart, Source.SkillId: var source, Location.Zone: CardZoneKind.PrivatePersistentPile } &&
                source == skill && game.CardMovements.Count(move => move.CardId == material.CardId && move.From == CardLocation.Processing &&
                    move.To == material.Location && move.Reason.Value == PlaceReason) == 1,
                $"Heart card {material.CardId} must move exactly once to holder {Holder}'s private pile for {skill}.");
        AssertQueue(game, skill, order);
        return (game, order);
    }

    private static void CheckOwnTurnCounterspell(GameEngine game, ContentRegistry registry, string skill, int[] order,
        int duel, int counterspell, int payment, int turn)
    {
        Play(game, Holder, duel, LegalActionKind.Duel, Peer);
        Reach(game, prompt => prompt is { Kind: DecisionKind.Nullification, PlayerSeat: Holder });
        Answer(game, choice => choice.Cards.SequenceEqual([counterspell]) &&
            choice.Parameters.GetValueOrDefault("response") == "nullification");
        Reach(game, prompt => BranchIs(prompt, skill, Holder, "discard"));
        var counterAction = Facts<CardActionAcceptedEvent>(game).Select(entry => entry.Action).Last(action => action is
            { ActorSeat: Holder, Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, EffectiveSuit: Suit.Diamond });
        Require(Facts<ShiCaoZUseIssuedEvent>(game).Single() is { Holder: Holder, UsedSuit: Suit.Diamond } first &&
            first.ActionId == counterAction.ActionId && P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([payment])) &&
            game.CardMovements.Any(move => move.CardId == counterspell && move.From == CardLocation.Hand(Holder) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification),
            "A physical same-turn counterspell is a use with its own frozen Diamond suit and exact payment.");
        AssertQueue(game, skill, order[1..]);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([payment]));
        ReachPlay(game, Holder);
        AssertUse(game, skill, order[1], duel, Suit.Heart);
        Require(game.State.TurnNumber == turn && Facts<ShiCaoZDiscardPaidEvent>(game).Select(entry => entry.CardId).SequenceEqual([payment]),
            "The original matching Duel resumes after the separate counterspell discard and consumes only the next queue entry.");
        AssertQueue(game, skill, order[2..]);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckPlayedDuelResponses(GameEngine game, ContentRegistry registry, string skill, int[] order,
        int duel, int peerSlash, int holderSlash)
    {
        Play(game, Holder, duel, LegalActionKind.Duel, Peer);
        Reach(game, prompt => prompt is { Kind: DecisionKind.Nullification, PlayerSeat: Holder });
        Answer(game, choice => choice.Cards.Count == 0);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Peer });
        Answer(game, choice => choice.Cards.SequenceEqual([peerSlash]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Holder });
        Answer(game, choice => choice.Cards.SequenceEqual([holderSlash]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Peer } or
            { Kind: DecisionKind.PlayCard, PlayerSeat: Holder });
        if (P(game)!.Kind == DecisionKind.RespondSlash)
            Answer(game, choice => choice.Cards.Count == 0);
        ReachPlay(game, Holder);
        Require(game.CardMovements.Any(move => move.CardId == holderSlash && move.From == CardLocation.Hand(Holder) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) &&
            Facts<ShiCaoZUseIssuedEvent>(game).Count() == 1 && !Facts<ShiCaoZDiscardPaidEvent>(game).Any(),
            "The holder's differently suited physical Slash is played in Duel, and only the original matching Duel consumes a queue entry.");
        AssertUse(game, skill, order[0], duel, Suit.Heart);
        AssertQueue(game, skill, order[1..]);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void AssertUse(GameEngine game, string skill, int mark, int physical, Suit suit)
    {
        var use = Facts<CardUseFinishedEvent>(game).Single(entry => entry.CardId == physical);
        var placed = Facts<ShiCaoZPlacedEvent>(game).Single(entry => entry.Material.CardId == mark).Material;
        var consumed = Facts<ShiCaoZUseIssuedEvent>(game).Single(entry => entry.UseId == use.ResolutionId && entry.UsedSuit == suit);
        Require(consumed.PlacementId == placed.PlacementId && consumed.Source.SkillId == skill && consumed.Holder == Holder &&
            game.CardMovements.Count(move => move.CardId == mark && move.From == placed.Location &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == RemoveReason) == 1,
            "One actual use consumes that exact physical queue head once.");
    }

    private static void AssertQueue(GameEngine game, string skill, int[] cards)
    {
        var owner = View(game, Owner, Holder).NamedAmbushPiles!.Single(pile => pile.SkillId == skill);
        Require(owner.Count == cards.Length && owner.Entries!.Select(entry => entry.Card.Id).SequenceEqual(cards) &&
            Enumerable.Range(1, 3).All(seat => View(game, seat, Holder).NamedAmbushPiles!.Single(pile => pile.SkillId == skill)
                is { Count: var count, Entries: null } && count == cards.Length),
            "Only the issuer sees face and order while all other viewers see the remaining count, including the holder.");
    }

    private static void AssertEnded(GameEngine game, string skill, int mark, bool obtained)
    {
        var placed = Facts<ShiCaoZPlacedEvent>(game).Single(entry => entry.Material.CardId == mark).Material;
        Require(Facts<ShiCaoZEndChoiceEvent>(game).Single() is { Count: 1, Obtain: var obtain } && obtain == obtained &&
            game.CardMovements.Count(move => move.CardId == mark && move.From == placed.Location &&
                move.To == (obtained ? CardLocation.Hand(Owner) : CardLocation.DiscardPile) &&
                move.Reason.Value == (obtained ? ObtainReason : RemoveReason)) == 1 &&
            Facts<DamageAppliedEvent>(game).Count(entry => entry is { SourceSeat: Owner, TargetSeat: Holder, Amount: 1 }) == (obtained ? 0 : 1) &&
            Enumerable.Range(0, 4).All(seat => !(View(game, seat, Holder).NamedAmbushPiles ?? []).Any(pile => pile.SkillId == skill)),
            "The selected original turn-end outcome settles the remaining entity and any damage exactly once.");
    }

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, params int[] targets)
    {
        var action = game.GetLegalActions(seat).Single(entry => entry.CardId == card && entry.Kind == kind &&
            (kind == LegalActionKind.Equip || entry.TargetSeats.SequenceEqual(targets)));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReachPlay(GameEngine game, int seat) => Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat);
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static bool BranchIs(PendingDecision prompt, string skill, int seat, string branch) =>
        prompt.PlayerSeat == seat && prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice => Branch(choice) == branch);
    private static PlayerSnapshot View(GameEngine game, int viewer, int seat) => game.CreateSnapshot(viewer).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(
        game.CardMovements.SequenceEqual(replay.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))) &&
        game.ResolutionStack.Select(frame => JsonSerializer.Serialize(frame, frame.GetType())).SequenceEqual(
            replay.ResolutionStack.Select(frame => JsonSerializer.Serialize(frame, frame.GetType()))),
        "Cold restore and command replay preserve the exact paid movements, continuation frames and all four views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock,
        string? holderGeneral = null, int startingHandSize = 5)
    {
        string[] generals = [general, holderGeneral ?? Peers[0], .. Peers.Skip(1)];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock, startingHandSize));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        ReachPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock, int startingHandSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-cao-zhen", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, generals.Where(id => !Peers.Contains(id)).ToArray());
            foreach (var peer in generals.Where(id => Peers.Contains(id)))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "伺锋回归牌堆", startingHandSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "伺锋回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
