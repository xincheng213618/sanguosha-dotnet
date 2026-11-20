using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MouXiaoQiaoMiluoRetainedGiftChecks
{
    private const string WeiYan = "happy:shen-wei-yan", XiaoQiao = "mou:xiao-qiao-ol";
    private const string Gujing = "happy:gujing", Ezhi = "happy:ezhi", Miluo = "mou-ol:miluo";
    private const string Watch = "fixture:miluo-retained-gift-reveal", GiftReason = "skill-program.mou-ol:miluo.give";
    private const string Mode = "identity:mou-miluo-retained-gift", Deck = "fixture:mou-miluo-retained-gift-deck";
    private const int Owner = 0, Blocked = 1, Recipient = 2;
    private static readonly string[] Generals = [WeiYan, "fixture:miluo-blocked", "fixture:miluo-recipient", "fixture:miluo-peer"];

    internal static void RetainedArmorLeavesOnlyTheDeliveredGiftInTheRoundRosterCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var bone = Player(game, Owner).Hand.First().Id;
        Accept(game, new UseProgramSkillCommand(Owner, Gujing, "bone-path", [], [Blocked], game.Revision, P(game)!.PromptId));
        ChooseGujing(game, "card:" + bone);
        ChooseGujing(game, "slot:Armor");
        ChooseGujing(game, "abolish:" + bone);
        ChooseGujing(game, "finish");
        Reach(game, prompt => IsPlay(prompt, Owner));

        var issue = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        var abolition = Facts<HappyWeiYanGujingAbolishedEvent>(game).Single();
        Require(issue.Source.OwnerSeat == Owner && abolition is { Holder: Blocked, Slot: EquipmentSlot.Armor } &&
            issue.FrameId == abolition.FrameId && Player(game, Blocked).EquipmentSlotCapacities![EquipmentSlot.Armor] == 0 &&
            (Player(game, Recipient).EquipmentSlotCapacities?.GetValueOrDefault(EquipmentSlot.Armor, 1) ?? 1) > 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.From == CardLocation.Equipment(Blocked) &&
                move.To == CardLocation.DiscardPile && move.Sequence == abolition.After),
            "The real bone pays for one abolished Armor slot and leaves the second recipient's matching slot available.");

        var armors = Player(game, Owner).Hand.Where(card => card.Kind == CardKind.BaguaFormation).Take(2).Select(card => card.Id).ToArray();
        Require(armors.Length == 2 && !armors.Contains(bone) && game.GetLegalActions(Owner).Any(action =>
            action.ProgramSkillId == Miluo && action.ProgramActivationId == "reveal-and-give"),
            "The combined skill holder can activate the official Miluo and still holds two physical armors.");
        var retained = armors[0];
        var delivered = armors[1];
        var originalRetainedMoves = game.CardMovements.Where(move => move.CardId == retained).ToArray();
        Accept(game, new UseProgramSkillCommand(Owner, Miluo, "reveal-and-give", [], [], game.Revision, P(game)!.PromptId));
        ChooseGift(game, retained, Blocked);
        ChooseGift(game, delivered, Recipient);
        Answer(game, choice => Branch(choice, "confirm"));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Watch });

        var accepted = Facts<MouXiaoQiaoMiluoAcceptedEvent>(game).Single();
        var reveal = Facts<ProgramCardsRevealedEvent>(game).Single(fact => fact.SkillId == Miluo);
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == accepted.FrameId);
        var window = game.ResolutionStack.OfType<PublicHandRevealWindowFrame>().Single();
        Require(accepted is { OwnerSeat: Owner, Count: 2, Round: 1 } && reveal.FrameId == accepted.FrameId &&
            reveal.OwnerSeat == Owner && reveal.Cards.Select(card => card.Id).SequenceEqual(armors) &&
            window.ParentFrameId == parent.Id && parent.MouXiaoQiaoOl is { Paid: true } receipt &&
            receipt.Gifts.Select(gift => (gift.CardId, gift.RecipientSeat)).SequenceEqual([(retained, Blocked), (delivered, Recipient)]) &&
            Facts<MouXiaoQiaoMiluoGiftEvent>(game).Length == 0 && Player(game, Owner).Hand.Count(card => armors.Contains(card.Id)) == 2,
            "The two real gifts are accepted and publicly revealed on the original frame before either entity can move.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => IsPlay(prompt, Owner));

        var payment = game.CardMovements.Single(move => move.Reason.Value == GiftReason);
        var gift = Facts<MouXiaoQiaoMiluoGiftEvent>(game).Single();
        Require(game.CardMovements.Where(move => move.CardId == retained).SequenceEqual(originalRetainedMoves) &&
            Player(game, Owner).Hand.Single(card => card.Id == retained).SkillMarkLabel != "迷落" &&
            payment.CardId == delivered && payment.From == CardLocation.Hand(Owner) && payment.To == CardLocation.Hand(Recipient) &&
            gift.FrameId == accepted.FrameId && gift.CardId == delivered && gift.RecipientSeat == Recipient && gift.Sequence == payment.Sequence &&
            Player(game, Recipient).Hand.Single(card => card.Id == delivered).SkillMarkLabel == "迷落" &&
            Facts<MouXiaoQiaoOlCompletedEvent>(game).Count(fact => fact.FrameId == accepted.FrameId) == 1,
            "The retained Armor creates no physical gift or mark. The second entity delivers and is marked once on the accepted Miluo.");

        for (var seat = Owner; seat < game.PlayerCount; seat++)
        {
            Reach(game, prompt => IsPlay(prompt, seat));
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
            if (Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Ezhi })
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == "skip");
        }
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Miluo } &&
            prompt.Choices.Any(choice => Branch(choice, "decline")));
        var round = Facts<RoundEndingStartedEvent>(game).Single(fact => fact.RoundNumber == accepted.Round);
        Require(P(game)!.Choices.Where(choice => choice.Targets.Count > 0).SelectMany(choice => choice.Targets).SequenceEqual([Recipient]) &&
            P(game)!.Choices.Any(choice => Branch(choice, "recover") && choice.Targets.SequenceEqual([Recipient])) &&
            game.ResolutionStack.OfType<RoundEndingBoundaryFrame>().Single().Id == round.BoundaryFrameId,
            "Only the seat that received the marked card appears in the original actual round-ending roster.");
        game = Cold(game, content);
        Answer(game, choice => Branch(choice, "decline"));
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(Facts<RoundEndedEvent>(game).Count(fact => fact.BoundaryFrameId == round.BoundaryFrameId) == 1 &&
            Player(game, Recipient).Hand.Single(card => card.Id == delivered).SkillMarkLabel != "迷落",
            "The original round ends once and expires the delivered card's mark.");
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == seat;
    private static bool Branch(PromptChoice choice, string branch) => choice.Parameters.GetValueOrDefault("branch") == branch;
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static void ChooseGift(GameEngine game, int card, int recipient)
    {
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Miluo && prompt.Choices.Any(choice => Branch(choice, "card")));
        Answer(game, choice => Branch(choice, "card") && choice.Cards.SequenceEqual([card]));
        Answer(game, choice => Branch(choice, "recipient") && choice.Targets.SequenceEqual([recipient]));
    }

    private static void ChooseGujing(GameEngine game, string option)
    {
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Gujing }, "The original Gujing owns the pending physical choice.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restore keeps the exact public reveal, private choices and physical journal.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 17, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } selection)
        {
            if (selection.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        }
        Reach(game, prompt => IsPlay(prompt, Owner));
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mou-miluo-retained-gift", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"before-first-gift","window":"publicHandRevealed","subject":"owner","optional":false,
                    "usageScope":"game","usageLimit":1,"invocation":{"source":"publicHandReveal"},
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [Watch] = new { name = "观察迷落", description = "迷落真实展示后暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } } }));
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            CharacterFixtureContent.Register(new WeiYanBuilder(builder), WeiYan, XiaoQiao);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "固定八卦阵", InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:bagua", Suit.Heart, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "迷落实付与保留", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WeiYanBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == WeiYan
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Miluo, Watch] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
