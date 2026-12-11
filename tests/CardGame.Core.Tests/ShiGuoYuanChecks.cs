using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ShiGuoYuanChecks
{
    private const string Hero = "mobile:shi-guo-yuan", Qingdao = "mobile:shi-qingdao", Xiugeng = "mobile:shi-xiugeng", Chenshe = "mobile:shi-chenshe",
        Driver = "fixture:shi-guo-yuan-driver", Watch = "fixture:shi-guo-yuan-watch", Quiet = "fixture:shi-guo-yuan-quiet", Aggressor = "fixture:shi-guo-yuan-aggro",
        Peer = "fixture:shi-guo-yuan-peer", Foe = "fixture:shi-guo-yuan-foe", Deck = "fixture:shi-guo-yuan-deck";
    private const string PeakHero = "card:peak-doudizhu-shi-guo-yuan", PeakQingdao = "card:peak-doudizhu-shi-qingdao";
    private const string PeakDrawReason = "skill.card-peak-doudizhu-shi-guo-yuan.qingdao.draw";
    public static void FrozenComparisonPersistentLimitAndLatestRecordCold()
    {
        var s = Scene.Start(); s.Offer(Xiugeng); s.Activate(); s.Record([0, 1]); s.Play();
        var first = s.E<ShiGyRecordCommittedEvent>().Single();
        s.Need(s.E<ShiGyComparedEvent>().Single(e => e.Target == 0) is { ActualHand: 5, RecordedHand: 5, DrawTwo: true, RaiseLimit: true } &&
            s.V(0).HandCount == 7 && s.E<ShiGyHandLimitRaisedEvent>().Count(e => e.Target == 0) == 1,
            "Equality freezes both branches before drawing two real cards; the added cards cannot erase the hand-limit benefit.");
        s.End(); s.Reach(() => s.E<ShiGyComparedEvent>().Any(e => e.Target == 1) && s.V(1).HandCount == 3);
        s.Need(s.E<ShiGyComparedEvent>().Single(e => e.Target == 1) is { ActualHand: 1, RecordedHand: 1, DrawTwo: true, RaiseLimit: true } &&
            s.V(1).HandCount == 3 && s.V(1).HandLimit == s.V(1).Hp + 1,
            "The exact recorded other player receives both effects at their real draw-phase start.");
        // TurnBeforeStart belongs to upcoming turn five; the public counter is
        // still four until the native prelude completes and TurnStarted commits.
        s.Reach(() => s.G.ResolutionStack.OfType<BeiMiHuTurnPreludeFrame>().Any(f => f.Proof.UpcomingTurnNumber == 5 && f.Proof.UpcomingOwnerSeat == 0) &&
            s.P?.SkillPrompt?.SkillId == Xiugeng && s.P.Choices.Any(c => Key(c) == "activate"));
        s.Activate(); s.Record([2]); s.Play();
        s.Need(s.E<ShiGyRecordCommittedEvent>().Last() is { Count: 1 } replacement && replacement.FrameId != first.FrameId &&
            s.E<ShiGyHandRecordedEvent>().Where(e => e.FrameId == replacement.FrameId).Select(e => e.Target).SequenceEqual([2]) &&
            s.E<ShiGyComparedEvent>().Count(e => e.Target == 0) == 1,
            "A new one-person record replaces the full previous list, so the former self target no longer triggers.");
        var limit = s.V(0).HandLimit; s.Skill("drop-xiugeng"); s.Play(); s.Cold();
        s.Need(s.V(0).HandLimit == limit && s.E<ShiGyHandLimitRaisedEvent>().Count(e => e.Target == 0) == 1,
            "An already applied permanent hand-limit increase remains after Xiugeng is lost through the shared mutation layer."); s.Replay();
    }

    internal static void QingdaoOmitsEmptyHandUseAndKeepsRealBenefits()
    {
        Check(withEquipment: true);
        Check(withEquipment: false);

        static void Check(bool withEquipment)
        {
            var dodge = new ShanheStartingCard(CardKind.Dodge, Suit.Heart, 2);
            var crossbow = new ShanheStartingCard(CardKind.Crossbow, Suit.Club, 1);
            var s = Scene.Start(aggressor: true, startingHand: withEquipment ? [dodge, crossbow] : [dodge]);
            s.Play();
            var dodgeId = s.V(0).Hand.Single(card => card.Kind == CardKind.Dodge).Id;
            var crossbowId = s.V(0).Hand.SingleOrDefault(card => card.Kind == CardKind.Crossbow)?.Id;
            var hp = s.V(0).Hp;
            s.End();
            s.Reach(() => s.P is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge });
            var slash = s.G.ResolutionStack.OfType<CardUseFrame>().Last();
            s.Need(slash is { SourceSeat: 1, CardKind: CardKind.Slash, Action.PhysicalCards: [{ CardKind: CardKind.Slash }] },
                "Another actor uses a real physical Slash against Guo Yuan.");
            s.Answer(choice => choice.Cards.SequenceEqual([dodgeId]));
            s.Offer(Qingdao);
            s.Need(s.V(0).Hp == hp && s.V(0).HandCount == (withEquipment ? 1 : 0) &&
                s.E<CardUseFinishedEvent>().Any(fact => fact.ResolutionId == slash.Id && fact.CardId == slash.CardId) &&
                s.G.CardMovements.Any(move => move.CardId == dodgeId && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.ResponseFinished) &&
                s.G.CardMovements.Any(move => move.CardId == slash.CardId && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.UseFinished),
                "The accepted Dodge pays the real entity without damage, and the original Slash has finished in the discard pile.");
            s.Activate();
            s.Reach(() => s.P?.SkillPrompt?.SkillId == Qingdao && s.P.Choices.Any(choice => Branch(choice) == "obtain"));
            var frame = s.G.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Qingdao);
            s.Cold();
            if (withEquipment)
            {
                s.Answer(choice => Branch(choice) == "use");
                s.Answer(choice => Branch(choice) == "native" && choice.Cards.SequenceEqual([crossbowId!.Value]));
                s.Reach(() => s.E<ShiGyNativeReturnedEvent>().Any(fact => fact.FrameId == frame.Id));
                s.Need(s.V(0).Equipment.Any(card => card.Id == crossbowId) &&
                    s.E<ShiGyNativeIssuedEvent>().Any(fact => fact.FrameId == frame.Id && fact.CardId == crossbowId),
                    "Qingdao retains the legal use and installs the actual remaining Crossbow through native resolution.");
                return;
            }

            s.Need(s.P!.Choices.All(choice => Branch(choice) != "use"),
                "With the sole hand card already paid as Dodge, Qingdao cannot offer to use a hand card.");
            s.Answer(choice => Branch(choice) == "obtain");
            s.Need(s.E<ShiGyBenefitObtainedEvent>().Single(fact => fact.FrameId == frame.Id).CardId == slash.CardId &&
                s.V(0).Hand.Single().Id == slash.CardId && s.G.CardMovements.Any(move => move.CardId == slash.CardId &&
                    move.From == CardLocation.DiscardPile && move.To == CardLocation.Hand(0)),
                "The remaining choice obtains the exact finished Slash from the discard pile.");
        }
    }

    internal static void PeakQingdaoClaimsDiscardOrDrawsCold()
    {
        Check(PeakHero, PeakQingdao, dodge: true);
        Check(PeakHero, PeakQingdao, dodge: false);
        Check(Hero, Qingdao, dodge: false);

        static void Check(string hero, string skill, bool dodge)
        {
            var hand = new ShanheStartingCard(dodge ? CardKind.Dodge : CardKind.Crossbow, Suit.Heart, 2);
            var scene = Scene.Start(aggressor: true, startingHand: [hand], hero: hero);
            scene.Play();
            var skillIds = scene.V(0).Skills!.Select(item => item.ContentId).ToArray();
            scene.Need(new[] { skill, Xiugeng, Chenshe }.All(skillIds.Contains),
                "The selected edition keeps its own Qingdao and shares the two unchanged skills.");
            var beforeHp = scene.V(0).Hp;
            var handCard = scene.V(0).Hand.Single().Id;
            scene.End();
            if (dodge)
            {
                scene.Reach(() => scene.P is { PlayerSeat: 0, Kind: DecisionKind.RespondDodge });
                scene.Answer(choice => choice.Cards.SequenceEqual([handCard]));
            }

            scene.Offer(skill);
            scene.Need(scene.V(0).Hp == beforeHp - (dodge ? 0 : 1),
                "The completed opponent Slash reaches the expected Qingdao damage branch.");
            scene.Activate();
            scene.Reach(() => scene.P?.SkillPrompt?.SkillId == skill && scene.P.Choices.Any(choice => Branch(choice) == "obtain"));
            var frame = scene.G.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == skill);
            var original = scene.E<CardUseFinishedEvent>().Single(fact => fact.ResolutionId == frame.ShiGuoYuan!.OriginalUse);
            scene.Cold();
            scene.Answer(choice => Branch(choice) == "obtain");
            if (!dodge && hero == PeakHero)
            {
                scene.Offer(Watch);
                scene.Need(scene.G.ResolutionStack.OfType<NativeDrawAttemptFrame>().Single().Context is
                    { ParentFrameId: var parent, RecipientSeat: 0, RequestedCount: 1 } && parent == frame.Id,
                    "A normal draw-start observer can suspend the original Qingdao fallback exactly once.");
                scene.Cold();
                scene.Answer(choice => Key(choice) == "skip");
            }
            scene.Reach(() => scene.G.ResolutionStack.All(item => item.Id != frame.Id));

            var obtained = scene.E<ShiGyBenefitObtainedEvent>().SingleOrDefault(fact => fact.FrameId == frame.Id);
            var draw = scene.E<NativeDrawAttemptStartedEvent>().SingleOrDefault(fact => fact.Context.ParentFrameId == frame.Id);
            if (dodge)
            {
                scene.Need(draw is null && obtained?.CardId == original.CardId && scene.G.CardMovements.Any(move =>
                        move.CardId == original.CardId && move.From == CardLocation.DiscardPile && move.To == CardLocation.Hand(0)),
                    "Peak Qingdao claims the exact available Slash from discard without requesting a draw.");
            }
            else if (hero == PeakHero)
            {
                var reason = new CardMoveReason(PeakDrawReason);
                scene.Need(obtained is null && draw is { Context: { RecipientSeat: 0, RequestedCount: 1, Reason: var source } } &&
                    source == reason && scene.G.CardMovements.Count(move => move.Reason == reason &&
                        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0)) == 1,
                    "Without a discarded Dodge, Peak Qingdao requests one native draw even with Dodges in the draw pile.");
            }
            else
            {
                scene.Need(draw is null && obtained is { RequestedKind: CardKind.Dodge, CardId: { } card } &&
                    scene.G.CardMovements.Any(move => move.CardId == card && move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0)),
                    "The mobile version still obtains a matching Dodge directly from the draw pile.");
            }

            scene.Cold();
        }
    }

    private static string? Key(PromptChoice c) => c.Parameters.GetValueOrDefault("program-action");
    private static string? Branch(PromptChoice c) => c.Parameters.GetValueOrDefault("branch");
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(i => G.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
        public PlayerSnapshot V(int seat) => G.CreateSnapshot(seat).Players.Single(p => p.Seat == seat);
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public void Play() => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        public void End() => Accept(new EndPlayPhaseCommand(0, G.Revision, P!.PromptId));
        public void Skill(string id, int[]? targets = null) => Accept(new UseProgramSkillCommand(0, Driver, id, [], targets ?? [], G.Revision, P!.PromptId));
        public void Offer(string id) => Reach(() => P?.SkillPrompt?.SkillId == id && P.Choices.Any(c => Key(c) == "activate"));
        public void Activate() { Answer(c => Key(c) == "activate"); }
        public void Record(int[] seats)
        {
            Reach(() => P?.Choices.Any(c => Branch(c) == "record") == true);
            foreach (var seat in seats) Answer(c => Branch(c) == "record" && c.Targets.SequenceEqual([seat]));
            Cold(); Answer(c => Branch(c) == "finish");
        }
        public void Answer(Func<PromptChoice, bool> pick)
        { var p = P!; var c = p.Choices.FirstOrDefault(pick); Need(c is not null, "Missing exact original native choice."); Accept(new AnswerPromptCommand(p.PlayerSeat, p.PromptId, c!.Id, G.Revision)); }
        public void Reach(Func<bool> ready)
        {
            for (var step = 0; step < 350; step++)
            {
                if (ready()) return;
                if (P is { PlayerSeat: 0 } p)
                {
                    if (p.Kind == DecisionKind.SelectFaction) { Answer(_ => true); continue; }
                    if (p.Choices.Any(c => Key(c) == "skip")) { Answer(c => Key(c) == "skip"); continue; }
                    if (p.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying)
                    { Answer(c => c.Cards.Count == 0 && c.Parameters.GetValueOrDefault("conversion-skill-id") is null); continue; }
                    throw new InvalidOperationException("Unexpected Shi Guo Yuan native prompt. " + Dump());
                }
                Need(G.State.Winner == Winner.None, "Bounded native fixture remains alive."); Accept(new AdvanceOneStepCommand(G.Revision));
            }
            Need(false, "Missing bounded actual native boundary.");
        }
        public void Cold()
        { var expected = State(); G = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry); Need(expected == State(), "Cold recovery preserves original record, native use and already-paid rescue children."); }
        public void Replay()
        { var expected = State(); G = GameReplay.Replay(G.CreateCheckpoint().Options, G.AcceptedCommands, registry); Need(expected == State(), "The accepted native command journal reproduces all physical payments and frame returns."); }
        public void Need(bool okay, string why) { if (!okay) throw new InvalidOperationException(why + " " + Dump()); }
        private void Accept(GameCommand command)
        { var result = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([command])).Single()); Need(result.Accepted, result.Error?.Message ?? "Rejected native Guo Yuan command."); }
        private string State() => JsonSerializer.Serialize(new { Views = Enumerable.Range(0, 4).Select(i => SnapshotJson.Serialize(G.CreateSnapshot(i))).ToArray(),
            Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray(), G.CardMovements, Events = G.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray(), Commands = CommandJson.Serialize(G.AcceptedCommands) });
        private string Dump() => JsonSerializer.Serialize(new { G.State.TurnNumber, P, Compared = E<ShiGyComparedEvent>(), Paid = E<ShiGyDiscardPaidEvent>(),
            Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray() });
        public static Scene Start(bool aggressor = false, IReadOnlyList<ShanheStartingCard>? startingHand = null, string hero = Hero)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hero));
            var hand = startingHand ?? [new(CardKind.Slash, Suit.Spade, 5), new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Dodge, Suit.Heart, 3), new(CardKind.Peach, Suit.Heart, 4), new(CardKind.Alcohol, Suit.Club, 6)];
            var foes = Enumerable.Range(1, 3).Select(seat => new ShanheCombatantDefinition(aggressor && seat == 1 ? Foe : Peer, Hp: 8)
            { StartingHand = [new(aggressor && seat == 1 ? CardKind.Slash : CardKind.Peach, Suit.Heart, 7)] }).ToArray();
            var setup = new ShanheBattleSetup(631, 1, "shi-guo-yuan-native", hero, 3, 0, 0, 0, 0, [Driver, Watch], hand, [], foes, [], new string('a', 64));
            var g = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null,
                HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
                UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 12 }, registry);
            var s = new Scene(g, registry); s.Accept(new StartGameCommand()); return s;
        }
    }
    private sealed class Fixture(string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-guo-yuan", new(1, 0, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, Hero, hero);
            var drawObserver = hero == PeakHero ? """
                ,{"id":"fallback-draw","window":"nativeDrawStarting","subject":"owner","optional":true,"isSkillInvocation":false,
                  "effects":[{"op":"chooseOption","target":"owner","resultBind":"draw","options":[{"id":"continue"}]}]}
                """ : "";
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
              {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":20,"priority":0}],
               "triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}],
               "activations":[
                 {"id":"damage-eight","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":8}]},
                 {"id":"drop-xiugeng","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["{{Xiugeng}}"],"sourceBind":"{{Quiet}}"}]}
               ]},
              {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid-discard","window":"discardPileReceived","subject":"owner","discardOwnerScope":"own","movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-guo-yuan.discard"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}{{drawObserver}}]},
              {"id":"{{Quiet}}","revision":1,"triggers":[
                {"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]},
                {"id":"no-play","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]},
              {"id":"{{Aggressor}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]}
            ]}
            """;
            var presentations = new Dictionary<string, object> { [Driver] = new { name = "真实濒死与技能变更驱动", description = "真实伤害与共享技能变更。" },
                [Watch] = new { name = "付款观察", description = "真实弃牌子结算。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } }, [Quiet] = new { name = "安静同桌", description = "保留真实回合。" }, [Aggressor] = new { name = "原生进攻者", description = "实际AI出牌。" } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = presentations }));
            foreach (var (id, program) in catalog.Programs) b.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = program, ProgramPresentation = catalog.Presentations[id] });
            b.AddGeneral(new(Peer, "真实同桌", "", Quiet, "wei", 8)); b.AddGeneral(new(Foe, "真实原生进攻者", "", Aggressor, "wei", 8));
            b.AddDeck(new(Deck, "固定实体牌堆", 0, 0, []) { PhysicalCards = Enumerable.Range(0, 80).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2)).ToArray() });
            b.AddMode(new(ShanheBattleSetup.BattleModeId, "势国渊真实记录与顺序救援", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [hero, Peer, Foe], ModeKind: ContentModeKind.Team, TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
