using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class SpringAutumnShiPangXiKuangxiangChecks
{
    private const string SpringHero = "card:spring-autumn-shi-pang-xi";
    private const string SpringKuangxiang = "card:spring-autumn-shi-kuangxiang";
    private const string MobileHero = "mobile:shi-pang-xi";
    private const string MobileKuangxiang = "mobile:shi-kuangxiang";
    private const string Driver = "fixture:pang-xi-hand-transitions";
    private const string SwapPeer = "fixture:pang-xi-exchange-peer";
    private const string QuietPeer = "fixture:pang-xi-quiet-peer";
    private const string Deck = "fixture:pang-xi-quiet-deck";
    private const int Owner = 0;

    internal static void WholeHandAndReceivedCardsTriggerDifferentEditionsCold()
    {
        var spring = Start(SpringHero);
        Swap(spring, SpringKuangxiang);
        var springReceived = Hand(spring.Game).Single().Id;
        Use(spring.Game, Driver, "draw-one");
        Settle(spring.Game);
        var otherCard = Hand(spring.Game).Single(card => card.Id != springReceived).Id;
        Use(spring.Game, Driver, "discard-one", [springReceived]);
        SettleWithoutRider(spring.Game, SpringKuangxiang);
        Require(Hand(spring.Game).Select(card => card.Id).SequenceEqual([otherCard]),
            "Spring-autumn Kuangxiang lets the original exchanged card go while a later card remains in hand.");

        var game = Cold(spring.Game, spring.Content);
        Use(game, Driver, "discard-one", [otherCard]);
        Reach(game, prompt => IsRider(prompt, SpringKuangxiang));
        Require(Hand(game).Count == 0 &&
            game.CardMovements.Any(move => move.CardId == otherCard && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile),
            "Spring-autumn Kuangxiang offers the shared XuYe effect on the actual loss of the last current hand card.");

        game = Cold(game, spring.Content);
        var before = game.CardMovements.Last().Sequence;
        var originTurn = game.State.TurnNumber;
        Answer(game, choice => IsBranch(choice, "arm"));
        Settle(game);
        Require(Hand(game).Count == 2 &&
            game.CardMovements.Count(move => move.Sequence > before && move.From == CardLocation.DrawPile &&
                move.To == CardLocation.Hand(Owner)) == 2,
            "Accepting the spring-autumn rider pays the shared two-card XuYe benefit once.");

        Use(game, Driver, "discard-all");
        Reach(game, prompt => IsRider(prompt, SpringKuangxiang));
        Require(game.State.TurnNumber == originTurn && Hand(game).Count == 0,
            "A later loss of the new hand can offer the rider again before owner Play opens anew.");
        game = Cold(game, spring.Content);
        Answer(game, choice => IsBranch(choice, "pass"));
        Settle(game);
        Require(Hand(game).Count == 0, "Declining a second offer leaves the empty hand intact.");

        var mobile = Start(MobileHero);
        Swap(mobile, MobileKuangxiang);
        var mobileReceived = Hand(mobile.Game).Single().Id;
        Use(mobile.Game, Driver, "draw-one");
        Settle(mobile.Game);
        var mobileOther = Hand(mobile.Game).Single(card => card.Id != mobileReceived).Id;
        Use(mobile.Game, Driver, "discard-one", [mobileReceived]);
        Reach(mobile.Game, prompt => IsRider(prompt, MobileKuangxiang));
        Require(Hand(mobile.Game).Select(card => card.Id).SequenceEqual([mobileOther]),
            "Mobile Kuangxiang still offers its rider when all originally exchanged cards are gone, even with a later card left.");
        var mobileReplay = Cold(mobile.Game, mobile.Content);
        Answer(mobileReplay, choice => IsBranch(choice, "pass"));
        Settle(mobileReplay);
        Use(mobileReplay, Driver, "discard-one", [mobileOther]);
        SettleWithoutRider(mobileReplay, MobileKuangxiang);
        Require(Hand(mobileReplay).Count == 0, "The consumed mobile rider makes no second offer for the later card.");
    }

    internal static void SwapToEmptyHandOnlyArmsLaterLosses()
    {
        var scene = Start(SpringHero, emptyTarget: true);
        Swap(scene, SpringKuangxiang);
        Require(Hand(scene.Game).Count == 0,
            "Trading into an empty hand completes the exchange without opening its own rider.");
        var game = Cold(scene.Game, scene.Content);
        Use(game, Driver, "draw-one");
        Settle(game);
        Use(game, Driver, "discard-one", [Hand(game).Single().Id]);
        Reach(game, prompt => IsRider(prompt, SpringKuangxiang));
        Require(Hand(game).Count == 0,
            "The exchange with an empty hand still arms its owner's next genuine hand-to-empty transition.");
    }

    internal static void MobilePartnerLosesTheExchangedCardsCold()
    {
        var scene = Start(MobileHero);
        var target = Swap(scene, MobileKuangxiang);
        DiscardFromPartner(scene.Game, target);
        SettleWithoutRider(scene.Game, MobileKuangxiang);
        var game = Cold(scene.Game, scene.Content);
        DiscardFromPartner(game, target);
        Reach(game, prompt => IsRider(prompt, MobileKuangxiang));
        Require(game.CreateSnapshot(Owner).Players[target].HandCount == 0 && Hand(game).Count == 1 &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Last().WindowContext?.SourceSeat == target,
            "Mobile Kuangxiang must use the partner's actual loss of exchanged cards.");
        game = Cold(game, scene.Content);
        Answer(game, choice => IsBranch(choice, "pass"));
        Settle(game);
        Use(game, Driver, "discard-one", [Hand(game).Single().Id]);
        SettleWithoutRider(game, MobileKuangxiang);
    }

    internal static void PartnerLossWorksUntilTheNextActualOwnerPlayCold()
    {
        var scene = Start(SpringHero);
        var game = scene.Game;
        var target = Swap(scene, SpringKuangxiang);
        var turn = game.State.TurnNumber;
        var live = Cold(game, scene.Content);
        DiscardFromPartner(live, target);
        SettleWithoutRider(live, SpringKuangxiang);
        Require(live.CreateSnapshot(Owner).Players[target].HandCount == 1 && Hand(live).Count == 1,
            "Taking a card while the exchange partner still holds another does not qualify.");
        DiscardFromPartner(live, target);
        Reach(live, prompt => IsRider(prompt, SpringKuangxiang));
        Require(live.CreateSnapshot(Owner).Players[target].HandCount == 0 && Hand(live).Count == 1 &&
            live.ResolutionStack.OfType<ProgramSkillFrame>().Last().WindowContext?.SourceSeat == target,
            "The partner's last real hand loss offers XuYe to Pang Xi while Pang Xi still has a card.");
        live = Cold(live, scene.Content);
        Answer(live, choice => IsBranch(choice, "pass"));
        Settle(live);

        game = Cold(game, scene.Content);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } && game.State.TurnNumber > turn);
        Require(game.CreateSnapshot(Owner).Players[target].HandCount == 2 && Hand(game).Count == 1,
            "Both original hands are still present as the next actual owner Play opens.");
        game = Cold(game, scene.Content);
        DiscardFromPartner(game, target);
        SettleWithoutRider(game, SpringKuangxiang);
        DiscardFromPartner(game, target);
        SettleWithoutRider(game, SpringKuangxiang);
        Require(game.CreateSnapshot(Owner).Players[target].HandCount == 0 && Hand(game).Count == 1,
            "The same real partner hand loss has no rider after the next actual owner Play began.");
    }

    private static bool IsRider(PendingDecision prompt, string skill) =>
        prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill &&
        prompt.Choices.Any(choice => IsBranch(choice, "arm"));

    private static bool IsBranch(PromptChoice choice, string branch) =>
        choice.Parameters.GetValueOrDefault("program-action") == "mobile-shi-pang-xi" &&
        choice.Parameters.GetValueOrDefault("branch") == branch;

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner].Hand;

    private static void Use(GameEngine game, string skill, string activation, int[]? cards = null, int[]? targets = null) =>
        Accept(game, new UseProgramSkillCommand(Owner, skill, activation, cards ?? [], targets ?? [], game.Revision, P(game)!.PromptId));

    private static void SettleWithoutRider(GameEngine game, string skill)
    {
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner } || IsRider(prompt, skill));
        Require(P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner },
            "This movement must return directly to Play without offering the Kuangxiang rider.");
    }

    private static void DiscardFromPartner(GameEngine game, int target)
    {
        const string action = "select-and-move-owned-card";
        Use(game, Driver, "discard-target-one", targets: [target]);
        Reach(game, prompt => prompt.PlayerSeat == Owner &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == action);
    }

    private static int Swap(Scene scene, string skill)
    {
        var game = scene.Game;
        var players = game.CreateSnapshot(Owner).Players;
        var target = players.Single(player => player.GeneralId == SwapPeer).Seat;
        var ownerBefore = Hand(game).Select(card => card.Id).Order().ToArray();
        var targetBefore = game.CreateSnapshot(target).Players[target].Hand.Select(card => card.Id).Order().ToArray();
        if (skill == SpringKuangxiang)
        {
            var action = game.GetLegalActions(Owner).Single(item => item.ProgramSkillId == skill &&
                item.ProgramActivationId == "kuangxiang-swap");
            var largerHand = players.Single(player => player.HandCount > ownerBefore.Length).Seat;
            Require(action.SelectableTargetSeats.Contains(target) && !action.SelectableTargetSeats.Contains(largerHand),
                "The offered exchange targets exclude a seat holding more cards than Pang Xi.");
        }
        Use(game, skill, "kuangxiang-swap", targets: [target]);
        SettleWithoutRider(game, skill);
        Require(Hand(game).Select(card => card.Id).Order().SequenceEqual(targetBefore) &&
            game.CreateSnapshot(target).Players[target].Hand.Select(card => card.Id).Order().SequenceEqual(ownerBefore),
            "The real activation exchanges exactly the two original hand sets.");
        return target;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "The accepted commands reproduce physical movements and all four private views of the exchange and rider.");
        return restored;
    }

    private static Scene Start(string hero, bool emptyTarget = false)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hero));
        var setup = new ShanheBattleSetup(316, 1, "pang-xi-current-hand-loss", hero, 3, 0, 0, 0, 0, [Driver],
            [new(CardKind.Dodge, Suit.Heart, 7), new(CardKind.Dodge, Suit.Spade, 8)], [],
            [new(SwapPeer, Hp: 4) { StartingHand = emptyTarget ? [] : [new(CardKind.Dodge, Suit.Club, 9)] },
             new(QuietPeer, Hp: 4) { StartingHand =
                 [new(CardKind.Dodge, Suit.Spade, 4), new(CardKind.Dodge, Suit.Spade, 5), new(CardKind.Dodge, Suit.Spade, 6)] }],
            [new(QuietPeer, Hp: 4) { StartingHand = [] }], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
            ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false,
            ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return new(game, content);
    }

    private sealed record Scene(GameEngine Game, ContentRegistry Content);

    private sealed class Fixture(string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-pang-xi-current-hand-loss", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (hero == SpringHero)
                CharacterFixtureContent.Register(builder, SpringHero, MobileHero);
            else
                CharacterFixtureContent.Register(builder, MobileHero);
            var rules = $$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"draw-one","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                   "targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"draw","target":"owner","amount":1}]},
                  {"id":"discard-one","minCards":1,"maxCards":1,"minTargets":0,"maxTargets":0,
                   "targetKind":"anyLiving","sourceZones":["hand"],"usesPerTurn":null,
                   "effects":[{"op":"discardSelected","target":"owner","amount":1}]},
                  {"id":"discard-all","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                   "targetKind":"anyLiving","usesPerTurn":null,
                   "effects":[{"op":"discardOwnedZoneCards","target":"owner","zones":["hand"]}]},
                  {"id":"discard-target-one","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,
                   "targetKind":"otherLivingWithHand","usesPerTurn":null,
                   "effects":[{"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},
                     "cardOwnerRef":{"kind":"selectedTarget"},"zones":["hand"],"count":1,
                     "destination":"discardPile","awaitMovementTriggers":true}]}
                ]}]}
                """;
            var presentation = $$$$"""
                {"schemaVersion":3,"skills":{"{{{{Driver}}}}":{"name":"摸弃测试","description":"生成真正的手牌增减和空手牌事件。"}}}
                """;
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(Driver, catalog.Presentations[Driver].Name, catalog.Presentations[Driver].Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = catalog.Presentations[Driver] });
            builder.AddGeneral(new(SwapPeer, "交换目标", "supporter", "standard:none", "wei", 4));
            builder.AddGeneral(new(QuietPeer, "无动作同桌", "supporter", "standard:none", "wu", 4));
            builder.AddDeck(new(Deck, "固定的真实闪牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 24).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "匡襄手牌变更回归", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [hero, SwapPeer, QuietPeer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
