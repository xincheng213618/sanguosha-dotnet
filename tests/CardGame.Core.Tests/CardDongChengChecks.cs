using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardDongChengChecks
{
    private const string Hero = "card:dong-cheng", Skill = "card:xuezhao", Mode = "identity:classic-xuezhao";
    private static readonly string[] Seats = [Hero, "fixture:xz-one", "fixture:xz-two", "fixture:xz-three"];

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 64).ToArray();
        var (probe, _) = Open(stock);
        var mine = Hand(probe, 0);
        var first = Hand(probe, 1);
        stock[first[0] - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[first[1] - 1] = new("standard:nullification", Suit.Club, 12);
        stock[mine[1] - 1] = new("standard:draw_two", Suit.Heart, 9);
        var (game, registry) = Open(stock);
        Require(registry.Generals[Hero].SkillIds.SequenceEqual([Skill]), "Dong Cheng has the classic edict.");
        var recipient2 = Hand(game, 2);
        var recipient3 = Hand(game, 3);
        Require(!game.Submit(Use(game, mine[0], [2])).Accepted &&
            !game.Submit(Use(game, first[0], [])).Accepted, "Targets are committed after paying a personal hand card.");
        Accept(game, Use(game, mine[0], []));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } targets &&
            targets.Choices.SelectMany(c => c.Targets).ToHashSet().SetEquals([1, 2, 3]) &&
            targets.Choices.All(c => c.Targets.Count == 1) && Hand(game, 0).Length == 3 &&
            game.CardMovements.Count(m => m.CardId == mine[0] && m.To == CardLocation.DiscardPile) == 1,
            "The cost is paid once before the first target is selected.");
        AllDecline(Cold(game, registry), registry, mine, first);

        Target(game, 2);
        Require(!Next(game).Choices.Any(c => c.Targets.Contains(2)), "A target cannot be selected twice.");
        game = Cold(game, registry);
        Target(game, 1);
        Target(game, 3);
        var gift = Next(game);
        Require(gift.IsPrivate && gift.PlayerSeat == 2 && gift.ValidCardIds.ToHashSet().SetEquals(recipient2) &&
            new[] { 0, 1, 3 }.All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            !game.Submit(new AnswerPromptCommand(0, gift.PromptId, gift.Choices.First().Id, game.Revision)).Accepted,
            "The first selected player alone sees and chooses the gift.");
        Answer(game, c => c.Cards.SequenceEqual([recipient2[0]]));
        Require(Next(game).PlayerSeat == 1 && Hand(game, 0).Contains(recipient2[0]) &&
            Hand(game, 2).Length == 4 && !Hand(game, 2).Contains(recipient2[0]),
            "Each completed gift and its replacement draw precede the next question.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).PlayerSeat == 3, "The last target follows the refusal.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([recipient3[0]]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 5 && Hand(game, 3).Length == 4 &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill) && !game.Submit(Use(game, mine[2], [])).Accepted,
            "Two successful gifts cannot start another edict this phase.");
        Play(game, 0, mine[1]);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == 6 && Hand(game, 1).Contains(first[1]),
            "Even a non-target counterspell from the refusing player is forbidden.");
        var hp = game.State.Players[1].Hp;
        foreach (int id in new[] { mine[2], mine[3], recipient2[0] })
        {
            Play(game, 0, id, 1);
            AtPlay(game, 0);
        }
        Require(game.State.Players[1].Hp == hp - 3 && Hand(game, 1).Contains(first[0]) &&
            !game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "Exactly two additional Slashes and no Dodge from the refusing player.");
        ReplayFourViews(game, registry);
        ExtraPlay(stock, mine, first);
    }

    private static void ExtraPlay(ContentDeckPhysicalCard[] stock, int[] mine, int[] first)
    {
        var (game, registry) = Open(stock, extra: true);
        Require(game.State.Players[0] is { Hp: 2, MaxHp: 3 }, "Lord bonus leaves the phase fixture at two of three HP.");
        Accept(game, Use(game, mine[0], []));
        Target(game, 2);
        Target(game, 1);
        Target(game, 3);
        Require(Next(game).PlayerSeat == 2, "Maximum HP allows three requests despite the wound.");
        Answer(game, c => c.Cards.Count == 1);
        Require(Next(game).PlayerSeat == 1, "The second player is asked.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).PlayerSeat == 3, "A third player can be asked at two current HP.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Next(game).PromptId));
        AtPlay(game, 0);
        game = Cold(game, registry);
        Require(game.GetLegalActions(0).Any(a => a.ProgramSkillId == Skill),
            "The normal Play phase has its own activation.");
        Play(game, 0, mine[1]);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 1 },
            "The previous refusal cannot block a counterspell in a new Play phase of the same turn.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Play(game, 0, mine[2], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Dodge also returns.");
        Answer(game, c => c.Cards.Contains(first[0]));
        AtPlay(game, 0);
        Require(!game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "The unused Slash bonus expires with the extra Play phase.");
        ReplayFourViews(game, registry);
    }

    private static void AllDecline(GameEngine game, ContentRegistry registry, int[] mine, int[] first)
    {
        Target(game, 2);
        Next(game);
        Answer(game, c => c.Targets.Count == 0);
        Require(Next(game).PlayerSeat == 2, "One selected player may be asked.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Require(Hand(game, 0).Length == game.State.Players[0].MaxHp, "No gifts means refill to maximum HP.");
        Play(game, 0, mine[1]);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 1 },
            "Unselected responders can still play a counterspell.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 0);
        Play(game, 0, mine[2], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 }, "The unrelated target can Dodge.");
        Answer(game, c => c.Cards.Contains(first[0]));
        AtPlay(game, 0);
        Require(!game.GetLegalActions(0).Any(a => a.Kind == LegalActionKind.Slash),
            "Refusals never grant Slash uses.");
        ReplayFourViews(game, registry);
    }

    private static UseProgramSkillCommand Use(GameEngine game, int card, int[] seats) =>
        new(0, Skill, "edict", [card], seats, game.Revision, Next(game).PromptId);

    private static void Target(GameEngine game, int seat)
    {
        Require(Next(game).PlayerSeat == 0, "The owner determines the complete order before any answers.");
        Answer(game, c => c.Targets.SequenceEqual([seat]));
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, bool extra = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, extra));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, extra && prompt.PlayerSeat == 0 ? Extra : Seats[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private const string Extra = "fixture:xz-early";
    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool extra) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-xuezhao", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            if (extra)
            {
                CharacterFixtureContent.Register(builder, Hero, "classic:liao-hua");
                builder.AddGeneral(new(Extra, "先行", "", Skill, "qun", 2, AdditionalSkillIds: ["classic:dangxian"])
                    { InitialHp = 1 });
            }
            else CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", 4));
            const string deck = "fixture:xz-deck";
            builder.AddDeck(new(deck, "血诏牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "血诏", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: extra ? [Extra, .. Seats.Skip(1)] : Seats));
        }
    }
}
