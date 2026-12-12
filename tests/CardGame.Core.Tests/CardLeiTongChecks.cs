using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class CardLeiTongChecks
{
    private const string Hero = "card:lei-tong", Skill = "card:kuiji", Mode = "identity:classic-lei-tong";
    private static readonly string[] Seats = [Hero, "fixture:lei-one", "fixture:lei-two", "fixture:lei-three"];

    private static UseProgramSkillCommand Use(GameEngine g, int card) =>
        new(0, Skill, "place", [card], [], g.Revision, P(g)!.PromptId);

    internal static void Rules()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 40).ToArray();
        var (probe, _) = Open(stock);
        var hand = Hand(probe, 0);
        stock[hand[1] - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[hand[2] - 1] = new("standard:duel", Suit.Club, 6);
        var (game, registry) = Open(stock);
        Require(!game.Submit(Use(game, hand[1])).Accepted && !game.Submit(Use(game, hand[2])).Accepted,
            "Kuiji accepts neither a red basic card nor a black trick.");
        Accept(game, Use(game, hand[0]));
        var offer = Next(game);
        Require(offer is { PlayerSeat: 0, SkillPrompt.SkillId: Skill, IsPrivate: true } &&
            offer.Choices.SelectMany(c => c.Targets).SequenceEqual([1, 2]) && game.CreateSnapshot(1).PendingDecision is null,
            $"Both highest-HP opponents are eligible. Got {offer.Kind} {offer.Prompt}.");
        Require(Hand(game, 0).Length == hand.Length && !Hand(game, 0).Contains(hand[0]) &&
            game.CardMovements.Any(m => m.CardId == hand[0] && m.From == CardLocation.Hand(0) && m.To == CardLocation.Judgment(0)) &&
            game.Events.Select(e => e.Payload).OfType<DelayedCardPlacedEvent>().Single() is
                { CardKind: CardKind.SupplyShortage, TargetSeat: 0 } placed && placed.CardId == hand[0] &&
            !game.Events.Any(e => e.Payload is CardUseDeclaredEvent), "Self-placement is followed by one draw without a card use.");
        var skip = Cold(game, registry);
        Answer(skip, c => c.Targets.Count == 0);
        AtPlay(skip, 0);
        Require(!skip.Submit(Use(skip, hand[3])).Accepted && skip.State.Players[1].Hp == 5,
            "Declining the damage spends the use and preserves the judgment card.");
        for (int seat = 0; seat < 4; seat++)
        {
            AtPlay(skip, seat);
            Accept(skip, new EndPlayPhaseCommand(seat, skip.Revision, P(skip)!.PromptId));
        }
        AtPlay(skip, 0);
        Require(skip.Events.Select(e => e.Payload).OfType<DelayedCardResolvedEvent>().Any(e =>
            e.CardId == hand[0] && e.CardKind == CardKind.SupplyShortage && e.SkippedDrawPhase),
            "The placed basic card actually resolves as Supply Shortage next turn.");

        Answer(game, c => c.Targets.SequenceEqual([2]));
        AtPlay(game, 0);
        Require(game.State.Players[2].Hp == 3 && game.State.Players[1].Hp == 5,
            "Only the chosen opponent takes two damage. A nonlethal hit cannot trigger rescue.");
        ReplayFourViews(game, registry);
        TeamRescue(stock);
    }

    private static void TeamRescue(ContentDeckPhysicalCard[] stock)
    {
        var (game, registry) = Open(stock, team: true);
        var material = game.CreateSnapshot(0).Players[0].Hand.Single(c => c.Kind == CardKind.Slash);
        Accept(game, Use(game, material.Id));
        var offer = Next(game);
        Require(offer.SkillPrompt?.SkillId == Skill && offer.Choices.SelectMany(c => c.Targets).SequenceEqual([2]),
            "The highest-HP enemy is eligible despite both allies having more HP.");
        Answer(game, c => c.Targets.SequenceEqual([2]));
        var rescue = Next(game);
        Require(rescue is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } && game.State.Players[2].Hp == 0 &&
            game.ResolutionStack.OfType<DyingFrame>().Single().VictimSeat == 2,
            $"Kuiji may recover an ally on this hit's dying entry. Saw {rescue.Kind} {rescue.Prompt}.");
        var pass = Cold(game, registry);
        Skip(pass);
        AtPlay(pass, 0);
        Require(pass.State.Players[0].Hp == 3, "The recovery is optional.");
        Activate(game);
        Require(Next(game).Choices.SelectMany(c => c.Targets).SequenceEqual([0]),
            "Only the least healthy ally may recover, including the user.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([0]));
        AtPlay(game, 0);
        Require(game.State.Players[0].Hp == 4 && game.State.Players[3].Hp == 1,
            "The dying opponent and the more wounded enemy cannot receive the recovery.");
        ReplayFourViews(game, registry);
    }

    private static (GameEngine, ContentRegistry) Open(ContentDeckPhysicalCard[] stock, bool team = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, team));
        var setup = new ShanheBattleSetup(67, 1, "lei-tong-kuiji", Hero, 3, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Club, 7)], [],
            [new(Seats[1], Hp: 2) { StartingHand = [] }, new(Seats[2], Hp: 1) { StartingHand = [] }],
            [new(Seats[3], Hp: 4) { StartingHand = [] }], new string('a', 64));
        var game = GameEngine.CreateStandard(team ? new GameOptions
        {
            Seed = setup.BattleSeed, HumanSeat = 0, HumanRole = null, PlayerCount = 4, ShanheBattle = setup,
            ModeId = ShanheBattleSetup.BattleModeId, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        } : new GameOptions
        {
            Seed = 7, HumanSeat = 0, HumanRole = Role.Lord, HumanSeats = [0, 1, 2, 3], PlayerCount = 4,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } select)
            Accept(game, new SelectGeneralCommand(select.PlayerSeat, Seats[select.PlayerSeat], game.Revision, select.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool team) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-lei-tong", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var id in Seats.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "wei", id == Seats[3] ? 4 : 5));
            const string deck = "fixture:lei-deck";
            builder.AddDeck(new(deck, "溃击牌堆", team ? 0 : 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(team
                ? new(ShanheBattleSetup.BattleModeId, "溃击阵营场", 4, 4, new Dictionary<string, int>(), deck,
                    GeneralPoolIds: Seats, ModeKind: ContentModeKind.Team, TeamCounts: new Dictionary<string, int>
                        { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 })
                : new(Mode, "溃击身份场", 4, 4, new Dictionary<string, int>
                    { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                    deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
