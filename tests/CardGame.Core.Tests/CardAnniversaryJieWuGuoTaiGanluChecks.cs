using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieWuGuoTaiGanluChecks
{
    private const string General = "card:anniversary-jie-wu-guo-tai";
    private const string Ganlu = "card:anniversary-jie-ganlu";
    private const string Activation = "exchange-equipment";
    private const string Lion = "fixture:anniversary-ganlu-silver-lion";
    private const string Deck = "fixture:anniversary-ganlu-deck";
    private const string Mode = "identity:classic-fixture-anniversary-ganlu";
    private const string ExchangeReason = "skill-program.card:anniversary-jie-ganlu.equipment-exchange";
    private const int Owner = 0, Peer = 1;
    private static readonly string[] Generals = [General, "fixture:anniversary-ganlu-first",
        "fixture:anniversary-ganlu-second", "fixture:anniversary-ganlu-third"];

    internal static void GanluUsesSettledEquipmentAndLostHp()
    {
        var (game, registry, lion) = StartWithEquipment(Lion, 3);
        var before = View(game, Owner);
        var payment = before.Hand.Select(card => card.Id).ToArray();
        var legal = game.GetLegalActions(Owner).Single(IsGanlu);
        Require(legal is { MinCardCount: 0, MaxCardCount: 0, MinTargetCount: 2, MaxTargetCount: 2 } &&
            legal.SelectableTargetSeats.Contains(Owner) && legal.SelectableTargetSeats.Contains(Peer),
            "Anniversary Ganlu accepts self and another living character without an up-front hand cost.");
        var illegal = game.Submit(Use(game, Owner, Owner));
        Require(!illegal.Accepted && View(game, Owner).Equipment.Single().Id == lion,
            "A repeated target cannot move its equipment.");

        Accept(game, Use(game, Peer, Owner));
        Reach(game, IsDiscardChoice);
        var exchange = game.CardMovements.Single(move => move.Reason.Value == ExchangeReason);
        var settled = View(game, Owner);
        Require(exchange.CardId == lion && exchange.From == CardLocation.Equipment(Owner) &&
            exchange.To == CardLocation.Equipment(Peer) && settled.Equipment.Count == 0 &&
            View(game, Peer).Equipment.Single().Id == lion && settled.Hp == settled.MaxHp && settled.Hp == before.Hp + 1 &&
            game.Events.Select(record => record.Payload).OfType<SilverLionRemovedRecoveryEvent>().Single()
                is { PlayerSeat: Owner, RecoveredAmount: 1 },
            "Ganlu uses the real equipment delivery and the original Silver Lion recovery before deciding the discard.");
        Require(payment.Length == 2 && P(game)!.ValidCardIds.ToHashSet().SetEquals(payment) &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The recovered owner must privately choose two actual hand cards.");
        Answer(game, choice => choice.Cards.SequenceEqual([payment[1]]));
        Reach(game, IsDiscardChoice);
        Require(!game.CardMovements.Any(move => move.Sequence > exchange.Sequence && move.To == CardLocation.DiscardPile),
            "The first draft selection does not spend any hand cards.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([payment[0]]));
        Reach(game, OwnerPlay);
        var paid = game.CardMovements.Where(move => move.Sequence > exchange.Sequence &&
            move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile).ToArray();
        Require(paid.Select(move => move.CardId).ToHashSet().SetEquals(payment) && paid.Length == 2 &&
            paid.Select(move => move.BatchId).Distinct().Count() == 1 &&
            !game.GetLegalActions(Owner).Any(IsGanlu),
            "Both hand cards are discarded together and the action is spent for this Play phase.");
        _ = Cold(game, registry);

        var (tied, _, crossbow) = StartWithEquipment("standard:crossbow", 3);
        var tiedHand = View(tied, Owner).Hand.Select(card => card.Id).ToArray();
        Accept(tied, Use(tied, Owner, Peer));
        Reach(tied, OwnerPlay);
        var tiedOwner = View(tied, Owner);
        Require(tiedOwner.MaxHp - tiedOwner.Hp == 1 && View(tied, Peer).Equipment.Single().Id == crossbow &&
            tiedOwner.Hand.Select(card => card.Id).SequenceEqual(tiedHand),
            "An equipment-count difference equal to current lost HP gives a free exchange.");

        var (shortHand, _, shortLion) = StartWithEquipment(Lion, 2);
        var lastCard = View(shortHand, Owner).Hand.Single().Id;
        Accept(shortHand, Use(shortHand, Peer, Owner));
        Reach(shortHand, IsDiscardChoice);
        Require(P(shortHand)!.ValidCardIds.SequenceEqual([lastCard]) && View(shortHand, Peer).Equipment.Single().Id == shortLion,
            "A one-card hand reduces the forced discard and never invalidates the completed exchange.");
        Answer(shortHand, choice => choice.Cards.SequenceEqual([lastCard]));
        Reach(shortHand, OwnerPlay);
        Require(View(shortHand, Owner).Hand.Count == 0 && shortHand.CardMovements.Single(move =>
                move.CardId == lastCard && move.From == CardLocation.Hand(Owner)).To == CardLocation.DiscardPile,
            "The only legal hand card is discarded once.");
    }

    private static bool IsGanlu(LegalAction action) => action.ProgramSkillId == Ganlu && action.ProgramActivationId == Activation;
    private static bool IsDiscardChoice(PendingDecision prompt) => prompt.PlayerSeat == Owner &&
        prompt.SkillPrompt?.SkillId == Ganlu && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("program-action") == "select-owned-cards");
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static UseProgramSkillCommand Use(GameEngine game, int first, int second) =>
        new(Owner, Ganlu, Activation, [], [first, second], game.Revision, P(game)!.PromptId);

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restoration retains the original equipment batch, discard draft and all four seat views.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry, int Equipment) StartWithEquipment(string definition, int handSize)
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart,
            index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, handSize);
        var equipment = View(probe, Owner).Hand[0].Id;
        stock[equipment - 1] = new(definition, Suit.Club, 1);
        var (game, registry) = Start(stock, handSize);
        var equip = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == equipment);
        Accept(game, new PlayCardCommand(Owner, equipment, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        var player = View(game, Owner);
        Require(player.Equipment.Single().Id == equipment && View(game, Peer).Equipment.Count == 0 &&
            player.MaxHp - player.Hp == 1 && player.Hand.Count == handSize - 1,
            "The fixed test enters Play with one equipped physical card, one lost HP and the intended hand size.");
        return (game, registry, equipment);
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int handSize)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, handSize));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } prompt)
        {
            Accept(game, new SelectGeneralCommand(prompt.PlayerSeat, Generals[prompt.PlayerSeat], game.Revision, prompt.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, OwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int handSize) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-ganlu", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new InitialHpBuilder(builder), General);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            if (stock.Any(card => card.CardDefinitionId == Lion))
                builder.AddCard(new(Lion, "白银狮子", "装备牌", "原生白银狮子", CardKind.SilverLion));
            builder.AddDeck(new(Deck, "甘露回归牌堆", handSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "甘露回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class InitialHpBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general with { InitialHp = 2 });
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
