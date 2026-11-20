using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouYuJinJieyueRedirectedGiftChecks
{
    private const string WeiYan = "happy:shen-wei-yan", YuJin = "mou:yu-jin-mobile";
    private const string Gujing = "happy:gujing", Ezhi = "happy:ezhi", Jieyue = "mou-mobile:jieyue";
    private const string Watch = "fixture:jieyue-gift-watcher", GiftReason = "skill-program.mou-mobile:jieyue.gift";
    private const string Mode = "identity:mou-jieyue-redirected-gift", Deck = "fixture:mou-jieyue-redirected-gift-deck";
    private const int GujingOwner = 0, JieyueOwner = 1, Giver = 2;
    private static readonly string[] Generals = [WeiYan, YuJin, "fixture:jieyue-giver", "fixture:jieyue-peer"];

    internal static void RedirectedEquipmentGiftReturnsTheOriginalEndingCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: GujingOwner });
        var bone = Player(game, GujingOwner).Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(GujingOwner, Gujing, "bone-path", [], [JieyueOwner], game.Revision, P(game)!.PromptId));
        ChooseGujing(game, "card:" + bone);
        ChooseGujing(game, "slot:Armor");
        ChooseGujing(game, "abolish:" + bone);
        ChooseGujing(game, "finish");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: GujingOwner });

        var gujing = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        var abolished = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        Require(gujing.Source.OwnerSeat == GujingOwner && abolished is { Holder: JieyueOwner, Slot: EquipmentSlot.Armor } &&
            abolished.FrameId == gujing.FrameId && Player(game, JieyueOwner).EquipmentSlotCapacities![EquipmentSlot.Armor] == 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(JieyueOwner) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolished.After),
            "Wei Yan pays the original real bone and abolishes Yu Jin's armor equipment slot.");
        EndPlay(game);
        if (Next(game) is { PlayerSeat: GujingOwner, SkillPrompt.SkillId: Ezhi })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: JieyueOwner });

        var turn = game.State.TurnNumber;
        var armorBefore = Player(game, Giver).Armor;
        var card = Player(game, Giver).Hand.First(card => card.Kind == CardKind.BaguaFormation);
        EndPlay(game);
        Reach(game, prompt => prompt is { PlayerSeat: JieyueOwner, SkillPrompt.SkillId: Jieyue } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: JieyueOwner, SkillPrompt.SkillId: Jieyue } &&
            prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Giver])));
        var chooseRecipient = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        Answer(game, choice => choice.Targets.SequenceEqual([Giver]));

        var giftPrompt = Next(game);
        var frame = Original(game);
        var ending = game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single();
        var reserved = Facts<MouYuJinJieyueReservedEvent>(game).Single();
        var grant = Facts<ArmorGrantedEvent>(game).Single(fact => fact.ProgramFrameId == frame.Id);
        var receipt = frame.MouYuJinJieyue ?? throw new InvalidOperationException("Missing original Jieyue receipt.");
        Require(giftPrompt is { PlayerSeat: Giver, IsPrivate: true, SkillPrompt.SkillId: Jieyue } &&
            giftPrompt.Choices.Any(choice => IsGift(choice, card.Id)) &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != Giver).All(seat => game.CreateSnapshot(seat).PendingDecision is null) &&
            ending.OwnerSeat == JieyueOwner && receipt is { Stage: MouYuJinJieyueStage.GiftChoice, RecipientSeat: Giver, GiftCardId: null } &&
            receipt.OriginalEndingWindowId == ending.Id && frame.WindowContext?.ParentFrameId == ending.Id &&
            reserved.FrameId == frame.Id && reserved.OriginalEndingWindowId == ending.Id && reserved.Phase == receipt.Phase &&
            receipt.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Ending, ActorSeat: JieyueOwner, ActualTurnOwnerSeat: JieyueOwner } &&
            receipt.Phase.TurnNumber == turn && grant is { PlayerSeat: Giver, Amount: 1 } &&
            grant.ArmorBefore == armorBefore && grant.ArmorAfter == armorBefore + 1 && Player(game, Giver).Armor == armorBefore + 1,
            "The selected seat gains the real armor before privately choosing its physical equipment gift from the original Ending.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == giftPrompt.PromptId && Original(game).MouYuJinJieyue == receipt &&
            Player(game, Giver).Armor == armorBefore + 1 && Player(game, Giver).Hand.Any(item => item.Id == card.Id),
            "Cold restore preserves the original armor gain, Ending receipt and untouched gift entity.");
        Answer(game, choice => IsGift(choice, card.Id));

        var observed = Next(game);
        var move = game.CardMovements.Single(move => move.Reason.Value == GiftReason);
        var paid = Facts<MouYuJinJieyueGiftPaidEvent>(game).Single();
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(window => window.Batch.Id == move.BatchId);
        var current = Original(game);
        Require(observed is { PlayerSeat: GujingOwner, SkillPrompt.SkillId: Watch } &&
            move.CardId == card.Id && move.From == CardLocation.Hand(Giver) && move.To == CardLocation.Hand(GujingOwner) &&
            move.HappyWeiYanGainDestination is { } destination && destination.RequestedTo == CardLocation.Hand(JieyueOwner) &&
            destination.ActualTo == move.To && destination.IssueFrameId == gujing.FrameId && destination.Slot == EquipmentSlot.Armor &&
            paid == new MouYuJinJieyueGiftPaidEvent(frame.Id, Giver, card.Id, move.From, move.To, move.Sequence) &&
            current.Id == frame.Id && current.MouYuJinJieyue == (receipt with
            {
                Stage = MouYuJinJieyueStage.GiftChildren, GiftCardId = card.Id, GiftFrom = move.From,
                GiftTo = move.To, GiftMovementSequence = move.Sequence
            }) && child.Batch.ParentFrameId == frame.Id && child.ResumeProgramFrameId == frame.Id &&
            game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single().Id == ending.Id &&
            Facts<MouYuJinJieyueCompletedEvent>(game).Length == 0,
            "Gujing receives the real equipment and the paid gain child holds Jieyue's exact original Ending receipt.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == observed.PromptId && Original(game).MouYuJinJieyue == current.MouYuJinJieyue &&
            game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(window => window.Id == child.Id && window.ResumeProgramFrameId == frame.Id),
            "Cold restore preserves the actual redirected gain and original paid child cursor.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Giver });
        Require(Facts<MouYuJinJieyueCompletedEvent>(game).Single() == new MouYuJinJieyueCompletedEvent(frame.Id) &&
            Facts<ArmorGrantedEvent>(game).Count(fact => fact.ProgramFrameId == frame.Id) == 1 &&
            Facts<TurnEndedEvent>(game).Count(fact => fact.TurnNumber == turn && fact.ActorSeat == JieyueOwner) == 1 &&
            Facts<TurnStartedEvent>(game).Any(fact => fact.TurnNumber == turn + 1 && fact.ActorSeat == Giver) &&
            game.CardMovements.Last(item => item.CardId == card.Id) == move &&
            Player(game, GujingOwner).Hand.Any(item => item.Id == card.Id) && Player(game, Giver).Armor == armorBefore + 1 &&
            game.ResolutionStack.All(item => item.Id != frame.Id && item.Id != ending.Id && item.Id != child.Id),
            "The confirmed armor and gift settle once, then the original Ending advances to the next actual turn.");

        VerifyRetainedAlternative(GameReplay.Restore(chooseRecipient, content), frame.Id, ending.Id, turn);
    }

    private static void VerifyRetainedAlternative(GameEngine game, long frameId, long endingId, int turn)
    {
        var weiYan = Player(game, GujingOwner);
        var card = weiYan.Hand.First(item => item.Kind == CardKind.BaguaFormation);
        var originalMovements = game.CardMovements.Where(move => move.CardId == card.Id).ToArray();
        Answer(game, choice => choice.Targets.SequenceEqual([GujingOwner]));
        var giftPrompt = Next(game);
        Require(Original(game) is { MouYuJinJieyue.Stage: MouYuJinJieyueStage.GiftChoice } frame && frame.Id == frameId &&
            frame.WindowContext?.ParentFrameId == endingId && giftPrompt is { PlayerSeat: GujingOwner, IsPrivate: true, SkillPrompt.SkillId: Jieyue } &&
            Player(game, GujingOwner).Armor == weiYan.Armor + 1 && giftPrompt.Choices.Any(choice => IsGift(choice, card.Id)),
            "On the same Ending, choosing Wei Yan grants him one armor and offers his original equipment as a private gift.");

        Answer(game, choice => IsGift(choice, card.Id));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Giver });
        Require(Facts<MouYuJinJieyueCompletedEvent>(game).Single() == new MouYuJinJieyueCompletedEvent(frameId) &&
            Facts<MouYuJinJieyueGiftPaidEvent>(game).Length == 0 && game.CardMovements.All(move => move.Reason.Value != GiftReason) &&
            game.CardMovements.Where(move => move.CardId == card.Id).SequenceEqual(originalMovements) &&
            Player(game, GujingOwner).Hand.Any(item => item.Id == card.Id) && Player(game, GujingOwner).Armor == weiYan.Armor + 1 &&
            Facts<TurnEndedEvent>(game).Count(fact => fact.TurnNumber == turn && fact.ActorSeat == JieyueOwner) == 1,
            "The retained equipment stays in Wei Yan's hand without a physical payment and the same Ending still completes once.");
    }

    private static ProgramSkillFrame Original(GameEngine game) => game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Jieyue);
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static bool IsGift(PromptChoice choice, int id) => choice.Parameters.GetValueOrDefault("option-id") == "give" && choice.Cards.SequenceEqual([id]);

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static void ChooseGujing(GameEngine game, string option)
    {
        Require(Next(game) is { PlayerSeat: GujingOwner, SkillPrompt.SkillId: Gujing }, $"Expected the original Gujing choice for {option}.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements), "Cold restore preserves the public physical movement journal.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, ModeId = Mode,
            HumanSeat = GujingOwner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-jieyue-redirected-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"wait-for-jieyue-gift","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{GiftReason}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察节钺", description = "收到节钺转移的牌后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new WeiYanBuilder(builder), WeiYan, YuJin);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定红桃八卦阵", InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "节钺受领与付款", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WeiYanBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == WeiYan
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
