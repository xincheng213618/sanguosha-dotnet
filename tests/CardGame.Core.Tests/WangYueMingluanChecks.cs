using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class WangYueMingluanChecks
{
    private const string Hero = "card:wang-yue", Skill = "card:mingluan";
    private const string Mode = "identity:classic-mingluan-fixture";
    private static readonly string[] Generals = [Hero, "fixture:mingluan-one", "fixture:mingluan-two", "fixture:mingluan-three"];

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 40).ToArray();
        var (probe, _) = Start(stock);
        var weapon = View(probe, 0).Hand[0].Id;
        var ownPeach = View(probe, 0).Hand[1].Id;
        var otherPeach = View(probe, 1).Hand[0].Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[ownPeach - 1] = new("standard:peach", Suit.Heart, 7);
        // A black first use keeps the other player's recovery independent of Huguan.
        stock[otherPeach - 1] = new("standard:peach", Suit.Spade, 8);
        var (game, registry) = Start(stock);
        Play(game, 0, weapon);
        Play(game, 0, ownPeach);
        Require(View(game, 0).Hp == View(game, 0).MaxHp && View(game, 0).HandCount == 3,
            "Wang Yue recovered during her own turn and kept three hand cards and one equipment.");
        End(game, 0);
        NextPlay(game, 1);

        var noRecovery = Cold(game, registry);
        End(noRecovery, 1);
        NextPlay(noRecovery, 2);
        Require(View(noRecovery, 1).Hp == 3,
            "The prior turn's recovery and a currently wounded player cannot enable Mingluan.");

        Play(game, 1, otherPeach);
        Require(View(game, 1) is { Hp: 4, HandCount: 4 }, "The current player recovered and has four hand cards.");
        game = Cold(game, registry);
        End(game, 1);
        Reach(game, p => p is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } && p.Choices.Any(c => Action(c) == "activate"));
        var declined = Cold(game, registry);
        Skip(declined);
        NextPlay(declined, 2);
        Require(View(declined, 0).HandCount == 3 && View(declined, 0).Equipment.Any(c => c.Id == weapon),
            "Declining Mingluan pays nothing and draws nothing.");

        Activate(game);
        Reach(game, IsPayment);
        Require(!P(game)!.Choices.Any(c => Action(c) == "finish-owned-cards") &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "A positive discard is required and only Wang Yue can inspect the payment choices.");
        var original = View(game, 0).Hand.Select(c => c.Id).ToArray();
        var start = game.CardMovements.Count;
        Pick(game, weapon);
        Reach(game, IsPayment);
        Require(game.CardMovements.Count == start && P(game)!.Choices.Any(c => Action(c) == "finish-owned-cards") &&
            !P(game)!.ValidCardIds.Contains(weapon), "A draft may finish after one selection without moving a card twice.");

        var capped = Cold(game, registry);
        Answer(capped, c => Action(c) == "finish-owned-cards");
        NextPlay(capped, 2);
        CheckMovement(capped, start, [weapon], 2);
        Require(View(capped, 0).HandCount == 5 && View(capped, 0).Equipment.Count == 0,
            "Discarding equipment leaves three hand cards, so Mingluan draws only two of the possible four.");
        End(capped, 2);
        NextPlay(capped, 3);
        _ = Cold(capped, registry);

        game = Cold(game, registry);
        foreach (var id in original)
        {
            Reach(game, IsPayment);
            Pick(game, id);
        }
        NextPlay(game, 2);
        CheckMovement(game, start, [weapon, .. original], 4);
        Require(View(game, 0).HandCount == 4 && View(game, 0).Hand.All(c => !original.Contains(c.Id)),
            "After paying every card, the current player's four cards limit the draw below five.");
        _ = Cold(game, registry);
    }

    private static void CheckMovement(GameEngine game, int start, int[] payment, int drawCount)
    {
        var moves = game.CardMovements.Skip(start).ToArray();
        var paid = moves.Where(m => m.From.OwnerSeat == 0 && m.To == CardLocation.DiscardPile).ToArray();
        var drawn = moves.Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(0)).ToArray();
        Require(paid.Select(m => m.CardId).Order().SequenceEqual(payment.Order()) &&
            paid.Select(m => m.BatchId).Distinct().Count() == 1 &&
            drawn.Length == drawCount && drawn.All(m => m.Sequence > paid.Max(p => p.Sequence)),
            "The complete selected payment moves once, before the native draw.");
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static string? Action(PromptChoice c) => c.Parameters.GetValueOrDefault("program-action");
    private static bool IsPayment(PendingDecision p) =>
        p.PlayerSeat == 0 && p.SkillPrompt?.SkillId == Skill && p.Choices.Any(c => Action(c) == "select-owned-cards");
    private static void Pick(GameEngine game, int id) =>
        Answer(game, c => Action(c) == "select-owned-cards" && c.Cards.SequenceEqual([id]));
    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void NextPlay(GameEngine game, int seat)
    {
        Reach(game, _ => true);
        Require(P(game) is { Kind: DecisionKind.PlayCard } prompt && prompt.PlayerSeat == seat,
            $"Expected seat {seat}'s next play decision, got {P(game)?.Prompt}.");
    }

    private static void Play(GameEngine game, int seat, int cardId)
    {
        var action = game.GetLegalActions(seat).Single(a => a.CardId == cardId);
        Accept(game, new PlayCardCommand(seat, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId));
        NextPlay(game, seat);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
            "Cold replay preserves paid cards, private selections and every seat's visible state.");
        return copy;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } p)
        {
            Accept(game, new SelectGeneralCommand(p.PlayerSeat, Generals[p.PlayerSeat], game.Revision, p.PromptId));
            Reach(game, _ => true);
        }
        NextPlay(game, 0);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mingluan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new WoundedOwner(builder), Hero);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4) { InitialHp = 3 });
            const string deck = "fixture:mingluan-deck";
            builder.AddDeck(new(deck, "鸣鸾实牌", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "鸣鸾结束阶段", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WoundedOwner(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general with { InitialHp = 2 });
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
