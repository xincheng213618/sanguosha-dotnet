using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJieZhangLiangChecks
{
    private const string Mode = "identity:classic-jie-zhang-liang", Hero = "card:jie-zhang-liang",
        Jijun = "card:jie-jijun", Fangtong = "card:jie-fangtong";
    private static readonly string[] Seats = [Hero, "fixture:fang-one", "fixture:fang-two", "fixture:fang-three"];

    private sealed class Fixture(int rank, int hand, string card) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-zhang-liang", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var other in Seats.Skip(1))
                builder.AddGeneral(new(other, other, "", "standard:none", "qun", 4));
            const string deck = "fixture:jie-zhang-liang-deck";
            builder.AddDeck(new(deck, "界张梁实牌", hand, 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 64).Select(_ =>
                    new ContentDeckPhysicalCard(card, Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "界张梁", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static (GameEngine, ContentRegistry) Opening(int rank, int hand, string card = "standard:crossbow")
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(rank, hand, card));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat,
                Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private static int[] Fang(GameEngine game, int seat = 1) =>
        (game.CreateSnapshot(seat).Players[0].PublicPersistentPileCards ?? []).Select(c => c.Id).ToArray();

    private static void Deposit(GameEngine game, int id)
    {
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        Require(Next(game).SkillPrompt?.SkillId == Fangtong, "The owner's ending phase offers Fangtong.");
        Activate(game);
        Next(game);
        if (!Fang(game).Contains(id))
        {
            Answer(game, c => c.Cards.SequenceEqual([id]));
            Next(game);
        }
        Require(Fang(game).Contains(id) && !Hand(game, 0).Contains(id) &&
            P(game)!.Choices.All(c => c.Targets.Count == 0),
            "The hand card enters the public pile before the optional removal. Zero cards cannot cause damage.");
    }

    internal static void Rules()
    {
        foreach (var (rank, expected) in new[] { (12, 1), (13, 3) })
        {
            var (game, registry) = Opening(rank, 3);
            var hand = Hand(game, 0);
            foreach (int equipment in hand.Take(2))
            {
                Play(game, 0, equipment);
                Require(Next(game).SkillPrompt?.SkillId == Jijun, "An implicit self equipment use offers Jijun once.");
                Activate(game);
                AtPlay(game, 0);
            }
            var judgments = game.CardMovements.Where(m => m.From == CardLocation.Processing &&
                m.To.Zone == CardZoneKind.PublicPersistentPile).Select(m => m.CardId).ToArray();
            Require(judgments.Length == 2 && !judgments.Intersect(hand).Any() &&
                Enumerable.Range(0, 4).All(seat => Fang(game, seat).Order().SequenceEqual(judgments.Order())),
                "Only the actual judgment cards enter the public Fang pile.");
            Deposit(game, hand[2]);
            foreach (int id in judgments.Append(hand[2]))
            {
                Answer(game, c => c.Cards.SequenceEqual([id]));
                Require(Next(game).Choices.All(c => !c.Cards.Contains(id) && !c.Targets.Contains(0)),
                    "Each physical Fang can be selected once and the owner is not a legal damage target.");
                if (id == judgments[0]) game = Cold(game, registry);
            }
            Answer(game, c => c.Targets.SequenceEqual([1]));
            AtPlay(game, 1);
            Require(Fang(game).Length == 0 &&
                game.CardMovements.Count(m => m.From.Zone == CardZoneKind.PublicPersistentPile && m.To == CardLocation.DiscardPile) == 3 &&
                game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
                    { SourceSeat: 0, TargetSeat: 1, Nature: DamageNature.Thunder } hit && hit.Amount == expected,
                "At rank 36 Fangtong deals one thunder damage. A larger sum deals three.");
            Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }

        var (keep, content) = Opening(1, 2);
        var ids = Hand(keep, 0);
        Deposit(keep, ids[1]);
        Answer(keep, c => c.Parameters.GetValueOrDefault("program-action") == "fangtong-pass");
        AtPlay(keep, 1);
        Require(Fang(keep).SequenceEqual([ids[1]]) && Hand(keep, 0).SequenceEqual([ids[0]]) &&
            !keep.Events.Any(e => e.Payload is DamageAppliedEvent), "Declining removal retains exactly the chosen deposit.");
        Same(keep, GameReplay.Replay(keep.CreateCheckpoint().Options, keep.AcceptedCommands, content));

        var (chain, chains) = Opening(8, 2, "standard:iron_chain");
        Play(chain, 0, Hand(chain, 0)[0], 1);
        AtPlay(chain, 0);
        Play(chain, 0, Hand(chain, 0).Single(), 0);
        Require(Next(chain).SkillPrompt?.SkillId == Jijun, "A self-targeting trick offers the judgment.");
        Activate(chain);
        AtPlay(chain, 0);
        Accept(chain, new EndPlayPhaseCommand(0, chain.Revision, P(chain)!.PromptId));
        AtPlay(chain, 1);
        Play(chain, 1, Hand(chain, 1)[0], 0);
        AtPlay(chain, 1);
        Require(Fang(chain).Length == 1, "Only a self-targeted use by the owner creates Fang. Fangtong needs a hand card.");
        Same(chain, GameReplay.Replay(chain.CreateCheckpoint().Options, chain.AcceptedCommands, chains));
    }
}
