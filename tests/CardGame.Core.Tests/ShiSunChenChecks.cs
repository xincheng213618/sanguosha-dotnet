using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ShiSunChenChecks
{
    private const string Hero = "mobile:shi-sun-chen", Nigu = "mobile:shi-nigu", Lulian = "mobile:shi-lulian", Driver = "fixture:shi-sun-chen-driver", WatchSkill = "fixture:shi-sun-chen-watch",
        Quiet = "fixture:shi-sun-chen-quiet", Shield = "fixture:shi-sun-chen-shield", Spent = "fixture:shi-sun-chen-spent", Peer = "fixture:shi-sun-chen-peer", Deck = "fixture:shi-sun-chen-deck";
    private const string OverseasHero = "card:overseas-shi-sun-chen", OverseasNigu = "card:overseas-shi-nigu", OverseasLulian = "card:overseas-shi-lulian";

    public static void DistinctCostPrivateCommitmentsNativeGiftsAndDamageQuotaCold()
    {
        var s = Scene.Start(); s.Play(); var peach = s.V(0).Hand.Single(c => c.Kind == CardKind.Peach).Id; var dodge = s.V(0).Hand.Single(c => c.Kind == CardKind.Dodge).Id; var armor = s.V(0).Equipment.Single().Id;
        var donated = s.V(1).Hand.Single().Id; s.ActivateNigu(); s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.Cards);
        s.Need(s.P!.MinimumCardCount == 0 && s.P.Choices.Any(c => Branch(c) == "pay"), "Nigu publishes the genuine zero-card option before any independent commitment.");
        s.Answer(c => Branch(c) == "add" && c.Cards.SequenceEqual([peach]));
        s.Need(s.P!.Choices.All(c => !c.Cards.Contains(dodge)) && s.Zone(peach) == CardLocation.Hand(0), "Selecting one Heart suppresses the other Heart without paying an individual click.");
        s.Answer(c => Branch(c) == "add" && c.Cards.SequenceEqual([armor])); s.Cold(); s.Answer(c => Branch(c) == "pay"); s.Watch("cost");
        var original = s.Root!.Id;
        s.Need(s.E<ShiScCostPaidEvent>().Single() is { Count: 2 } && s.E<NativeLogicalDiscardInvocationRecordedEvent>().Count(e => e.ParentFrameId == original && e.ActualCount == 2 && e.Reason.Value == "skill.mobile-shi-sun-chen.nigu.discard") == 1 &&
            s.Zone(peach) == CardLocation.DiscardPile && s.Zone(armor) == CardLocation.DiscardPile && s.E<ShiScVoteRevealedEvent>().Length == 0,
            "One real logical HE discard pays both different suits before its native observer child and before any vote is revealed.");
        s.Cold(); s.Continue("cost"); s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.Votes);
        var participants = s.Root!.ShiSunChen!.Participants.ToArray(); s.Need(participants.SequenceEqual([1, 2, 3]), "The post-payment attack range freezes all living other participants.");
        for (var i = 0; i < participants.Length; i++)
        {
            var index = i; s.Reach(() => s.Root?.ShiSunChen is { Stage: ShiScStage.Votes } r && r.Votes.Count == index && s.P?.PlayerSeat == participants[index]);
            var chooser = participants[i]; s.Need(s.P is { IsPrivate: true } && Enumerable.Range(0, 4).Where(seat => seat != chooser).All(seat => s.G.CreateSnapshot(seat).PendingDecision is null) &&
                s.E<ShiScVoteRevealedEvent>().Length == 0 && s.E<ShiScGiftPaidEvent>().Length == 0, "Every private commitment stays hidden and cannot pay a card before all participants have committed.");
            s.Cold(); s.Step();
        }
        s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.GiveCard);
        s.Need(s.E<ShiScVoteRevealedEvent>().Length == 3 && s.E<ShiScGiftPaidEvent>().Length == 0 && s.Zone(donated) == CardLocation.Hand(1), "The complete simultaneous decision reveals before the willing giver selects a genuine material.");
        s.Cold(); s.Play(); var arm = s.E<ShiScArmedEvent>().Single();
        s.Need(arm.Count == 2 && s.E<ShiScGiftPaidEvent>().Single() is { Seat: 1, CardId: var paid, From: var from, To: var to } && paid == donated && from == CardLocation.Hand(1) && to == CardLocation.Hand(0) &&
            s.Zone(donated) == CardLocation.Hand(0) && s.E<ShiScCostPaidEvent>().Length == 1 && s.G.GetHumanLegalActions().All(a => a.ProgramSkillId != Nigu), "One real ally gift and two actual refusals issue two damage charges without paying the original discard again.");
        s.Use("lose-nigu"); s.Play(); s.Need(s.V(0).Skills!.All(k => k.ContentId != Nigu), "The fixture genuinely removes Nigu before its already-issued damage charges are spent.");
        s.Use("source-less"); s.Play();
        s.Need(s.E<DamageAppliedEvent>().Any(e => e.SourceLess && e.TargetSeat == 0 && e.Amount == 1) && s.E<ShiScDamageConsumedEvent>().Length == 0, "An actual source-less damage does not borrow the placeholder source seat's outgoing Nigu charge.");
        s.Use("damage", [2]); s.Play(); s.Need(s.E<ShiScDamageConsumedEvent>().Length == 0, "Preventing the first real sourced damage preserves both next-damage charges.");
        for (var i = 0; i < 3; i++) { s.Use("damage", [2]); s.Play(); }
        s.Need(s.E<DamageAppliedEvent>().Where(e => e.SourceSeat == 0 && e.TargetSeat == 2 && !e.SourceLess).Select(e => e.Amount).SequenceEqual([2, 2, 1]) &&
            s.E<ShiScDamageConsumedEvent>().Length == 2 && s.E<ShiScDamageConsumedEvent>().All(e => e.ArmId == arm.FrameId), "The two issued actual-turn charges survive source loss and add one to two separate genuine damages, never to a third."); s.Cold(); s.Replay();

        var zero = Scene.Start(); zero.Play(); var before = zero.V(0).HandCount; zero.ActivateNigu(); zero.Reach(() => zero.Root?.ShiSunChen?.Stage == ShiScStage.Cards); zero.Answer(c => Branch(c) == "pay"); zero.Play();
        zero.Need(zero.E<ShiScCostPaidEvent>().Single().Count == 0 && zero.E<ShiScArmedEvent>().Single().Count == 2 && zero.V(0).HandCount == before + 1, "Zero discarded cards still resolve the original simultaneous choice and genuine gift.");
        zero.End(); zero.Play(); zero.Use("damage", [3]); zero.Play();
        zero.Need(zero.E<DamageAppliedEvent>().Last(e => e.TargetSeat == 3).Amount == 1 && zero.E<ShiScDamageConsumedEvent>().Length == 0, "Unspent charges expire with their original actual turn rather than following the next Play."); zero.Replay();
    }
    public static void LulianDuelDrawAndMomentumReturnCold()
    {
        var s = Scene.Start("duel");
        s.Play();
        var material = s.V(0).Hand.Single().Id;
        s.Native(CardKind.Duel, 3);
        s.Watch("draw");
        var root = s.Root!;
        var original = root.ShiSunChen!;
        s.Need(s.E<CardUseFinishedEvent>().Any(fact => fact.ResolutionId == original.UseId && fact.CardId == material) &&
            s.E<ShiScLulianBoundEvent>().Single() is { Chain: true, Draw: true, TargetCount: 1 } &&
            s.V(3).IsChained && s.E<ShiScDrawPaidEvent>().Single().Count == 1 &&
            s.E<NativeDrawInvocationRecordedEvent>().Count(fact => fact.ParentFrameId == root.Id) == 1 &&
            s.E<ShiScMomentumIssuedEvent>().Length == 0,
            "The finished Duel binds its original Lulian, chains the target and pays one native draw before momentum.");

        s.Cold();
        s.Continue("draw");
        s.Reach(() => s.Root is { ShiSunChen.Stage: ShiScStage.Momentum } resumed && resumed.Id == root.Id);
        s.Need(s.V(3).Hp < s.V(0).Hp && s.P!.Choices.All(choice => !choice.Targets.Contains(3)),
            "Mobile Lulian excludes the minimum-HP target from momentum.");
        var hp = s.V(0).Hp;
        s.Answer(choice => choice.Targets.SequenceEqual([0]));
        s.Play();
        s.Need(s.V(0).Hp == hp - 1 && s.E<ShiScMomentumIssuedEvent>().Length == 1 &&
            s.E<ShiScDrawPaidEvent>().Length == 1 && s.E<ShiScCompletedEvent>().Count(fact => fact.FrameId == root.Id) == 1,
            "The original Lulian resumes after its paid draw, resolves one momentum choice and completes once.");
    }

    public static void OverseasNiguKeepsPrivateGiftsWithoutDamageCharges()
    {
        var registry = StandardContentRegistry.CreateWithClassicGenerals();
        if (registry.Generals[OverseasHero] is not { CharacterId: "character:sun-chen", FactionId: "wu", BaseHp: 4 } overseas ||
            !overseas.SkillIds.SequenceEqual([OverseasNigu, OverseasLulian]) ||
            registry.Modes["identity:classic-8"].GeneralSelectionPoolIds is not { } pool ||
            !pool.Contains(OverseasHero) || !pool.Contains(Hero))
            throw new InvalidOperationException("The two Sun Chen editions have separate entries in the classic identity pool.");

        var s = Scene.Start(hero: OverseasHero);
        s.Play();
        var peach = s.V(0).Hand.Single(card => card.Kind == CardKind.Peach).Id;
        var dodge = s.V(0).Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        var armor = s.V(0).Equipment.Single().Id;
        var gift = s.V(1).Hand.Single().Id;
        s.ActivateNigu(OverseasNigu);
        s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.Cards);
        var root = s.Root!;
        s.Need(root.ShiSunChen?.Source.SkillId == OverseasNigu, "The overseas activation owns the original cost selection.");
        s.Answer(choice => Branch(choice) == "add" && choice.Cards.SequenceEqual([peach]));
        s.Need(s.P!.Choices.All(choice => !choice.Cards.Contains(dodge)), "A second Heart cannot be added to the overseas cost.");
        s.Answer(choice => Branch(choice) == "add" && choice.Cards.SequenceEqual([armor]));
        s.Answer(choice => Branch(choice) == "pay");
        s.Watch("cost");
        s.Need(s.E<ShiScCostPaidEvent>().Single() is { Count: 2 } paid && paid.FrameId == root.Id &&
            s.E<NativeLogicalDiscardInvocationRecordedEvent>().Count(fact => fact.ParentFrameId == root.Id && fact.ActualCount == 2) == 1 &&
            s.Zone(peach) == CardLocation.DiscardPile && s.Zone(armor) == CardLocation.DiscardPile,
            "The chosen Hand and Equipment entities are paid together before the first commitment.");
        s.Cold();
        s.Continue("cost");

        foreach (var seat in new[] { 1, 2, 3 })
        {
            s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.Votes && s.P?.PlayerSeat == seat);
            s.Need(s.P is { IsPrivate: true } && Enumerable.Range(0, 4).Where(viewer => viewer != seat)
                .All(viewer => s.G.CreateSnapshot(viewer).PendingDecision is null) &&
                s.E<ShiScVoteRevealedEvent>().Length == 0 && s.E<ShiScGiftPaidEvent>().Length == 0,
                "Every commitment stays private until all three players answer.");
            s.Step();
        }

        s.Reach(() => s.Root?.ShiSunChen?.Stage == ShiScStage.GiveCard);
        s.Need(s.E<ShiScVoteRevealedEvent>().Select(vote => (vote.Seat, vote.Give))
                .SequenceEqual([(1, true), (2, false), (3, false)]) && s.Zone(gift) == CardLocation.Hand(1),
            "After collective reveal one ally will give and two opponents refuse.");
        s.Cold();
        s.Play();
        s.Need(s.E<ShiScGiftPaidEvent>().Single() is { Seat: 1 } moved && moved.FrameId == root.Id && moved.CardId == gift &&
                moved.From == CardLocation.Hand(1) && moved.To == CardLocation.Hand(0) && s.Zone(gift) == moved.To &&
                s.G.CardMovements.Count(move => move.CardId == gift && move.From == moved.From && move.To == moved.To) == 1 &&
                s.E<ShiScArmedEvent>().Length == 0 && s.E<ShiScCompletedEvent>().Count(fact => fact.FrameId == root.Id) == 1,
            "The original gift arrives once and the two refusals leave no damage charges.");

        s.Use("damage", [3]);
        s.Play();
        s.Need(s.E<DamageAppliedEvent>().Single() is { SourceSeat: 0, TargetSeat: 3, Amount: 1 } &&
            s.E<ShiScDamageIssuedEvent>().Length == 0 && s.E<ShiScDamageConsumedEvent>().Length == 0,
            "The next actual outgoing damage remains one.");
        s.Replay();
    }

    public static void OverseasLulianCanChooseEitherTiedMinimumIncludingSelf()
    {
        foreach (var target in new[] { 0, 3 })
        {
            var s = Scene.Start("duel", OverseasHero, duelTargetHp: 5);
            s.Play();
            var duel = s.V(0).Hand.Single().Id;
            s.Native(CardKind.Duel, 3);
            s.Watch("draw");
            var root = s.Root!;
            var use = root.ShiSunChen!;
            s.Need(use.Source.SkillId == OverseasLulian &&
                s.E<CardUseFinishedEvent>().Any(fact => fact.ResolutionId == use.UseId && fact.CardId == duel) &&
                s.E<ShiScLulianBoundEvent>().Single() is { Chain: true, Draw: true, TargetCount: 1 } &&
                s.Zone(duel) == CardLocation.DiscardPile && s.V(3).IsChained &&
                s.E<NativeDrawInvocationRecordedEvent>().Count(fact => fact.ParentFrameId == root.Id) == 1 &&
                s.G.CardMovements.Count(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0) &&
                    move.Reason.Value == "skill.mobile-shi-sun-chen.lulian.draw") == 1,
                "The finished physical Duel chains its target and pays one native draw on the original overseas skill frame.");

            s.Cold();
            s.Continue("draw");
            s.Reach(() => s.Root is { ShiSunChen.Stage: ShiScStage.Momentum } resumed && resumed.Id == root.Id);
            var living = Enumerable.Range(0, 4).Select(s.V).Where(player => player.IsAlive).ToArray();
            var minimumHp = living.Min(player => player.Hp);
            s.Need(living.Where(player => player.Hp == minimumHp).Select(player => player.Seat).SequenceEqual([0, 3]) &&
                s.P!.Choices.Where(choice => Branch(choice) == "fire").SelectMany(choice => choice.Targets)
                    .Order().SequenceEqual(living.Select(player => player.Seat)),
                "Overseas momentum admits every living seat, including the owner and opponent tied for minimum HP.");

            var hp = s.V(target).Hp;
            s.Answer(choice => choice.Targets.SequenceEqual([target]));
            s.Play();
            s.Need(s.E<ShiScMomentumIssuedEvent>().Single() is { } issue && issue.FrameId == root.Id && issue.Target == target &&
                s.E<DamageAppliedEvent>().Single(fact => fact.Nature == DamageNature.Fire) is { SourceSeat: 0, Amount: 1 } hit &&
                hit.TargetSeat == target && s.V(target).Hp == hp - 1 &&
                s.E<ShiScDrawPaidEvent>().Count(fact => fact.FrameId == root.Id) == 1 &&
                s.E<ShiScCompletedEvent>().Count(fact => fact.FrameId == root.Id) == 1,
                "The selected minimum-HP seat takes one real fire damage and the original skill completes once.");
            s.Replay();
        }
    }

    private static string? Branch(PromptChoice c) => c.Parameters.GetValueOrDefault("branch");
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(i => G.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
        public ProgramSkillFrame? Root => G.ResolutionStack.OfType<ProgramSkillFrame>().LastOrDefault(f => f.ShiSunChen is not null);
        public PlayerSnapshot V(int seat) => G.CreateSnapshot(seat).Players.Single(p => p.Seat == seat);
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public CardLocation Zone(int id) => G.CreateCardZoneDiagnostics().Single(c => c.CardId == id).Location;
        public void Play() => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        public void End() => Accept(new EndPlayPhaseCommand(0, G.Revision, P!.PromptId));
        public void ActivateNigu(string skillId = Nigu) => Accept(new UseProgramSkillCommand(0, skillId, "distinct-suits-private-gifts", [], [], G.Revision, P!.PromptId));
        public void Use(string id, int[]? targets = null) => Accept(new UseProgramSkillCommand(0, Driver, id, [], targets ?? [], G.Revision, P!.PromptId));
        public void Watch(string option) => Reach(() => P?.SkillPrompt?.SkillId == WatchSkill && P.Choices.Any(c => c.Parameters.GetValueOrDefault("option-id") == option));
        public void Continue(string option) => Answer(c => c.Parameters.GetValueOrDefault("option-id") == option);
        public void Step() => Accept(new AdvanceOneStepCommand(G.Revision));
        public void Native(CardKind kind, int? target = null)
        {
            var a = G.GetHumanLegalActions().FirstOrDefault(a => a.CardId is { } id && V(0).Hand.Any(c => c.Id == id && c.Kind == kind) && a.ConversionSource is null && a.Kind != LegalActionKind.Recast && (target is null || a.TargetSeats.SequenceEqual([target.Value])));
            Need(a is not null, "The original physical Hand entity has its native action."); Accept(new PlayCardCommand(0, a!.CardId!.Value, a.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId));
        }
        public void Answer(Func<PromptChoice, bool> pick) { var p = P!; var c = p.Choices.FirstOrDefault(pick); Need(c is not null, "The exact original native prompt choice exists."); Accept(new AnswerPromptCommand(p.PlayerSeat, p.PromptId, c!.Id, G.Revision)); }
        public void Reach(Func<bool> ready)
        {
            for (var i = 0; i < 360; i++)
            {
                if (ready()) return;
                if (P is { PlayerSeat: 0 } p)
                {
                    if (p.Kind == DecisionKind.SelectFaction) { Answer(_ => true); continue; }
                    if (p.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip")) { Answer(c => c.Parameters.GetValueOrDefault("program-action") == "skip"); continue; }
                    if (p.Choices.Any(c => c.Parameters.ContainsKey("option-id"))) { Answer(c => c.Parameters.ContainsKey("option-id")); continue; }
                    if (p.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying) { Answer(c => c.Cards.Count == 0 && c.Parameters.GetValueOrDefault("conversion-skill-id") is null); continue; }
                    throw new InvalidOperationException("Unexpected Sun Chen native boundary. " + Dump());
                }
                Need(G.State.Winner == Winner.None, "The bounded table remains alive."); Step();
            }
            Need(false, "The original Sun Chen boundary was not reached.");
        }
        public void Cold() { var before = State(); G = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry); Need(State() == before, "Cold recovery preserves all independent private commitments and original paid native child."); }
        public void Replay() { var before = State(); G = GameReplay.Replay(G.CreateCheckpoint().Options, G.AcceptedCommands, registry); Need(State() == before, "The accepted journal reproduces original payment, actual-turn damage quota and completed-use effects."); }
        public void Need(bool good, string why) { if (!good) throw new InvalidOperationException(why + " " + Dump()); }
        private void Accept(GameCommand c) { var result = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([c])).Single()); Need(result.Accepted, result.Error?.Message ?? "Rejected Sun Chen native command."); }
        private string State() => JsonSerializer.Serialize(new { Views = Enumerable.Range(0, 4).Select(i => SnapshotJson.Serialize(G.CreateSnapshot(i))).ToArray(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray(), G.CardMovements, Events = G.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray(), Commands = CommandJson.Serialize(G.AcceptedCommands) });
        private string Dump() => JsonSerializer.Serialize(new { G.State.TurnNumber, P, Root?.ShiSunChen, Arm = E<ShiScArmedEvent>(), Hits = E<DamageAppliedEvent>(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray() });
        public static Scene Start(string scenario = "nigu", string hero = Hero, int duelTargetHp = 4)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(scenario, hero));
            ShanheStartingCard[] own = scenario == "draw-two" ? [new(CardKind.DrawTwo, Suit.Heart, 7)] : scenario == "duel" ? [new(CardKind.Duel, Suit.Heart, 7)] : [new(CardKind.Peach, Suit.Heart, 3), new(CardKind.Dodge, Suit.Heart, 4), new(CardKind.Slash, Suit.Spade, 7)];
            var setup = new ShanheBattleSetup(660, 1, "shi-sun-chen-native", hero, 4, 0, 0, 0, 0, [Driver, WatchSkill], own, scenario == "nigu" ? [new(CardKind.BaguaFormation, Suit.Club, 2)] : [],
                [new(Peer, Hp: 10, ExtraSkillIds: scenario == "nigu" ? [Shield] : []) { StartingHand = [new(CardKind.Dodge, Suit.Spade, 2)] }, new(Peer, Hp: scenario == "duel" ? duelTargetHp : 8) { StartingHand = [new(CardKind.Peach, Suit.Club, 4)] }],
                [new(Peer, Hp: 6) { StartingHand = [new(CardKind.Peach, Suit.Diamond, 4)] }], new string('c', 64));
            var g = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
                ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 10 }, registry);
            var s = new Scene(g, registry); s.Accept(new StartGameCommand()); return s;
        }
    }
    private sealed class Fixture(string scenario, string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-sun-chen", new(1, 0, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, hero);
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
              {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":30,"priority":0},{"id":"range","query":"attackRange","operation":"set","value":3,"priority":0}],
                "triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}],"activations":[
                  {"id":"damage","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":1}]},
                  {"id":"source-less","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"receiveOwnerDamage","target":"owner","amount":1}]},
                  {"id":"lose-nigu","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"loseOwnerSkillsAndGrant","target":"owner","skillIds":["{{Nigu}}"],"sourceBind":"{{Spent}}"}]}]},
              {"id":"{{Quiet}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]},{"id":"no-play","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]},
              {"id":"{{Shield}}","revision":1,"triggers":[{"id":"first-prevent","window":"beforeDamageApplied","subject":"damageTarget","usageScope":"game","usageLimit":1,"optional":false,"effects":[{"op":"preventCurrentDamage","target":"owner"}]}]},
              {"id":"{{WatchSkill}}","revision":1,"triggers":[
                {"id":"paid-cost","window":"cardsMoved","subject":"owner","sourceZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-sun-chen.nigu.discard"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"cost","options":[{"id":"cost"}]}]},
                {"id":"paid-draw","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-sun-chen.lulian.draw"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"draw","options":[{"id":"draw"}]}]}]}
            ]}
            """;
            var presentations = new Dictionary<string, object> { [Driver] = new { name = "真实伤害与失源", description = "固定范围与实际伤害。" }, [Quiet] = new { name = "安静同桌", description = "固定短局。" }, [Shield] = new { name = "首次真实防伤", description = "防止第一次原生伤害。" },
                [WatchSkill] = new { name = "已付子结算", description = "支付后暂停。", optionLabels = new Dictionary<string, string> { ["cost"] = "继续原弃牌", ["draw"] = "继续原摸牌" } } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = presentations }));
            foreach (var (id, p) in catalog.Programs) b.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = p, ProgramPresentation = catalog.Presentations[id] });
            b.AddSkill(new(Spent, "逆固已失去", "原签发额度仍有效。")); b.AddGeneral(new(Peer, "真实同桌", "", Quiet, "wei", 10));
            b.AddDeck(new(Deck, "固定实际牌堆", 0, 0, []) { PhysicalCards = Enumerable.Range(0, 100).Select(_ => new ContentDeckPhysicalCard(scenario == "draw-two" ? "standard:draw_two" : "standard:peach", Suit.Heart, 7)).ToArray() });
            b.AddMode(new(ShanheBattleSetup.BattleModeId, "势孙綝原生流程", 4, 4, new Dictionary<string, int>(), Deck, GeneralPoolIds: [hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
