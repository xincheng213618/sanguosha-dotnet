using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class EliteShiWangChangChecks
{
    private const string Hero = "card:elite-iii-shi-wang-chang";
    private const string Kaiji = "card:elite-iii-shi-kaiji";
    private const string Mobile = "mobile:shi-wang-chang";
    private const string MobileKaiji = "mobile:shi-kaiji";
    private const string Driver = "fixture:elite-kaiji-driver";
    private const string Rival = "fixture:elite-kaiji-rival";
    private const string Deck = "fixture:elite-kaiji-deck";
    private const string RecipientDraw = "skill-program.mobile:shi-kaiji.recipient-draw";
    private const string RewardDraw = "skill-program.card:elite-iii-shi-kaiji.Draw";

    internal static void ThirdTestKaijiQualifiesOnlyDiamondCold()
    {
        CheckReward("standard:slash", Suit.Diamond, true);
        CheckReward("standard:draw_two", Suit.Heart, false);

        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture("standard:draw_two", Suit.Heart));
        var mobile = Start(content, Mobile);
        Reach(mobile, prompt => prompt.SkillPrompt?.SkillId == MobileKaiji);
        Require(Maximum(mobile, MobileKaiji) == 1 && Prompt(mobile)!.Choices.Any(choice => Action(choice) == "activate"),
            "The mobile edition still offers Kaiji to one recipient without any prior dying seat.");
    }

    private static void CheckReward(string cardId, Suit suit, bool shouldReward)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cardId, suit));
        Require(GeneralRulesCatalog.IsCanonical(Hero) && content.Generals[Hero].SkillIds.SequenceEqual([Kaiji, "mobile:shi-shepan"]),
            "The historical edition has a distinct Kaiji and reuses the registered Shepan.");
        var game = Start(content, Hero);
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        Require(Maximum(game, Kaiji) == 0, "No prior dying character means no Kaiji offer and no target slots.");

        Drive(game, "hurt", [1]);
        Reach(game, prompt => prompt.Kind == DecisionKind.RescueDying);
        var peach = game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Kind == CardKind.Peach);
        Answer(game, choice => choice.Cards.SequenceEqual([peach.Id]));
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        Require(game.CreateSnapshot(0).Players[1].IsAlive && Maximum(game, Kaiji) == 1,
            "The native entry into dying and actual Peach rescue opened one slot.");
        Drive(game, "extra", []);
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard);
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, Prompt(game)!.PromptId));

        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Kaiji && prompt.Choices.Any(choice => Action(choice) == "activate"));
        Answer(game, choice => Action(choice) == "activate");
        Reach(game, prompt => prompt.Choices.Any(choice => Branch(choice) == "pick"));
        Answer(game, choice => Branch(choice) == "pick" && choice.Targets.SequenceEqual([0]));
        Require(Prompt(game)!.Choices.All(choice => Branch(choice) != "pick"), "The sole frozen slot is consumed by the selected recipient.");
        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "done");
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard);

        var recipient = game.CardMovements.Single(move => move.Reason.Value == RecipientDraw);
        var reward = game.CardMovements.Where(move => move.Reason.Value == RewardDraw).ToArray();
        Require(recipient.From == CardLocation.DrawPile && recipient.To == CardLocation.Hand(0) &&
            game.CreateSnapshot(0).Players[0].Hand.Single(card => card.Id == recipient.CardId).Suit == suit &&
            reward.Length == (shouldReward ? 1 : 0) && reward.All(move => move.To == CardLocation.Hand(0) && move.Sequence > recipient.Sequence),
            "Every recipient draws once, and only the actual Diamond draw, including a basic card, grants the owner one later draw.");
        _ = Cold(game, content);
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PendingDecision? Prompt(GameEngine game) => game.CreateSnapshot(0).PendingDecision;
    private static int Maximum(GameEngine game, string skill) => game.CreateSnapshot(0).Players[0].SkillRuntimeStates!
        .Single(state => state.SkillId == skill).PublicRuleStates!.Single(state => state.StateId == "kaiji-maximum").Value;

    private static void Answer(GameEngine game, Func<PromptChoice, bool> matches)
    {
        var prompt = Prompt(game)!;
        Accept(game, new AnswerPromptCommand(0, prompt.PromptId, prompt.Choices.Single(matches).Id, game.Revision));
    }

    private static void Drive(GameEngine game, string activation, int[] targets) =>
        Accept(game, new UseProgramSkillCommand(0, Driver, activation, [], targets, game.Revision, Prompt(game)!.PromptId));

    private static void Reach(GameEngine game, Func<PendingDecision, bool> expected)
    {
        for (var step = 0; step < 100; step++)
        {
            if (Prompt(game) is { PlayerSeat: 0 } prompt)
            {
                Require(expected(prompt), $"Unexpected owner prompt during elite Kaiji: {prompt.Prompt}.");
                return;
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Elite Kaiji did not reach its expected owner boundary.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the historical skill's selected target, views and actual drawn entities.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content, string hero)
    {
        var setup = new ShanheBattleSetup(61, 1, "elite-shi-wang-chang", hero, 3, 0, 0, 0, 0, [Driver],
            [new(CardKind.Peach, Suit.Heart, 3)], [], [new(Rival, Hp: 1) { StartingHand = [] }], [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false, ConfirmOpeningHand = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 6
        }, content);
        Accept(game, new StartGameCommand());
        return game;
    }

    private sealed class Fixture(string cardId, Suit suit) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-kaiji", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Mobile);
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{
              "id":"{{Driver}}","revision":1,"activations":[
                {"id":"hurt","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                 "usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":1}]},
                {"id":"extra","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving",
                 "usesPerTurn":null,"usesPerGame":1,"effects":[{"op":"pendExtraTurn","target":"owner"}]}]}]}
            """;
            var presentation = $$"""
            {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
              "{{Driver}}":{"name":"开济场景驱动","description":"真实伤害与额外回合。"}
            } }
            """;
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            builder.AddSkill(new(Driver, "开济场景驱动", "真实伤害与额外回合。")
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(Rival, "濒死测试角色", "supporter", "standard:none", "shu", 3));
            builder.AddDeck(new(Deck, "固定花色的实战牌堆", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard(cardId, suit, 7), 20).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "势王昶历史版本回归", 2, 2, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Mobile, Rival], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
