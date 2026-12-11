using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOverseasShiChenDaoChecks
{
    private const string Overseas = "card:overseas-shi-chen-dao", Mobile = "mobile:shi-chen-dao";
    private const string OverseasHongyi = "card:overseas-shi-hongyi", MobileHongyi = "mobile:shi-hongyi";
    private const string Test = "card:test-shi-chen-dao", TestHongyi = "card:test-shi-hongyi";
    private const string Wanglie = "mobile:shi-wanglie";
    private const string Mode = "identity:classic-fixture-overseas-shi-chen-dao", Deck = "fixture:overseas-shi-chen-dao-deck";
    private const int Owner = 0, Next = 1, Across = 2, Previous = 3;
    private static readonly string[] Peers = ["fixture:hongyi-next", "fixture:hongyi-across", "fixture:hongyi-previous"];

    public static void RealDamageAndFrozenPreparationDrawCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        foreach (var (general, hongyi, initial, gain, cap) in new[]
        {
            (Overseas, OverseasHongyi, 4, 2, 5),
            (Mobile, MobileHongyi, 2, 1, 4),
            (Test, TestHongyi, 2, 2, 4)
        })
        {
            Require(pool.Contains(general) &&
                classic.Generals[general] is { CharacterId: "character:chen-dao", FactionId: "shu", BaseHp: 4 } edition &&
                edition.SkillIds.SequenceEqual([Wanglie, hongyi]),
                $"Classic identity drafts {general} with shared Wanglie and its own Hongyi.");
            CheckEdition(general, hongyi, initial, gain, cap);
        }
    }

    private static void CheckEdition(string general, string hongyi, int initial, int gain, int cap)
    {
        var stock = Enumerable.Range(0, 44)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(general, hongyi, stock);
        var attackers = new[] { Owner, Next, Previous }.ToDictionary(seat => seat, seat =>
        {
            var hand = View(probe, seat).Hand;
            stock[hand[0].Id - 1] = new("standard:alcohol", Suit.Heart, 8);
            stock[hand[1].Id - 1] = new("standard:slash", Suit.Club, 7);
            return (Wine: hand[0].Id, Slash: hand[1].Id);
        });

        var ownerDuel = View(probe, Owner).Hand[2].Id;
        stock[ownerDuel - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(general, hongyi, stock);
        Require(State(game, hongyi, "hongyi-marks") == initial &&
            State(game, hongyi, "hongyi-cap") == (hongyi == MobileHongyi ? (int?)null : cap),
            $"{general} starts with {initial} public Yi marks before choosing a preparation effect.");
        var drawFirst = Cold(game, registry);
        var beforeClear = Draws(game);
        UsePreparation(game, "clear");
        ReachPlayAfterWanglie(game);
        Require(State(game, hongyi, "hongyi-marks") == 0 && State(game, hongyi, "hongyi-frozen-x") == initial &&
            Draws(game) == beforeClear, "The clear-first branch saves the preparation count without drawing early.");

        Attack(game, Owner, Next, attackers[Owner], suppressesResponse: false);
        Require(State(game, hongyi, "hongyi-marks") == gain && State(game, hongyi, "hongyi-frozen-x") == initial,
            "Dealing two points changes live Yi by the edition's rule, while the stored draw count stays fixed.");
        game = Cold(game, registry);
        EndPlay(game, Owner);
        ReachPlay(game, Next);
        Require(Draws(game) - beforeClear == initial && State(game, hongyi, "hongyi-marks") == gain &&
            State(game, hongyi, "hongyi-frozen-x") is null,
            "The ending draws the original preparation count as physical cards, keeps new marks and consumes the pending choice.");

        Attack(game, Next, Owner, attackers[Next], suppressesResponse: false);
        Require(State(game, hongyi, "hongyi-marks") == 2 * gain,
            "Receiving two points also grows Yi by the edition's damage granularity.");
        EndPlay(game, Next);
        ReachPlay(game, Across);
        EndPlay(game, Across);
        ReachPlay(game, Previous);
        Attack(game, Previous, Owner, attackers[Previous], suppressesResponse: false);
        var afterDamage = Math.Min(cap, 3 * gain);
        Require(State(game, hongyi, "hongyi-marks") == afterDamage,
            $"{general} gains Yi for further two-point damage up to its own limit of {cap}.");
        EndPlay(game, Previous);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == hongyi && prompt.Choices.Any(choice => Branch(choice) == "clear"));
        game = Cold(game, registry);
        var beforeCappedDraw = Draws(game);
        UsePreparation(game, "clear");
        ReachPlayAfterWanglie(game);
        EndPlay(game, Owner);
        ReachPlay(game, Next);
        Require(Draws(game) - beforeCappedDraw == afterDamage && State(game, hongyi, "hongyi-marks") == 0,
            $"{general} clears the marks and draws the captured {afterDamage} cards after cold restore.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var beforeDraw = Draws(drawFirst);
        UsePreparation(drawFirst, "draw");
        ReachPlayAfterWanglie(drawFirst, attackers[Owner].Slash);
        Require(Draws(drawFirst) - beforeDraw == initial && State(drawFirst, hongyi, "hongyi-marks") == initial,
            "Draw-first immediately draws the captured count and preserves the accumulated marks until the ending.");
        Attack(drawFirst, Owner, Across, attackers[Owner], suppressesResponse: true);
        Require(!drawFirst.GetLegalActions(Owner).Any(action => action.CardId == ownerDuel && action.TargetSeats.Contains(Next)) &&
            State(drawFirst, hongyi, "hongyi-marks") == Math.Min(cap, initial + gain),
            $"{general} shares the chosen Wanglie Slash exemption and its settled ban on using other-target cards.");
        drawFirst = Cold(drawFirst, registry);
        EndPlay(drawFirst, Owner);
        ReachPlay(drawFirst, Next);
        Require(Draws(drawFirst) - beforeDraw == initial && State(drawFirst, hongyi, "hongyi-marks") == 0 &&
            State(drawFirst, hongyi, "hongyi-frozen-x") is null,
            "The draw-first ending clears even marks gained after preparation and grants no further physical cards.");
        AssertSame(drawFirst, GameReplay.Replay(drawFirst.CreateCheckpoint().Options, drawFirst.AcceptedCommands, registry));

        void UsePreparation(GameEngine state, string branch)
        {
            var prompt = P(state)!;
            Require(prompt.SkillPrompt?.SkillId == hongyi && prompt.Choices.Any(choice => Branch(choice) == branch),
                "The exact edition publishes its preparation ordering at the public command boundary.");
            Answer(state, choice => Branch(choice) == branch);
        }
    }

    private static void Attack(GameEngine game, int actor, int target, (int Wine, int Slash) hand, bool suppressesResponse)
    {
        var damageCount = game.Events.Count(item => item.Payload is DamageAppliedEvent);
        Play(game, actor, hand.Wine, LegalActionKind.Alcohol);
        ReachPlay(game, actor);
        Play(game, actor, hand.Slash, LegalActionKind.Slash, target);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge } && prompt.PlayerSeat == target ||
            prompt is { Kind: DecisionKind.PlayCard } && prompt.PlayerSeat == actor);
        var askedForResponse = P(game)!.Kind == DecisionKind.RespondDodge;
        Require(askedForResponse != suppressesResponse, "Only the selected Wanglie Slash suppresses the physical Dodge response.");
        if (askedForResponse)
            Answer(game, choice => choice.Cards.Count == 0);
        ReachPlay(game, actor);
        var damage = game.Events.Select(item => item.Payload).OfType<DamageAppliedEvent>().Skip(damageCount).Single();
        Require(damage is { Amount: 2 } && damage.SourceSeat == actor && damage.TargetSeat == target,
            "The alcoholic Slash settles as one real two-point damage event in the intended direction.");
    }

    private static void Play(GameEngine game, int actor, int id, LegalActionKind kind, int? target = null)
    {
        var action = game.GetLegalActions(actor).Single(candidate => candidate.CardId == id && candidate.Kind == kind &&
            candidate.ConversionSource is null && (target is null || candidate.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(actor, id, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void ReachPlayAfterWanglie(GameEngine game, int? selected = null)
    {
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Wanglie);
        if (selected is null)
            Skip(game);
        else
        {
            Activate(game);
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Wanglie && prompt.Choices.Any(choice => Branch(choice) == "card"));
            Answer(game, choice => Branch(choice) == "card" && choice.Cards.SequenceEqual([selected.Value]));
        }
        ReachPlay(game, Owner);
    }

    private static void ReachPlay(GameEngine game, int seat) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int? State(GameEngine game, string skill, string state) => View(game, Owner).SkillRuntimeStates!
        .Single(item => item.SkillId == skill).PublicRuleStates!.SingleOrDefault(item => item.StateId == state)?.Value;
    private static int Draws(GameEngine game) => game.CardMovements.Count(movement =>
        movement.From == CardLocation.DrawPile && movement.To == CardLocation.Hand(Owner));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertSame(GameEngine original, GameEngine copy) => Require(
        original.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, original.PlayerCount).All(seat =>
            SnapshotJson.Serialize(original.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold restore and command replay preserve the choice, live marks, physical draws and each viewer's state.");

    private static (GameEngine Game, ContentRegistry Registry) Start(string general, string hongyi, ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(general, stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, Next, Across, Previous], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        var generals = new[] { general }.Concat(Peers).ToArray();
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } draft)
        {
            Accept(game, new SelectGeneralCommand(draft.PlayerSeat, generals[draft.PlayerSeat], game.Revision, draft.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == hongyi && prompt.Choices.Any(choice => Branch(choice) == "clear"));
        return (game, registry);
    }

    private sealed class Fixture(string general, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-overseas-shi-chen-dao", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, general, Mobile);
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 6));
            builder.AddDeck(new(Deck, "弘毅回归牌堆", InitialHandSize: 4, DrawPerTurn: 0, Cards: []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "弘毅回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: [general, .. Peers]));
        }
    }
}
