using System.Globalization;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileJiLiDianChecks
{
    internal static void DuanjinUse() => DuanjinScene.Use();
    internal static void DuanjinAlliance() => DuanjinScene.Alliance();

    private static class DuanjinScene
    {
        private const string Hero = "mobile:ji-li-dian", Skill = "mobile:duanjin", Ally = "mobile:ji-yue-jin";
        private const string Mode = "identity:classic-duanjin", Discard = "skill-program.mobile:duanjin.SelectAndMoveOwnedCard";
        private const string Obtain = "skill-program.mobile:duanjin.obtain";

        private static ContentDeckPhysicalCard[] Stock() =>
            Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 40).ToArray();

        internal static void Use()
        {
            var stock = Stock();
            var (probe, _) = Start(stock);
            var own = Hand(probe, 0);
            var peer = Hand(probe, 1);
            stock[own[0] - 1] = new("standard:duel", Suit.Club, 1);
            stock[own[1] - 1] = new("standard:peach", Suit.Heart, 4);
            stock[own[2] - 1] = stock[peer[0] - 1] = new("standard:slash", Suit.Spade, 7);
            var (game, registry) = Start(stock);
            Play(game, 0, own[0], 1);
            Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }, "Duel starts a Slash exchange.");
            Answer(game, c => c.Cards.SequenceEqual([peer[0]]));
            Require(Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0 }, "Li Dian may decline to play a Slash.");
            Answer(game, c => c.Cards.Count == 0);
            if (Next(game).SkillPrompt?.SkillId == "mobile:kaigong") Skip(game);
            AtPlay(game, 0);
            Play(game, 0, own[1]);
            AtPlay(game, 0);
            Require(!game.Events.Any(e => e.Payload is ProgramBindingStartedEvent { SkillId: Skill }),
                "A Slash played to Duel does not make the other player a card user for Duanjin.");

            Play(game, 0, own[2], 1);
            Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The Slash still awaits a Dodge.");
            Answer(game, c => c.Cards.SequenceEqual([peer[1]]));
            OfferAndSelect(game, registry);
            var menu = Next(game);
            Require(menu is { IsPrivate: true, TargetSeat: 1, PlayerSeat: 0, SkillPrompt.SkillId: Skill } &&
                menu.Choices is [{ Cards.Count: 0 }] && menu.ValidCardIds.Count == 0 &&
                Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
                "The only payment is a blind hand slot. Other seats see no private choices.");
            game = Cold(game, registry);
            Answer(game, c => c.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand));
            AtPlay(game, 0);
            Require(game.CardMovements.Count(m => m.CardId == peer[2] && m.From == CardLocation.Hand(1) &&
                m.To == CardLocation.DiscardPile && m.Reason.Value == Discard) == 1 &&
                !game.CardMovements.Any(m => m.Reason.Value == Obtain), "Without Yue Jin, the sole remaining hand card stays discarded.");
            Replay(game, registry);
        }

        internal static void Alliance()
        {
            var stock = Stock();
            var (probe, _) = Start(stock);
            var loyalist = Enumerable.Range(1, 3).Single(s => probe.CreateSnapshot(s).Players[s].Role == Role.Loyalist);
            var user = Hand(probe, 1);
            stock[user[0] - 1] = new("standard:crossbow", Suit.Club, 1);
            stock[user[1] - 1] = new("standard:slash", Suit.Spade, 7);
            stock[user[2] - 1] = new("standard:duel", Suit.Club, 1);
            var (game, registry) = Start(stock, loyalist);
            Require(game.CreateSnapshot(loyalist).Players[loyalist].Role == Role.Loyalist, "Yue Jin must be the Lord's ally.");
            Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
            AtPlay(game, 1);
            Play(game, 1, user[0]);
            AtPlay(game, 1);
            Play(game, 1, user[1], 0);
            if (loyalist == 1)
            {
                Require(Next(game).SkillPrompt?.SkillId == "mobile:xianjian", "The real allied Yue Jin can use Xianjian.");
                Skip(game);
            }
            Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "Li Dian defends off turn.");
            var dodge = Hand(game, 0).First();
            Answer(game, c => c.Cards.SequenceEqual([dodge]));
            OfferAndSelect(game, registry);
            Require(Next(game).Choices.Any(c => c.Cards.SequenceEqual([user[0]])), "Duanjin may also discard visible equipment.");
            var intercepted = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([user[0]]));
            AtPlay(game, 1);
            var paid = game.CardMovements.Single(m => m.CardId == user[0] && m.Reason.Value == Discard);
            var gain = game.CardMovements.Single(m => m.CardId == user[0] && m.Reason.Value == Obtain);
            Require(paid.From == CardLocation.Equipment(1) && paid.To == CardLocation.DiscardPile &&
                gain.Sequence > paid.Sequence && gain.From == paid.To && gain.To == CardLocation.Hand(0) &&
                Hand(game, 0).Contains(user[0]), "Heyu obtains the exact discarded equipment after its movement children.");
            Replay(game, registry);

            var slot = Array.IndexOf(Hand(intercepted, 1), user[2]).ToString(CultureInfo.InvariantCulture);
            Answer(intercepted, c => c.Parameters["source-zone"] == nameof(CardZoneKind.Hand) && c.Parameters["slot-index"] == slot);
            var jiang = Next(intercepted);
            Require(jiang.SkillPrompt?.SkillId == "boundary:jiang-current" &&
                intercepted.CardMovements.Any(m => m.CardId == user[2] && m.Reason.Value == Discard) &&
                !intercepted.CardMovements.Any(m => m.Reason.Value == Obtain),
                "Jiang gets a real discard window before the pending acquisition.");
            intercepted = Cold(intercepted, registry);
            Activate(intercepted);
            AtPlay(intercepted, 1);
            Require(Hand(intercepted, jiang.PlayerSeat).Contains(user[2]) &&
                !intercepted.CardMovements.Any(m => m.Reason.Value == Obtain),
                "Heyu cannot take the card after Jiang already removed its original discard entry.");
            Replay(intercepted, registry);
        }

        private static void OfferAndSelect(GameEngine game, ContentRegistry registry)
        {
            Require(Next(game) is { SkillPrompt.SkillId: Skill, PlayerSeat: 0 },
                "The completed Basic use offers Duanjin to the actual user.");
            ReplayFourViews(game, registry);
            Activate(game);
            var targets = Next(game);
            Require(targets.Choices is [{ Targets: [1] }], "Only the other actual user is eligible, once per player.");
            var revision = game.Revision;
            Require(!game.Submit(new AnswerPromptCommand(1, targets.PromptId, targets.Choices[0].Id, revision)).Accepted &&
                game.Revision == revision && P(game)!.PromptId == targets.PromptId, "The target cannot choose for Li Dian.");
            Answer(game, c => c.Targets.SequenceEqual([1]));
        }

        private static void Replay(GameEngine game, ContentRegistry registry) =>
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        private static (GameEngine, ContentRegistry) Start(ContentDeckPhysicalCard[] stock, int ally = -1)
        {
            var generals = new[] { Hero, "fixture:duanjin-one", "fixture:duanjin-two", "fixture:duanjin-three" };
            if (ally > 0)
            {
                generals[ally] = Ally;
                generals[ally == 2 ? 3 : 2] = "boundary:sun-ce";
            }
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
                ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
            }, registry);
            Accept(game, new StartGameCommand());
            while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
                Accept(game, new SelectGeneralCommand(setup.PlayerSeat, generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            AtPlay(game, 0);
            return (game, registry);
        }

        private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals) : IGameContentPackage
        {
            public PackageManifest Manifest { get; } = new("fixture-duanjin", new(1, 0));
            public void Register(IContentRegistryBuilder builder)
            {
                CharacterFixtureContent.Register(builder, Hero);
                if (generals.Contains("boundary:sun-ce"))
                    CharacterFixtureContent.Register(builder, "boundary:sun-ce", "classic:sun-jian", "classic:zhou-yu");
                if (generals.Contains(Ally)) CharacterFixtureContent.Register(builder, Ally);
                foreach (var peer in generals.Skip(1).Where(g => g is not ("boundary:sun-ce" or Ally)))
                    builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", 4));
                const string deck = "fixture:duanjin-deck";
                builder.AddDeck(new(deck, "断津实牌", 3, 0, []) { PhysicalCards = stock });
                builder.AddMode(new(Mode, "断津", 4, 4, new Dictionary<string, int>
                    { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                    deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
            }
        }
    }
}
