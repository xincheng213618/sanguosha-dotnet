using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileStarMaDaiChecks
{
    private const string Hero = "mobile:star-ma-dai", YinfengSkill = "mobile:star-yinfeng",
        LongxiaoSkill = "mobile:star-longxiao", JuechouSkill = "mobile:star-juechou";
    private const string Mode = "identity:classic-mobile-star-ma-dai";

    internal static void Longxiao()
    {
        const int owner = 1, equal = 2, healthy = 3;
        var stock = Stock();
        var wounds = new Dictionary<int, int> { [equal] = 3 };
        var (probe, _) = Opening(stock, hand: 5, ownerSeat: owner, initialHp: wounds);
        var opener = Hand(probe, 0)[0];
        var slashes = Hand(probe, owner).Take(4).ToArray();
        foreach (var card in slashes.Prepend(opener))
            stock[card - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, hand: 5, ownerSeat: owner, initialHp: wounds);
        Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "qun" } hero &&
            hero.SkillIds.SequenceEqual([YinfengSkill, LongxiaoSkill, JuechouSkill, "classic:mashu"]),
            "Mobile Star Ma Dai combines the three printed skills and the shared Mashu.");
        Play(game, 0, opener, owner);
        ResolveDodge(game, owner, dodge: false);
        Yinfeng(game, claim: false);
        AtPlay(game, 0);
        End(game, 0);
        Require(View(game, owner) is { Hp: 3, MaxHp: 4 } && View(game, equal) is { Hp: 3, MaxHp: 4 } &&
            View(game, healthy) is { Hp: 4, MaxHp: 4 } && Hand(game, owner).Length == 5,
            "Ordinary damage leaves Ma Dai and the adjacent target equally wounded without a Longxiao draw.");

        Play(game, owner, slashes[0], healthy);
        ResolveDodge(game, healthy, dodge: true);
        AtPlay(game, owner);
        game = Cold(game, registry);
        Require(CanTarget(game, slashes[1], equal), "The Slash against a healthier target preserved ordinary quota.");
        Play(game, owner, slashes[1], equal);
        ResolveDodge(game, equal, dodge: true);
        AtPlay(game, owner);
        game = Cold(game, registry);
        var revision = game.Revision;
        Require(!CanTarget(game, slashes[2], equal) && CanTarget(game, slashes[2], healthy) &&
            !game.Submit(new PlayCardCommand(owner, slashes[2], [equal], revision, P(game)!.PromptId, CardKind.Slash)).Accepted &&
            game.Revision == revision, "After the ordinary Slash only targets with fewer lost HP remain legal.");

        Play(game, owner, slashes[2], healthy);
        ResolveDodge(game, healthy, dodge: false);
        var prompt = Next(game);
        Require(prompt.SkillPrompt?.SkillId == YinfengSkill, "A quota-exempt Slash still runs the real damage pipeline.");
        var movements = game.CardMovements.Count;
        var blocked = Cold(game, registry);
        Yinfeng(blocked, claim: false);
        AtPlay(blocked, owner);
        Require(View(blocked, healthy) is { Hp: 3, MaxHp: 4 } && !CanTarget(blocked, slashes[3], healthy) &&
            CanTarget(blocked, slashes[3], 0) && !Gains(blocked).Any(),
            "Equalizing lost HP by damage alone removes the exemption without rewarding a draw.");
        ReplayAll(blocked, registry);

        var top = Pile(game)[0];
        game = Cold(game, registry);
        Yinfeng(game, claim: true);
        AtPlay(game, owner);
        Require(View(game, healthy) is { Hp: 3, MaxHp: 3 } && Hand(game, healthy).Contains(slashes[2]) &&
            Gains(game).SequenceEqual([top]) && Hand(game, owner).Contains(top) &&
            CanTarget(game, slashes[3], healthy) && !CanTarget(game, slashes[3], equal),
            $"After the claim expect 3/3, Slash returned, one draw of {top} and quota restored. Got {View(game, healthy).Hp}/{View(game, healthy).MaxHp}, " +
            $"returned={Hand(game, healthy).Contains(slashes[2])}, draws=[{string.Join(",", Gains(game))}], target={CanTarget(game, slashes[3], healthy)}");
        Play(game, owner, slashes[3], healthy);
        ResolveDodge(game, healthy, dodge: true);
        AtPlay(game, owner);
        Require(Gains(game).SequenceEqual([top]), "A subsequent Dodge does not repeat the maximum-HP reward.");
        ReplayAll(game, registry);

        static bool CanTarget(GameEngine game, int card, int target) =>
            game.GetLegalActions(owner).Any(a => a.CardId == card && a.TargetSeats.SequenceEqual([target]));
        IEnumerable<int> Gains(GameEngine match) => match.CardMovements.Skip(movements)
            .Where(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(owner)).Select(m => m.CardId);
    }

    internal static void Increase()
    {
        // Neither participant in this damage owns Longxiao.
        var stock = Stock();
        var wounds = new Dictionary<int, int> { [1] = 1 };
        var (probe, _) = Opening(stock, ownerSeat: 2, initialHp: wounds, withZhugeDan: true);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, ownerSeat: 2, initialHp: wounds, withZhugeDan: true);
        var hand = Hand(game, 2).Length;
        Play(game, 0, slash, 1);
        ResolveDodge(game, 1, dodge: false);
        AtPlay(game, 0);
        Require(View(game, 3) is { Hp: 5, MaxHp: 5 } && Hand(game, 2).Length == hand + 1 &&
            game.Events.Count(e => e.Payload is ProgramBindingResolvedEvent
                { SkillId: LongxiaoSkill, Activated: true, Completed: true }) == 1,
            "Gongao raises maximum HP and recovers. Only the increase draws a card for Ma Dai.");
        ReplayAll(Cold(game, registry), registry);
    }

    private static void ResolveDodge(GameEngine game, int seat, bool dodge)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"Seat {seat} receives the expected real Slash.");
        Answer(game, c => c.Cards.Count == (dodge ? 1 : 0));
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard("standard:slash",
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(4, 0), 4, 2, null));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: YinfengSkill, Activated: true, Completed: true }),
            "The all-AI game completes after resolving Star Ma Dai's mandatory damage choice.");
        ReplayAll(game, registry);
    }

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats(int count, int ownerSeat) => Enumerable.Range(0, count)
        .Select(seat => seat == ownerSeat ? Hero : $"fixture:star-ma-dai-peer-{seat}").ToArray();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock,
        int hand = 4, int draw = 0, int ownerSeat = 0, int count = 4, IReadOnlyDictionary<int, int>? initialHp = null,
        bool withZhugeDan = false)
    {
        var seats = Seats(count, ownerSeat);
        if (withZhugeDan) seats[3] = "classic:zhuge-dan";
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, seats, hand, draw, initialHp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = count, HumanSeat = 0, HumanSeats = Enumerable.Range(0, count).ToArray(),
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, 0);
        return (game, registry);
    }

    private static PendingDecision? P(GameEngine game) => game.PendingDecision ?? Enumerable.Range(0, game.PlayerCount)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(p => p != null);

    private static PendingDecision Next(GameEngine game)
    {
        for (var steps = 0; steps < 100; steps++)
        {
            if (P(game) is { } prompt) return prompt;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Star Ma Dai scenario did not reach another decision.");
    }

    private static void AtPlay(GameEngine game, int seat) =>
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat,
            $"Expected seat {seat}'s Play decision.");

    private static void Answer(GameEngine game, Func<PromptChoice, bool> choose)
    {
        var prompt = Next(game);
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(choose).Id, game.Revision));
    }

    private static void Play(GameEngine game, int seat, int card, int? target = null)
    {
        var action = game.GetLegalActions(seat).Single(a => a.CardId == card &&
            (target is null || a.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        AtPlay(game, (seat + 1) % game.PlayerCount);
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertAllSeats(game, restored);
        return restored;
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) => AssertAllSeats(game,
        GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertAllSeats(GameEngine game, GameEngine restored) =>
        Require(game.State.Winner == restored.State.Winner && game.CardMovements.SequenceEqual(restored.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold restore and command replay preserve the winner, exact movements and every seat's private view.");

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw,
        IReadOnlyDictionary<int, int>? initialHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-star-ma-dai", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, generals.Contains("classic:zhuge-dan")
                ? [Hero, "classic:ma-chao", "classic:zhuge-dan", "classic:dong-zhuo"] : [Hero, "classic:ma-chao"]);
            for (var seat = 0; seat < generals.Length; seat++)
            {
                var id = generals[seat];
                if (id is Hero or "classic:zhuge-dan") continue;
                var peer = new ContentGeneralDefinition(id, id, "", "standard:none", "qun", 4);
                if (initialHp?.TryGetValue(seat, out var hp) == true) peer = peer with { InitialHp = hp };
                builder.AddGeneral(peer);
            }
            const string deck = "fixture:mobile-star-ma-dai-deck";
            builder.AddDeck(new(deck, "星马岱实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "星马岱", generals.Length, generals.Length, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = generals.Length - 2 },
                deck, GeneralCandidateCount: generals.Length, GeneralPoolIds: generals));
        }
    }
}
