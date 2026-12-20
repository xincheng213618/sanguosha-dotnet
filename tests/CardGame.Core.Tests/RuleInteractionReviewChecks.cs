using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class RuleInteractionReviewChecks
{
    private const string Mode = "identity:classic-review", Deck = "fixture:review-deck";
    private const string Forge = "fixture:review-forge", Filler = "fixture:review-peer";
    private const string PanJun = "ol:pan-jun", LiaoHua = "card:anniversary-jie-liao-hua";
    private const string YuJin = "card:anniversary-jie-yu-jin", GuanPing = "card:anniversary-jie-guan-ping";
    private const string WeiYan = "happy:shen-wei-yan", DianWei = "card:shi-dian-wei";
    private const string MaDai = "card:jie-ma-dai", KongShu = "ol:kong-shu";

    internal static void NestedPlay()
    {
        const string dangxian = "card:anniversary-jie-dangxian", guanwei = "ol:guanwei";
        var game = Start(LiaoHua, PanJun, 2, Stock("standard:crossbow"));
        Settle(game);
        var turn = game.State.TurnNumber;
        Require(Facts<ProgramPhaseScheduledEvent>(game).Any(e => e is { Started: true, SkillId: dangxian }),
            "Expected Dangxian before normal preparation.");
        foreach (var id in Hand(game, 0).Take(2).ToArray())
        {
            var action = game.GetLegalActions(0).Single(a => a.Kind == LegalActionKind.Equip && a.CardId == id);
            Accept(game, new PlayCardCommand(0, id, action.TargetSeats, game.Revision, P(game)!.PromptId));
            Settle(game);
        }
        EndPlay(game);
        Reach(game, p => p.SkillPrompt?.SkillId == guanwei);
        Activate(game);
        Reach(game, _ => true);
        if (P(game)!.Choices.Any(c => Action(c) == "select-target"))
        {
            Answer(game, c => c.Targets.SequenceEqual([0]));
            Reach(game, _ => true);
        }
        var cost = P(game)!.Choices.First(c => Action(c) == "select-and-move-owned-card").Cards.Single();
        game = Restore(game);
        Answer(game, c => c.Cards.SequenceEqual([cost]));
        Settle(game);
        Require(Facts<ProgramPhaseScheduledEvent>(game).Where(e => e.Started).Select(e => e.SkillId).SequenceEqual([dangxian, guanwei]) &&
            Hand(game, 0).Length == 2 && game.CardMovements.Count(m => m.CardId == cost &&
                m.From == CardLocation.Hand(1) && m.To == CardLocation.DiscardPile) == 1,
            "Guanwei pays once, draws two and enters its extra Play while Dangxian is suspended.");
        game = Restore(game);
        EndPlay(game);
        Settle(game);
        var phases = Facts<ProgramPhaseScheduledEvent>(game).ToArray();
        Require(phases.Length == 4 && !phases[2].Started && phases[2].FrameId == phases[1].FrameId &&
            !phases[3].Started && phases[3].FrameId == phases[0].FrameId &&
            game.State.TurnNumber == turn && Facts<ProgramSkillHpLostEvent>(game).Count(e => e.SkillId == dangxian) == 1 &&
            Facts<PhaseChangedEvent>(game).Count(e => e is { Phase: TurnPhase.Play, ActorSeat: 0 }) == 3,
            "The nested Play returns through its original grant, closes Dangxian once and reaches regular Play in this turn.");
        _ = Restore(game);
    }

    internal static void DiscardForgedArmor()
    {
        var game = Start(YuJin, Filler, 4, Stock(), armorSeat: 1);
        Reach(game, p => p.SkillPrompt?.SkillId == "card:anniversary-jie-zhenjun");
        var armor = Armor(game, 1);
        Activate(game);
        Answer(game, c => Step(c) == "target" && c.Targets.SequenceEqual([1]));
        Answer(game, c => Step(c) == "card" && c.Cards.SequenceEqual([armor]));
        game = Restore(game);
        Answer(game, c => Step(c) == "finish");
        Settle(game);
        Require(Facts<PrepDiscardPaidEvent>(game).Single() is { PayerSeat: 1, ActualCount: 1, NonEquipmentCount: 0 } &&
            !Facts<PrepDiscardImmediateDrawPaidEvent>(game).Any() && DestroyedAfterDiscard(game, armor, 1),
            "One actual equipment discard followed by destruction completes Zhenjun with no reward.");
        _ = Restore(game);
        static string? Step(PromptChoice c) => c.Parameters.GetValueOrDefault("prep-discard-step");
    }

    internal static void MatchingRankAfterDestruction()
    {
        var stock = Stock();
        var slash = Hand(Start(GuanPing, Filler, 2, stock, armorSeat: 0), 1)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 9);
        var game = Start(GuanPing, Filler, 2, stock, armorSeat: 0);
        Reach(game, p => p.SkillPrompt?.SkillId == "card:anniversary-jie-jiezhong");
        Activate(game);
        Settle(game);
        var armor = Armor(game, 0);
        EndPlay(game);
        Reach(game, p => p is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 });
        Accept(game, new PlayCardCommand(1, slash, [2], game.Revision, P(game)!.PromptId));
        Reach(game, p => p.SkillPrompt?.SkillId == "card:anniversary-jie-longyin");
        Activate(game);
        Reach(game, p => p.Choices.Any(c => c.Cards.Contains(armor)));
        game = Restore(game);
        Answer(game, c => c.Cards.SequenceEqual([armor]));
        Reach(game, p => p.Kind is DecisionKind.RespondDodge or DecisionKind.PlayCard);
        var refund = Facts<CardUseDebitRefundedEvent>(game).Single();
        Require(DestroyedAfterDiscard(game, armor, 0),
            "Longyin paid the forged nine and refunded the Slash.");
        var restored = Facts<LimitedSkillTriggerUsageRestoredEvent>(game).SingleOrDefault();
        Require(restored is { SkillId: "card:anniversary-jie-jiezhong" } && restored.DiscardedCardId == armor &&
            restored.CardActionId == refund.Debit.CardActionId, "The original Slash and discarded nine must restore spent Jiezhong once.");
        _ = Restore(game);
    }

    internal static void ConcealedBone()
    {
        var stock = Stock();
        var bone = Hand(Start(WeiYan, DianWei, 3, stock), 0)[0];
        stock[bone - 1] = new("standard:peach", Suit.Heart, 7);
        var game = Start(WeiYan, DianWei, 3, stock);
        Settle(game);
        Accept(game, new UseProgramSkillCommand(0, "happy:gujing", "bone-path", [], [3], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, p => p.SkillPrompt?.SkillId == "happy:gujing");
            Answer(game, c => c.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        EndPlay(game);
        Reach(game, p => p is { Kind: DecisionKind.PlayCard, PlayerSeat: 1 });
        Accept(game, new UseProgramSkillCommand(1, "card:shi-kuangji", "discard-and-slash", [], [3], game.Revision, P(game)!.PromptId));
        Reach(game, p => p.SkillPrompt?.SkillId == "card:shi-kuangji");
        game = Restore(game);
        var view = game.CreateSnapshot(1);
        var board = view.Players[3].Equipment.Single(c => c.Id == bone);
        var label = view.PendingDecision!.Choices.Single(c => c.Cards.Contains(bone)).Description;
        Require(board.Kind == CardSnapshot.UndisclosedKind && label.Contains("骨") && !label.Contains("桃") &&
            game.CreateSnapshot(0).Players[3].Equipment.Single(c => c.Id == bone).Kind == CardKind.Peach &&
            game.CreateSnapshot(3).PendingDecision is null,
            $"Same viewer and entity #{bone}, board '{board.DisplayName}', prompt '{label}'.");
        Answer(game, c => c.Cards.SequenceEqual([bone]));
        Reach(game, p => p.SkillPrompt?.SkillId == "card:shi-kuangji");
        Require(game.CardMovements.Count(m => m.CardId == bone && m.From == CardLocation.Equipment(3) &&
            m.To == CardLocation.DiscardPile) == 1, "The masked choice still discards the exact physical bone.");
        _ = Restore(game);
    }

    internal static void MixedColorDodge()
    {
        var stock = Stock();
        var probe = Start(MaDai, KongShu, 5, stock);
        var defense = Hand(probe, 1);
        var attack = Hand(probe, 0);
        foreach (var id in defense) stock[id - 1] = new("standard:slash", Suit.Club, 6);
        stock[defense[0] - 1] = new("standard:dodge", Suit.Heart, 7);
        stock[attack[0] - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[attack[1] - 1] = new("standard:slash", Suit.Diamond, 7);
        stock[attack[2] - 1] = new("standard:iron_chain", Suit.Club, 8);
        foreach (var affected in new[] { 3, 1 })
        {
            var game = Start(MaDai, KongShu, 5, stock);
            Reach(game, p => p.SkillPrompt?.SkillId == "card:jie-qianxi");
            Activate(game);
            Reach(game, p => p.Choices.Any(c => c.Cards.Contains(attack[0])));
            Answer(game, c => c.Cards.Contains(attack[0]));
            Reach(game, p => p.Choices.Any(c => Action(c) == "select-target"));
            Answer(game, c => c.Targets.SequenceEqual([affected]));
            Settle(game);
            Accept(game, new PlayCardCommand(0, attack[2], [1, 2], game.Revision, P(game)!.PromptId, CardKind.IronChain));
            Settle(game);
            Require(game.CreateSnapshot(1).Players.Count(p => p.IsChained) == 2, "Leiluan requires two materials.");
            Accept(game, new PlayCardCommand(0, attack[1], [1], game.Revision, P(game)!.PromptId, CardKind.Slash));
            Reach(game, p => p is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 });
            var choices = game.CreateSnapshot(1).PendingDecision!.Choices;
            var mixed = choices.Count(c => c.Cards.Count == 2 && c.Cards.Contains(defense[0]));
            Require(mixed == 4, $"Restricted seat {affected}, expected four red/black pairs, got {mixed}.");
            if (affected != 1) continue;
            Require(!choices.Any(c => c.Cards.Count == 2 && !c.Cards.Contains(defense[0])), "All-black pairs must be blocked.");
            game = Restore(game);
            var pair = choices.First(c => c.Cards.Count == 2 && c.Cards.Contains(defense[0]));
            var hp = game.CreateSnapshot(1).Players[1].Hp;
            Answer(game, c => c.Id == pair.Id);
            Settle(game);
            Require(pair.Cards.All(id => game.CardMovements.Count(m => m.CardId == id &&
                m.From == CardLocation.Hand(1) && m.To == CardLocation.Processing) == 1) &&
                game.CreateSnapshot(1).Players[1].Hp == hp, "The legal mixed pair pays for one native Dodge.");
            _ = Restore(game);
        }
    }

    private static bool DestroyedAfterDiscard(GameEngine game, int cardId, int seat) =>
        game.CardMovements.Where(m => m.CardId == cardId && m.From != CardLocation.OutsideGame)
            .Select(m => (m.From, m.To)).SequenceEqual([
                (CardLocation.Equipment(seat), CardLocation.DiscardPile),
                (CardLocation.DiscardPile, CardLocation.OutsideGame)]);

    private static GameEngine Restore(GameEngine game)
    {
        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var restored = GameReplay.Restore(checkpoint, game.ContentRegistry);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "The accepted command prefix restores each seat's prompt, visible state and physical movements.");
        return restored;
    }

    private static ContentDeckPhysicalCard[] Stock(string kind = "standard:dodge") =>
        Enumerable.Range(0, 64).Select(i => new ContentDeckPhysicalCard(kind, Suit.Club, i % 13 + 1)).ToArray();
    private static int[] Hand(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Select(c => c.Id).ToArray();
    private static int Armor(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Equipment.Single(c => c.Kind == CardKind.NationalStyleRobe && c.Rank == 9).Id;
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();
    private static void EndPlay(GameEngine game) => Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));

    private static GameEngine Start(string owner, string next, int hand, ContentDeckPhysicalCard[] stock, int? armorSeat = null)
    {
        string[] generals = [owner, next, "fixture:review-two", "fixture:review-three"];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, hand, stock, armorSeat));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, c => c.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        if (armorSeat is { } recipient)
        {
            Answer(game, c => Action(c) == "equipment-offer");
            Reach(game, p => p.Choices.Any(c => Action(c) == "equipment-recipient"));
            Answer(game, c => c.Targets.SequenceEqual([recipient]));
            Reach(game, _ => true);
        }
        return game;
    }

    private sealed class Fixture(string[] generals, int hand, ContentDeckPhysicalCard[] stock, int? armorSeat) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-review-interaction", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var heroes = generals.Where(id => !id.StartsWith("fixture:")).ToList();
            if (generals[0] == MaDai) heroes.Add("classic:ma-chao");
            CharacterFixtureContent.Register(builder, heroes.ToArray());
            if (armorSeat is not null) RegisterForge(builder);
            foreach (var general in generals.Where(id => id.StartsWith("fixture:")))
                builder.AddGeneral(new(general, general, "", general == Filler ? Forge : "standard:none", "qun", 3));
            builder.AddDeck(new(Deck, "交互回归牌堆", hand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "交互回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }

        // Use the ordinary forged-equipment operations with a fixed template instead of random forge quality.
        private static void RegisterForge(IContentRegistryBuilder builder)
        {
            var forge = SkillProgramCatalog.LoadCurrent("""
                {"skills":[{"id":"fixture:review-forge","revision":1,"triggers":[
                  {"id":"make","window":"gameStarting","subject":"owner","optional":false,"effects":[
                    {"op":"offerGeneratedEquipment","target":"owner","amount":1,"source":"equipment:forged",
                     "resultBind":"forged","templates":[{"kind":"nationalStyleRobe","suit":"spade","rank":9}]},
                    {"op":"placeBoundEquipment","target":"owner","sourceBind":"forged","chooseRecipient":true}
                  ]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Forge] = new { name = "锻造", description = "固定锻造防具。" } } }));
            builder.AddSkill(new(Forge, "锻造", "固定锻造防具。")
                { Program = forge.Programs[Forge], ProgramPresentation = forge.Presentations[Forge] });
        }
    }
}
