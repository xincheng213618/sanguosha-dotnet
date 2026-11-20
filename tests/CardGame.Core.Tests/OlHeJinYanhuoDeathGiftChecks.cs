using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Core.EngineOwners;

using static BoundaryLiDianChecks;

internal static class OlHeJinYanhuoDeathGiftChecks
{
    private const int Killer = 0, Receiver = 2, HeJin = 3;
    private const string YuanYin = "anniversary:yuan-yin", Yunjiu = "anniversary:yunjiu";
    private const string Victim = "ol:he-jin", Yanhuo = "ol:yanhuo", Peer = "fixture:yanhuo-death-peer";
    private const string Watch = "fixture:yanhuo-death-payment", Deck = "fixture:yanhuo-death-deck";
    private const string GiftReason = "skill-program.anniversary:yunjiu.give";
    private const string DiscardReason = "skill-program.he-jin.yanhuo.discard";

    internal static void YanhuoKeepsDeathCountAfterYunjiuGiftCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var victim = new ShanheCombatantDefinition(Victim, Hp: 1)
        {
            StartingHand = [new(CardKind.Slash, Suit.Club, 3), new(CardKind.Dismantlement, Suit.Club, 4)]
        };
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var setup = new ShanheBattleSetup(7, 1, "yanhuo-death-gift", YuanYin, 1, 0, 0, 0, 0, [Watch],
            [new(CardKind.Slash, Suit.Heart, 9), new(CardKind.Dodge, Suit.Heart, 11)],
            [new(CardKind.SilverLion, Suit.Club, 1)], [peer, victim], [peer], new string('b', 64))
            { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Killer, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);

        Accept(game, new StartGameCommand());
        Settle(game);
        var corpseCards = Player(HeJin).Hand.Select(card => card.Id).ToArray();
        var lion = Player(Killer).Equipment.Single(card => card.Kind == CardKind.SilverLion);
        var handPayment = Player(Killer).Hand.Single(card => card.Kind == CardKind.Dodge && card.Rank == 11);
        Require(Player(HeJin) is { GeneralId: Victim, Hp: 1 } && corpseCards.Length == 2 && Player(Killer).Hp == 1,
            "The real He Jin owns exactly two hand entities and the wounded Yuan Yin has a physical Silver Lion.");
        var slash = game.GetLegalActions(Killer).Single(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([HeJin]));
        Accept(game, new PlayCardCommand(Killer, slash.CardId!.Value, slash.TargetSeats, game.Revision, P(game)!.PromptId, slash.PlayedCardKind));
        ReachPrompt(Yunjiu, "program-action", "activate");
        var originalDeath = Death();
        var originalDying = game.ResolutionStack.OfType<DyingFrame>().Single();
        Require(originalDeath.VictimSeat == HeJin && originalDeath.KillerSeat == Killer &&
            originalDeath.ParentFrameId == originalDying.Id &&
            Facts<HeJinYanhuoDeathCapturedEvent>().SequenceEqual([new(originalDeath.Id, HeJin, 2, 0)]) &&
            game.ResolutionStack.OfType<ProgramKillTriggerWindowFrame>().Single() is { BeforeDeathCleanup: true, DeathFrameId: var beforeId } &&
            beforeId == originalDeath.Id && originalDeath.CleanedUpCardIds.Count == 0,
            "Yanhuo freezes the two owned cards on the original native death before Yunjiu or cleanup.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        ReachPrompt(Yunjiu, "branch", "recipient");
        Answer(game, choice => choice.Targets.SequenceEqual([Receiver]));
        ReachPrompt(Yunjiu, "branch", "card");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
            choice.Parameters.GetValueOrDefault("slot-index") == "0");

