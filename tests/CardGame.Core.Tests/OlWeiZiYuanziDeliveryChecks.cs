using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlWeiZiYuanziDeliveryChecks
{
    private const string Hero = "ol:wei-zi", Yuanzi = "ol:yuanzi";
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string Driver = "fixture:yuanzi-native-damage", Watch = "fixture:yuanzi-gift-observer";
    private const string Deck = "fixture:yuanzi-crossbows", Mode = "identity:yuanzi-native-delivery";
    private const string Gift = "skill-program.ol:yuanzi.yuanzi-give", Reward = "skill-program.ol:yuanzi.yuanzi-draw";
    private const int BoneOwner = 0, Recipient = 1, Donor = 2, Victim = 3;
    private static readonly string[] Generals = ["fixture:yuanzi-bone-owner", "fixture:yuanzi-recipient", Hero, "fixture:yuanzi-victim"];

    internal static void YuanziRequiresDeliveryToTheOriginalPreparationActorCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        var control = Cold(game, content);
        var bone = Player(game, BoneOwner).Hand.Single().Id;
        Accept(game, new UseProgramSkillCommand(BoneOwner, Gujing, "bone-path", [], [Recipient], game.Revision, P(game)!.PromptId));
        BoneChoice(game, $"card:{bone}");
        BoneChoice(game, "slot:Weapon");
        BoneChoice(game, $"abolish:{bone}");
        BoneChoice(game, "finish");
        Settle(game);
        var issue = Facts<HappyWeiYanGujingIssuedEvent>(game).Single();
        Require(Facts<HappyWeiYanGujingAbolishedEvent>(game).Single() is { Holder: Recipient, Slot: EquipmentSlot.Weapon } removed &&
            removed.FrameId == issue.FrameId && Player(game, Recipient).EquipmentSlotCapacities?[EquipmentSlot.Weapon] == 0 &&
            game.CardMovements.Any(move => move.CardId == bone && move.Sequence == removed.After &&
                move.From == CardLocation.Equipment(Recipient) && move.To == CardLocation.DiscardPile),
            "Accepted Gujing physically pays the original bone and abolishes the exact intended recipient's weapon slot.");

        CheckGiftAndDamage(game, content, issue.FrameId);
        CheckGiftAndDamage(control, content, null);
    }

    private static void CheckGiftAndDamage(GameEngine game, ContentRegistry content, long? redirectIssue)
    {
        var donation = Player(game, Donor).Hand.Single();
        Require(Player(game, Donor).GeneralId == Hero && donation.Kind == CardKind.Crossbow,
            "The actual Wei Zi holds exactly one physical Crossbow for Yuanzi.");
        Accept(game, new EndPlayPhaseCommand(BoneOwner, game.Revision, P(game)!.PromptId));
        Reach(game, IsArmOffer);
        var turn = game.State.TurnNumber;
        Activate(game);
        var redirected = redirectIssue is not null;
        var actualSeat = redirected ? BoneOwner : Recipient;
        Reach(game, prompt => prompt.PlayerSeat == actualSeat && prompt.SkillPrompt?.SkillId == Watch);

        var move = game.CardMovements.Single(fact => fact.Reason.Value == Gift);
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(fact => fact.SkillId == Yuanzi);
        var child = game.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single(fact => fact.Batch.Id == move.BatchId);
        var actualGifts = Facts<NativeCardsGivenEvent>(game).Where(fact => fact.ProducerId == frame.Id && fact.Giver == Donor).ToArray();
        Require(frame is { OwnerSeat: Donor, WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, SourceSeat: Recipient } } &&
            child.Batch.ParentFrameId == frame.Id && move.CardId == donation.Id && move.From == CardLocation.Hand(Donor) &&
            move.To == CardLocation.Hand(actualSeat) && Player(game, Donor).HandCount == 0 &&
            Player(game, actualSeat).Hand.Any(card => card.Id == donation.Id),
            "The native movement observer still belongs to the original Yuanzi frame, attempted recipient and one actual Crossbow.");
        if (redirected)
        {
            Require(move.HappyWeiYanGainDestination is { Slot: EquipmentSlot.Weapon, RecipientSlotCapacity: 0 } plan &&
                plan.IssueFrameId == redirectIssue && plan.RequestedTo == CardLocation.Hand(Recipient) && plan.ActualTo == move.To &&
                Player(game, Recipient).Hand.All(card => card.Id != donation.Id) && actualGifts.Length == 0,
                "The original weapon-slot replacement redirects the whole hand to Gujing's owner and records no native Give to the Preparation actor.");
        }
        else
        {
            Require(move.HappyWeiYanGainDestination is null && actualGifts is
                [{ Recipient: Recipient, Count: 1, TurnOwner: Recipient } gift] && gift.Turn == turn && gift.CompletionSequence == move.Sequence,
                "The same physical gift reaches the original Preparation actor through one typed native Give when that slot is open.");
        }

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, IsRecipientPlay);
        Accept(game, new UseProgramSkillCommand(Recipient, Driver, "hit", [], [Victim], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsRecipientPlay(prompt) || IsPayoffOffer(prompt));
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Recipient, TargetSeat: Victim, Amount: 1, SourceLess: false } &&
            game.State.TurnNumber == turn && Player(game, Recipient).HandCount >= Player(game, Donor).HandCount,
            "The same Preparation actor deals native sourced damage in the original turn and meets the actual hand-count comparison.");
        if (redirected)
        {
            Require(IsRecipientPlay(P(game)!) && Facts<ProgramYuanziDamageDrawEvent>(game).Count() == 0,
                "Yuanzi must not offer the damage payoff when the original Preparation actor actually received none of the hand.");
            return;
        }

        Require(IsPayoffOffer(P(game)!), "The original actor's real receipt entitles Wei Zi to the normal damage payoff.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "yuanzi-draw");
        Reach(game, IsRecipientPlay);
        var result = Facts<ProgramYuanziDamageDrawEvent>(game).Single();
        var draws = game.CardMovements.Where(fact => fact.Reason.Value == Reward).ToArray();
        Require(result is { OwnerSeat: Donor, RecipientSeat: Recipient, DrawnCardIds.Count: 2 } && result.TurnNumber == turn &&
            draws.Select(fact => fact.CardId).SequenceEqual(result.DrawnCardIds) &&
            draws.All(fact => fact.From == CardLocation.DrawPile && fact.To == CardLocation.Hand(Donor)),
            "The actual recipient's same-turn damage lets Wei Zi collect exactly one pair of physical cards.");
    }

    private static bool IsArmOffer(PendingDecision prompt) => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Yuanzi } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool IsPayoffOffer(PendingDecision prompt) => prompt is { PlayerSeat: Donor, SkillPrompt.SkillId: Yuanzi } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "yuanzi-draw");
    private static bool IsRecipientPlay(PendingDecision prompt) => prompt is { PlayerSeat: Recipient, Kind: DecisionKind.PlayCard };

    private static void BoneChoice(GameEngine game, string value)
    {
        Reach(game, prompt => prompt is { PlayerSeat: BoneOwner, SkillPrompt.SkillId: Gujing } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == value));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == value);
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = BoneOwner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } prompt)
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
        Reach(game, IsArmOffer);
        Skip(game);
        Settle(game);
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the original arm, equipment replacement, payment and native observation.");
        return restored;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-wei-zi-yuanzi-delivery", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, WeiYan, "mou:huang-quan");
            var rules = $$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"hit","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[{
                    "id":"observe-gift","window":"cardsGained","subject":"owner","destinationZones":["hand"],
                    "movementOccurrence":"perBatch","movementReasons":["{{Gift}}"],"optional":false,"isSkillInvocation":false,
                    "effects":[{"op":"chooseOption","target":"owner","resultBind":"seen","options":[{"id":"continue"}]}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [Driver] = new { name = "实际伤害", description = "对一名其他角色造成一点伤害。" },
                    [Watch] = new { name = "援资交付观察", description = "收到援资牌后暂停。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                } });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
            {
                var shown = catalog.Presentations[id];
                builder.AddSkill(new(id, shown.Name, shown.Description) { Program = program, ProgramPresentation = shown });
            }
            builder.AddGeneral(new(Generals[BoneOwner], "骨径持有者", "supporter", Gujing, "wei", 5, [Watch]));
            builder.AddGeneral(new(Generals[Recipient], "准备阶段角色", "supporter", Driver, "shu", 5, [Watch]));
            builder.AddGeneral(new(Generals[Victim], "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "八张诸葛连弩", InitialHandSize: 1, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(2, 8).Select(rank => new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "援资实际受领", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
