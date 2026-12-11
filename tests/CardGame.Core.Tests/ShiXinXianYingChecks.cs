using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
internal static class ShiXinXianYingChecks
{
    private const string EliteHero = "card:elite-i-shi-xin-xian-ying", EliteJiejie = "card:elite-i-shi-jiejie",
        QuotaMode = "identity:classic-shi-xxy-quota";
    private const string Hero = "mobile:shi-xin-xian-ying", Jiejie = "mobile:shi-jiejie", Qingshi = "mobile:shi-qingshi",
        Driver = "fixture:shi-xxy-driver", Watch = "fixture:shi-xxy-watch", Peer = "fixture:shi-xxy-peer", Quiet = "fixture:shi-xxy-quiet", Deck = "fixture:shi-xxy-deck";
    public static void OwnPrivateViewAtomicDiscardSuitQuotaAndSelfQingshiCold()
    {
        var s = Scene.Start(); s.Play();
        var before = s.V(0).HandCount; var hand = s.V(0).Hand.ToArray();
        s.ActivateJiejie();
        s.Need(s.P is { PlayerSeat: 0, IsPrivate: true } && s.G.CreateSnapshot(1).PendingDecision is null &&
            s.G.CreateSnapshot(0).PrivateRevealedCards!.Select(c => c.Id).Order().SequenceEqual(hand.Select(c => c.Id).Order()) &&
            s.G.CreateSnapshot(1).PrivateRevealedCards?.Any(c => hand.Any(h => h.Id == c.Id)) != true,
            "Only the actual skill owner receives the complete private real hand view and suit choices.");
        s.Cold(); s.Answer(c => Branch(c) == "Spade"); s.AtWatch();
        var root = s.G.ResolutionStack.OfType<ProgramSkillFrame>().Single(f => f.SkillId == Jiejie);
        var paid = s.G.CardMovements.Where(m => m.Reason.Value == "skill-program.mobile-shi-jiejie.discard").ToArray();
        s.Need(root.ShiXinXianYing?.Stage == ShiXinXianYingStage.JiejieChildren && paid.Length == 2 &&
            paid.Select(m => m.CardId).Order().SequenceEqual(hand.Where(c => c.Suit != Suit.Spade).Select(c => c.Id).Order()) &&
            s.G.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Single().Batch.Movements.Count == 2 &&
            s.E<ShiXinXianYingQingshiIssuedEvent>().Length == 0,
            "Jiejie discards the whole nonmatching hand group in one native logical batch, before its paid children or automatic Qingshi.");
        s.Cold(); s.Answer(c => c.Parameters.GetValueOrDefault("option-id") == "continue"); s.Play();
        s.Need(s.V(0).HandCount == before && s.E<ShiXinXianYingSuitAllowanceEvent>() is [{ Actor: 0, Suit: Suit.Spade }] &&
            s.E<ShiXinXianYingQingshiIssuedEvent>() is [{ Target: 0, FromJiejie: true, SameCamp: true }] &&
            s.E<ShiXinXianYingDrawReturnedEvent>() is [{ Recipient: 0, Actual: 2 }],
            "The uniquely leading first view issues one Qingshi; choosing oneself draws exactly two actual cards after the cost child.");
        var physical = hand.Where(c => c.Kind == CardKind.Slash).Select(c => c.Id).ToArray();
        var spadeAlcohol = hand.Where(c => c.Kind == CardKind.Alcohol && c.Suit == Suit.Spade).Select(c => c.Id).ToArray();
        var heartAlcohol = s.V(0).Hand.Where(c => c.Kind == CardKind.Alcohol && c.Suit == Suit.Heart).Select(c => c.Id).ToArray();
        s.UseAlcohol(spadeAlcohol[0]); s.Play();
        s.Slash(physical[0], 1); s.Play();
        s.Need(heartAlcohol.Length == 2 && s.G.GetHumanLegalActions().Any(a => a.CardId == heartAlcohol[0] && a.Kind == LegalActionKind.Alcohol),
            "The selected-suit Alcohol does not consume the ordinary Alcohol quota.");
        s.UseAlcohol(heartAlcohol[0]); s.Play();
        s.Need(s.G.GetHumanLegalActions().Any(a => a.CardId == physical[1] && a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([1])) &&
            !s.G.GetHumanLegalActions().Any(a => a.CardId == physical[1] && a.Kind == LegalActionKind.Slash && a.TargetSeats.SequenceEqual([2])),
            "The granted suit permits another real Slash while retaining the native distance restriction.");
        s.Slash(physical[1], 1); s.Play();
        s.Need(!s.G.GetHumanLegalActions().Any(a => a.CardId == heartAlcohol[1] && a.Kind == LegalActionKind.Alcohol) &&
            s.G.GetHumanLegalActions().Any(a => a.CardId == spadeAlcohol[1] && a.Kind == LegalActionKind.Alcohol),
            "After an ordinary other-suit Alcohol, only the granted suit continues past the real quota.");
        s.UseAlcohol(spadeAlcohol[1]); s.Play(); s.Slash(physical[2], 1); s.Play(); s.Cold();
        s.Need(s.G.GetHumanLegalActions().All(a => a.ProgramSkillId != Jiejie), "The actual own Play phase consumes its single Jiejie activation.");
        s.Replay();
    }
    public static void EliteJiejieThirdUniqueLeaderAndTieCold()
    {
        foreach (var (hero, skill) in new[] { (Hero, Jiejie), (EliteHero, EliteJiejie) })
        {
            var stock = Enumerable.Range(0, 48)
                .Select(i => new ContentDeckPhysicalCard("standard:crossbow", Suit.Heart, i % 13 + 1)).ToArray();
            var probe = Scene.StartQuota(hero, stock);
            // Keep every normal draw a heart. Successive views now have 1, 2, 2 and 3 distinct suits.
            for (var seat = 1; seat < 4; seat++)
                stock[probe.V(seat).Hand[0].Id - 1] = new("standard:crossbow", Suit.Spade, 5);
            stock[probe.V(3).Hand[1].Id - 1] = new("standard:crossbow", Suit.Club, 7);
            var s = Scene.StartQuota(hero, stock);
            int[] suitCounts = [1, 2, 2, 3];
            for (var actor = 0; actor < 4; actor++)
            {
                s.Reach(() => s.P is { Kind: DecisionKind.PlayCard } p && p.PlayerSeat == actor);
                var hand = s.V(actor).Hand;
                s.Need(hand.Select(card => card.Suit).Distinct().Count() == suitCounts[actor],
                    "The actual hand contains the expected distinct suits before viewing.");
                s.ActivateJiejie(actor, skill);
                s.Need(s.P is { PlayerSeat: 0, IsPrivate: true } prompt && prompt.SkillPrompt?.SkillId == skill &&
                    s.G.CreateSnapshot(0).PrivateRevealedCards!.Select(c => c.Id).Order().SequenceEqual(hand.Select(c => c.Id).Order()) &&
                    Enumerable.Range(1, 3).All(seat => s.G.CreateSnapshot(seat) is { PendingDecision: null } view &&
                        view.PrivateRevealedCards?.Count is null or 0),
                    "Only Xin Xian Ying sees the exact private hand and can choose a suit.");
                if (actor == 3) s.Cold();
                s.Answer(c => Branch(c) == "Heart");
                var enemyQingshi = actor == 1 || (actor == 3 && skill == EliteJiejie);
                if (enemyQingshi)
                {
                    s.ReachDiscard(skill);
                    s.Answer(c => Branch(c) == "discard" && c.Targets.SequenceEqual([0]));
                    s.ReachDiscard(skill);
                    s.Need(s.P!.Choices.All(c => c.Cards.Count == 0), "Enemy hand payment exposes positions only.");
                    if (actor == 3) s.Cold();
                    s.Answer(c => Branch(c) == "discard" && c.Targets.SequenceEqual([actor]));
                }
                s.Reach(() => s.P is { Kind: DecisionKind.PlayCard } p && p.PlayerSeat == actor);
                var expected = actor == 0 ? 1 : actor == 3 && skill == EliteJiejie ? 3 : 2;
                var issued = s.E<ShiXinXianYingQingshiIssuedEvent>();
                var progress = s.V(0).SkillRuntimeStates!.Single(state => state.SkillId == skill).PublicRuleStates!
                    .Single(state => state.StateId == "qingshi-round");
                s.Need(issued.Length == expected && progress.Value == expected &&
                    issued.All(e => e.FromJiejie && e.Source.SkillId == skill && e.Round == issued[0].Round) &&
                    issued[^1].Target == (expected == 3 ? 3 : expected - 1) &&
                    s.G.GetLegalActions(actor).All(a => a.ProgramSkillId != skill),
                    "A tie never triggers Qingshi. Only Elite I grants a third unique leader, still once per Play phase.");
                if (actor < 3) s.EndPlay(actor);
            }
            s.Cold();
            s.Replay();
        }
    }

