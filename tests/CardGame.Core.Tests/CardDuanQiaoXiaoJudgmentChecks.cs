using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardDuanQiaoXiaoJudgmentChecks
{
    private const string General = "card:duan-qiao-xiao", Skill = "card:huayi", Red = "card:huayi-red", Black = "card:huayi-black";
    private const string JudgmentReason = "skill.card.huayi", Mode = "identity:classic-card-huayi", Deck = "fixture:card-huayi-deck";
    private const int Owner = 0, Attacker = 1;
    private static readonly string[] Generals = [General, "fixture:huayi-attacker", "fixture:huayi-peer-a", "fixture:huayi-peer-b"];

    public static void JudgmentGrantsOneBranchUntilNextOwnActualStart()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General].SkillIds.SequenceEqual([Skill, "card:caizhuang"]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The standard eight-player draft registers the playable general with both original skills.");
        var draft = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 8, HumanSeat = Owner,
            HumanRole = Role.Lord, ModeId = "identity:classic-8", UseInteractiveSetup = true, AdvanceAfterHumanCommands = false }, standard);
        Accept(draft, new StartGameCommand());
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(General), "The public full roster offers Duan Qiao Xiao.");
        Accept(draft, new SelectGeneralCommand(Owner, General, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: General }),
            "The classic identity roster accepts her exact general ID.");

        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Diamond, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var incoming = probe.CreateSnapshot(Attacker).Players[Attacker].Hand;
        var wine = incoming[0].Id;
        var slash = incoming[1].Id;
        var reserved = probe.CreateCardZoneDiagnostics().Where(card => card.Location == CardLocation.DrawPile)
            .OrderByDescending(card => card.ZoneIndex).Take(4).Select(card => card.CardId).ToArray();
        stock[wine - 1] = new("standard:alcohol", Suit.Heart, 8);
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);

        Verify(Suit.Heart, Red, [1, 1, 1]);
        Verify(Suit.Spade, Black, [2]);

        void Verify(Suit suit, string branch, int[] rewards)
        {
            stock[reserved[0] - 1] = new("standard:peach", suit, 2);
            var (game, registry) = Start(stock);
            var pastSetupMovements = game.CardMovements.Count;
            EndPlay(game, Owner);
            Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill });
            Require(!Facts<TurnEndedEvent>(game).Any() && !Facts<JudgmentResolvedEvent>(game).Any(),
                "The optional judgment is offered during the owner's Ending phase before either outcome is known.");
            game = Cold(game, registry);
            Activate(game);
            Reach(game, prompt => IsPlay(prompt, Attacker));
            var judgment = Facts<JudgmentResolvedEvent>(game).Single(item => item.Reason == JudgmentReason);
            var grant = Facts<ProgramTurnSkillsGrantedEvent>(game).Single(item => item.SkillId == Skill);
            Require(judgment.TargetSeat == Owner && judgment.CardId == reserved[0] && judgment.Suit == suit &&
                game.CardMovements.Count(move => move.CardId == reserved[0] && move.To == CardLocation.DiscardPile) == 1 &&
                grant.OwnerSeat == Owner && grant.GrantedSkillIds.SequenceEqual([branch]) && grant.RecipientSeat == Owner &&
                grant.NextActualTurnStartExpiry is { GrantedTurnNumber: 1, GrantedTurnOwnerSeat: Owner, RecipientSeat: Owner } &&
                !Facts<CardsDrawnEvent>(game).Any(),
                "The final public judgment is discarded once, grants only its matching timed branch and gives no own turn-end draw.");
            game = Cold(game, registry);

            var oldHp = game.CreateSnapshot(Owner).Players[Owner].Hp;
            Play(game, Attacker, wine, LegalActionKind.Alcohol);
            Reach(game, prompt => IsPlay(prompt, Attacker));
            Play(game, Attacker, slash, LegalActionKind.Slash, [Owner]);
            Reach(game, prompt => IsPlay(prompt, Attacker));
            Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 2 } &&
                game.CreateSnapshot(Owner).Players[Owner].Hp == oldHp - 2 &&
                Facts<CardsDrawnEvent>(game).Where(item => item.PlayerSeat == Owner).Select(item => item.Count)
                    .SequenceEqual(branch == Black ? [2] : Array.Empty<int>()),
                "Black draws two once for an actual two-point damage event, while the red branch stays idle during damage.");

            for (var seat = Attacker; seat < game.PlayerCount; seat++)
            {
                EndPlay(game, seat);
                var next = (seat + 1) % game.PlayerCount;
                Reach(game, prompt => IsPlay(prompt, next));
                var ownerDraws = Facts<CardsDrawnEvent>(game).Where(item => item.PlayerSeat == Owner).Select(item => item.Count);
                Require(ownerDraws.SequenceEqual(branch == Red ? rewards.Take(seat) : rewards),
                    "Red pays one after each finished foreign turn, and black never pays at turn end.");
            }

            var cutoff = Facts<ProgramNextActualTurnStartSkillGrantExpiredEvent>(game).Single(item => item.Grant.SkillId == branch);
            Require(cutoff is { TurnNumber: 5, TurnOwnerSeat: Owner, RecipientSeat: Owner } && cutoff.Grant.SourceId == grant.GrantSourceId &&
                game.CardMovements.Skip(pastSetupMovements).Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner))
                    .Select(move => move.CardId).SequenceEqual(reserved.Skip(1).Take(rewards.Sum())),
                "The original timed grant expires at the owner's next actual start and rewards use the exact next deck entities.");
            AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
        }
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static void Play(GameEngine game, int seat, int card, LegalActionKind kind, int[]? targets = null)
    {
        var action = game.GetLegalActions(seat).Single(item => item.Kind == kind && item.CardId == card && item.ConversionSource is null &&
            (targets is null || item.TargetSeats.SequenceEqual(targets)));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, replay);
        return replay;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Cold replay preserves the settlement, exact movements and all four seat views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => IsPlay(prompt, Owner));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-huayi", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "华衣判定测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "华衣判定回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
