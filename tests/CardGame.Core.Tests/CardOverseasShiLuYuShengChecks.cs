using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOverseasShiLuYuShengChecks
{
    private const string Overseas = "card:overseas-shi-lu-yu-sheng", Mobile = "mobile:shi-lu-yu-sheng";
    private const string Elite = "card:elite-i-shi-lu-yu-sheng", EliteRunwei = "card:elite-i-shi-runwei";
    private const string OverseasGuard = "card:overseas-shi-shuanghuai", MobileGuard = "mobile:shi-shuanghuai";
    private const string Mode = "identity:classic-fixture-shuanghuai", Deck = "fixture:shuanghuai-deck";
    private const int Owner = 0, First = 1, Middle = 2, Last = 3;
    private static readonly string[] Peers = ["fixture:shuanghuai-first", "fixture:shuanghuai-middle", "fixture:shuanghuai-last"];

    public static void EliteRunweiCapsRevealAndRenewsOnce()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(Elite) &&
                classic.Generals[Elite] is { CharacterId: "character:lu-yu-sheng", FactionId: "wu", BaseHp: 3 } hero &&
                hero.SkillIds.SequenceEqual([EliteRunwei, MobileGuard]),
            "Elite I uses the three-card Runwei and shares the mobile Shuanghuai binding.");

        var stock = Enumerable.Range(0, 36).Select(index => new ContentDeckPhysicalCard("standard:crossbow", Suit.Heart, index % 13 + 1)).ToArray();
        var (game, registry) = Start(Elite, stock);
        var original = View(game, Owner).Hand[0].Id;
        BeginRunwei(game, EliteRunwei, 3);
        var prompt = P(game)!;
        var revision = game.Revision;
        var invalid = new ChoiceId($"shi-lu-yu-sheng.{Frame(game).Id}.n4");
        Require(!game.Submit(new AnswerPromptCommand(Owner, prompt.PromptId, invalid, revision)).Accepted &&
                game.Revision == revision && P(game)!.PromptId == prompt.PromptId,
            "Elite I rejects an unpublished fourth card without advancing the reveal.");
        ChooseRunweiCount(game, "1", First);
        Require(Facts<MobileShiRunweiGrantIssuedEvent>(game).Single() is
                { Source.SkillId: EliteRunwei, TargetSeat: First, GainedCount: 1 } &&
                !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == EliteRunwei),
            "The first real grant spends the activation and sets the renewal cost to one.");

        Equip(game, original);
        Require(Facts<MobileShiRunweiDebtRefundedEvent>(game).Single() is
                { Source.SkillId: EliteRunwei, Required: 1, Counted: 1 },
            "The owner's next hand loss renews the same edition's activation.");
        BeginRunwei(game, EliteRunwei, 3);
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        game = restored;
        ChooseRunweiCount(game, "3", Owner, excluded: First);
        var granted = Facts<MobileShiRunweiCardGrantedEvent>(game).Where(e => e.TargetSeat == Owner).Select(e => e.CardId).ToArray();
        Require(granted.Length == 3 && Facts<MobileShiRunweiGrantIssuedEvent>(game).Last() is
                { Source.SkillId: EliteRunwei, RevealedCount: 3, GainedCount: 3 },
            "The renewed reveal grants all three red cards to the new recipient.");
        Equip(game, granted[0]);
        Require(Facts<MobileShiRunweiDebtRefundedEvent>(game).Count() == 1 &&
                !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == EliteRunwei),
            "More losses cannot open a third Runwei in the same Play phase.");
        EndPlay(game, Owner, First);
        Require(Facts<MobileShiRunweiPhaseEndDiscardedEvent>(game).Single() is
                { Source.SkillId: EliteRunwei, DiscardedCount: 2, LeftHandCount: 1 } &&
                View(game, Owner).Equipment.Any(card => card.Id == granted[0]) &&
                granted.Skip(1).All(id => game.CardMovements.Any(move => move.CardId == id &&
                    move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile &&
                    move.Reason.Value == $"skill-program.{EliteRunwei}.phase-end")),
            "Phase end discards only Runwei cards still in the owner's hand.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (mobile, _) = Start(Mobile, stock);
        BeginRunwei(mobile, "mobile:shi-runwei", 5);
        ChooseRunweiCount(mobile, "5", First);
        Require(Facts<MobileShiRunweiGrantIssuedEvent>(mobile).Single() is { RevealedCount: 5, GainedCount: 5 },
            "The mobile edition keeps its five-card reveal and grant.");
    }

    private static void BeginRunwei(GameEngine game, string skill, int limit)
    {
        Accept(game, new UseProgramSkillCommand(Owner, skill, "reveal-grant", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == skill && prompt.Choices.Any(c => c.Parameters.ContainsKey("count")));
        Require(P(game)!.Choices.Select(c => c.Parameters["count"]).SequenceEqual(Enumerable.Range(1, limit).Select(n => n.ToString())),
            "The published counts must match the active Runwei edition.");
    }

    private static void ChooseRunweiCount(GameEngine game, string count, int target, int? excluded = null)
    {
        Answer(game, c => c.Parameters.GetValueOrDefault("count") == count);
        Reach(game, prompt => prompt.Choices.Any(c => c.Parameters.GetValueOrDefault("branch") == "target"));
        if (excluded is { } seat)
            Require(!P(game)!.Choices.Any(c => c.Targets.Contains(seat)), "The previous recipient cannot be chosen again.");
        Answer(game, c => c.Targets.SequenceEqual([target]));
        Settle(game);
    }

    private static void Equip(GameEngine game, int card)
    {
        var action = game.GetLegalActions(Owner).Single(entry => entry.Kind == LegalActionKind.Equip && entry.CardId == card);
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
        Settle(game);
    }

    public static void ShuanghuaiGuardsSelfAndRepeatsDrawsCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(pool.Contains(Overseas) && pool.Contains(Mobile) &&
                classic.Generals[Overseas] is { CharacterId: "character:lu-yu-sheng", FactionId: "wu", BaseHp: 3 } hero &&
                hero.SkillIds.Contains(OverseasGuard) && classic.Generals[Mobile].SkillIds.Contains(MobileGuard),
            "The two Shuanghuai bindings belong to independent characters in the classic identity pool.");

        CheckOverseas();
        CheckMobile();
    }

    private static void CheckOverseas()
    {
        var (game, registry, firstSlash, duel, _, lastSlash) = Start(Overseas);
        EndPlay(game, Owner, First);
        var firstTurn = game.State.TurnNumber;
        var startingHp = View(game, Owner).Hp;

        StartSlash(game, First, firstSlash, Owner);
        game = TakeGuardCold(game, registry, First, Owner, OverseasGuard);
        var firstGuard = Facts<MobileShiShuanghuaiGuardIssuedEvent>(game).Single();
        Require(firstGuard is { VictimSeat: Owner, SameAsLast: false, Option: "prevent" } &&
                firstGuard.Source.SkillId == OverseasGuard && firstGuard.ActualTurn == firstTurn &&
                Facts<MobileShiShuanghuaiHpPaidEvent>(game).Single() == new MobileShiShuanghuaiHpPaidEvent(firstGuard.FrameId, Owner, startingHp, startingHp - 1) &&
                !Facts<DamageAppliedEvent>(game).Any() && View(game, Owner).Hp == startingHp - 1,
            "The original Slash is prevented; the first Shuanghuai pays its separate one-point HP loss.");

        Play(game, First, duel, LegalActionKind.Duel, Owner);
        Reach(game, prompt => IsPlay(prompt, First) || IsGuard(prompt, OverseasGuard));
        var duelUse = Facts<CardUseFinishedEvent>(game).Single(entry => entry.CardId == duel);
        Require(IsPlay(P(game)!, First) && game.State.TurnNumber == firstTurn &&
                Facts<MobileShiShuanghuaiGuardIssuedEvent>(game).Count() == 1 &&
                Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: First, TargetSeat: Owner, Amount: 1 } hit &&
                hit.SourceCardUseResolutionId == duelUse.ResolutionId && View(game, Owner).Hp == startingHp - 2,
            "A second real damage attempt in the same actual turn bypasses the exhausted Shuanghuai quota.");

        EndPlay(game, First, Middle);
        EndPlay(game, Middle, Last);
        var lastTurn = game.State.TurnNumber;
        var startHand = View(game, Owner).Hand.Count;
        var movementStart = game.CardMovements.Count;
        StartSlash(game, Last, lastSlash, Owner);
        game = TakeGuardCold(game, registry, Last, Owner, OverseasGuard);
        var repeatedGuard = Facts<MobileShiShuanghuaiGuardIssuedEvent>(game).Last();
        var drawMoves = game.CardMovements.Skip(movementStart).Where(move =>
            move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner) &&
            move.Reason.Value == "skill-program.mobile:shi-shuanghuai.draw").ToArray();
        Require(repeatedGuard is { VictimSeat: Owner, SameAsLast: true, Option: "prevent" } &&
                repeatedGuard.ActualTurn == lastTurn && lastTurn > firstTurn &&
                Facts<MobileShiShuanghuaiHpPaidEvent>(game).Count() == 1 && Facts<DamageAppliedEvent>(game).Count() == 1 &&
                Facts<MobileShiShuanghuaiDrawReturnedEvent>(game).Where(entry => entry.FrameId == repeatedGuard.FrameId)
                    .Select(entry => (entry.Cursor, entry.RecipientSeat, entry.ActualCount)).SequenceEqual([(0, Owner, 1), (1, Owner, 1)]) &&
                drawMoves.Length == 2 && drawMoves[0].CardId != drawMoves[1].CardId &&
                View(game, Owner).Hp == startingHp - 2 && View(game, Owner).Hand.Count == startHand + 2,
            "A later self guard prevents its own Slash and returns two ordered one-card drawings to the same recipient from distinct native draws.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckMobile()
    {
        var (game, registry, firstSlash, _, middleSlash, _) = Start(Mobile);
        var hp = View(game, Owner).Hp;
        EndPlay(game, Owner, First);
        StartSlash(game, First, firstSlash, Owner);
        Reach(game, prompt => IsPlay(prompt, First) || IsGuard(prompt, MobileGuard));
        Require(IsPlay(P(game)!, First) && Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: First, TargetSeat: Owner, Amount: 1 } &&
                !Facts<MobileShiShuanghuaiGuardIssuedEvent>(game).Any() && View(game, Owner).Hp == hp - 1,
            "Mobile Shuanghuai never offers to guard its own incoming Slash.");

        EndPlay(game, First, Middle);
        StartSlash(game, Middle, middleSlash, First);
        game = TakeGuardCold(game, registry, Middle, First, MobileGuard);
        Require(Facts<MobileShiShuanghuaiGuardIssuedEvent>(game).Single() is { VictimSeat: First, Source.SkillId: MobileGuard },
            "The original mobile edition still protects a distinct living neighbor at distance one.");
    }

    private static void StartSlash(GameEngine game, int actor, int card, int target)
    {
        Play(game, actor, card, LegalActionKind.Slash, target);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge } && prompt.PlayerSeat == target);
        Answer(game, choice => choice.Cards.Count == 0);
    }

    private static GameEngine TakeGuardCold(GameEngine game, ContentRegistry registry, int attacker, int target, string skill)
    {
        Reach(game, prompt => IsGuard(prompt, skill));
        var beforeDamage = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Last();
        Require(beforeDamage.SourceSeat == attacker && beforeDamage.TargetSeat == target && beforeDamage.Amount == 1,
            "The optional guard belongs to the original one-point native damage window.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        Activate(restored);
        Reach(restored, prompt => IsPlay(prompt, attacker));
        Require(Facts<ProgramDamagePreventedEvent>(restored).Count(entry => entry.FrameId == beforeDamage.Id &&
                entry.SkillId == skill && entry.OwnerSeat == Owner && entry.SourceSeat == attacker && entry.TargetSeat == target && entry.Amount == 1) == 1,
            "The restored guard prevents the same native damage window once.");
        return restored;
    }

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsGuard(PendingDecision prompt, string skill) => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill;
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind, int target)
    {
        var action = game.GetLegalActions(actor).Single(entry => entry.Kind == kind && entry.CardId == card && entry.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void EndPlay(GameEngine game, int actor, int next)
    {
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, next));
    }

    private static void AssertSame(GameEngine original, GameEngine restored) => Require(
        original.CardMovements.SequenceEqual(restored.CardMovements) &&
        Enumerable.Range(0, original.PlayerCount).All(seat => SnapshotJson.Serialize(original.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Save restore and accepted-command replay preserve exact movements and all four viewer projections.");

    private static (GameEngine Game, ContentRegistry Registry, int FirstSlash, int Duel, int MiddleSlash, int LastSlash) Start(string general)
    {
        var stock = Enumerable.Range(0, 36).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(general, stock);
        var first = View(probe, First).Hand[0].Id;
        var duel = View(probe, First).Hand[1].Id;
        var middle = View(probe, Middle).Hand[0].Id;
        var last = View(probe, Last).Hand[0].Id;
        stock[first - 1] = new("standard:slash", Suit.Club, 7);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 8);
        stock[middle - 1] = new("standard:slash", Suit.Club, 9);
        stock[last - 1] = new("standard:slash", Suit.Spade, 10);
        var (game, registry) = Start(general, stock);
        return (game, registry, first, duel, middle, last);
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, ContentDeckPhysicalCard[] stock)
    {
        string[] generals = [general, .. Peers];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 29, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Middle, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Require(IsPlay(P(game)!, Owner), "The fixture starts in Lu Yu Sheng's actual Play phase.");
        return (game, registry);
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shuanghuai", new(1, 0, 0), []);

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, generals[Owner], Mobile);
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wu", 4));
            builder.AddDeck(new(Deck, "霜怀测试牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "霜怀测试", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
