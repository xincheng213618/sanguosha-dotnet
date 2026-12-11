using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieZhouCangZhongyongChecks
{
    private const string Hero = "card:anniversary-jie-zhou-cang";
    private const string Zhongyong = "card:anniversary-jie-zhongyong";
    private const string Dodger = "fixture:anniversary-zhongyong-dodger";
    private const string FarPeer = "fixture:anniversary-zhongyong-far-peer";
    private const string Receiver = "fixture:anniversary-zhongyong-receiver";
    private const string Watch = "fixture:anniversary-zhongyong-draw-child";
    private const string Deck = "fixture:anniversary-zhongyong-deck";
    private const string GiftReason = "skill-program." + Zhongyong + ".completed-card-gift";
    private const string BlackDrawReason = GiftReason + "-black-draw";
    private const int Owner = 0;

    internal static void MixedGiftDrawsBeforeTheRecipientUsesSlashCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(179, 1, "anniversary-zhongyong-mixed", Hero, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Spade, 7)], [],
            [new(Dodger, Hp: 4) { StartingHand = [new(CardKind.Dodge, Suit.Heart, 2)] },
                new(FarPeer, Hp: 4) { StartingHand = [] }, new(Receiver, Hp: 4) { StartingHand = [] }],
            [], new string('a', 64));
        var game = Start(setup, content);

        var players = game.CreateSnapshot(Owner).Players;
        var dodger = players.Single(player => player.GeneralId == Dodger).Seat;
        var farPeer = players.Single(player => player.GeneralId == FarPeer).Seat;
        var receiver = players.Single(player => player.GeneralId == Receiver).Seat;
        Require(game.GetCombatDistance(Owner, dodger) == 1 && game.GetCombatDistance(receiver, dodger) > 1 &&
            game.GetCombatDistance(Owner, farPeer) > 1 && game.GetCombatDistance(receiver, farPeer) == 1,
            "The original target is reachable only from Zhou Cang; a nearby recipient target lies outside Zhou Cang's range.");

        var slash = players[Owner].Hand.Single(card => card is { Kind: CardKind.Slash, Suit: Suit.Spade }).Id;
        var dodge = Player(game, dodger).Hand.Single(card => card is { Kind: CardKind.Dodge, Suit: Suit.Heart }).Id;
        Accept(game, new PlayCardCommand(Owner, slash, [dodger], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt.PlayerSeat == dodger && prompt.Kind == DecisionKind.RespondDodge);
        Require(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])),
            "The native AI response window offers the exact physical Dodge.");
        Accept(game, new AdvanceOneStepCommand(game.Revision));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Zhongyong);

        var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Zhongyong);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == binding.WindowContext!.CardUse!.ParentCardUseFrameId);
        var response = use.NativeDodgeResponses!.Single();
        var gifts = P(game)!.Choices.Where(choice => choice.Parameters.GetValueOrDefault("gift-option") == "give").ToArray();
        Require(use.Action!.PhysicalCards.Single().CardId == slash && response.Action.ResponderSeat == dodger &&
            response.Entries.Single().CardId == dodge && gifts.Length == 2 &&
            gifts.All(choice => choice.Cards.SequenceEqual([slash, dodge])) &&
            gifts.Select(choice => choice.Targets.Single()).ToHashSet().SetEquals([farPeer, receiver]),
            "The original physical Slash and response Dodge are offered together only to the two eligible other characters.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("gift-option") == "give" &&
            choice.Targets.SequenceEqual([receiver]));
        Reach(game, prompt => prompt.PlayerSeat == receiver && prompt.SkillPrompt?.SkillId == Watch);
        var gift = Facts<CompletedCardGiftedEvent>(game).Single(item => item.FrameId == binding.Id);
        var transfers = game.CardMovements.Where(move => move.Reason.Value == GiftReason).ToArray();
        var draw = game.CardMovements.Single(move => move.Reason.Value == BlackDrawReason);
        var held = Player(game, receiver).Hand.Select(card => card.Id).ToHashSet();
        Require(gift.CardActionId == use.Action.ActionId && gift.RecipientSeat == receiver &&
            gift.CardIds.SequenceEqual([slash, dodge]) && transfers.Select(move => move.CardId).ToHashSet().SetEquals([slash, dodge]) &&
            transfers.All(move => move.To == CardLocation.Hand(receiver) && move.Sequence < draw.Sequence) &&
            draw.From == CardLocation.DrawPile && draw.To == CardLocation.Hand(receiver) &&
            held.SetEquals([slash, dodge, draw.CardId]),
            "The receiving seat gets the exact two offered entities and a single real black-card draw afterward.");
        Require(game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == binding.Id).SlashRequest is null,
            "The black-card draw's child resolves before the red-card follow-up Slash request.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Reach(game, prompt => prompt.PlayerSeat == receiver && prompt.SkillPrompt?.SkillId == Zhongyong &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("gift-option") == "slash"));
        var slashChoices = P(game)!.Choices.Where(choice => choice.Parameters.GetValueOrDefault("gift-option") == "slash").ToArray();
        Require(slashChoices.Any(choice => choice.Cards.SequenceEqual([slash]) && choice.Targets.SequenceEqual([dodger])) &&
            slashChoices.Any(choice => choice.Cards.SequenceEqual([draw.CardId]) && choice.Targets.SequenceEqual([dodger])) &&
            slashChoices.All(choice => !choice.Targets.Contains(Owner) && !choice.Targets.Contains(farPeer)),
            "The native follow-up includes the newly drawn Slash, ignores recipient distance and uses Zhou Cang's attack range.");

        game = Cold(game, content);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("gift-option") == "slash" &&
            choice.Cards.SequenceEqual([slash]) && choice.Targets.SequenceEqual([dodger]));
        Settle(game);
        var useAgain = Facts<CardActionAcceptedEvent>(game).Select(item => item.Action).Single(action =>
            action is { Type: CardActionType.Use, EffectiveKind: CardKind.Slash } && action.ActorSeat == receiver);
        Require(useAgain.PhysicalCards.Single().CardId == slash && useAgain.EffectiveDesignatedTargetSeats.SequenceEqual([dodger]) &&
            Facts<DamageAppliedEvent>(game).Any(item => item.SourceSeat == receiver && item.TargetSeat == dodger && item.Amount == 1) &&
            Facts<CompletedCardGiftedEvent>(game).Count(item => item.FrameId == binding.Id) == 1 &&
            Facts<ProgramBindingResolvedEvent>(game).Count(item => item.FrameId == binding.Id && item.Completed) == 1 &&
            Player(game, receiver).Hand.Select(card => card.Id).ToHashSet().SetEquals([dodge, draw.CardId]),
            "The follow-up pays the gifted physical Slash through real combat and settles its original gifting frame only once.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, content));
    }

    internal static void RedGiftUsesAnAnchoredNativeFangtianSlashCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(179, 1, "anniversary-zhongyong-fangtian", Hero, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Heart, 7)], [],
            [new(Dodger, Hp: 4) { StartingHand = [] },
                new(FarPeer, Hp: 4) { StartingHand = [new(CardKind.Dodge, Suit.Diamond, 2)] },
                new(Receiver, Hp: 4) { StartingHand = [], StartingEquipment = [new(CardKind.FangtianHalberd, Suit.Spade, 12)] }],
            [], new string('a', 64));
        var game = Start(setup, content);
        var players = game.CreateSnapshot(Owner).Players;
        var anchor = players.Single(player => player.GeneralId == Dodger).Seat;
        var additional = players.Single(player => player.GeneralId == FarPeer).Seat;
        var receiver = players.Single(player => player.GeneralId == Receiver).Seat;
        Require(Player(game, receiver).Equipment.Single().Kind == CardKind.FangtianHalberd &&
            Player(game, receiver).Hand.Count == 0 && game.GetCombatDistance(Owner, anchor) == 1 &&
            game.GetCombatDistance(Owner, additional) > 1,
            "The real Fangtian recipient starts with an empty hand and the planned additional target is outside Zhou Cang's range.");

        var slash = players[Owner].Hand.Single(card => card is { Kind: CardKind.Slash, Suit: Suit.Heart }).Id;
        var dodge = Player(game, additional).Hand.Single().Id;
        Accept(game, new PlayCardCommand(Owner, slash, [anchor], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Zhongyong);
        var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Zhongyong);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("gift-option") == "give" &&
            choice.Cards.SequenceEqual([slash]) && choice.Targets.SequenceEqual([receiver]));
        Reach(game, prompt => prompt.PlayerSeat == receiver && prompt.SkillPrompt?.SkillId == Zhongyong);

        var groups = P(game)!.Choices.Where(choice => choice.Parameters.GetValueOrDefault("gift-option") == "group-slash").ToArray();
        var selected = groups.Single(choice => choice.Cards.SequenceEqual([slash]) &&
            choice.Targets.Count == 2 && choice.Targets.Contains(anchor) && choice.Targets.Contains(additional));
        Require(groups.All(choice => choice.Targets.Contains(anchor)) &&
            Player(game, receiver).Hand.Select(card => card.Id).SequenceEqual([slash]) &&
            game.CardMovements.All(move => move.Reason.Value != BlackDrawReason),
            "Fangtian offers the anchor and outside target together, rejects groups with no anchor and uses the sole received red card.");

        game = Cold(game, content);
        Answer(game, choice => choice.Id == selected.Id);
        Reach(game, prompt => prompt.PlayerSeat == additional && prompt.Kind == DecisionKind.RespondDodge);
        var groupUse = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.SourceSeat == receiver && frame.CardId == slash);
        var declaration = Facts<FangtianHalberdUsedEvent>(game).Single(fact => fact.ResolutionId == groupUse.Id);
        Require(groupUse.TargetSeats.SequenceEqual(selected.Targets) &&
            declaration.TargetSeats.SequenceEqual(selected.Targets) &&
            groupUse.ProgramSlashRequestExecution?.ProgramFrameId == binding.Id &&
            game.CardMovements.Count(move => move.CardId == slash && move.From == CardLocation.Hand(receiver) &&
                move.To == CardLocation.Processing) == 1,
            "The accepted group opens one real Fangtian use under the original gifting instruction and pays one physical entity.");

        game = Cold(game, content);
        Require(P(game)!.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])),
            "The restored native AI response window retains the exact physical Dodge.");
        Accept(game, new AdvanceOneStepCommand(game.Revision));
        Settle(game);
        Require(Facts<CardActionAcceptedEvent>(game).Any(fact =>
                fact.Action is { Type: CardActionType.Response, EffectiveKind: CardKind.Dodge } action &&
                action.ActorSeat == additional && action.ParentActionId == groupUse.Action!.ActionId) &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceSeat == receiver && fact.TargetSeat == anchor && fact.Amount == 1) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == groupUse.Id && fact.CardId == slash) == 1 &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == binding.Id && fact.Completed) == 1 &&
            Player(game, receiver).Hand.Count == 0,
            "Both native targets resolve, the additional target pays Dodge and the group returns to the original gift exactly once.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, content));
    }

    private static GameEngine Start(ShanheBattleSetup setup, ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return game;
    }

    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent =>
        game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Same(game, restored);
        return restored;
    }

    private static void Same(GameEngine game, GameEngine replayed) => Require(
        game.CardMovements.SequenceEqual(replayed.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
        "Cold replay keeps the actual gift, draws, card-use lineage and each seat's visible state.");

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-zhongyong-mixed", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var rules = $$"""
                {"skills":[{"id":"{{Watch}}","revision":1,"triggers":[{"id":"black-gift-draw-child",
                  "window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch",
                  "movementReasons":["{{BlackDrawReason}}"],"optional":false,"isSkillInvocation":false,"effects":[
                    {"op":"chooseOption","target":"owner","resultBind":"draw-child","options":[{"id":"continue"}]}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new
            {
                schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object>
                {
                    [Watch] = new { name = "忠勇摸牌观察", description = "在实际摸牌的子结算中暂停。",
                        optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }
                }
            });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            builder.AddSkill(new(Watch, catalog.Presentations[Watch].Name, catalog.Presentations[Watch].Description)
                { Program = catalog.Programs[Watch], ProgramPresentation = catalog.Presentations[Watch] });
            builder.AddGeneral(new(Dodger, "应闪者", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(FarPeer, "远处角色", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(Receiver, "收牌者", "supporter", Watch, "qun", 4));
            var halberd = CardCatalog.Get(CardKind.FangtianHalberd);
            builder.AddCard(new("fixture:anniversary-zhongyong-fangtian", halberd.DisplayName, halberd.CategoryName,
                halberd.Description, CardKind.FangtianHalberd));
            builder.AddDeck(new(Deck, "忠勇回归牌堆", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Diamond, 9), 16).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "忠勇双色交牌", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Dodger, FarPeer, Receiver], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