    private static string? Branch(PromptChoice c) => c.Parameters.GetValueOrDefault("branch");
    private static string? Key(PromptChoice c) => c.Parameters.GetValueOrDefault("program-action");
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(i => G.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
        public PlayerSnapshot V(int seat) => G.CreateSnapshot(seat).Players.Single(p => p.Seat == seat);
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public void Play() => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        public void AtWatch() => Reach(() => P?.SkillPrompt?.SkillId == Watch);
        public void Incoming() => Accept(new UseProgramSkillCommand(0, Driver, "incoming", [], [], G.Revision, P!.PromptId));
        public void EndPlay(int actor) => Accept(new EndPlayPhaseCommand(actor, G.Revision, P!.PromptId));
        public void ReachDiscard(string skill) => Reach(() => P is { PlayerSeat: 0 } p &&
            p.SkillPrompt?.SkillId == skill && p.Choices.Any(c => Branch(c) == "discard"));
        public void ActivateJiejie(int actor = 0, string skill = Jiejie)
        {
            var a = G.GetLegalActions(actor).Single(a => a.ProgramSkillId == skill);
            Accept(new UseProgramSkillCommand(actor, skill, a.ProgramActivationId!, [], [], G.Revision, P!.PromptId) { SkillOwnerSeat = a.ProgramSkillOwnerSeat });
        }
        public void UseAlcohol(int card)
        { var a = G.GetHumanLegalActions().First(a => a.Kind == LegalActionKind.Alcohol && a.CardId == card); Accept(new PlayCardCommand(0, card, a.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind)); }
        public void Slash(int card, int target)
        { var a = G.GetHumanLegalActions().First(a => a.Kind == LegalActionKind.Slash && a.CardId == card && a.TargetSeats.SequenceEqual([target])); Accept(new PlayCardCommand(0, card, a.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind)); }
        public void Answer(Func<PromptChoice, bool> pick)
        { var p = P!; var c = p.Choices.FirstOrDefault(pick); Need(c is not null, "Expected original current native choice."); Accept(new AnswerPromptCommand(p.PlayerSeat, p.PromptId, c!.Id, G.Revision)); }
        public void Reach(Func<bool> ready)
        {
            for (var i = 0; i < 220; i++)
            {
                if (ready()) return;
                if (P is { PlayerSeat: 0 } p)
                {
                    if (p.Kind == DecisionKind.SelectFaction) { Answer(_ => true); continue; }
                    if (p.Choices.Any(c => Key(c) == "skip")) { Answer(c => Key(c) == "skip"); continue; }
                    if (p.Kind is DecisionKind.RespondSlash or DecisionKind.RespondDodge or DecisionKind.Nullification)
                    { Answer(c => c.Cards.Count == 0 && c.Parameters.GetValueOrDefault("conversion-skill-id") is null); continue; }
                    throw new InvalidOperationException("Unexpected native Xin Xian Ying boundary. " + Dump());
                }
                Need(G.State.Winner == Winner.None, "The real fixture keeps all participants alive."); Accept(new AdvanceOneStepCommand(G.Revision));
            }
            Need(false, "Missing bounded Xin Xian Ying boundary.");
        }
        public void Cold()
        { var before = State(); G = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry); Need(before == State(), "Cold restore retains actual actor, private view, suit benefit and unpaid/paid child state."); }
        public void Replay()
        { var before = State(); G = GameReplay.Replay(G.CreateCheckpoint().Options, G.AcceptedCommands, registry); Need(before == State(), "The actual command journal reproduces native shared choices and real entity movements."); }
        private void Accept(GameCommand command)
        { var r = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([command])).Single()); Need(r.Accepted, r.Error?.Message ?? "Rejected actual native command."); }
        public void Need(bool okay, string message) { if (!okay) throw new InvalidOperationException(message + " " + Dump()); }
        private string State() => JsonSerializer.Serialize(new { Views = Enumerable.Range(0, 4).Select(i => SnapshotJson.Serialize(G.CreateSnapshot(i))).ToArray(), G.CardMovements,
            Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray(), Events = G.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray() });
        private string Dump() => JsonSerializer.Serialize(new { G.State.TurnNumber, G.State.Phase, P, Hand = V(0).Hand,
            SuitGrants = E<ShiXinXianYingSuitAllowanceEvent>(), Draws = E<ShiXinXianYingDrawReturnedEvent>(),
            AlcoholActions = E<CardActionAcceptedEvent>().Where(e => e.Action.EffectiveKind == CardKind.Alcohol).Select(e => new { e.Action.ActionId, e.Action.ActorSeat, e.Action.EffectiveSuit }).ToArray(),
            Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray() });
        public static Scene StartQuota(string hero, ContentDeckPhysicalCard[] stock)
        {
            string[] generals = [hero, Peer + "-1", Peer + "-2", Peer + "-3"];
            var registry = ContentRegistry.Build(new StandardContentPackage(), new QuotaFixture(generals, stock));
            var game = GameEngine.CreateStandard(new GameOptions
            {
                Seed = 47, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3],
                HumanRole = Role.Lord, ModeId = QuotaMode, UseInteractiveSetup = true,
                UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
            }, registry);
            var scene = new Scene(game, registry);
            scene.Need(registry.Generals[hero].SkillIds.SequenceEqual([hero == Hero ? Jiejie : EliteJiejie, Qingshi]),
                "Both editions use the same Qingshi and their own Jiejie.");
            scene.Accept(new StartGameCommand());
            scene.Reach(() => scene.P?.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
            while (scene.P is { Kind: DecisionKind.SelectGeneral } p)
            {
                scene.Accept(new SelectGeneralCommand(p.PlayerSeat, generals[p.PlayerSeat], game.Revision, p.PromptId));
                scene.Reach(() => scene.P?.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
            }
            return scene;
        }
        public static Scene Start(bool shared = false)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(shared));
            ShanheStartingCard[] hand = [new(CardKind.Slash, Suit.Spade, 4), new(CardKind.Slash, Suit.Spade, 5), new(CardKind.Slash, Suit.Spade, 6), new(CardKind.Alcohol, Suit.Spade, 8), new(CardKind.Alcohol, Suit.Spade, 9), new(CardKind.Alcohol, Suit.Heart, 6), new(CardKind.Peach, Suit.Club, 7)];
            var enemies = Enumerable.Range(1, 3).Select(i => new ShanheCombatantDefinition(shared && i == 1 ? Hero : Peer, Hp: shared && i == 1 ? 3 : 8)
                { StartingHand = [new(CardKind.Peach, Suit.Heart, 2)] }).ToArray();
            var setup = new ShanheBattleSetup(633, 1, "shi-xxy-native", shared ? Peer : Hero, 3, 0, 0, 0, 0, [Driver, Watch], hand, [], enemies, [], new string('f', 64));
            var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
                HumanRole = null, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false,
                AdvanceAfterHumanCommands = false, MaxTurns = 6 }, registry);
            var scene = new Scene(game, registry); scene.Accept(new StartGameCommand()); return scene;
        }
    }
    private sealed class QuotaFixture(string[] generals, ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-xxy-quota", new(1, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, Hero, EliteHero);
            for (var seat = 1; seat < generals.Length; seat++)
                b.AddGeneral(new(generals[seat], $"测试座位{seat}", "", "standard:none", "qun", 4));
            b.AddDeck(new(Deck, "诫节固定牌堆", 4, 0, []) { PhysicalCards = stock });
            b.AddMode(new(QuotaMode, "诫节轮次", 4, 4,
                new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Rebel)] = 3 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
    private sealed class Fixture(bool shared) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-xxy", new(1, 0, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, Hero);
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
             {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":20,"priority":0}],
              "triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}],
              "activations":[{"id":"incoming","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"damage","target":"owner","amount":1}]}]},
             {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid-group","window":"cardsMoved","subject":"owner","sourceZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill-program.mobile-shi-jiejie.discard"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}]},
             {"id":"{{Quiet}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]}
            ]}
            """;
            var presentation = new Dictionary<string, object> { [Driver] = new { name = "真实命令驱动", description = "实际原生伤害与固定手牌。" },
                [Watch] = new { name = "成本子结算", description = "同组弃牌后暂停。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } },
                [Quiet] = new { name = "安静同桌", description = "固定摸牌数量。" } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = presentation }));
            foreach (var (id, p) in catalog.Programs) b.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = p, ProgramPresentation = catalog.Presentations[id] });
            b.AddGeneral(new(Peer, "同势力异阵营", "", Quiet, "wei", 8));
            b.AddDeck(new(Deck, "固定实体牌堆", 0, 0, []) { PhysicalCards = Enumerable.Range(0, 80).Select(i => new ContentDeckPhysicalCard(shared ? "standard:peach" : "standard:alcohol", shared && i % 2 == 0 ? Suit.Diamond : Suit.Heart, 7)).ToArray() });
            b.AddMode(new(ShanheBattleSetup.BattleModeId, "势辛宪英真实阵营与私有观看", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team, TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
