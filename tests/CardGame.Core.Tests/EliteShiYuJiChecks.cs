using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class EliteShiYuJiChecks
{
    private const string Elite = "card:elite-iv-shi-yu-ji", EliteFuji = "card:elite-iv-shi-fuji";
    private const string Overseas = "card:overseas-shi-yu-ji", OverseasFuji = "card:overseas-shi-fuji";
    private const string Mobile = "mobile:shi-yu-ji", Daozhuan = "mobile:shi-daozhuan";
    private const string Mode = "identity:classic-elite-shi-yu-ji", Deck = "fixture:elite-shi-yu-ji-deck";
    private const int Owner = 0, Recipient = 1, Other = 2, Last = 3;
    private static readonly string[] Peers = ["fixture:fuji-recipient", "fixture:fuji-other", "fixture:fuji-last"];

    internal static void SplitGiftAndDodgeRewardsStayWithTheirEditionCold()
    {
        var content = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = content.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(pool.Contains(Elite) && pool.Contains(Overseas) && pool.Contains(Mobile) &&
            content.Generals[Elite] is { CharacterId: "character:yu-ji", BaseHp: 3, FactionId: "qun" } general &&
            general.SkillIds.SequenceEqual([EliteFuji, Daozhuan]),
            "The reverted Elite IV version has its own selection identity and retains mobile Daozhuan.");

        CheckEdition(Elite, EliteFuji, giftDraw: 1, dodgeDraw: 2);
        CheckEdition(Overseas, OverseasFuji, giftDraw: 2, dodgeDraw: 1);
    }

    private static void CheckEdition(string general, string skill, int giftDraw, int dodgeDraw)
    {
        var stock = Enumerable.Range(0, 48).Select(i => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, i % 13 + 1)).ToArray();
        var (probe, _) = Start(general, stock);
        var opening = View(probe, Owner).Hand;
        var giftedDodge = opening[0].Id;
        var secondGift = opening[1].Id;
        var slash = opening[2].Id;
        var counter = View(probe, Recipient).Hand[0].Id;
        var later = View(probe, Last).Hand[0].Id;
        stock[secondGift - 1] = new("standard:peach", Suit.Heart, 4);
        foreach (var card in new[] { slash, counter, later })
            stock[card - 1] = new("standard:slash", Suit.Club, 7);

        var (game, registry) = Start(general, stock);
        UseProgramSkillCommand Gift(params int[] targets) => new(Owner, skill, "gift", [giftedDodge, secondGift],
            targets, game.Revision, P(game)!.PromptId);
        Require(!game.Submit(Gift(Recipient)).Accepted && !game.Submit(Gift(Recipient, Recipient)).Accepted,
            "Two shown cards require two distinct other recipients.");
        Accept(game, Gift(Recipient, Other));
        Allocate(secondGift, Other);
        Require(!Facts<MobileShiFujiCardMarkedEvent>(game).Any() && View(game, Owner).HandCount == 4,
            "The first assignment leaves the two cards on the original pending distribution.");
        game = Cold(game, registry);
        Allocate(giftedDodge, Recipient);
        Settle(game);
        var marks = Facts<MobileShiFujiCardMarkedEvent>(game).OrderBy(item => item.RecipientSeat).ToArray();
        bool Shown(IEnumerable<CardSnapshot> cards) =>
            cards.Select(card => card.Id).Order().SequenceEqual(new[] { giftedDodge, secondGift }.Order());
        Require((Facts<ProgramCardsRevealedEvent>(game).Any(item => item.SkillId == skill && Shown(item.Cards)) ||
                 Facts<CardsRevealedEvent>(game).Any(item => Shown(item.Cards))) &&
            marks is [{ RecipientSeat: Recipient }, { RecipientSeat: Other }] &&
            marks[0].CardId == giftedDodge && marks[1].CardId == secondGift && marks.All(mark => mark.Source.SkillId == skill) &&
            View(game, Recipient).Hand.Any(card => card.Id == giftedDodge) && View(game, Other).Hand.Any(card => card.Id == secondGift),
            "The revealed cards reach the chosen hands exactly once with the original edition's marks.");
        Require(Draws(game, skill, Owner, "bonus-draw").Length == giftDraw && View(game, Owner).HandCount == 2 + giftDraw &&
            Facts<MobileShiFujiEmpowerIssuedEvent>(game).Single().OwnerSeat == Owner,
            $"{general} arms the owner and draws exactly {giftDraw} after reaching the fewest hand cards.");

        PlaySlash(game, Owner, slash, Recipient);
        var hit = Cold(game, registry);
        Answer(hit, choice => choice.Cards.Count == 0);
        Settle(hit);
        Require(Facts<DamageAppliedEvent>(hit).Single() is { SourceSeat: Owner, TargetSeat: Recipient, Amount: 2 } &&
            Facts<MobileShiFujiCardUsedEvent>(hit).Single() is { UserSeat: Owner, Name: CardKind.Slash, Empowered: true } &&
            !Facts<MobileShiFujiDodgeDrawIssuedEvent>(hit).Any(),
            "Declining the gifted Dodge exposes the owner's first empowered Slash and its extra damage.");

        ResolveDodge(Recipient, giftedDodge, Owner, empowered: false);
        EndTurn(Owner, Recipient);
        PlaySlash(game, Recipient, counter, Owner);
        var ownDodge = View(game, Owner).Hand.First(card => card.Kind == CardKind.Dodge).Id;
        ResolveDodge(Owner, ownDodge, Recipient, empowered: true);
        EndTurn(Recipient, Other);
        EndTurn(Other, Last);
        PlaySlash(game, Last, later, Owner);
        var nextDodge = View(game, Owner).Hand.First(card => card.Kind == CardKind.Dodge).Id;
        var before = View(game, Owner).HandCount;
        ChooseDodge(nextDodge);
        ReachPlay(Last);
        Require(View(game, Owner).HandCount == before - 1 &&
            Facts<MobileShiFujiDodgeDrawIssuedEvent>(game).Count() == 2 &&
            Facts<MobileShiFujiCardUsedEvent>(game).Count() == 3 && !Facts<DamageAppliedEvent>(game).Any(),
            "The next Dodge is ordinary. The first Slash and first Dodge each consumed their own authorization.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void Allocate(int card, int target)
        {
            Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice =>
                choice.Parameters.GetValueOrDefault("program-action") == "distribute-owned-card"));
            Answer(game, choice => choice.Cards.SequenceEqual([card]) && choice.Targets.SequenceEqual([target]));
        }

        void ResolveDodge(int user, int card, int actor, bool empowered)
        {
            game = Cold(game, registry);
            var beforeUse = View(game, user).HandCount;
            ChooseDodge(card);
            ReachPlay(actor);
            var use = Facts<MobileShiFujiCardUsedEvent>(game).Single(item => item.CardId == card);
            var gain = Facts<MobileShiFujiSuitGainIssuedEvent>(game).Single(item => item.ActionId == use.ActionId);
            var completed = game.Events.Single(item => item.Payload is CardResponseCompletedEvent e &&
                e.ActionId == use.ActionId && e.ActorSeat == user && e.EffectiveKind == CardKind.Dodge);
            var issued = game.Events.Single(item => item.Payload is MobileShiFujiDodgeDrawIssuedEvent e &&
                e.ActionId == use.ActionId && e.UserSeat == user && e.Empowered == empowered);
            var draws = Draws(game, skill, user, "dodge-draw");
            Require(use.Name == CardKind.Dodge && use.UserSeat == user && use.Empowered == empowered &&
                gain.Suit == Suit.Club && gain.UserSeat == user && View(game, user).Hand.Any(item => item.Id == gain.GainedCardId) &&
                completed.Sequence < issued.Sequence && draws.Length == dodgeDraw && draws.All(move => move.Sequence > gain.MovementSequence) &&
                View(game, user).HandCount == beforeUse + dodgeDraw,
                $"{general} grants one same-suit card, then {dodgeDraw} cards to the actual Dodge user after completion.");
            game = Cold(game, registry);
        }

        void ChooseDodge(int card) => Answer(game, choice => choice.Cards.SequenceEqual([card]) &&
            !choice.Parameters.ContainsKey("conversion-skill-id"));
        void ReachPlay(int seat) => Reach(game, prompt => prompt.PlayerSeat == seat && prompt.Kind == DecisionKind.PlayCard);
        void EndTurn(int actor, int next)
        {
            Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
            ReachPlay(next);
        }
    }

    private static void PlaySlash(GameEngine game, int actor, int card, int target)
    {
        var action = game.GetLegalActions(actor).Single(item => item.Kind == LegalActionKind.Slash && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge && prompt.PlayerSeat == target);
    }

    private static CardMovementRecord[] Draws(GameEngine game, string skill, int user, string kind) => game.CardMovements
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(user) &&
            move.Reason.Value == $"skill-program.{skill}.{kind}").ToArray();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine expected, GameEngine actual) => Require(
        expected.CardMovements.SequenceEqual(actual.CardMovements) && Enumerable.Range(0, expected.PlayerCount).All(seat =>
            SnapshotJson.Serialize(expected.CreateSnapshot(seat)) == SnapshotJson.Serialize(actual.CreateSnapshot(seat))),
        "Cold restore and command replay reproduce every movement and each private hand.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [general, .. Peers];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-shi-yu-ji", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Mobile, Overseas, Elite);
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "符济回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "符济版本对照", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
