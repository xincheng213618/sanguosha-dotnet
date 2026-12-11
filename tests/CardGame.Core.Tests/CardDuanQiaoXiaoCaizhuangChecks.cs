using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardDuanQiaoXiaoCaizhuangChecks
{
    private const string General = "card:duan-qiao-xiao", Caizhuang = "card:caizhuang";
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string Watch = "fixture:caizhuang-draw-observer";
    private const string Mode = "identity:classic-caizhuang-fixture", Deck = "fixture:caizhuang-deck";
    private const string DrawReason = "skill-program.card:caizhuang.DrawUntilHandSuitCount";
    private const int Owner = 0;
    private static readonly string[] Generals = [General, "fixture:caizhuang-first", "fixture:caizhuang-second", "fixture:caizhuang-third"];

    internal static void CaizhuangCountsActualPaidCardsAndRepeatsNativeDrawOneCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var opening = Hand(probe).Select(card => card.Id).ToArray();
        var top = probe.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile)
            .OrderByDescending(item => item.ZoneIndex).Take(4).Select(item => item.CardId).ToArray();
        var (spade, crossbow, heart, otherHeart) = (opening[0], opening[1], opening[2], opening[3]);
        stock[spade - 1] = new("standard:dodge", Suit.Spade, 2);
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[top[2] - 1] = new("standard:dodge", Suit.Diamond, 10);
        stock[top[3] - 1] = new("standard:dodge", Suit.Spade, 11);

        var (game, registry) = Start(stock);
        var equip = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == crossbow);
        Accept(game, new PlayCardCommand(Owner, crossbow, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, IsOwnerPlay);
        Require(game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(card => card.Id == crossbow) &&
            Hand(game).Select(card => card.Id).Order().SequenceEqual(new[] { spade, heart, otherHeart }.Order()),
            "The real opening leaves one spade and two hearts in hand and the club Crossbow in equipment.");

        var revision = game.Revision;
        var movementCount = game.CardMovements.Count;
        Require(!game.Submit(Use(game, heart, otherHeart)).Accepted && game.Revision == revision && game.CardMovements.Count == movementCount,
            "The activation rejects two cards of the same printed suit before committing the limited use or its payment.");

        var onePaid = Cold(game, registry);
        Accept(onePaid, Use(onePaid, spade));
        Reach(onePaid, IsOwnerPlay);
        Require(Payments(onePaid, movementCount).Select(move => move.CardId).SequenceEqual([spade]) && Draws(onePaid).Length == 0 &&
            Hand(onePaid).All(card => card.Suit == Suit.Heart),
            "The native discard of one card leaves an already-sufficient single hand suit and issues no draw.");

        Accept(game, Use(game, spade, crossbow));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option-id") == "resume"));
        var payments = Payments(game, movementCount);
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(active => active.SkillId == Caizhuang);
        Require(payments.Select(move => move.CardId).Order().SequenceEqual(new[] { spade, crossbow }.Order()) &&
            payments.Single(move => move.CardId == spade).From == CardLocation.Hand(Owner) &&
            payments.Single(move => move.CardId == crossbow).From == CardLocation.Equipment(Owner) &&
            payments.Select(move => move.BatchId).Distinct().Count() == 1 &&
            frame.CardSetBindings.Single(binding => binding.Name == "paid").CardIds.Order().SequenceEqual(new[] { spade, crossbow }.Order()),
            "The activation's original frame owns both actual paid discards from one native movement batch.");
        Require(Draws(game) is [var first] && first.CardId == top[0] && first.Sequence > payments.Max(move => move.Sequence) &&
            Hand(game).Count == 3 && Hand(game).All(card => card.Suit == Suit.Heart),
            "Only the first native Draw1 has delivered during its gain observer. Increasing hand size leaves the hand at one suit.");

        var promptId = P(game)!.PromptId;
        game = Cold(game, registry);
        Require(P(game)!.PromptId == promptId && Draws(game).Length == 1, "Cold restore keeps the exact first draw's observer and a single delivery.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "resume");
        Reach(game, IsOwnerPlay);

        Require(Draws(game).Select(move => move.CardId).SequenceEqual(top.Take(3)) &&
            Facts<CardsDrawnEvent>(game).Where(fact => fact.PlayerSeat == Owner).Select(fact => fact.Count).SequenceEqual([1, 1, 1]) &&
            Hand(game).Select(card => card.Suit).Distinct().Order().SequenceEqual(new[] { Suit.Heart, Suit.Diamond }.Order()) &&
            !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Caizhuang) &&
            Payments(game, movementCount).SequenceEqual(payments),
            "Two same-suit returns do not satisfy Caizhuang. The third individual draw reaches the paid two-suit target and the same phase cannot use it again.");
        _ = Cold(game, registry);
    }

    internal static void CaizhuangContinuesAfterARealDrawMaterialIsRedirected()
    {
        const int duan = 1;
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, withGujing: true);
        var opening = probe.CreateSnapshot(duan).Players[duan].Hand;
        var (spade, club) = (opening[0].Id, opening[1].Id);
        var top = probe.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile)
            .OrderByDescending(item => item.ZoneIndex).Take(2).Select(item => item.CardId).ToArray();
        stock[spade - 1] = new("standard:dodge", Suit.Spade, 2);
        stock[club - 1] = new("standard:dodge", Suit.Club, 3);
        stock[top[0] - 1] = new("standard:bagua", Suit.Club, 2);
        stock[top[1] - 1] = new("standard:dodge", Suit.Diamond, 11);

        var (game, registry) = Start(stock, withGujing: true);
        var bone = Hand(game)[0].Id;
        Accept(game, new UseProgramSkillCommand(Owner, Gujing, "bone-path", [], [duan], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", $"abolish:{bone}", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Reach(game, IsOwnerPlay);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsDuanPlay);
        Accept(game, new UseProgramSkillCommand(duan, Caizhuang, "caizhuang", [spade, club], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: duan, SkillPrompt.SkillId: Watch });

        var moves = game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();
        Require(moves is [var diverted, var delivered] && diverted.CardId == top[0] && delivered.CardId == top[1] &&
            diverted.From == CardLocation.DrawPile && diverted.To == CardLocation.Hand(Owner) &&
            diverted.HappyWeiYanGainDestination?.RequestedTo == CardLocation.Hand(duan) &&
            delivered.From == CardLocation.DrawPile && delivered.To == CardLocation.Hand(duan) &&
            Facts<CardsDrawnEvent>(game).Where(fact => fact.PlayerSeat == duan).Select(fact => fact.Count).SequenceEqual([1]),
            "Gujing diverts the first physical draw material, and the next Draw1 reaches Duan's second suit without crediting the diverted Armor.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "resume");
        Reach(game, IsDuanPlay);
        Require(game.CardMovements.Where(move => move.Reason.Value == DrawReason).SequenceEqual(moves),
            "The restored draw observes the reached suit count and issues no more Draw1 requests.");

        static bool IsDuanPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: duan };
    }

    private static UseProgramSkillCommand Use(GameEngine game, params int[] cards) =>
        new(Owner, Caizhuang, "caizhuang", cards, [], game.Revision, P(game)!.PromptId);
    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner].Hand;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static CardMovementRecord[] Draws(GameEngine game) => game.CardMovements.Where(move =>
        move.Reason.Value == DrawReason && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner)).ToArray();
    private static CardMovementRecord[] Payments(GameEngine game, int from) => game.CardMovements.Skip(from).Where(move =>
        move.From.OwnerSeat == Owner && move.To == CardLocation.DiscardPile && move.Reason.Value.StartsWith($"skill-program.{Caizhuang}.", StringComparison.Ordinal)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Cold replay preserves the original payment and draw movements and all four seats' views.");
        return replay;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, bool withGujing = false)
    {
        var generals = withGujing ? [WeiYan, General, .. Generals.Skip(2)] : Generals;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, withGujing));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (true)
        {
            Reach(game, _ => true);
            var prompt = P(game)!;
            if (IsOwnerPlay(prompt))
                break;
            if (prompt.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
            {
                Require(prompt.Kind == DecisionKind.SelectGeneral, "Expected the next fixture setup choice.");
                Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
            }
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, bool withGujing) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-caizhuang", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                  {"id":"observe-first-draw","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch",
                   "movementReasons":["{{DrawReason}}"],"optional":false,"usageScope":"game","usageLimit":1,
                   "effects":[{"op":"chooseOption","target":"owner","resultBind":"resume","options":[{"id":"resume"}]}]}
                ]}]}
                """;
            var presentation = $$"""
                {
                  "schemaVersion":3,
                  "skills":{
                    "{{Watch}}":{
                      "name":"摸牌观察","description":"在首笔实际摸牌后暂停。",
                      "optionLabels":{"resume":"继续"}
                    }
                  }
                }
                """;
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            builder.AddSkill(new(Watch, "摸牌观察", "在首笔实际摸牌后暂停。")
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new ObserverBuilder(builder), General);
            if (withGujing)
                CharacterFixtureContent.Register(builder, WeiYan);
            foreach (var general in generals.Where(id => id != General && id != WeiYan))
                builder.AddGeneral(new(general, general, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "彩妆测试牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "彩妆回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class ObserverBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
