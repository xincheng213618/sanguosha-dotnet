using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardLuoTongDamageChecks
{
    private const string LuoTong = "card:luo-tong", Skill = "card:jinjian";
    private const string Mode = "identity:classic-card-luo-tong", Deck = "fixture:card-luo-tong-damage-deck";
    private const int Owner = 0, Rival = 1, Neighbor = 2;
    private static readonly string[] Generals = [LuoTong, "fixture:luo-tong-rival", "fixture:luo-tong-neighbor", "fixture:luo-tong-peer"];

    public static void MatchingDamageReversalsAndActualTurnResetReplayCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[LuoTong] is { CharacterId: "character:luo-tong", SkillId: Skill, BaseHp: 3 } &&
            standard.Generals[LuoTong].SkillIds.SequenceEqual([Skill, "card:renzheng"]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(LuoTong),
            "The three-HP Luo Tong and both skills are registered in the normal eight-seat classic roster.");

        var stock = Enumerable.Range(0, 28)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var outgoing = Opening(probe, Owner, 3);
        var incoming = Opening(probe, Rival, 2);
        foreach (var card in outgoing.Concat(incoming))
            stock[card - 1] = new("standard:duel", Suit.Diamond, 1);

        var (game, registry) = Start(stock);
        Settle(game);
        VerifyDuel(Owner, Rival, outgoing[0], damage: 2, optional: true);
        ColdRestore();
        VerifyDuel(Owner, Rival, outgoing[1], damage: 0, optional: false);
        VerifyDuel(Owner, Neighbor, outgoing[2], damage: 2, optional: true);

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Rival));
        Require(Facts<ProgramBooleanStateChangedEvent>(game).Where(e => e.SkillId == Skill)
            .Select(e => (e.StateId, e.Value)).SequenceEqual([
                ("outgoing-reversal", true), ("outgoing-reversal", false),
                ("outgoing-reversal", true), ("outgoing-reversal", false)]),
            "The unresolved outgoing reversal expires when the next actual turn begins.");

        VerifyDuel(Rival, Owner, incoming[0], damage: 0, optional: true);
        ColdRestore();
        VerifyDuel(Rival, Owner, incoming[1], damage: 2, optional: false);
        Require(Facts<ProgramBooleanStateChangedEvent>(game).Where(e => e.SkillId == Skill && e.StateId == "incoming-reversal")
            .Select(e => e.Value).SequenceEqual([true, false]),
            "Incoming damage uses its separate obligation and consumes it once.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void VerifyDuel(int actor, int target, int card, int damage, bool optional)
        {
            var hp = game.CreateSnapshot(target).Players[target].Hp;
            var action = game.GetLegalActions(actor).Single(candidate => candidate.Kind == LegalActionKind.Duel &&
                candidate.CardId == card && candidate.ConversionSource is null && candidate.TargetSeats.SequenceEqual([target]));
            Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
            if (optional)
            {
                Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill });
                Require(game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Last() is { Amount: 1 } original &&
                    original.SourceSeat == actor && original.TargetSeat == target,
                    "A real Duel's original one-point damage offers the appropriate optional change.");
                Activate(game);
            }

            Reach(game, prompt => IsPlay(prompt, actor));
            var use = Facts<CardUseFinishedEvent>(game).Single(item => item.CardId == card);
            var applied = Facts<DamageAppliedEvent>(game).Where(item => item.SourceCardUseResolutionId == use.ResolutionId).ToArray();
            Require(game.CreateSnapshot(target).Players[target].Hp == hp - damage &&
                (damage == 0 ? applied.Length == 0 : applied.Length == 1 && applied[0].Amount == damage),
                "Each pinned Duel completes with the expected adjusted damage and no repeated adjustment.");
        }

        void ColdRestore()
        {
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            AssertSame(game, restored);
            game = restored;
        }
    }

    private static int[] Opening(GameEngine game, int seat, int count) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Take(count).Select(card => card.Id).ToArray();

    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;

    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertSame(GameEngine expected, GameEngine actual)
    {
        Require(expected.CardMovements.SequenceEqual(actual.CardMovements) && Enumerable.Range(0, expected.PlayerCount).All(seat =>
            SnapshotJson.Serialize(expected.CreateSnapshot(seat)) == SnapshotJson.Serialize(actual.CreateSnapshot(seat))),
            "Replaying public commands preserves the pending reversals and every seat's view.");
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-luo-tong-damage", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, LuoTong);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "骆统伤害测试牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "骆统伤害回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
