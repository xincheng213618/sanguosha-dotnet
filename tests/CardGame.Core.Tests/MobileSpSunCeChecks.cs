using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileSpSunCeChecks
{
    private const string Hero = "mobile:sp-sun-ce", Skill = "mobile:liantao";
    private const string Activity = "wushuang:skill-3301", ActivityHero = "fixture:liantao-wushuang";
    private const string Reveal = "fixture:liantao-jueyan";
    private const string Mode = "identity:classic-mobile-sp-sun-ce";

    internal static void NoMatch()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var slash = Hand(probe, 0)[0];
        stock[slash - 1] = new("standard:slash", Suit.Diamond, 9);
        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "qun" } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "Mobile SP Sun Ce has Liantao in the Qun identity roster.");
        var hand = Hand(game, 0);
        var top = Pile(game);
        var declined = Cold(game, registry);
        Skip(declined);
        AtPlay(declined, 0);
        Require(Hand(declined, 0).SequenceEqual(hand) && Pile(declined).SequenceEqual(top) &&
            View(declined, 0).HandLimit == View(declined, 0).Hp && CanSlash(declined, slash) &&
            !declined.Events.Any(e => e.Payload is CardsRevealedEvent),
            "Declining at Play start keeps the hand secret and grants neither a reward nor a restriction.");
        ReplayAll(declined, registry);

        var parent = ChooseTarget(game, 1);
        var prompt = P(game)!;
        var black = prompt.Choices.Single(c => c.Parameters["value"] == "black");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, prompt.PromptId, black.Id, revision)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == prompt.PromptId,
            "Sun Ce cannot answer the selected player's color choice.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters["value"] == "black");
        AtPlay(game, 0);
        CheckReveal(game, parent, hand);
        Require(Hand(game, 0).Order().SequenceEqual(hand.Append(top[0]).Order()) &&
            Pile(game).SequenceEqual(top.Skip(1)) && View(game, 0).HandLimit == View(game, 0).Hp + 1 &&
            !game.Events.Any(e => e.Payload is CardUseDeclaredEvent { CardKind: CardKind.Duel }) && !CanSlash(game, slash),
            "No black cards means no Duel, one compensating draw, one extra hand slot and no Slash this turn.");
        game = Cold(game, registry);
        revision = game.Revision;
        Require(!game.Submit(new PlayCardCommand(0, slash, [1], revision, P(game)!.PromptId, CardKind.Slash)).Accepted &&
            game.Revision == revision && Hand(game, 0).Contains(slash),
            "Submitting a physical Slash directly cannot bypass the prohibition.");

        for (var seat = 0; seat < 4; seat++)
        {
            AtPlay(game, seat);
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        }
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Skill }, "The next Play has a fresh offer.");
        Skip(game);
        AtPlay(game, 0);
        Require(View(game, 0).HandLimit == View(game, 0).Hp && CanSlash(game, slash),
            "Both the hand-limit bonus and Slash prohibition expire by Sun Ce's next turn.");
        Play(game, 0, slash, 1);
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge }, "The restored Slash reaches its target.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, 0);
        ReplayAll(game, registry);
    }

    internal static void Series()
    {
        const int target = 2;
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var ids = Hand(probe, 0);
        var response = Hand(probe, target)[0];
        stock[ids[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[ids[2] - 1] = new("standard:dodge", Suit.Diamond, 5);
        stock[ids[3] - 1] = new("standard:dodge", Suit.Club, 3);
        stock[response - 1] = new("standard:slash", Suit.Club, 8);
        var (game, registry) = Opening(stock);
        var hand = Hand(game, 0);
        var materials = hand.Where(id => id == ids[0] || id == ids[2]).ToArray();
        var top = Pile(game);
        var hp = View(game, target).Hp;
        var parent = ChooseTarget(game, target);
        Answer(game, c => c.Parameters["value"] == "red");
        var uses = new List<long>();
        foreach (var card in materials)
        {
            var next = Next(game);
            Require(next is { PlayerSeat: target, Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel } decision &&
                decision.Choices.Any(c => c.Cards.SequenceEqual([response])) && View(game, target).Hp == hp - uses.Count &&
                Pile(game).SequenceEqual(top), $"Duel {uses.Count + 1} must allow a response before the reward.");
            CheckReveal(game, parent, hand);
            var duel = game.ResolutionStack.OfType<CardUseFrame>().Single(f => f.CardKind == CardKind.Duel);
            Require(duel.SourceSeat == 0 && duel.TargetSeats.SequenceEqual([target]) &&
                duel.PhysicalCardIds?.SequenceEqual([card]) == true &&
                duel.WushuangBReturn is { Source.SkillId: Skill, OutputKind: CardKind.Duel } receipt &&
                receipt.ProgramFrameId == parent && receipt.CardUseFrameId == duel.Id && !uses.Contains(duel.Id),
                "Each matching physical card issues a distinct Duel from the original Liantao frame.");
            uses.Add(duel.Id);
            game = Cold(game, registry);
            Answer(game, c => c.Cards.Count == 0);
        }
        AtPlay(game, 0);
        var damage = game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().ToArray();
        Require(uses.Count == 2 && damage.Length == 2 && View(game, target).Hp == hp - 2 &&
            damage.All(d => d is { SourceSeat: 0, TargetSeat: target, Amount: 1, SourceLess: false }) &&
            damage.Select(d => d.SourceCardUseResolutionId).SequenceEqual(uses.Select(id => (long?)id)) &&
            uses.All(id => game.Events.Count(e => e.Payload is CardUseFinishedEvent end && end.ResolutionId == id) == 1),
            "Each original Duel deals one damage to the chosen player and finishes once.");
        Require(Hand(game, 0).Order().SequenceEqual(new[] { ids[1], ids[3], top[0], top[1] }.Order()) &&
            Pile(game).SequenceEqual(top.Skip(2)) && CanSlash(game, ids[1]) && View(game, 0).HandLimit == View(game, 0).Hp,
            "Two damage earns two cards, preserves both black cards and leaves the retained Slash usable.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void NullifiedFirst()
    {
        foreach (var owner in new[] { Hero, ActivityHero })
        {
            var stock = Stock();
            var (probe, _) = Opening(stock, hand: 2, owner: owner);
            var counter = Hand(probe, 2)[0];
            stock[counter - 1] = new("standard:nullification", Suit.Spade, 11);
            var (game, registry) = Opening(stock, hand: 2, owner: owner);
            var top = Pile(game);
            Activate(game);
            Answer(game, c => c.Targets.SequenceEqual([1]));
            Answer(game, c => c.Parameters["value"] == "red");
            Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 2 },
                "Each real Duel can be nullified before its response.");
            game = Cold(game, registry);
            Answer(game, c => c.Cards.SequenceEqual([counter]));
            AtPlay(game, 0);
            var returns = game.Events.Select(e => e.Payload).OfType<WushuangBNativeReturnedEvent>()
                .Select(e => e.Return).ToArray();
            Require(returns.Length == 2 && returns.All(use => use.Source.SkillId == (owner == Hero ? Skill : Activity)) &&
                returns[0].CardUseFrameId != returns[1].CardUseFrameId &&
                View(game, 1).Hp == 3 && Hand(game, 0).SequenceEqual([top[0]]) &&
                View(game, 0).HandLimit == View(game, 0).Hp,
                "Both bindings continue past a nullified Duel and award exactly the second Duel's damage.");
            ReplayAll(game, registry);
        }
    }

    internal static void RevealDraw()
    {
        var (game, registry) = Opening(Stock(), hand: 2, owner: Reveal);
        var hand = Hand(game, 0);
        var top = Pile(game);
        var parent = ChooseTarget(game, 1);
        Answer(game, c => c.Parameters["value"] == "red");
        AtPlay(game, 0);
        CheckReveal(game, parent, hand);
        Require(game.Events.Count(e => e.Payload is ProgramBindingStartedEvent { SkillId: "mou-ol:jueyan" }) == 1 &&
            game.Events.Count(e => e.Payload is CardUseDeclaredEvent { SourceSeat: 0, CardKind: CardKind.Duel }) == 2 &&
            View(game, 1).Hp == 2 && Hand(game, 0).Order().SequenceEqual(top.Take(3).Order()),
            "Jueyan draws one matching card on reveal. Only the two original red cards become Duels.");
        ReplayAll(Cold(game, registry), registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(
            (i % 6) switch { 0 => "standard:arrow_barrage", 1 => "standard:dodge", _ => "standard:slash" },
            i % 2 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is WushuangBNativeIssuedEvent { Return.Source.SkillId: Skill }),
            "AI uses Liantao for a physical Duel and reaches a normal ending.");
        ReplayAll(game, registry);
    }

    private static bool CanSlash(GameEngine game, int card) => game.GetLegalActions(0)
        .Any(a => a.CardId == card && a.TargetSeats.SequenceEqual([1]));

    private static long ChooseTarget(GameEngine game, int target)
    {
        Activate(game);
        var targets = Next(game);
        Require(targets is { PlayerSeat: 0, SkillPrompt.SkillId: Skill } &&
            targets.Choices.All(c => c.Parameters["step"] == "target") &&
            targets.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]),
            "Sun Ce can select exactly one other living player.");
        Answer(game, c => c.Targets.SequenceEqual([target]));
        var colors = Next(game);
        Require(colors is { IsPrivate: true, SkillPrompt.SkillId: Skill } && colors.PlayerSeat == target &&
            colors.Choices.All(c => c.Parameters["step"] == "color") &&
            colors.Choices.Select(c => c.Parameters["value"]).Order().SequenceEqual(["black", "red"]) &&
            game.CreateSnapshot(target).PendingDecision?.PromptId == colors.PromptId &&
            Enumerable.Range(-1, 5).Where(seat => seat != target).All(seat => game.CreateSnapshot(seat).PendingDecision is null) &&
            !game.Events.Any(e => e.Payload is CardsRevealedEvent), "Only the target chooses a color before the reveal.");
        return game.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Skill).Id;
    }

    private static void CheckReveal(GameEngine game, long parent, int[] hand) =>
        Require(game.Events.Select(e => e.Payload).OfType<CardsRevealedEvent>().Single(e => e.ResolutionId == parent)
            .Cards.Select(c => c.Id).Order().SequenceEqual(hand.Order()), "Liantao reveals the entire original hand once.");

    private static PendingDecision? P(GameEngine game) => BoundaryLiDianChecks.P(game);
    private static PendingDecision Next(GameEngine game) => BianXiDunxiChecks.Next(game);
    private static void Answer(GameEngine game, Func<PromptChoice, bool> select)
    {
        var prompt = Next(game);
        Accept(game, new AnswerPromptCommand(prompt.PlayerSeat, prompt.PromptId, prompt.Choices.First(select).Id, game.Revision));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry) => BianXiDunxiChecks.Cold(game, registry);
    private static void Same(GameEngine game, GameEngine copy) => BianXiDunxiChecks.Same(game, copy);
    private static void ReplayAll(GameEngine game, ContentRegistry registry)
    {
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.State.Winner == replay.State.Winner, "Replay preserves the winner.");
        Same(game, replay);
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 80).ToArray();
    private static string[] Seats() => [Hero, "fixture:liantao-peer-1", "fixture:liantao-peer-2", "fixture:liantao-peer-3"];

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 4, int draw = 0,
        string owner = Hero)
    {
        var generals = Seats();
        generals[0] = owner;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals, hand, draw));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(P(game) is { Kind: DecisionKind.ProgramTrigger, PlayerSeat: 0 } offer &&
            offer.SkillPrompt?.SkillId == (owner == ActivityHero ? Activity : Skill) &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate") &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "Liantao is an optional offer at the start of the lord's Play phase.");
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals, int hand, int draw) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-sp-sun-ce", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            if (generals[0] == ActivityHero)
            {
                var bundle = CharacterFixtureContent.EmbeddedProgramBundle("wushuang-skills-b");
                var entry = bundle.Presentations[Activity];
                builder.AddSkill(new(Activity, entry.Name, entry.Description)
                    { Program = bundle.Programs[Activity], ProgramPresentation = entry });
                builder.AddGeneral(new(generals[0], "无双连讨", "", Activity, "qun", 4));
            }
            else if (generals[0] == Hero) CharacterFixtureContent.Register(builder, [Hero]);
            else
            {
                CharacterFixtureContent.Register(builder, Hero, "mou:xiao-qiao-ol");
                builder.AddGeneral(new(generals[0], "连讨展示", "", Skill, "qun", 4, ["mou-ol:jueyan"]));
            }
            foreach (var id in generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            const string deck = "fixture:mobile-sp-sun-ce-deck";
            builder.AddDeck(new(deck, "SP孙策实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "SP孙策", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
