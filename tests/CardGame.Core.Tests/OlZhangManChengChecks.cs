using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class OlZhangManChengChecks
{
    private const int Owner = 0;
    private const string Watcher = "fixture:judgment-loss", Watched = "fixture:leishi-watched";
    private const string Hero = "ol:zhang-man-cheng", Faith = "ol:kuangxin", Thunder = "ol:leishi",
        Mode = "identity:classic-zhang-man-cheng";
    private static readonly string[] Generals = [Hero, "fixture:leishi-next", "fixture:leishi-peer", "fixture:leishi-last"];

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("ol-zhang-man-cheng." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["optional"] = true);
        Reject(0, skill => skill["triggers"]![0]!["isSkillInvocation"] = true);
        Reject(0, skill => skill["triggers"]!.AsArray().RemoveAt(2));
        Reject(1, skill => skill["triggers"]![0]!["optional"] = false);
        Reject(1, skill =>
        {
            skill["triggers"]![0]!["usageScope"] = "phase";
            skill["triggers"]![0]!["usageLimit"] = 1;
        });
        Reject(1, skill => skill["triggers"]![0]!["effects"]![0]!["judgmentReason"] = "other");
        Reject(1, skill => skill["triggers"]![0]!["effects"]![1]!["destination"] = "discardPile");

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Zhang Man Cheng trigger or judgment accepted for skill {index}.");
        }
    }

    internal static void Kuangxin()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 6), 64).ToArray();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var top = Pile(probe);
        var duel = Hand(probe, 1)[0];
        stock[hand[3] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Opening(stock);
        Require(registry.Generals[Hero] is { FactionId: "qun", BaseHp: 4, Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Faith, Thunder]), "OL Zhang Man Cheng has his two printed skills.");
        var hp = Hp(game);
        var dying = Cold(game, registry);
        Pay(game, 2);
        Require(Next(game).Choices.All(c => Action(c) == "kuangxin-reveal") && Hp(game) == hp - 2 &&
            Hand(game, Owner).Order().SequenceEqual(hand.Concat(top.Take(2)).Order()),
            "The selected loss draws exactly two new cards before the reveal.");
        Pick(game, hand[0]);
        game = Cold(game, registry);
        Pick(game, top[0]);
        Pick(game, hand[1]);
        AtPlay(game, Owner);
        Require(Shown(game).Order().SequenceEqual(new[] { hand[0], top[0], hand[1] }.Order()),
            "The three public cards can include a card drawn by this very activation.");
        Play(game, Owner, hand[3]);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Require(Hp(game) == hp && !Judgments(game).Any(), "An unshown weapon gives no judgment and the ending phase restores both points.");

        Play(game, 1, duel, Owner);
        AtPlay(game, 1);
        Require(Hp(game) == hp - 1, "An ordinary Duel leaves Zhang Man Cheng wounded before his next preparation.");
        for (var seat = 1; seat <= 3; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        Pay(game, 1);
        var second = Next(game);
        if (second.Kind != DecisionKind.PlayCard)
            foreach (var id in Hand(game, Owner).Take(3)) Pick(game, id);
        AtPlay(game, Owner);
        Require(Shown(game).Length == 3 && Hp(game) == hp - 2,
            "One new payment on a wounded turn publicly shows three cards, counting the earlier wound.");
        CheckLimit(game, 3, 0);
        var heal = Cold(game, registry);
        End(game, Owner);
        AtPlay(game, 1);
        Require(Hp(game) == hp - 1, "The later ending phase uses the most recent preparation HP.");
        ReplayAll(game, registry);
        foreach (var id in Shown(heal).Take(2))
        {
            Play(heal, Owner, id);
            Offer(heal);
            Skip(heal);
            AtPlay(heal, Owner);
        }
        Require(Hp(heal) == hp, "Two shown Peaches can heal above the preparation value.");
        End(heal, Owner);
        AtPlay(heal, 1);
        Require(Hp(heal) == hp - 1, "Kuangxin also adjusts HP down to the value recorded at preparation.");
        ReplayAll(heal, registry);

        Pay(dying, hp);
        Require(Next(dying) is { PlayerSeat: Owner, Kind: DecisionKind.RescueDying } && Hp(dying) == 0 &&
            Hand(dying, Owner).Order().SequenceEqual(hand.Order()), "Paying the last point reaches rescue before drawing.");
        dying = Cold(dying, registry);
        Answer(dying, c => c.Parameters.GetValueOrDefault("response") == "peach" && c.Cards.SequenceEqual([hand[0]]));
        Require(Next(dying).Choices.All(c => Action(c) == "kuangxin-reveal") && Hp(dying) == 1 &&
            Hand(dying, Owner).Length == hand.Length - 1 + hp, "Rescue resumes the original paid draw exactly once.");
        foreach (var id in top.Take(hp)) Pick(dying, id);
        AtPlay(dying, Owner);
        Require(Shown(dying).Order().SequenceEqual(top.Take(hp).Order()),
            "The reveal count uses the rescued HP and includes all newly drawn cards.");
        ReplayAll(dying, registry);
    }

    private static void CheckLimit(GameEngine game, int limit, int spent)
    {
        foreach (var viewer in Enumerable.Range(0, 4))
        {
            var states = game.CreateSnapshot(viewer).Players[Owner].SkillRuntimeStates!
                .Single(state => state.SkillId == Thunder).PublicRuleStates!;
            Require(states.Single(s => s.Kind == ProgramPublicRuleStateKind.ActivationLimit &&
                s.Scope == SkillUsageScope.Phase) is { } quota && quota.Value == limit && quota.Used == spent,
                "Every seat sees the actual show count and accepted Leishi invocations.");
        }
    }

    internal static void Leishi()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 2), 64).ToArray();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var top = Pile(probe);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:offensive_horse", Suit.Diamond, 5);
        stock[hand[2] - 1] = new("standard:defensive_horse", Suit.Diamond, 13);
        stock[top[1] - 1] = new("standard:bagua", Suit.Heart, 2);
        var (game, registry) = Opening(stock);
        var hp = Hp(game);
        Pay(game, 1);
        Pick(game, hand[0]);
        Pick(game, hand[1]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[0]);
        Offer(game);
        CheckLimit(game, 2, 0);
        Require(Equipped(game, hand[0]) && !Judgments(game).Any(), "The shown weapon has resolved before optional Leishi.");
        game = Cold(game, registry);
        Activate(game);
        var reveal = Next(game);
        CheckLimit(game, 2, 1);
        Require(reveal.PlayerSeat == Owner && reveal.Choices.All(c => c.Cards.Count == 1) &&
            reveal.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(Hand(game, Owner).Order()) &&
            Judgments(game).Single() is { Suit: Suit.Heart } first && first.CardId == top[1] &&
            Hand(game, Owner).Contains(top[1]) && !Hits(game).Any(),
            "A different suit returns the judgment card first. It too is eligible for the new reveal.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, Owner);
        foreach (var mode in new[] { "reserved", "spent", "declined" })
        {
            var branch = Cold(game, registry);
            if (mode == "declined")
            {
                Play(branch, Owner, hand[1]);
                Offer(branch);
                Skip(branch);
                AtPlay(branch, Owner);
                CheckLimit(branch, 2, 1);
                Require(Judgments(branch).Count() == 1, "Declining spends neither a judgment nor the remaining activation.");
            }
            var reserved = mode == "reserved";
            var second = reserved ? hand[1] : hand[2];
            Play(branch, Owner, second);
            Offer(branch);
            Activate(branch);
            var target = Next(branch);
            CheckLimit(branch, 2, 2);
            var result = reserved ? hand[2] : top[2];
            Require(target.PlayerSeat == Owner && target.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([0, 1, 2, 3]) &&
                Judgments(branch).Select(j => j.CardId).SequenceEqual([top[1], result]) &&
                Hand(branch, Owner).Contains(result) && Pile(branch)[0] == top[reserved ? 2 : 3],
                "An in-hand reservation replaces the top draw. Playing that reservation instead falls back to the deck.");
            branch = Cold(branch, registry);
            var seat = mode == "spent" ? Owner : 2;
            var before = Hp(branch, seat);
            Answer(branch, c => c.Targets.SequenceEqual([seat]));
            AtPlay(branch, Owner);
            Require(Hits(branch).Single() is { SourceSeat: Owner, Amount: 1, Nature: DamageNature.Thunder } hit &&
                hit.TargetSeat == seat && Hp(branch, seat) == before - 1,
                "A suit match deals one thunder damage to the selected player, including the user.");
            if (mode != "declined")
            {
                var last = reserved ? hand[2] : hand[1];
                Play(branch, Owner, last);
                AtPlay(branch, Owner);
                Require(Equipped(branch, last) && Judgments(branch).Count() == 2,
                    "Leishi's own reveal cannot expand the original two-use limit.");
            }
            End(branch, Owner);
            AtPlay(branch, 1);
            Require(Hp(branch) == hp, "Ending adjustment also repairs thunder damage suffered after Kuangxin.");
            ReplayAll(branch, registry);
        }
    }

    internal static void ForeignJudgment()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 2), 64).ToArray();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var armor = Hand(probe, 1)[0];
        var top = Pile(probe);
        stock[armor - 1] = new("standard:bagua", Suit.Club, 2);
        stock[hand[0] - 1] = new("standard:bagua", Suit.Spade, 2);
        stock[hand[1] - 1] = new("standard:offensive_horse", Suit.Heart, 5);
        stock[hand[2] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[top[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[top[1] - 1] = new("standard:indulgence", Suit.Club, 6);
        stock[top[3] - 1] = new("standard:peach", Suit.Heart, 3);

        var (game, registry) = Opening(stock, watchJudgment: true);
        Pay(game, 1);
        Pick(game, hand[2]);
        Pick(game, hand[3]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[1]);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, armor);
        for (var seat = 1; seat < 4; seat++)
        {
            AtPlay(game, seat);
            End(game, seat);
        }

        Pay(game, 1);
        Pick(game, top[0]);
        Pick(game, hand[3]);
        AtPlay(game, Owner);
        Play(game, Owner, top[0]);
        Offer(game);
        Activate(game);
        Require(Next(game).IsPrivate && game.CreateSnapshot(1).PendingDecision?.Choices.All(c => c.Cards.Count == 0) != false,
            "Other seats cannot see the offered cards before the public show.");
        Answer(game, c => c.Cards.SequenceEqual([hand[3]]));
        AtPlay(game, Owner);
        var delayed = Cold(game, registry);

        // The Slash was shown only on the previous turn. It must not offer Leishi after Bagua.
        Play(game, Owner, hand[2], 1);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The target can judge for Bagua.");
        game = Cold(game, registry);
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "bagua");
        Require(Next(game).SkillPrompt?.SkillId == Watcher && Judgments(game).Count() == 1 &&
            game.CardMovements.Any(m => m.CardId == hand[3] && m.From == CardLocation.Hand(Owner) &&
                m.To == CardLocation.Judgment(1) && m.Reason == CardMoveReasons.JudgmentReveal),
            "The hand departure must settle on Bagua before the final judgment.");
        var draw = Cold(game, registry);
        Activate(draw);
        AtPlay(draw, Owner);
        Require(Hand(draw, Owner).Contains(top[3]) && Judgments(draw).Last().CardId == hand[3] &&
            Judgments(draw).Count() == 2 && !Hits(draw).Any(), "A suspended hand loss returns to the exact original judgment.");
        ReplayAll(draw, registry);
        Skip(game);
        AtPlay(game, Owner);
        Require(Judgments(game).Count() == 2 && Judgments(game).Last() is { TargetSeat: 1, Succeeded: true } bagua &&
            bagua.CardId == hand[3] && !Hand(game, Owner).Contains(hand[3]) && Pile(game)[0] == top[3] &&
            !Hits(game).Any(), "Another player's Bagua takes the shown hand card and preserves the top draw.");
        ReplayAll(game, registry);

        Play(delayed, Owner, top[1], 1);
        AtPlay(delayed, Owner);
        End(delayed, Owner);
        AtPlay(delayed, 1);
        Require(Judgments(delayed).Count() == 2 && Judgments(delayed).Last().CardId == top[3] &&
            Hand(delayed, Owner).Contains(hand[3]), "Next turn's Indulgence cannot consume an expired hand reservation.");
        ReplayAll(delayed, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 80).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramCardsRevealedEvent { SkillId: Faith, Cards.Count: > 0 }) &&
            Judgments(game).Any(j => j.Reason == "skill.leishi") && Hits(game).Any(hit => hit.Nature == DamageNature.Thunder),
            "The four AIs complete a match with a real Kuangxin show, judgment and thunder damage.");
        game = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The winner survives full AI replay.");
        Same(game, replay);
    }

    private static void Pay(GameEngine game, int amount)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.Choices.All(c => Action(c) == "kuangxin-loss") &&
            prompt.Choices.Select(c => int.Parse(c.Parameters["amount"])).Order().SequenceEqual(Enumerable.Range(1, Hp(game))),
            "Kuangxin requires a positive payment up to and including the current HP.");
        Answer(game, c => c.Parameters["amount"] == amount.ToString());
    }

    private static void Pick(GameEngine game, int card)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.Choices.All(c => Action(c) == "kuangxin-reveal" && c.Cards.Count == 1),
            "Kuangxin selects distinct individual hand cards.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static void Offer(GameEngine game)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Thunder &&
            prompt.Choices.Any(c => Action(c) == "activate") && prompt.Choices.Any(c => Action(c) == "skip"),
            "A shown card offers the optional Leishi judgment after resolving.");
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static int Hp(GameEngine game, int seat = Owner) => game.CreateSnapshot(seat).Players[seat].Hp;
    private static bool Equipped(GameEngine game, int id) =>
        game.CreateSnapshot(Owner).Players[Owner].Equipment.Any(c => c.Id == id);
    private static int[] Shown(GameEngine game) => game.Events.Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>()
        .Last(e => e.SkillId == Faith).Cards.Select(c => c.Id).ToArray();
    private static IEnumerable<JudgmentResolvedEvent> Judgments(GameEngine game) =>
        game.Events.Select(e => e.Payload).OfType<JudgmentResolvedEvent>();
    private static IEnumerable<DamageAppliedEvent> Hits(GameEngine game) =>
        game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>();
    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, bool watchJudgment = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 0, watchJudgment));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat,
                watchJudgment && selection.PlayerSeat == Owner ? Watched : Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int draw, bool watchJudgment = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-zhang-man-cheng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var generals = Generals.ToArray();
            if (watchJudgment)
            {
                var catalog = SkillProgramCatalog.Load($$"""
                    {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                      {"id":"fixture:judgment-loss","revision":1,"triggers":[
                        {"id":"lost","window":"cardsMoved","subject":"owner","sourceZones":["hand"],
                         "movementReasons":["judgment.reveal"],"movementOccurrence":"perCard","optional":true,
                         "effects":[{"op":"draw","target":"owner","amount":1,"awaitMovementTriggers":true}]}]}]}
                    """, """{"schemaVersion":3,"skills":{"fixture:judgment-loss":{"name":"失牌观察","description":"可摸一张牌。"}}}""");
                builder.AddSkill(new(Watcher, "失牌观察", "可摸一张牌。") { Program = catalog.Programs[Watcher] });
                builder.AddGeneral(new(Watched, "张曼成判定交互", "", Faith, "qun", 4, [Thunder, Watcher]));
                generals[0] = Watched;
            }
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            const string deck = "fixture:ol-zhang-man-cheng-deck";
            builder.AddDeck(new(deck, "张曼成实牌", 4, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "张曼成", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
