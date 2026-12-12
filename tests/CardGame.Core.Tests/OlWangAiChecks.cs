using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class OlWangAiChecks
{
    private const int Owner = 0, Attacker = 1;
    private const string Hero = "ol:wang-ai", Skill = "ol:qinli", Mode = "identity:classic-wang-ai";
    private static readonly string[] Generals = [Hero, "fixture:qinli-next", "fixture:qinli-peer", "fixture:qinli-last"];

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var name = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("ol-wang-ai." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            return reader.ReadToEnd();
        }
        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(s => s[0]!["triggers"]![0]!["effects"]![0]!["resultBind"] = "other");
        Reject(s => s[0]!["triggers"]![1]!["damageOccurrence"] = "perDamage");
        Reject(s => s[0]!["triggers"]![2]!["turnOwnerScope"] = "own");
        Reject(s => s[0]!["triggers"]![2]!["optional"] = false);
        Reject(s => s[0]!["triggers"]![2]!.AsObject().Remove("invocation"));

        void Reject(Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("The loader accepted an invalid Qinli draw or payment.");
        }
    }

    internal static void Ai()
    {
        // With only Dodge and no normal draws, only Qinli can deal damage.
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(Stock(), 1, 0));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Paid() => game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
            { SkillId: Skill, BindingId: "turn-end", Window: SkillProgramTriggerWindow.AfterTurnEnded,
                Activated: true, Completed: true });
        for (var i = 0; i < 350 && game.State.Winner == Winner.None && !Paid(); ++i)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var owner = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        Require(Paid() && game.Events.Any(e => e.Payload is DamageAppliedEvent hit &&
                hit.SourceSeat == owner && hit.TargetSeat != owner) &&
            !game.Events.Any(e => e.Payload is DamageAppliedEvent self && self.SourceSeat == owner && self.TargetSeat == owner) &&
            game.CardMovements.Any(m => m.From == CardLocation.Hand(owner) && m.To == CardLocation.DiscardPile),
            "AI Wang Ai skips her own turn and uses Qinli against another player.");
        ReplayAll(game, registry);
    }

    internal static void Payment()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 2);
        var ordinary = View(probe, Owner).Hand.Where(c => !Marked(c)).Select(c => c.Id).ToArray();
        var attack = Hand(probe, Attacker);
        foreach (var id in ordinary) stock[id - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[attack[0] - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[attack[1] - 1] = new("standard:slash", Suit.Club, 7);
        var (opening, registry) = Opening(stock, 2);
        Require(registry.Generals[Hero] is { FactionId: "wei", Gender: GeneralGender.Female, BaseHp: 4 } hero &&
            hero.SkillIds.SequenceEqual([Skill]) && ordinary.Length == 2 && Hand(opening, Owner).Length == 3,
            "Wang Ai gains exactly one Qinli card in preparation, in addition to two initial cards.");
        var prepared = Marks(opening).Single();
        foreach (var empty in new[] { false, true })
        {
            var game = Cold(opening, registry);
            if (empty)
                foreach (var id in ordinary)
                {
                    Play(game, Owner, id);
                    AtPlay(game, Owner);
                }
            Offer(game, Owner);
            Skip(game);
            AtPlay(game, Attacker);
            Require(Marks(game).SequenceEqual([prepared]), "Declining keeps the marked card into the next actual turn.");
            Play(game, Attacker, attack[0]);
            AtPlay(game, Attacker);
            var hp = View(game, Owner).Hp;
            var start = game.CardMovements.Count;
            Play(game, Attacker, attack[1], Owner);
            Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.RespondDodge }, "Wang Ai can decline Dodge.");
            Answer(game, c => c.Cards.Count == 0);
            AtPlay(game, Attacker);
            var draws = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.DrawPile &&
                m.To == CardLocation.Hand(Owner)).Select(m => m.CardId).ToArray();
            var marked = Marks(game);
            Require(View(game, Owner).Hp == hp - 2 && draws.Length == 2 && marked.Length == 3 &&
                marked.ToHashSet().SetEquals(draws.Append(prepared)) && Hand(game, Owner).Length == (empty ? 3 : 5),
                "One two-point hit produces two marked draws while retaining the earlier preparation card.");
            Offer(game, Attacker);
            game = Cold(game, registry);
            var prompt = P(game)!;
            var revision = game.Revision;
            Require(!game.Submit(new AnswerPromptCommand(Attacker, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
                game.Revision == revision && P(game)?.PromptId == prompt.PromptId,
                "The ending player cannot spend another player's Qinli cards.");
            start = game.CardMovements.Count;
            Activate(game);
            AtPlay(game, 2);
            var paid = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.Hand(Owner) &&
                m.To == CardLocation.DiscardPile).ToArray();
            var amount = empty ? 3 : 1;
            Require(paid.Select(m => m.CardId).Order().SequenceEqual(marked.Order()) &&
                paid.Select(m => m.BatchId).Distinct().Count() == 1 &&
                Hand(game, Owner).Order().SequenceEqual(empty ? Array.Empty<int>() : ordinary.Order().ToArray()) &&
                View(game, Attacker).Hp == 8 - amount && game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>()
                    .Single(hit => hit.SourceSeat == Owner && hit.TargetSeat == Attacker).Amount == amount,
                "The full Qinli hand moves together. Damage scales only if no ordinary hand cards remain.");
            End(game, 2);
            AtPlay(game, 3);
            ReplayAll(game, registry);
        }
    }

    internal static void TurnEnd()
    {
        var (game, registry) = Opening(Stock(), 1, normalDraw: 1);
        var prepared = Marks(game).Single();
        var ordinary = Hand(game, Owner).Where(id => id != prepared).Order().ToArray();
        Require(ordinary.Length == 2, "Neither initial cards nor ordinary draw-phase cards acquire a Qinli mark.");
        var hp = View(game, Owner).Hp;
        Offer(game, Owner);
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, Attacker);
        var fresh = Marks(game).Single();
        Require(View(game, Owner).Hp == hp - 1 && fresh != prepared &&
            Hand(game, Owner).Order().SequenceEqual(ordinary.Append(fresh).Order()) &&
            game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
                { SourceSeat: Owner, TargetSeat: Owner, Amount: 1 },
            "Wang Ai may damage herself at her own turn end. The new marked draw survives that same window.");
        Offer(game, Attacker);
        Skip(game);
        AtPlay(game, 2);
        Require(Marks(game).SequenceEqual([fresh]), "The fresh card remains available after another player's turn.");
        for (var actor = 2; actor < 4; ++actor)
        {
            Offer(game, actor);
            Skip(game);
            AtPlay(game, (actor + 1) % 4);
        }
        Require(Marks(game).Length == 2 && Marks(game).Contains(fresh) && Hand(game, Owner).Length == 5,
            "Next preparation adds one new mark alongside the old one. The normal draw stays unmarked.");
        ReplayAll(game, registry);

        // With one card left in the draw pile, Draw Two has to reshuffle the only discarded card.
        var stock = Stock(6);
        var (probe, _) = Opening(stock, 1);
        var used = Marks(probe).Single();
        var trick = Hand(probe, Owner).Single(id => id != used);
        stock[used - 1] = new("standard:alcohol", Suit.Spade, 9);
        stock[trick - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (returned, returnRegistry) = Opening(stock, 1);
        Play(returned, Owner, used);
        AtPlay(returned, Owner);
        returned = Cold(returned, returnRegistry);
        Play(returned, Owner, trick);
        AtPlay(returned, Owner);
        Require(returned.CardMovements.Any(m => m.CardId == used && m.Reason == CardMoveReasons.Reshuffle) &&
            Hand(returned, Owner).Contains(used) && Marks(returned).Length == 0,
            "The same physical card drawn again by an unrelated trick has lost its old mark.");
        End(returned, Owner);
        AtPlay(returned, Attacker);
        ReplayAll(returned, returnRegistry);
    }

    internal static void SharedHand()
    {
        const string share = "mobile:shi-haoshi";
        var (game, registry) = Opening(Stock(), 2, extra: share);
        var marked = Marks(game).Single();
        End(game, Owner);
        Require(Next(game).SkillPrompt?.SkillId == share, "Haoshi offers hand access before the actual turn ends.");
        Activate(game);
        Require(Next(game).SkillPrompt?.SkillId == share, "Choose the recipient of Haoshi.");
        Answer(game, c => c.Parameters.GetValueOrDefault("branch") == "share" && c.Targets.SequenceEqual([Attacker]));
        Require(Next(game).SkillPrompt?.SkillId == Skill, "Qinli remains independently optional.");
        Skip(game);
        AtPlay(game, Attacker);
        game = Cold(game, registry);
        var shared = game.CreateSnapshot(Attacker).Players[Owner].Hand;
        Require(shared.Count == Hand(game, Owner).Length && !Marked(shared.Single(c => c.Id == marked)) &&
            Marks(game).Single() == marked && game.CreateSnapshot(2).Players[Owner].Hand.Count == 0,
            "Haoshi exposes the card faces to one player without sharing the private Qinli label.");
        ReplayAll(game, registry);
    }

    internal static void Refill()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 1, extra: "classic:lianying");
        var equipment = View(probe, Owner).Hand.Single(c => !Marked(c)).Id;
        var slash = Hand(probe, Attacker).Single();
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, 1, extra: "classic:lianying");
        Play(game, Owner, equipment);
        AtPlay(game, Owner);
        Offer(game, Owner);
        Skip(game);
        AtPlay(game, Attacker);
        Play(game, Attacker, slash, Owner);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner }, "Wang Ai can take the hit.");
        Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, Attacker);
        Offer(game, Attacker);
        var paid = Marks(game);
        Require(paid.Length == 2 && Hand(game, Owner).Length == 2, "The two Qinli draws form the entire hand.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: "classic:lianying" } &&
            Hand(game, Owner).Length == 0 && View(game, Attacker).Hp == 8 &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Any(f => f is
                { SkillId: Skill, Qinli: { TargetSeat: Attacker, Count: 2, EmptiedHand: true } }),
            "Lianying interrupts after both cards leave and before Qinli damage resolves.");
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 2);
        Require(Hand(game, Owner) is [var drawn] && !paid.Contains(drawn) && Marks(game).Length == 0 &&
            View(game, Attacker).Hp == 6 && game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>()
                .Single(hit => hit.SourceSeat == Owner && hit.TargetSeat == Attacker).Amount == 2,
            "Refilling through Lianying preserves the two damage earned by emptying the hand at payment.");
        ReplayAll(game, registry);
    }

    private static void Offer(GameEngine game, int actor)
    {
        End(game, actor);
        var prompt = Next(game);
        Require(prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill } &&
            game.State.Phase == TurnPhase.Finished &&
            game.ResolutionStack.OfType<DeferredTurnEndFrame>().Single() is { AfterTurnEnded: not null } end &&
            end.OwnerSeat == actor && game.Events.Any(e => e.Payload is TurnEndedEvent fact &&
                fact.ActorSeat == actor && fact.TurnNumber == end.TurnNumber) &&
            Enumerable.Range(1, 3).All(viewer => game.CreateSnapshot(viewer).Players[Owner].Hand.Count == 0),
            "Only Wang Ai decides after the actual turn ends, without revealing hand identities to other seats.");
    }

    private static bool Marked(CardSnapshot card) => card.SkillMarkLabel?.Contains("勤励", StringComparison.Ordinal) == true;
    private static int[] Marks(GameEngine game) => View(game, Owner).Hand.Where(Marked).Select(c => c.Id).ToArray();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock(int count = 48) =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), count).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand,
        int normalDraw = 0, string? extra = null)
    {
        var fixture = new Fixture(stock, hand, normalDraw, extra);
        var registry = ContentRegistry.Build(new StandardContentPackage(), fixture);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, fixture.Seats[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int normalDraw, string? extra = null) : IGameContentPackage
    {
        internal string[] Seats { get; } = extra is null ? Generals : ["fixture:qinli-combined", .. Generals.Skip(1)];
        public PackageManifest Manifest { get; } = new("fixture-wang-ai", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, extra switch
            {
                "classic:lianying" => [Hero, "classic:lu-xun"],
                "mobile:shi-haoshi" => [Hero, "mobile:shi-lu-su"],
                _ => [Hero]
            });
            if (extra is not null)
                builder.AddGeneral(new(Seats[Owner], "勤励联动", "", Skill, "wei", 4, [extra], GeneralGender.Female));
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 8));
            const string deck = "fixture:wang-ai-deck";
            builder.AddDeck(new(deck, "王皑实牌", hand, normalDraw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "王皑", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Seats));
        }
    }
}