        ReachPrompt(Yanhuo, "program-action", "activate");
        var gift = game.CardMovements.Single(move => move.Reason.Value == GiftReason);
        Require(gift.CardId == corpseCards[0] && gift.From == CardLocation.Hand(HeJin) && gift.To == CardLocation.Hand(Receiver) &&
            Facts<AnniversaryYuanYinGiftPaidEvent>().Single() is { Delivered: true, DeathId: var giftDeath } && giftDeath == originalDeath.Id &&
            Death().CleanedUpCardIds.SequenceEqual([corpseCards[1]]) &&
            Death().NativeCleanupDiscardEntries is [var cleanup] && cleanup.CardId == corpseCards[1] &&
            gift.Sequence < cleanup.Sequence && Player(Killer) is { Hp: 2, MaxHp: 4 },
            "Yunjiu physically gives away one frozen entity, and the original native cleanup discards only the other.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        ReachPrompt(Yanhuo, "branch", "card");
        var start = Facts<HeJinYanhuoStartedEvent>().Single();
        var nativeWindow = game.ResolutionStack.OfType<ProgramDeathTriggerWindowFrame>().Single();
        Require(start is { Limit: 2, KillerSeat: Killer } && start.DeathFrameId == originalDeath.Id &&
            nativeWindow.DeathFrameId == originalDeath.Id && YanhuoFrame().WindowContext?.ParentFrameId == nativeWindow.Id &&
            P(game) is { PlayerSeat: HeJin, IsPrivate: true },
            "The deceased He Jin receives his original private limit-two choice after one corpse card has already gone elsewhere.");
        var suspended = OriginalDyingIsSuspended();
        Cold();
        var restoredSuspension = OriginalDyingIsSuspended();
        var handSlot = Array.FindIndex(Player(Killer).Hand.ToArray(), card => card.Id == handPayment.Id)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand) &&
            choice.Parameters.GetValueOrDefault("slot-index") == handSlot);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Equipment) &&
            choice.Cards.SequenceEqual([lion.Id]));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "confirm");
        ReachPrompt(Watch, "option-id", "continue");
        var moving = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(frame => frame.Batch.ParentFrameId == start.FrameId);
        var payments = game.CardMovements.Where(move => move.Reason.Value == DiscardReason).ToArray();
        Require(moving.Batch.Movements.Any(move => move.CardId == lion.Id) && YanhuoFrame().Id == start.FrameId &&
            Death().Id == originalDeath.Id && Facts<HeJinYanhuoCompletedEvent>().Length == 0 &&
            payments.Length == 2 && payments.Any(move => move.CardId == lion.Id && move.From == CardLocation.Equipment(Killer)) &&
            payments.Any(move => move.CardId == handPayment.Id && move.From == CardLocation.Hand(Killer)) &&
            payments.All(move => move.To == CardLocation.DiscardPile),
            "The exact native death remains open while both original payments settle and the equipment movement is observed.");
        Cold();
        Require(Death().Id == originalDeath.Id && YanhuoFrame().Id == start.FrameId &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Id == moving.Id && frame.Batch.ParentFrameId == start.FrameId),
            "Cold restore retains the actual death, the paid Yanhuo and the child already observing its equipment movement.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Settle(game);
        Require(Facts<HeJinYanhuoCompletedEvent>().SequenceEqual([new(start.FrameId, 2)]) &&
            Facts<SilverLionRemovedRecoveryEvent>().Single() is { PlayerSeat: Killer, RecoveredAmount: 1, Reason.Value: DiscardReason } &&
            Player(Killer).Hp == 3 && Player(Receiver).Hand.Any(card => card.Id == gift.CardId) &&
            game.ResolutionStack.All(frame => frame.Id != originalDeath.Id && frame.Id != originalDying.Id),
            "Yanhuo completes its two exact discards, including one real Silver Lion recovery, and returns through the original death once.");
        Require(suspended && restoredSuspension,
            $"A paid pre-cleanup gift cannot reactivate the deceased He Jin's original dying cursor during Yanhuo. Live {suspended}, cold {restoredSuspension}.");

        PlayerSnapshot Player(int seat) => game.CreateSnapshot(seat).Players[seat];
        T[] Facts<T>() where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
        DeathFrame Death() => game.ResolutionStack.OfType<DeathFrame>().Single();
        ProgramSkillFrame YanhuoFrame() => game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yanhuo);
        bool OriginalDyingIsSuspended() => game.GetRuntimeModule<CoreDyingCursorRuntimeRuntime>().ActiveDying?.Id != originalDying.Id;

        void ReachPrompt(string skill, string key, string value)
        {
            for (var step = 0; step < 100; step++)
            {
                var prompt = P(game);
                if (prompt?.SkillPrompt?.SkillId == skill && prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault(key) == value))
                    return;
                if (prompt is null)
                    Accept(game, new AdvanceOneStepCommand(game.Revision));
                else if (prompt.Kind is DecisionKind.RescueDying or DecisionKind.RespondDodge)
                    Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "let-die" or "take-damage");
                else
                    throw new InvalidOperationException($"Yanhuo expected {skill} and found {prompt.Kind}/{prompt.SkillPrompt?.SkillId}.");
            }
            throw new InvalidOperationException($"Yanhuo did not reach {skill}.");
        }

        void Cold()
        {
            var views = Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat))).ToArray();
            game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(views.SequenceEqual(Enumerable.Range(0, game.PlayerCount).Select(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)))),
                "Public-command cold replay preserves every seat's view at the exact private boundary.");
        }
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-yanhuo-death-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, YuanYin, Victim);
            builder.AddCard(StandardContentRegistry.CreateWithClassicGenerals().GetCard("classic:silver-lion"));
            var catalog = SkillProgramCatalog.Load($$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Watch}}","revision":1,"triggers":[
                    {"id":"equipment-paid","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perBatch",
                     "movementReasons":["{{DiscardReason}}"],"optional":false,"effects":[
                         {"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}
                     ]}
                ]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{"{{Watch}}":{
                    "name":"延祸移牌观察","description":"观察真实装备弃置。","optionLabels":{"continue":"继续"}
                } }
                }
                """);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Peer, "存活同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定清理观察牌堆", 0, 2, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 5), 32).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "延祸与真实死亡清理", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [YuanYin, Victim, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
