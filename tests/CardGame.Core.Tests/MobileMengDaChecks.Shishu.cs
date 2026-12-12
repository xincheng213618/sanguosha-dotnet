using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileMengDaChecks
{
    internal static void ShishuSnatch()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, 0);
        var taken = Hand(probe, 1)[0];
        stock[hand[0] - 1] = new("standard:snatch", Suit.Spade, 3);
        stock[hand[1] - 1] = new("standard:duel", Suit.Spade, 1);
        stock[hand[2] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock);
        Play(game, 0, hand[2]);
        AtPlay(game, 0);
        Accept(game, new PlayCardCommand(0, hand[0], [1], game.Revision, P(game)!.PromptId, CardKind.Snatch)
            { TargetHandSlot = 0 });
        var menu = CheckShishuChoices(game, [taken], [hand[1], hand[2]]);
        Require(game.CardMovements.Any(m => m.CardId == taken && m.From == CardLocation.Hand(1) &&
                    m.To == CardLocation.Processing && m.Reason == CardMoveReasons.Snatch) &&
                game.CardMovements.Any(m => m.CardId == taken && m.From == CardLocation.Processing &&
                    m.To == CardLocation.Hand(0) && m.Reason == CardMoveReasons.SnatchFinished),
            "Snatch preserves the former owner through Processing and finishes delivery before Shishu.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(1, menu.PromptId, menu.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision && P(game)!.PromptId == menu.PromptId,
            "Meng Da cannot answer the recipient's private choice.");

        var discard = Cold(game, registry);
        Answer(discard, c => c.Parameters.GetValueOrDefault("program-action") == "received-discard");
        AtPlay(discard, 0);
        Require(!Hand(discard, 0).Contains(taken) && Hand(discard, 0).Contains(hand[3]) &&
            View(discard, 0).Equipment.Single().Id == hand[2] &&
            discard.CardMovements.Count(m => m.CardId == taken && m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile) == 1,
            "Discarding removes only the newly acquired Dodge and preserves a previous copy.");
        ReplayAll(discard, registry);

        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 0);
        Require(Hand(game, 0).Contains(taken) && Hand(game, 1).Contains(hand[2]) &&
            game.CardMovements.Any(m => m.CardId == hand[2] &&
                m.From == CardLocation.Equipment(0) && m.To == CardLocation.Hand(1)) &&
            game.Events.Count(e => e.Payload is NativeCardsGivenEvent { Giver: 0, Recipient: 1, Count: 1 }) == 1,
            "Returning an equipped card is one native gift. The actor keeps the original gain.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void ShishuBatch()
    {
        var stock = Stock();
        var (probe, _) = StartShishuBatch(stock);
        var original = Hand(probe, 0);
        var gained = Hand(probe, 1);
        stock[original[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[original[1] - 1] = stock[gained[0] - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = StartShishuBatch(stock);

        var offTurn = Cold(game, registry);
        Skip(offTurn);
        AtPlay(offTurn, 0);
        EndToNext(offTurn, 0);
        AtPlay(offTurn, 1);
        Accept(offTurn, new UseProgramSkillCommand(1, "classic:rende", "give-and-heal-after-two",
            [gained[0]], [2], offTurn.Revision, P(offTurn)!.PromptId));
        AtPlay(offTurn, 1);
        Require(Hand(offTurn, 2).Contains(gained[0]) && !offTurn.Events.Any(e =>
                e.Payload is ProgramBindingStartedEvent { SkillId: Shishu }),
            "A player receiving a card on its giver's turn keeps it without Shishu.");
        ReplayAll(offTurn, registry);

        TakeHand(game);
        CheckShishuChoices(game, gained, [original[0]]);
        var discard = Cold(game, registry);
        Answer(discard, c => c.Parameters.GetValueOrDefault("program-action") == "received-discard");
        VerifyBatchDiscard(discard, registry);
        Answer(game, c => c.Cards.SequenceEqual([original[0]]));
        AtPlay(game, 0);
        Require(Hand(game, 1).SequenceEqual([original[0]]) && gained.All(Hand(game, 0).Contains),
            "A mixed Basic and Trick gift permits only the Equipment return and preserves all gains.");
        ReplayAll(game, registry);

        stock[gained[1] - 1] = new("standard:crossbow", Suit.Club, 1);
        var (forced, forcedRegistry) = StartShishuBatch(stock);
        TakeHand(forced);
        VerifyBatchDiscard(forced, forcedRegistry);

        static void TakeHand(GameEngine game)
        {
            Activate(game);
            Next(game);
            Answer(game, c => c.Targets.SequenceEqual([1]));
            Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "ol:luelve" },
                "The smaller hand's owner chooses whether to give it to Liang Xing.");
            Answer(game, c => c.Parameters.GetValueOrDefault("option-id") == "give-hand");
        }

        void VerifyBatchDiscard(GameEngine branch, ContentRegistry content)
        {
            AtPlay(branch, 0);
            var paid = branch.CardMovements.Where(m => m.From == CardLocation.Hand(0) &&
                m.To == CardLocation.DiscardPile).ToArray();
            Require(Hand(branch, 0).Order().SequenceEqual(original.Order()) && Hand(branch, 1).Length == 0 &&
                paid.Select(m => m.CardId).Order().SequenceEqual(gained.Order()) &&
                paid.Select(m => m.BatchId).Distinct().Count() == 1 &&
                branch.Events.Count(e => e.Payload is NativeCardsGivenEvent { Giver: 1, Recipient: 0, Count: 3 }) == 1,
                "The whole acquired batch goes to discard once. A three-category batch admits no alternative.");
            ReplayAll(Cold(branch, content), content);
        }
    }

    private static PendingDecision CheckShishuChoices(GameEngine game, int[] gained, int[] eligible)
    {
        var menu = Next(game);
        Require(menu is { PlayerSeat: 0, Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: Shishu } &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            $"Only the actual recipient chooses a Shishu payment. Got {menu.Kind} {menu.PlayerSeat} {menu.SkillPrompt?.SkillId}.");
        var gifts = menu.Choices.Where(c => c.Parameters.GetValueOrDefault("program-action") == "received-give").ToArray();
        Require(menu.Choices.Count == eligible.Length + 1 &&
            menu.Choices.Single(c => c.Parameters.GetValueOrDefault("program-action") == "received-discard")
                .Cards.Order().SequenceEqual(gained.Order()) &&
            gifts.Select(c => c.Cards.Single()).Order().SequenceEqual(eligible.Order()),
            "The recipient may discard exactly the delivered cards or return one card of a category absent from the batch.");
        return menu;
    }

    private static (GameEngine Game, ContentRegistry Registry) StartShishuBatch(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new ShishuBatchFixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = ShishuBatchFixture.ModeId, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, ShishuBatchFixture.Generals[setup.PlayerSeat],
                game.Revision, setup.PromptId));
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: "ol:luelve" },
            "Liang Xing can take a real smaller hand at Play start.");
        return (game, registry);
    }

    private sealed class ShishuBatchFixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        internal const string ModeId = "identity:classic-meng-da-batch";
        internal static readonly string[] Generals =
            ["ol:liang-xing", "fixture:shishu-giver", "fixture:shishu-peer-2", "fixture:shishu-peer-3"];
        public PackageManifest Manifest { get; } = new("fixture-meng-da-batch", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Generals[0], "classic:liu-bei");
            builder.AddGeneral(new(Generals[1], "恃术测试", "", Shishu, "qun", 4, ["classic:rende"]));
            foreach (var id in Generals.Skip(2))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            const string deck = "fixture:shishu-batch-deck";
            builder.AddDeck(new(deck, "恃术实牌", 3, 2, []) { PhysicalCards = stock });
            builder.AddMode(new(ModeId, "恃术给牌", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
