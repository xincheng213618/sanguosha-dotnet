using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardChenShiGroupedResponseChecks
{
    private const string Skill = "card:qingbei";
    private const string Conversion = "fixture:two-clubs-as-dodge";
    private const string Mode = "identity:classic-card-grouped-dodge";
    private const string Deck = "fixture:card-grouped-dodge-deck";
    private const int Defender = 0;
    private const int Attacker = 1;
    private static readonly string[] Generals = ["fixture:grouped-dodge-owner", "fixture:grouped-dodge-attacker",
        "fixture:grouped-dodge-peer-a", "fixture:grouped-dodge-peer-b"];

    public static void TwoMaterialDodgeRespectsRoundSuitChoice()
    {
        var stock = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Diamond, index % 13 + 1)).ToArray();
        var (probe, _) = StartAtRoundChoice(stock);
        var hand = probe.CreateSnapshot(Defender).Players[Defender].Hand;
        var pair = hand.Take(2).Select(card => card.Id).Order().ToArray();
        var heartDodge = hand[2].Id;
        var attack = probe.CreateSnapshot(Attacker).Players[Attacker].Hand[0].Id;
        foreach (var card in pair)
            stock[card - 1] = new("standard:peach", Suit.Club, 5);
        stock[heartDodge - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[attack - 1] = new("standard:slash", Suit.Diamond, 7);

        var (barred, registry) = StartAtRoundChoice(stock);
        var unbarred = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(barred.CreateCheckpoint())), registry);
        OpenDodge(unbarred, "suits-0", attack);
        var permitted = P(unbarred)!.Choices.Single(choice => choice.Cards.SequenceEqual(pair) &&
            choice.Parameters.GetValueOrDefault("response") == "extended-view-as");
        Require(P(unbarred)!.Choices.Any(choice => choice.Cards.SequenceEqual([heartDodge])),
            "The original two-card conversion and ordinary Heart Dodge are both available with an empty suit choice.");

        OpenDodge(barred, "suits-4", attack);
        var prompt = P(barred)!;
        Require(!prompt.Choices.Any(choice => choice.Cards.SequenceEqual(pair)) &&
            prompt.Choices.Any(choice => choice.Cards.SequenceEqual([heartDodge])),
            "Barring Club removes its complete two-material Dodge while leaving the ordinary Heart response available.");
        var revision = barred.Revision;
        var moves = barred.CardMovements.Count;
        var rejected = barred.Submit(new AnswerPromptCommand(Defender, prompt.PromptId, permitted.Id, revision));
        Require(!rejected.Accepted && barred.Revision == revision && barred.CardMovements.Count == moves && P(barred)?.PromptId == prompt.PromptId,
            "The two-material choice from the unbarred branch cannot pay either card in the barred response window.");

        var hp = unbarred.CreateSnapshot(Defender).Players[Defender].Hp;
        Answer(unbarred, choice => choice.Id == permitted.Id);
        Reach(unbarred, prompt => IsPlay(prompt, Attacker));
        Require(pair.All(card => unbarred.CardMovements.Count(move => move.CardId == card && move.From == CardLocation.Hand(Defender) &&
            move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) == 1) &&
            unbarred.Events.Select(item => item.Payload).OfType<CardUseFinishedEvent>().Count(item => item.CardId == attack) == 1 &&
            unbarred.CreateSnapshot(Defender).Players[Defender].Hp == hp,
            "The permitted Dodge pays both original hand entities once, prevents damage, and returns to the original attacker's Play.");
    }

    private static void OpenDodge(GameEngine game, string option, int attack)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == option);
        Reach(game, prompt => IsPlay(prompt, Defender));
        Accept(game, new EndPlayPhaseCommand(Defender, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Attacker));
        Accept(game, new PlayCardCommand(Attacker, attack, [Defender], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Defender });
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;

    private static (GameEngine Game, ContentRegistry Registry) StartAtRoundChoice(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Defender,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => prompt is { PlayerSeat: Defender, SkillPrompt.SkillId: Skill } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "suits-0"));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-grouped-dodge", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "card:chen-shi");
            var rules = SkillProgramTestJson.CurrentSchema($$"""
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"{{Conversion}}","revision":1,"viewAs":[{
                  "id":"club-pair","inputKinds":[],"inputSuits":["club"],"inputCount":2,"sameSuit":true,
                  "outputKind":"dodge","forPlay":false,"forResponse":true,"sourceZones":["hand"],"extendedUse":true
                }]}]}
                """);
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:two-clubs-as-dodge":{"name":"双牌闪","description":"两张梅花手牌当闪。"}}}
                """;
            builder.AddSkill(new(Conversion, "双牌闪", "两张梅花手牌当闪。") { Program = SkillProgramCatalog.Load(rules, presentation).Programs[Conversion] });
            builder.AddGeneral(new(Generals[Defender], "测试选将", "", Skill, "qun", 4, [Conversion]));
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "双牌闪测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "双牌闪花色回归", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
