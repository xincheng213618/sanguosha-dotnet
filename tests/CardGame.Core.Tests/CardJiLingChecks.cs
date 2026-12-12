using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardJiLingChecks
{
    private const string Hero = "card:ji-ling", Skill = "card:shuangren", Mode = "identity:classic-ji-ling";
    private static readonly string[] Seats = [Hero, "fixture:contest-one", "fixture:contest-two", "fixture:contest-three"];

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHandSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ji-ling", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            for (int i = 1; i < Seats.Length; i++)
                builder.AddGeneral(new(Seats[i], Seats[i], "", "standard:none", i == 3 ? "wu" : "wei", 4));
            const string deck = "fixture:ji-ling-deck";
            builder.AddDeck(new(deck, "双刃实牌", initialHandSize, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "纪灵", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }

    private static (GameEngine, ContentRegistry) Opening(ContentDeckPhysicalCard[] stock, int initialHandSize = 4)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, initialHandSize));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (initialHandSize > 0)
            Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Skill }, "Ji Ling may contest when his own Play opens.");
        return (game, registry);
    }

    private static void Contest(GameEngine game, int ownCard, int opposingCard)
    {
        Activate(game);
        Require(Next(game).Choices.SelectMany(c => c.Targets).Order().SequenceEqual([1, 2, 3]),
            "The contest itself does not require a particular faction or attack range.");
        Answer(game, c => c.Targets.SequenceEqual([1]));
        Require(Next(game).PlayerSeat == 0, "The source commits first.");
        Answer(game, c => c.Cards.SequenceEqual([ownCard]));
        Require(Next(game).PlayerSeat == 1 && game.CreateSnapshot(2).PendingDecision is null,
            "Only the opponent receives the reply prompt before the reveal.");
        Answer(game, c => c.Cards.SequenceEqual([opposingCard]));
    }

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 5), 80).ToArray();
        var (alone, _) = Opening(stock, initialHandSize: 0);
        AtPlay(alone, 0);
        Require(Hand(alone, 0).Length == 2 && Hand(alone, 1).Length == 0,
            "No contest is offered when the owner has cards but no other player has an input.");
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var peer = Hand(probe, 1);
        stock[hand[0] - 1] = new("standard:dodge", Suit.Heart, 13);
        stock[hand[2] - 1] = new("standard:dodge", Suit.Heart, 1);
        stock[hand[3] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[hand[4] - 1] = new("standard:fire_slash", Suit.Heart, 8);
        stock[hand[5] - 1] = new("standard:duel", Suit.Club, 1);
        stock[peer[1] - 1] = new("standard:slash", Suit.Spade, 2);

        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { BaseHp: 4, FactionId: "qun", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Skill]) && game.GetCombatDistance(0, 2) > game.GetAttackRange(0),
            "Ji Ling is a four-HP Qun character. The second Wei seat is out of ordinary reach.");
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 0);
        Require(Hand(declined, 0).Length == hand.Length && declined.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "Skipping the opening contest keeps all cards and ordinary uses.");

        var win = Cold(game, registry);
        Contest(win, hand[0], peer[0]);
        var pick = Next(win);
        Require(pick is { PlayerSeat: 0, IsPrivate: true, Choices.Count: 3 } &&
            pick.Choices.Any(c => c.Targets.SequenceEqual([1])) && pick.Choices.Any(c => c.Targets.SequenceEqual([1, 2])) &&
            pick.Choices.Any(c => c.Targets.SequenceEqual([2, 1])) && win.CreateSnapshot(1).PendingDecision is null,
            "Every ordered target set includes the contestant. Only the other Wei character can join.");
        foreach (var choice in pick.Choices)
        {
            var branch = Cold(win, registry);
            Answer(branch, c => c.Id == choice.Id);
            var replies = new List<int>();
            while (Next(branch) is { Kind: DecisionKind.RespondDodge } prompt)
            {
                replies.Add(prompt.PlayerSeat);
                Answer(branch, c => c.Cards.Count == 0);
            }
            AtPlay(branch, 0);
            var declared = branch.Events.Select(e => e.Payload).OfType<CardUseDeclaredEvent>().Single();
            Require(declared is { CardKind: CardKind.Slash, CardId: 0, SourceSeat: 0 } &&
                branch.Events.Select(e => e.Payload).OfType<TargetsConfirmedEvent>()
                    .Single(e => e.ResolutionId == declared.ResolutionId).TargetSeats.SequenceEqual(choice.Targets) &&
                replies.Order().SequenceEqual(choice.Targets.Order()),
                "One virtual Slash declares the selected targets and each answers once.");
            var targets = branch.GetLegalActions(0).Where(a => a.CardId == hand[3]).SelectMany(a => a.TargetSeats);
            Require(targets.Contains(1) && !targets.Contains(2), "The free Slash leaves the normal quota and range unchanged.");
            Same(branch, GameReplay.Replay(branch.CreateCheckpoint().Options, branch.AcceptedCommands, registry));
        }

        foreach (int own in new[] { hand[1], hand[2] })
        {
            var loss = Cold(game, registry);
            Contest(loss, own, peer[0]);
            AtPlay(loss, 0);
            loss = Cold(loss, registry);
            Require(!loss.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash) &&
                (loss.CreateSnapshot(1).Players[0].ActiveEffects ?? []).Any(e =>
                    e.SkillId == Skill && e.Expiry == ActivePlayerEffectExpiry.PlayPhaseEnd),
                "Both a tie and a loss prohibit normal and elemental Slash use only during this Play.");
            Play(loss, 0, hand[5], 1);
            Require(Next(loss) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }, "A Duel can still be used.");
            Answer(loss, c => c.Cards.SequenceEqual([peer[1]]));
            Require(Next(loss) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0 },
                "The ban on use does not prevent a Slash response.");
            Answer(loss, c => c.Cards.SequenceEqual([hand[3]]));
            if (Next(loss) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 1 }) Answer(loss, c => c.Cards.Count == 0);
            AtPlay(loss, 0);
            Accept(loss, new EndPlayPhaseCommand(0, loss.Revision, P(loss)!.PromptId));
            AtPlay(loss, 1);
            Require(!(loss.CreateSnapshot(1).Players[0].ActiveEffects ?? []).Any(e => e.SkillId == Skill),
                "The prohibition is gone after the issuing Play.");
            Same(loss, GameReplay.Replay(loss.CreateCheckpoint().Options, loss.AcceptedCommands, registry));
        }
    }
}
