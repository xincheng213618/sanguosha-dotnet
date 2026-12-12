using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieSimaLangQujiChecks
{
    private const string Hero = "card:anniversary-jie-sima-lang", Quji = "card:anniversary-jie-quji";
    private const string Mode = "identity:classic-anniversary-quji", Activation = "discard-lost-hp-and-recover";

    internal static void DrawsOnlyForStillWoundedTargetsBeforeBlackPenaltyCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 32).ToArray();
        var red = Start(Hero, stock);
        Require(red.Registry.Generals[Hero] is { BaseHp: 3, FactionId: "wei", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual(["card:anniversary-jie-junbing", Quji]), "Jie Sima Lang has the two anniversary skills.");
        var payment = View(red.Game, 0).Hand.Take(2).Select(card => card.Id).ToArray();
        Check(red, Quji, payment, [1, 3], draws: [1, 3], black: false);

        // Keep the same deal and change just the second cost to a black card.
        var mixed = stock.ToArray();
        mixed[payment[1] - 1] = new("standard:dodge", Suit.Club, 2);
        Check(Start(Hero, mixed), Quji, payment, [1, 2], draws: [1], black: true);
        Check(Start(Hero, mixed), Quji, payment, [], draws: [], black: true);
        Check(Start(Hero, mixed), Quji, payment, [2], draws: [], black: true);
        Check(Start("ol:sima-lang", mixed), "ol:quji", payment, [1, 2], draws: [], black: true);
    }

    private static void Check((GameEngine Game, ContentRegistry Registry) setup, string skill, int[] payment,
        int[] targets, int[] draws, bool black)
    {
        var (game, registry) = setup;
        var before = Enumerable.Range(0, 4).Select(seat => View(game, seat)).ToArray();
        var start = game.Events.Count;
        Require(before[0] is { Hp: 2, MaxHp: 4 } && before[1].Hp == 2 && before[2].Hp == 3 && before[3].Hp == 2 &&
            before[0].Hand.Single(card => card.Id == payment[0]).Suit == Suit.Heart &&
            before[0].Hand.Single(card => card.Id == payment[1]).Suit == (black ? Suit.Club : Suit.Heart) &&
            game.GetLegalActions(0).Any(a => a.ProgramSkillId == skill && a.ProgramActivationId == Activation),
            "The wounded lord can activate Quji with the two intended physical costs.");
        Accept(game, new UseProgramSkillCommand(0, skill, Activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, IsPayment);
        Answer(game, c => c.Cards.SequenceEqual([payment[0]]));
        Reach(game, IsPayment);
        Require(View(game, 0).HandCount == before[0].HandCount && !P(game)!.ValidCardIds.Contains(payment[0]) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null) &&
            P(game)!.Choices.All(c => c.Cards.Count == 1), "The first selection neither spends a card nor ends the two-card payment.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([payment[1]]));
        Reach(game, p => p.SkillPrompt?.SkillId == skill && p.Choices.Any(c => Action(c) == "select-targets"));
        var choices = P(game)!.Choices.Where(c => Action(c) == "select-targets").ToArray();
        Require(choices.Max(c => c.Targets.Count) == 2 && choices.Any(c => c.Targets.Count == 0) &&
            choices.Any(c => c.Targets.SequenceEqual([0])) &&
            game.CardMovements.Where(m => m.From == CardLocation.Hand(0) && m.To == CardLocation.DiscardPile)
                .Select(m => m.CardId).Order().SequenceEqual(payment.Order()),
            "Both cards are discarded before the choice of up to two targets, including Sima Lang himself.");
        game = Cold(game, registry);
        Answer(game, c => Action(c) == "select-targets" && c.Targets.Order().SequenceEqual(targets));
        Settle(game);

        var effects = game.Events.Skip(start).Select(e => e.Payload)
            .Where(e => e is RecoveryAppliedEvent or CardsDrawnEvent or ProgramSkillHpLostEvent).ToArray();
        Require(effects.Length == targets.Length + draws.Length + (black ? 1 : 0) &&
            effects.Take(targets.Length).OfType<RecoveryAppliedEvent>().Where(e => e.SourceSeat == 0 && e.Amount == 1)
                .Select(e => e.TargetSeat).Order().SequenceEqual(targets) &&
            effects.Skip(targets.Length).OfType<CardsDrawnEvent>().Where(e => e.Count == 1)
                .Select(e => e.PlayerSeat).Order().SequenceEqual(draws) &&
            (!black || effects[^1] is ProgramSkillHpLostEvent { TargetSeat: 0, Amount: 1 } loss && loss.SkillId == skill),
            "All recoveries precede draws. A black payment loses HP last even when no one recovers or draws.");
        var after = game.CreateSnapshot(0).Players;
        Require(after[0].Hp == before[0].Hp - (black ? 1 : 0) && after[0].HandCount == before[0].HandCount - 2 &&
            Enumerable.Range(1, 3).All(seat => after[seat].Hp == before[seat].Hp + (targets.Contains(seat) ? 1 : 0) &&
                after[seat].HandCount == before[seat].HandCount + (draws.Contains(seat) ? 1 : 0)),
            "Only the chosen targets recover. A fully healed target and unchosen wounded players draw nothing.");
        Require(after[0].HandCount >= after[0].MaxHp - after[0].Hp &&
            !game.GetLegalActions(0).Any(a => a.ProgramSkillId == skill) &&
            !game.Submit(new UseProgramSkillCommand(0, skill, Activation, [], [], game.Revision, P(game)!.PromptId)).Accepted,
            "Even an empty target choice spends Quji for this Play phase with enough cards to pay again.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        bool IsPayment(PendingDecision prompt) => prompt is { PlayerSeat: 0, IsPrivate: true } &&
            prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(c => Action(c) == "select-owned-cards");
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve the physical payment, all four views and pending choices.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string hero, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [hero, "fixture:quji-wounded", "fixture:quji-almost-full", "fixture:quji-other"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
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
        public PackageManifest Manifest { get; } = new("fixture-anniversary-quji", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new WoundedLord(builder), generals[0]);
            for (var seat = 1; seat < 4; seat++)
                builder.AddGeneral(new(generals[seat], generals[seat], "", "standard:none", "qun", 4)
                    { InitialHp = seat == 2 ? 3 : 2 });
            const string deck = "fixture:anniversary-quji-deck";
            builder.AddDeck(new(deck, "去疾实牌", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "去疾多目标回复", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class WoundedLord(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general with { InitialHp = 1 });
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
