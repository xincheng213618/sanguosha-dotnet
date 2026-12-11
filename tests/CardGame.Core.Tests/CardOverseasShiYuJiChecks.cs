using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class CardOverseasShiYuJiChecks
{
    private const string Overseas = "card:overseas-shi-yu-ji", OverseasFuji = "card:overseas-shi-fuji";
    private const string Domestic = "mobile:shi-yu-ji", DomesticFuji = "mobile:shi-fuji", Daozhuan = "mobile:shi-daozhuan";
    private const string RewardObserver = "fixture:shi-yu-ji-overseas-reward", Calm = "fixture:shi-yu-ji-overseas-calm";
    private const string Peer = "fixture:shi-yu-ji-overseas-peer", Deck = "fixture:shi-yu-ji-overseas-deck";
    private const int Owner = 0, FirstRecipient = 1, TiedPeer = 2, SlashTarget = 3;

    public static void FujiDrawsTwoForTiedFewestAndKeepsIssuedActionCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var classicPool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(classicPool.Contains(Overseas) && classicPool.Contains(Domestic) &&
            classic.Generals[Overseas] is { BaseHp: 3, FactionId: "qun", CharacterId: "character:yu-ji" } overseas &&
            overseas.SkillIds.SequenceEqual([OverseasFuji, Daozhuan]) &&
            classic.Generals[Domestic].SkillIds.SequenceEqual([DomesticFuji, Daozhuan]),
            "Both versions select independently and share the unchanged Daozhuan binding.");

        var domestic = Start(Domestic, giftPair: false);
        var domesticGift = Hand(domestic, 2);
        Gift(domestic, DomesticFuji, [domesticGift], [FirstRecipient]);
        AtReward(domestic, expected: 1);
        ContinueReward(domestic);

        var noReward = Start(Overseas, giftPair: true);
        var singleGift = Hand(noReward, 2);
        Gift(noReward, OverseasFuji, [singleGift], [FirstRecipient]);
        Distribute(noReward.Game, singleGift, FirstRecipient);
        Reach(noReward.Game, IsOwnerPlay);
        Require(RewardCards(noReward.Game).Length == 0 && !Facts<MobileShiFujiEmpowerIssuedEvent>(noReward.Game).Any(),
            "Giving just one card leaves Yu Ji above the live minimum and grants no reinforcement.");

        var scene = Start(Overseas, giftPair: true);
        var firstGift = Hand(scene, 2);
        var secondGift = Hand(scene, 3);
        var material = Hand(scene, 9);
        var duplicate = scene.Game.Submit(new UseProgramSkillCommand(Owner, OverseasFuji, "gift",
            [firstGift, secondGift], [FirstRecipient, FirstRecipient], scene.Game.Revision, Prompt(scene.Game)!.PromptId));
        Require(!duplicate.Accepted, "The same living recipient cannot occupy two positions in the split gift.");

        Gift(scene, OverseasFuji, [firstGift, secondGift], [FirstRecipient, TiedPeer]);
        Distribute(scene.Game, secondGift, FirstRecipient);
        Require(View(scene.Game, Owner).Hand.Any(card => card.Id == firstGift) &&
            View(scene.Game, Owner).Hand.Any(card => card.Id == secondGift) && !Facts<MobileShiFujiCardMarkedEvent>(scene.Game).Any(),
            "A single selection is just a commitment until the complete one-to-one allocation is accepted.");
        var partial = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(scene.Game.CreateCheckpoint())), scene.Registry);
        AssertSame(scene.Game, partial);
        scene = scene with { Game = partial };
        Distribute(scene.Game, firstGift, TiedPeer);
        AtReward(scene, expected: 2);
        var game = scene.Game;
        var revealedTogether = Facts<ProgramCardsRevealedEvent>(game).Any(fact => fact.SkillId == OverseasFuji &&
                fact.Cards.Select(card => card.Id).Order().SequenceEqual(new[] { firstGift, secondGift }.Order())) ||
            Facts<CardsRevealedEvent>(game).Any(fact =>
                fact.Cards.Select(card => card.Id).Order().SequenceEqual(new[] { firstGift, secondGift }.Order()));
        Require(revealedTogether, "The two original entities are publicly shown as the same committed gift selection.");
        var marks = Facts<MobileShiFujiCardMarkedEvent>(game).OrderBy(fact => fact.RecipientSeat).ToArray();
        Require(marks is [{ RecipientSeat: FirstRecipient }, { RecipientSeat: TiedPeer }] &&
            marks[0].CardId == secondGift && marks[1].CardId == firstGift && marks.All(fact => fact.Source.SkillId == OverseasFuji) &&
            game.CardMovements.Any(move => move.CardId == secondGift && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Hand(FirstRecipient)) &&
            game.CardMovements.Any(move => move.CardId == firstGift && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Hand(TiedPeer)),
            "The revealed cards follow the explicit pair choices independently of the initial selection order.");
        Require(View(game, Owner).Hand.Count - RewardCards(game).Length == View(game, SlashTarget).HandCount,
            "A live non-recipient and Yu Ji had identical hand counts at the instant he qualified for the reward.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), scene.Registry);
        AssertSame(game, restored);
        scene = scene with { Game = restored };
        ContinueReward(scene);
        Require(RewardCards(restored).Length == 2 && Facts<MobileShiFujiEmpowerIssuedEvent>(restored).Count() == 1,
            "Completing the interrupted reward window does not duplicate the cards or arm a second receipt.");

        var action = restored.GetHumanLegalActions().Single(candidate => candidate.CardId == material &&
            candidate.ConversionSource is { SkillId: Daozhuan, BindingId: "daozhuan-slash" } && candidate.TargetSeats.SequenceEqual([SlashTarget]));
        var targetHp = View(restored, SlashTarget).Hp;
        Accept(restored, new PlayCardCommand(Owner, material, action.TargetSeats, restored.Revision, Prompt(restored)!.PromptId,
            action.PlayedCardKind, action.TargetCardId)
        {
            ConversionSource = action.ConversionSource,
            AdditionalConversionSources = action.AdditionalConversionSources
        });
        Reach(restored, IsOwnerPlay);
        var empowered = Facts<MobileShiFujiCardUsedEvent>(restored).Single(fact => fact.Empowered && fact.Name == CardKind.Slash);
        Require(empowered.UserSeat == Owner && empowered.CardId == material &&
            Facts<MobileShiDaozhuanUseRecordedEvent>(restored).Single().ActionId == empowered.ActionId &&
            Facts<MobileShiFujiSuitGainIssuedEvent>(restored).Count(fact => fact.ActionId == empowered.ActionId && fact.Suit == Suit.Club) == 1 &&
            View(restored, SlashTarget).Hp == targetHp - 2,
            "The shared Daozhuan command consumes its original material and carries exactly one Fuji Slash benefit into native damage.");
        AssertSame(restored, GameReplay.Replay(restored.CreateCheckpoint().Options, restored.AcceptedCommands, scene.Registry));
    }

    private static void Gift(Scene scene, string skill, int[] cards, int[] recipients) =>
        Accept(scene.Game, new UseProgramSkillCommand(Owner, skill, "gift", cards, recipients, scene.Game.Revision,
            Prompt(scene.Game)!.PromptId));

    private static int Hand(Scene scene, int rank) => View(scene.Game, Owner).Hand.Single(card => card.Rank == rank).Id;

    private static void Distribute(GameEngine game, int card, int recipient)
    {
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "distribute-owned-card"));
        var pending = Prompt(game)!;
        var pair = pending.Choices.Single(choice => choice.Cards.SequenceEqual([card]) && choice.Targets.SequenceEqual([recipient]));
        Accept(game, new AnswerPromptCommand(Owner, pending.PromptId, pair.Id, game.Revision));
    }

    private static CardMovementRecord[] RewardCards(GameEngine game) => game.CardMovements.Where(move =>
        move.Reason.Value.EndsWith(".bonus-draw", StringComparison.Ordinal) && move.From == CardLocation.DrawPile &&
        move.To == CardLocation.Hand(Owner)).ToArray();

    private static void AtReward(Scene scene, int expected)
    {
        Reach(scene.Game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == RewardObserver);
        Require(RewardCards(scene.Game).Length == expected && Facts<MobileShiFujiEmpowerIssuedEvent>(scene.Game).Count() == 1,
            "After the physical gift leaves the owner tied for fewest, the exact edition reward enters the paid draw child once.");
    }

    private static void ContinueReward(Scene scene)
    {
        var game = scene.Game;
        var prompt = Prompt(game)!;
        Accept(game, new AnswerPromptCommand(Owner, prompt.PromptId, prompt.Choices.Single().Id, game.Revision));
        Reach(game, IsOwnerPlay);
    }

    private static void Reach(GameEngine game, Func<PendingDecision, bool> ready)
    {
        for (var step = 0; step < 140; step++)
        {
            if (Prompt(game) is { } pending)
            {
                if (ready(pending)) return;
                if (pending.PlayerSeat == Owner && pending.Kind is DecisionKind.SelectFaction or DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification)
                {
                    var choice = pending.Kind == DecisionKind.SelectFaction ? pending.Choices.First() :
                        pending.Choices.First(item => item.Cards.Count == 0 && !item.Parameters.ContainsKey("conversion-skill-id"));
                    Accept(game, new AnswerPromptCommand(Owner, pending.PromptId, choice.Id, game.Revision));
                    continue;
                }
                Require(pending.PlayerSeat != Owner, $"Unexpected owner prompt {pending.Kind}/{pending.SkillPrompt?.SkillId}.");
            }
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("The Fuji fixture did not reach the expected native prompt.");
    }

    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };

    private static PendingDecision? Prompt(GameEngine game) => game.PendingDecision ?? Enumerable.Range(0, 4)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(pending => pending is not null);

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "The accepted Fuji and Daozhuan prefix reproduces every physical movement and observable seat view.");

    private static Scene Start(string general, bool giftPair)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(general));
        var opening = new List<ShanheStartingCard>
        {
            new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Peach, Suit.Club, 9), new(CardKind.Peach, Suit.Spade, 6)
        };
        if (giftPair) opening.Add(new(CardKind.Alcohol, Suit.Diamond, 3));
        static ShanheCombatantDefinition Opponent(int count) => new(Peer, Hp: 8)
        {
            StartingHand = Enumerable.Range(0, count).Select(index => new ShanheStartingCard(CardKind.Peach, Suit.Heart, 3 + index)).ToArray()
        };
        var setup = new ShanheBattleSetup(91, 1, "fuji-overseas-reward", general, 3, 0, 0, 0, 0,
            [Calm, RewardObserver], opening.ToArray(), [], [Opponent(3), Opponent(2), Opponent(2)], [], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 5
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, IsOwnerPlay);
        Require(View(game, Owner).Hand.Count == opening.Count && View(game, TiedPeer).Hand.Count == 2,
            "The native setup has the original hands needed for the tied-minimum payment.");
        return new(game, registry);
    }

    private sealed record Scene(GameEngine Game, ContentRegistry Registry);

    private sealed class Fixture(string general) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-overseas-shi-yu-ji", new(1, 0, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, general);
            if (general == Overseas)
                CharacterFixtureContent.Register(builder, Domestic);
            var rules = $$"""
            {"skills":[
              {"id":"{{Calm}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting",
                "subject":"owner","optional":false,"isSkillInvocation":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]},
              {"id":"{{RewardObserver}}","revision":1,"triggers":[{"id":"observe-reward","window":"cardsGained",
                "subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","usageScope":"game","usageLimit":1,
                "movementReasons":["skill-program.{{DomesticFuji}}.bonus-draw","skill-program.{{OverseasFuji}}.bonus-draw"],
                "optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"witness","options":[{"id":"continue"}]}]}]}
            ]}
            """;
            var presentation = JsonSerializer.Serialize(new
            {
                schemaVersion = 3,
                skills = new Dictionary<string, object>
                {
                    [Calm] = new { name = "静手", description = "保留初始手牌。" },
                    [RewardObserver] = new
                    {
                        name = "得牌见证", description = "暂停已发生的奖励摸牌。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" }
                    }
                }
            });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
            {
                var text = catalog.Presentations[id];
                builder.AddSkill(new(id, text.Name, text.Description) { Program = program, ProgramPresentation = text });
            }
            builder.AddGeneral(new(Peer, "定局同桌", "", Calm, "wei", 8));
            builder.AddDeck(new(Deck, "确定花色测试牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 7), 64).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "符济发牌测试", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [general, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
