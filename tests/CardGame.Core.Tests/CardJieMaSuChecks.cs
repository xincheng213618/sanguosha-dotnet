using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Lan;
using static BoundaryLiDianChecks;

internal static class CardJieMaSuChecks
{
    private const string General = "card:jie-ma-su", Sanyao = "card:jie-sanyao", Zhiman = "classic:zhiman";
    private const string Activation = "discard-and-damage";
    private const string Mode = "identity:classic-card-jie-ma-su", Deck = "fixture:card-jie-ma-su-deck";
    private const string FixtureLion = "fixture:card-jie-ma-su-silver-lion";
    private const int Owner = 0, First = 1, Second = 2, Lower = 3;
    private static readonly string[] Generals = [General, "fixture:jie-ma-su-first", "fixture:jie-ma-su-second", "fixture:jie-ma-su-lower"];

    public static void SanyaoPaysExactCardsAndHitsTiedHighestOtherSeats()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "shu", BaseHp: 3 } general &&
            general.SkillIds.Contains(Sanyao) && standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The independent Shu three-HP edition is registered in the classic identity draft.");
        var stock = Stock();
        var (probe, _) = Start(stock);
        var armor = View(probe, Owner).Hand[0].Id;
        stock[armor - 1] = new(FixtureLion, Suit.Club, 1);
        var (game, registry) = Start(stock);
        var equip = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == armor);
        Accept(game, new PlayCardCommand(Owner, armor, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        var initialHp = View(game, Owner).Hp;
        var hand = View(game, Owner).Hand[0].Id;
        var legal = game.GetLegalActions(Owner).Single(IsSanyao);
        Require(initialHp == View(game, First).Hp && initialHp == View(game, Second).Hp &&
            legal.SelectableTargetSeats.Order().SequenceEqual([First, Second]) &&
            legal.SelectableCardIds.Contains(armor) && legal.SelectableCardIds.Contains(hand) &&
            legal is { SelectedCardCountMatchesTargets: true, MaxCardCount: 2, MaxTargetCount: 2,
                ProgramAiHint: { TargetDamage: 1, DiscardsSelected: true } },
            "The actual tied maxima cap both input counts, allow Hand and Equipment, and publish one damage per target.");
        Reject(game, [hand], [Owner]);
        Reject(game, [hand], [Lower]);
        Reject(game, [hand], [First, Second]);
        Reject(game, [armor, hand], [First]);
        Reject(game, [hand, hand], [First, Second]);
        var roomAction = LanActions.Describe(game, Owner).Single(action => action.SelectedCardCountMatchesTargets);
        var roomInput = new RoomInput(Guid.Empty, game.Revision, P(game)!.PromptId.Value,
            roomAction.Id, [armor, hand], [First, Second]);
        try
        {
            _ = LanActions.CreateCommand(game, Owner, roomInput with { TargetSeats = [First] });
            throw new InvalidOperationException("The room host accepted an unequal draft.");
        }
        catch (RoomException error) when (error.StatusCode == 400) { }

        var start = game.CardMovements.Count;
        Accept(game, LanActions.CreateCommand(game, Owner, roomInput));
        Reach(game, IsZhimanOffer);
        var paid = game.CardMovements.Skip(start).Where(move => move.To == CardLocation.DiscardPile).ToArray();
        Require(paid.Select(move => move.CardId).Order().SequenceEqual(new[] { armor, hand }.Order()) &&
            paid.All(move => move.Reason.Value == "skill-program.card:jie-sanyao.DiscardSelected") &&
            paid.Single(move => move.CardId == armor).From == CardLocation.Equipment(Owner) &&
            paid.Single(move => move.CardId == hand).From == CardLocation.Hand(Owner) &&
            View(game, Owner).Hp == initialHp + 1 && !Facts<DamageAppliedEvent>(game).Any(),
            "Both exact costs settle before damage, including the armor recovery that changes the current maximum.");

        game = Cold(game, registry);
        Skip(game);
        Reach(game, IsZhimanOffer);
        Skip(game);
        Reach(game, OwnerPlay);
        var hits = Facts<DamageAppliedEvent>(game).ToArray();
        Require(hits.Length == 2 && hits.Select(fact => fact.TargetSeat).Order().SequenceEqual([First, Second]) &&
            hits.All(fact => fact is { SourceSeat: Owner, Amount: 1 }) &&
            View(game, Lower).Hp == 2 && View(game, Owner).Hp == initialHp + 1,
            "The original two targets each take one native damage even after paying changes the highest HP seat.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (soleMaximum, _) = Start(stock, ownerInitialHp: 3);
        Require(View(soleMaximum, Owner).Hp > View(soleMaximum, First).Hp &&
            !soleMaximum.GetLegalActions(Owner).Any(IsSanyao),
            "The owner's unique current maximum prevents an activation against the next-highest opponent.");
    }

    public static void ZhimanPreventsSanyaoDamageAndTakesActualZoneCard()
    {
        var (game, registry) = Start(Stock());
        var payment = View(game, Owner).Hand[0].Id;
        var victim = View(game, First);
        var targetCards = victim.Hand.Select(card => card.Id).ToHashSet();
        Accept(game, Use(game, [payment], [First]));
        Reach(game, IsZhimanOffer);
        Require(P(game) is { IsPrivate: true, PlayerSeat: Owner } &&
            new[] { First, Second, Lower }.All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The optional prevention and its real damage parent pause privately at the skill owner.");
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Zhiman && prompt.Choices.Any(IsMoveChoice));
        Require(P(game)!.Choices.Where(IsMoveChoice).All(choice => choice.Cards.Count == 0),
            "Choosing the victim's Hand card preserves its hidden identities.");
        game = Cold(game, registry);
        Answer(game, IsMoveChoice);
        Reach(game, OwnerPlay);
        var received = game.CardMovements.Where(move => move.From == CardLocation.Hand(First) &&
            move.To == CardLocation.Hand(Owner)).ToArray();
        Require(received is [{ CardId: var cardId }] && targetCards.Contains(cardId) &&
            View(game, Owner).Hand.Any(card => card.Id == cardId) && View(game, First).Hp == victim.Hp &&
            !Facts<DamageAppliedEvent>(game).Any(),
            "Zhiman prevents the original damage and moves one actual victim Hand entity to its owner.");
        Require(View(game, First).Hp == View(game, Owner).Hp && !game.GetLegalActions(Owner).Any(IsSanyao),
            "Sanyao is consumed for the phase while another valid highest-HP choice remains.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static UseProgramSkillCommand Use(GameEngine game, IReadOnlyList<int> cards, IReadOnlyList<int> targets) =>
        new(Owner, Sanyao, Activation, cards, targets, game.Revision, P(game)!.PromptId);

    private static void Reject(GameEngine game, IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        var prompt = P(game)!.PromptId;
        Require(!game.Submit(Use(game, cards, targets)).Accepted && P(game)?.PromptId == prompt,
            "Invalid costs or targets cannot enter the paid rules path.");
    }

    private static bool IsSanyao(LegalAction action) => action.ProgramSkillId == Sanyao && action.ProgramActivationId == Activation;
    private static bool IsMoveChoice(PromptChoice choice) =>
        choice.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card";
    private static bool IsZhimanOffer(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Zhiman &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 44)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Checkpoint restore and accepted-command replay retain exact movements and every seat's view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int ownerInitialHp = 2)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, ownerInitialHp));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Second, Lower], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, OwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int ownerInitialHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-jie-ma-su", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new InitialHpBuilder(builder, ownerInitialHp), General, "classic:ma-su");
            builder.AddGeneral(new(Generals[First], Generals[First], "", "standard:none", "qun", 4) { InitialHp = 3 });
            builder.AddGeneral(new(Generals[Second], Generals[Second], "", "standard:none", "qun", 4) { InitialHp = 3 });
            builder.AddGeneral(new(Generals[Lower], Generals[Lower], "", "standard:none", "qun", 4) { InitialHp = 2 });
            if (stock.Any(card => card.CardDefinitionId == FixtureLion))
                builder.AddCard(new(FixtureLion, "白银狮子", "装备牌", "原生白银狮子", CardKind.SilverLion));
            builder.AddDeck(new(Deck, "界马谡回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界马谡回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class InitialHpBuilder(IContentRegistryBuilder builder, int hp) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { InitialHp = hp }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
