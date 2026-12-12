using CardGame.Content.Standard;
using CardGame.Core;
using Match = BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiLiDianChecks
{
    internal static void KaigongAlliance()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
        var (probe, _) = AllianceFixture.Open(stock, 1);
        var original = Match.Hand(probe, 0);
        var pile = Pile(probe);
        var slash = pile[^1];
        stock[original[0] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[original[2] - 1] = new("standard:dodge", Suit.Diamond, 8);
        stock[original[3] - 1] = new("standard:slash", Suit.Heart, 10);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[pile[^2] - 1] = new("standard:dodge", Suit.Club, 5);

        foreach (var role in new[] { Role.Loyalist, Role.Rebel })
        {
            var ally = role == Role.Loyalist;
            var zhang = Enumerable.Range(1, 3).First(seat => AllianceFixture.View(probe, seat).Role == role);
            var (game, registry) = AllianceFixture.Open(stock, zhang);
            Require(AllianceFixture.View(game, 0).Role == Role.Lord &&
                AllianceFixture.View(game, zhang) is { GeneralId: AllianceFixture.Zhang } partner && partner.Role == role,
                "The same Wei roster seats Ji Zhang Liao as either a loyalist or a rebel.");
            var dodges = Match.Hand(game, 3);
            Match.Play(game, 0, original[0], 1);
            Require(Match.Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "mobile:kaigong" } &&
                AllianceFixture.View(game, 1).Hp == 3, "The unanswered Duel offers Kaigong to its damage source.");
            Activate(game);
            AllianceFixture.Choose(game, "kaigong-holder", c => c.Targets.SequenceEqual([0]));
            foreach (var id in original[1..3])
                AllianceFixture.Choose(game, "kaigong-card", c => c.Cards.SequenceEqual([id]));
            var use = Match.Next(game);
            Require(use.PlayerSeat == 0 && Match.Hand(game, 0).Contains(slash) &&
                Pile(game).TakeLast(2).Order().SequenceEqual(original[1..3].Order()),
                "After the four-suit exchange the bottom Slash is in Li Dian's hand and both Dodges are on the bottom.");
            game = Match.Cold(game, registry);
            AllianceFixture.Choose(game, "material-use", c => c.Cards.SequenceEqual([slash]) && c.Targets.SequenceEqual([3]));
            if (!ally)
            {
                Require(Match.Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3, IncomingCard: CardKind.Slash },
                    "A rebel Ji Zhang Liao shares Wei but cannot block the target's Dodge.");
                game = Match.Cold(game, registry);
                BoundaryLiDianChecks.Answer(game, c => c.Cards.SequenceEqual([dodges[0]]));
            }
            AllianceFixture.ReturnToPlay(game);
            Require(game.Events.Count(e => e.Payload is ResponseRequestedEvent
                    { SourceSeat: 0, TargetSeat: 3, IncomingCard: CardKind.Slash, RequiredCardKind: CardKind.Dodge }) == (ally ? 0 : 1) &&
                game.Events.Count(e => e.Payload is CardUseFinishedEvent { CardKind: CardKind.Slash } end && end.CardId == slash) == 1 &&
                AllianceFixture.View(game, 3).Hp == (ally ? 3 : 4) &&
                Match.Hand(game, 3).Order().SequenceEqual(dodges.Skip(ally ? 0 : 1).Order()),
                "Only a living allied Ji Zhang Liao suppresses the response and leaves all Dodges in hand.");

            Match.Play(game, 0, original[3], 3);
            Require(Match.Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 3 },
                "The extra Slash spends no ordinary quota and Heyu never blocks the next ordinary Slash response.");
            BoundaryLiDianChecks.Answer(game, c => c.Cards.SequenceEqual([dodges[1]]));
            AllianceFixture.ReturnToPlay(game);
            var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
            Require(replay.State.Winner == game.State.Winner, "The replay preserves the match outcome.");
            Match.Same(game, replay);
        }
    }

    private sealed class AllianceFixture(ContentDeckPhysicalCard[] stock, int draw = 0) : IGameContentPackage
    {
        internal const string Mode = "identity:classic-mobile-ji-li-dian-alliance";
        internal const string Zhang = "mobile:ji-zhang-liao";
        private static string[] Seats() => ["mobile:ji-li-dian", Zhang, "fixture:ji-peer-2", "fixture:ji-peer-3"];

        internal static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

        internal static void Choose(GameEngine game, string action, Func<PromptChoice, bool> match)
        {
            Match.Next(game);
            BoundaryLiDianChecks.Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == action && match(c));
        }

        internal static void ReturnToPlay(GameEngine game)
        {
            if (Match.Next(game).SkillPrompt?.SkillId == "mobile:duanjin") Skip(game);
            Match.AtPlay(game, 0);
        }

        internal static (GameEngine Game, ContentRegistry Registry) Open(ContentDeckPhysicalCard[] stock, int zhang, int owner = 0)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new AllianceFixture(stock));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
                ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
            }, registry);
            var generals = Seats();
            (generals[1], generals[zhang]) = (generals[zhang], generals[1]);
            (generals[0], generals[owner]) = (generals[owner], generals[0]);
            Accept(game, new StartGameCommand());
            while (Match.Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat],
                    game.Revision, selection.PromptId));
            Match.AtPlay(game, 0);
            return (game, registry);
        }

        public PackageManifest Manifest { get; } = new("fixture-mobile-ji-li-dian-alliance", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            var generals = Seats();
            CharacterFixtureContent.Register(builder, generals[0], Zhang);
            foreach (var id in generals.Skip(1).Where(id => id != Zhang))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:mobile-ji-li-dian-alliance";
            builder.AddDeck(new(deck, "合御实牌", 4, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "合御", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
