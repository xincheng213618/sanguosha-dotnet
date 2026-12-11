using System.Runtime.CompilerServices;
using System.Reflection;
using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ShiDengAiChecks
{
    private const string Hero = "mobile:shi-deng-ai", Tuntian = "mobile:shi-tuntian", Jixi = "mobile:shi-jixi", Driver = "fixture:shi-deng-ai-driver", Quiet = "fixture:shi-deng-ai-quiet", WatchSkill = "fixture:shi-deng-ai-watch", Peer = "fixture:shi-deng-ai-peer", Deck = "fixture:shi-deng-ai-deck";
    private const string Overseas = "card:overseas-shi-deng-ai", OverseasZaoxian = "card:overseas-shi-zaoxian", MobileZaoxian = "mobile:shi-zaoxian";
    private const string Peak = "card:peak-doudizhu-shi-deng-ai", PeakTuntian = "card:peak-doudizhu-shi-tuntian", PeakZaoxian = "card:peak-doudizhu-shi-zaoxian";
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    public static void FullCapacityPerEntityLossAndThresholdSpendPaidChildCold()
    {
        FullCapacityPerEntityLossAndThresholdSpendPaidChildCold(Hero, MobileZaoxian, 3);
        JixiFreezesEverTargetsAcrossPaidNativeChildren();
    }

    public static void OverseasSpendsAtTwoFiveAndSevenCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        RequireInClassicPool(Overseas, OverseasZaoxian);
        RequireInClassicPool(Hero, MobileZaoxian);

        var s = Scene.Start(grow: true, hero: Overseas);
        s.Watch("full-paid");
        s.Continue("full-paid");
        s.Play();
        while (s.Charge().Current < 2) { s.End(); s.Play(); }
        var before = s.Charge();
        var matchingDraws = DiscardCandidates(s, CardKind.DrawTwo);
        s.Need(matchingDraws.Length == 2, "Two physical Draw Two cards compete for the single two-point reward.");
        var drawTwo = matchingDraws[0];
        s.Activate(Tuntian, "spend-charge");
        s.Stage(ShiDaStage.Amount);
        s.Answer(c => c.Parameters.GetValueOrDefault("number") == "2");
        s.Answer(c => Branch(c) == "target" && c.Targets.SequenceEqual([1]));
        s.Answer(c => Branch(c) == "spend");
        s.Watch("reward-paid");
        s.Need(s.Charge() == (before.Current - 2, before.Capacity) && s.E<ShiDaSpentEvent>().Single() is { Amount: 2, Zaoxian.SkillId: OverseasZaoxian },
            "Exactly two paid charge points open the separate overseas Zaoxian reward.");
        s.Cold();
        s.Replay();
        s.Continue("reward-paid");
        s.Play();
        s.Need(s.E<ShiDaThresholdObtainedEvent>().Single() is { Threshold: 2, Source.SkillId: OverseasZaoxian } &&
            s.G.CardMovements.Count(m => m.CardId == drawTwo && m.From == CardLocation.DiscardPile && m.To == CardLocation.Hand(0)) == 1 &&
            s.Zone(drawTwo) == CardLocation.Hand(0) && s.Zone(matchingDraws[1]) == CardLocation.DiscardPile,
            "The two-point spend automatically obtains the first exact Draw Two entity, leaves the second in discard, and survives resumption of the paid child.");
        FullCapacityPerEntityLossAndThresholdSpendPaidChildCold(Overseas, OverseasZaoxian, 2);

        void RequireInClassicPool(string general, string zaoxian) => BoundaryLiDianChecks.Require(
            pool.Contains(general) && classic.Generals[general] is { CharacterId: "character:deng-ai", SkillId: Tuntian, BaseHp: 4 } definition &&
            definition.SkillIds.Contains(Jixi) && definition.SkillIds.Contains(zaoxian),
            "The normal classic roster includes each Deng Ai edition with its exact Zaoxian and shared native skills.");
    }

    public static void PeakAutomaticDiscardRewardsThenTwoOrdinaryDrawsCold()
    {
        var s = Scene.Start(grow: true, hero: Peak);
        s.Watch("full-paid");
        s.Continue("full-paid");
        s.Play();
        while (s.G.State.TurnNumber < 9) { s.End(); s.Play(); }
        var pool = new[] { CardKind.DrawTwo, CardKind.Nullification, CardKind.FiveGrains };
        var rewards = pool.Select(kind => DiscardCandidates(s, kind).Single()).ToArray();
        var top = s.G.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile)
            .OrderByDescending(item => item.ZoneIndex).Take(2).Select(item => item.CardId).ToArray();
        var before = s.G.CardMovements.Count;
        s.Need(s.Charge() == (9, 9) && top.Length == 2 && s.V(0).Skills!.Any(skill => skill.ContentId == Jixi),
            "The Peak edition has its real full-charge progression, two known deck-top entities and the shared Jixi.");
        s.Activate(PeakTuntian, "spend-charge");
        s.Stage(ShiDaStage.Amount);
        s.Need(s.E<ShiDaSpentEvent>().Length == 0 && s.Charge() == (9, 9),
            "Publishing the amount choice neither pays charge nor offers recipients.");
        s.Cold();
        s.Answer(choice => choice.Parameters.GetValueOrDefault("number") == "7");
        s.Watch("reward-paid");
        var payment = s.E<ShiDaSpentEvent>().Single();
        var obtained = s.E<ShiDaThresholdObtainedEvent>();
        var zao = s.E<PlayerMarkerChangedEvent>().Single(fact => fact.Marker == PlayerMarkerKind.PeakShiDengAiZao);
        var rewardMoves = s.G.CardMovements.Skip(before).Where(move =>
            move.From == CardLocation.DiscardPile && move.To == CardLocation.Hand(0)).ToArray();
        s.Need(s.Charge() == (2, 9) && payment is { Source.SkillId: PeakTuntian, Amount: 7, Recipients: 0, Zaoxian.SkillId: PeakZaoxian } &&
            zao is { PlayerSeat: 0, Delta: 1, Count: 1 } && zao.ResolutionId == payment.FrameId &&
            obtained.Select(fact => (fact.Threshold, fact.Kind, fact.CardId)).SequenceEqual(
                new[] { (3, pool[0], rewards[0]), (5, pool[1], rewards[1]), (7, pool[2], rewards[2]) }) &&
            obtained.All(fact => fact.FrameId == payment.FrameId && fact.Source.SkillId == PeakZaoxian) &&
            rewardMoves.Select(move => move.CardId).SequenceEqual(rewards) && rewards.All(id => s.Zone(id) == CardLocation.Hand(0)) &&
            rewardMoves[0].BatchId > 0 && rewardMoves.All(move => move.BatchId == rewardMoves[0].BatchId) &&
            s.G.ResolutionStack.OfType<CardsMovedTriggerWindowFrame>().Any(frame => frame.Batch.Id == rewardMoves[0].BatchId &&
                frame.Batch.ParentFrameId == payment.FrameId && frame.Batch.Movements.Select(move => move.CardId).SequenceEqual(rewards)) &&
            s.Root?.Id == payment.FrameId && s.E<ShiDaRecipientEvent>().Length == 0 &&
            top.All(id => s.Zone(id) == CardLocation.DrawPile),
            "The first native movement child sees one Zao marker and all three rewards from one paid atomic discard acquisition.");
        s.Cold();
        s.Replay();
        s.Continue("reward-paid");
        s.Stage(ShiDaStage.Recipients);
        s.Need(s.E<ShiDaThresholdObtainedEvent>().SequenceEqual(obtained) &&
            rewards.All(id => s.Zone(id) == CardLocation.Hand(0)) && s.E<ShiDaRecipientEvent>().Length == 0 &&
            top.All(id => s.Zone(id) == CardLocation.DrawPile),
            "The original movement child returns before the recipient selection first opens.");

        var none = s.ForkCold();
        none.Answer(choice => Branch(choice) == "spend");
        none.Play();
        none.Need(none.E<ShiDaSpentEvent>().SequenceEqual([payment]) && none.E<ShiDaRecipientEvent>().Length == 0 &&
            none.Charge() == (2, 9) && top.All(id => none.Zone(id) == CardLocation.DrawPile),
            "Zero recipients is a valid completion that keeps the original debit and leaves the Draw pile alone.");

        s.Answer(choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([2]));
        s.Need(s.Root!.ShiDengAi!.Targets.SequenceEqual([2]) &&
            s.P!.Choices.Count(choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([2])) == 1,
            "A chosen role remains one reversible target choice in the paid use.");
        s.Answer(choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([2]));
        s.Need(s.Root!.ShiDengAi!.Targets.Count == 0 && top.All(id => s.Zone(id) == CardLocation.DrawPile),
            "Toggling the same target again removes its selection without drawing.");
        s.Answer(choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([2]));
        s.Answer(choice => Branch(choice) == "target" && choice.Targets.SequenceEqual([1]));
        s.Need(s.Root!.ShiDengAi!.Targets.Count == 2 && s.Root.ShiDengAi.Targets.ToHashSet().SetEquals([1, 2]),
            "The two selected target slots contain distinct roles regardless of choice order.");
        s.Cold();
        s.Answer(choice => Branch(choice) == "spend");
        s.Play();
        var given = s.G.CardMovements.Skip(before).Where(move => move.From == CardLocation.DrawPile).ToArray();
        s.Need(given.Select(move => move.CardId).SequenceEqual(top) &&
            given.Select(move => move.To).SequenceEqual([CardLocation.Hand(1), CardLocation.Hand(2)]) &&
            s.V(1).Hand.Single(card => card.Id == top[0]).Suit == Suit.Club &&
            s.V(2).Hand.Single(card => card.Id == top[1]).Suit == Suit.Club &&
            s.E<ShiDaSpentEvent>().SequenceEqual([payment]) && s.Charge() == (2, 9) &&
            s.E<PlayerMarkerChangedEvent>().Where(fact => fact.Marker == PlayerMarkerKind.PeakShiDengAiZao).SequenceEqual([zao]) &&
            s.E<ShiDaRandomIssuedEvent>().Length == 0,
            "Both roles draw an original physical deck-top Club card in current-turn table order without another debit.");
        s.Cold();
        s.Replay();
        VerifyPeakEquipmentUseExclusion();
    }

    private static void VerifyPeakEquipmentUseExclusion()
    {
        var s = Scene.Start(grow: false, hero: Peak);
        s.Play();
        var before = s.Charge();
        var armor = s.V(0).Hand.Single(card => card.Kind == CardKind.BaguaFormation).Id;
        s.Need(before.Current < before.Capacity, "The equipment-use comparison has a free charge slot.");
        s.Native(CardKind.BaguaFormation);
        s.Watch("equipment-paid");
        s.Cold();
        s.Continue("equipment-paid");
        s.Play();
        s.Need(s.Zone(armor) == CardLocation.Equipment(0) && s.Charge() == before &&
            s.G.CardMovements.Any(move => move.CardId == armor && move.From == CardLocation.Hand(0) && move.To == CardLocation.Processing),
            "Real equipment use leaves hand and reaches the equipment area without awarding charge.");
        s.Activate(Driver, "draw-and-drop");
        s.Play();
        s.Need(s.Charge().Current > before.Current && s.Charge().Capacity == before.Capacity,
            "Actual non-damage hand losses in the same open charge slot still earn charge.");
        s.Cold();
    }

    private static void FullCapacityPerEntityLossAndThresholdSpendPaidChildCold(string hero, string zaoxian, int firstThreshold)
    {
        var automatic = hero == Overseas;
        var s = Scene.Start(grow: true, hero: hero);
        s.Watch("full-paid");
        s.Need(s.E<ShiDaDrawPaidEvent>().Length == 1 && s.Charge() == (0, 0), "Initial zero-of-zero is full: one actual native draw precedes the capacity increase.");
        var full = s.Root!.Id; s.Cold(); s.Replay(); s.Continue("full-paid"); s.Play();
        s.Need(s.Charge() == (1, 1) && s.E<ShiDaDrawPaidEvent>().Single().FrameId == full, "The resumed first full-charge draw grows capacity once; the later real loss fills the new point.");
        while (s.G.State.TurnNumber < 9) { s.End(); s.Play(); }
        s.Need(s.Charge() == (9, 9) && s.E<ShiDaDrawPaidEvent>().Length == 9, "Each real own or foreign turn sees the prior full charge once, with no fixed capacity ceiling.");
        var rewards = new[] { CardKind.DrawTwo, CardKind.Nullification, CardKind.FiveGrains }.Select(kind => DiscardCandidates(s, kind).First()).ToArray();
        s.Activate(Tuntian, "spend-charge"); s.Stage(ShiDaStage.Amount); s.Answer(c => c.Parameters.GetValueOrDefault("number") == "7");
        s.Answer(c => Branch(c) == "target" && c.Targets.SequenceEqual([0])); s.Answer(c => Branch(c) == "target" && c.Targets.SequenceEqual([1]));
        s.Need(s.Charge() == (9, 9) && s.E<ShiDaSpentEvent>().Length == 0, "Choosing points and recipients remains an unpaid editable draft until confirmation.");
        s.Cold(); s.Answer(c => Branch(c) == "spend");
        if (!automatic)
        {
            s.Stage(ShiDaStage.Rewards);
            s.Answer(c => Branch(c) == "reward" && c.Cards.Contains(rewards[0]));
        }
        s.Watch("reward-paid");
        var frame = s.Root!.Id;
        s.Need(s.Charge() == (2, 9) && s.E<ShiDaSpentEvent>() is [{ Amount: 7, Recipients: 2, Zaoxian: { } rewardSource }] && rewardSource.SkillId == zaoxian, "One confirmed payment debits seven points while allowing fewer than seven recipients and freezing the exact locked reward source.");
        s.Need(s.Zone(rewards[0]) == CardLocation.Hand(0) && s.E<ShiDaThresholdObtainedEvent>().Length == 1, "The first threshold obtains its real discard entity before the native gain child.");
        s.Cold(); s.Replay(); s.Continue("reward-paid");
        if (!automatic)
            for (var i = 1; i < rewards.Length; i++) { var index = i; s.Stage(ShiDaStage.Rewards); s.Answer(c => Branch(c) == "reward" && c.Cards.Contains(rewards[index])); }
        s.Play();
        s.Need(s.E<ShiDaThresholdObtainedEvent>().Where(e => e.FrameId == frame).Select(e => (e.Source.SkillId, e.Threshold)).SequenceEqual([(zaoxian, firstThreshold), (zaoxian, 5), (zaoxian, 7)]) && rewards.All(id => s.Zone(id) == CardLocation.Hand(0)) &&
            s.E<ShiDaRandomIssuedEvent>().Where(e => e.FrameId == frame).Select(e => e.Recipient).SequenceEqual([0, 1]) &&
            s.E<ShiDaRandomIssuedEvent>().Where(e => e.FrameId == frame).All(e => e.CardId > 0 && s.V(e.Recipient).Hand.Single(c => c.Id == e.CardId).Suit == Suit.Heart) && s.E<ShiDaSpentEvent>().Length == 1,
            "Seven points independently grant all three current thresholds, then each chosen recipient obtains one actual random Heart without repaying the debit.");
        var before = s.Charge(); var movement = s.G.CardMovements.Count;
        s.Activate(Driver, "draw-and-drop"); s.Play();
        var lost = s.G.CardMovements.Skip(movement).Where(m => m.From == CardLocation.Hand(0) && m.To == CardLocation.DiscardPile).ToArray();
        s.Need(lost.Length >= 2 && s.Charge() == (Math.Min(before.Capacity, before.Current + lost.Length), before.Capacity), "One real batch containing several non-damage entities gains one point for each entity, capped by the current capacity.");
        s.Cold(); s.Replay();
    }

    private static int[] DiscardCandidates(Scene s, CardKind kind) => s.G.CardMovements
        .Where(m => m.To == CardLocation.DiscardPile && m.CardKind == kind && s.Zone(m.CardId) == CardLocation.DiscardPile)
        .OrderByDescending(m => m.Sequence).DistinctBy(m => m.CardId).OrderBy(m => m.Sequence).Select(m => m.CardId).ToArray();

    private static void JixiFreezesEverTargetsAcrossPaidNativeChildren()
    {
        var s = Scene.Start(grow: false); s.Play();
        s.Native(CardKind.IronChain, [2]); s.Play();
        s.Native(CardKind.BaguaFormation); s.Watch("equipment-paid"); s.Continue("equipment-paid"); s.Play();
        var equipment = s.V(0).Equipment.Single().Id;
        s.Need(s.G.GetCombatDistance(0, 2) > 1, "The original historical target really lies outside ordinary Snatch distance.");
        s.End(); s.Reach(() => s.P?.SkillPrompt?.SkillId == Jixi && s.P.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate"));
        s.Answer(c => c.Parameters.GetValueOrDefault("program-action") == "activate"); s.Stage(ShiDaStage.Cost);
        var frame = s.Root!.Id; var receipt = s.Root.ShiDengAi!;
        s.Need(receipt.History.SequenceEqual([2]), "Actual native target history is frozen on the original Jixi receipt before its cost.");
        s.Answer(c => Branch(c) == "cost" && c.Cards.SequenceEqual([equipment])); s.Watch("cost-paid");
        s.Need(s.E<ShiDaCostPaidEvent>().Single().FrameId == frame && s.Zone(equipment) == CardLocation.DiscardPile,
            "The exact original equipment is genuinely discarded before the suspended paid child.");
        s.Cold(); s.Continue("cost-paid");
        s.Reach(() => s.P?.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "select-target") == true);
        s.Answer(c => c.Targets.SequenceEqual([1])); s.Watch("history-after");
        var history = ((ProgramCapabilityRegistry)typeof(GameEngine).GetProperty("ProgramCapabilities", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(s.G)!).Get<IActualCardUseHistoryQueries>();
        s.Need(new CardUseHistoryTestWorld(history, new(receipt.Turn, receipt.TurnOwner, history.CardUseHistoryCursor)).Seats(CardUseHistoryTestWorld.EstablishedOtherTargets)!.Order().SequenceEqual([1, 2]) &&
            s.Root!.ShiDengAi!.History.SequenceEqual([2]) && receipt.History.SequenceEqual([2]),
            "A real nested late Slash expands live ever-target history but cannot change the paid parent's frozen eligible targets.");
        s.Cold(); s.Continue("history-after"); s.Stage(ShiDaStage.Targets);
        s.Need(s.P!.Choices.Where(c => Branch(c) == "target").SelectMany(c => c.Targets).SequenceEqual([2]),
            "The actual paid menu uses only the original snapshot, not the new target introduced by its child.");
        s.Answer(c => Branch(c) == "target" && c.Targets.SequenceEqual([2])); s.Answer(c => Branch(c) == "snatch");
        s.Reach(() => s.G.ResolutionStack.OfType<CardUseFrame>().Any(f => f.VirtualOrdinaryTrickOrigin?.SkillId == Jixi));
        var use = s.G.ResolutionStack.OfType<CardUseFrame>().Single(f => f.VirtualOrdinaryTrickOrigin?.SkillId == Jixi);
        s.Need(use.CardKind == CardKind.Snatch && use.TargetSeats.SequenceEqual([2]) && use.PhysicalCardIds.Count == 0 &&
            use.VirtualOrdinaryTrickOrigin!.ParentProgramFrameId == frame, "The frozen distant target receives the actual zero-material native Snatch.");
        s.Cold(); s.Play();
        var claim = s.G.CardMovements.Single(m => m.From == CardLocation.Hand(2) && m.To == CardLocation.Processing && m.Reason.Value == "card.effect.snatch");
        s.Need(s.E<ShiDaSnatchReturnedEvent>().Count(e => e.UseId == use.Id) == 1 &&
            s.E<CardUseFinishedEvent>().Count(e => e.ResolutionId == use.Id) == 1 && s.E<ShiDaCostPaidEvent>().Count(e => e.FrameId == frame) == 1 &&
            s.G.CardMovements.Count(m => m.CardId == claim.CardId && m.Sequence > claim.Sequence && m.From == CardLocation.Processing && m.To == CardLocation.Hand(0) && m.Reason.Value == "card.effect.snatch-finished") == 1,
            "The original payment and true two-step Snatch claim return once after cold recovery.");
        s.Cold();
    }
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(i => G.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
        public ProgramSkillFrame? Root => G.ResolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(f => f.ShiDengAi is not null);
        public PlayerSnapshot V(int seat) => G.CreateSnapshot(seat).Players.Single(p => p.Seat == seat);
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public CardLocation Zone(int id) => G.CreateCardZoneDiagnostics().Single(c => c.CardId == id).Location;
        public (int Current, int Capacity) Charge() { var e = E<ShiDaChargeChangedEvent>().LastOrDefault(e => e.Source.OwnerSeat == 0); return e is null ? (0, 0) : (e.After, e.CapacityAfter); }
        public void Play() => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        public void End() => Accept(new EndPlayPhaseCommand(0, G.Revision, P!.PromptId));
        public void Stage(ShiDaStage stage) => Reach(() => Root?.ShiDengAi?.Stage == stage && P is { PlayerSeat: 0 });
        public void Watch(string option) => Reach(() => P?.SkillPrompt?.SkillId == WatchSkill && P.Choices.Any(c => c.Parameters.GetValueOrDefault("option-id") == option));
        public void Continue(string option) => Answer(c => c.Parameters.GetValueOrDefault("option-id") == option);
        public void Activate(string skill, string activation) => Accept(new UseProgramSkillCommand(0, skill, activation, [], [], G.Revision, P!.PromptId));
        public void Native(CardKind kind, IReadOnlyList<int>? targets = null)
        {
            var a = G.GetHumanLegalActions().FirstOrDefault(a => a.CardId is { } id && V(0).Hand.Any(c => c.Id == id && c.Kind == kind) && a.Kind != LegalActionKind.Recast && a.ConversionSource is null && (targets is null || a.TargetSeats.SequenceEqual(targets)));
            Need(a is not null, "The original hand material retains its actual native action."); Accept(new PlayCardCommand(0, a!.CardId!.Value, a.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId));
        }
        public void Answer(Func<PromptChoice, bool> select) { var p = P!; var c = p.Choices.FirstOrDefault(select); Need(c is not null, "The expected original choice exists."); Accept(new AnswerPromptCommand(p.PlayerSeat, p.PromptId, c!.Id, G.Revision)); }
        public void Reach(Func<bool> ready, [CallerLineNumber] int line = 0)
        {
            for (var n = 0; n < 1400; n++)
            {
                if (ready()) return;
                if (P is { PlayerSeat: 0 } p)
                {
                    if (p.Kind == DecisionKind.SelectFaction || p.Kind == DecisionKind.SelectTargetCard) { Answer(_ => true); continue; }
                    if (p.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip")) { Answer(c => c.Parameters.GetValueOrDefault("program-action") == "skip"); continue; }
                    if (p.Choices.Any(c => c.Parameters.ContainsKey("option-id"))) { Answer(c => c.Parameters.ContainsKey("option-id")); continue; }
                    if (p.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying) { Answer(c => c.Cards.Count == 0 && c.Parameters.GetValueOrDefault("response") is not "bagua"); continue; }
                    throw new InvalidOperationException("Unexpected Shi Deng Ai boundary at " + line + " " + Dump());
                }
                Need(G.State.Winner == Winner.None, "The small table remains alive."); Accept(new AdvanceOneStepCommand(G.Revision));
            }
            Need(false, "The bounded native Shi Deng Ai boundary was not reached at " + line);
        }
        public Scene ForkCold()
        {
            var restore = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry);
            var fork = new Scene(restore, registry);
            Need(fork.State() == State(), "Cold recovery retains the same original paid child, private sample and native Use.");
            return fork;
        }
        public void Cold() => G = ForkCold().G;
        public void Replay() { var before = State(); G = GameReplay.Replay(G.CreateCheckpoint().Options, G.AcceptedCommands, registry); Need(State() == before, "The actual command journal reproduces original capacity, debit, target history and native card use."); }
        public void Need(bool good, string why) { if (!good) throw new InvalidOperationException(why + " " + Dump()); }
        private void Accept(GameCommand command) { var result = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([command])).Single()); Need(result.Accepted, result.Error?.Message ?? "Rejected native Shi Deng Ai command."); }
        private string State() => JsonSerializer.Serialize(new { Views = Enumerable.Range(0, 4).Select(i => SnapshotJson.Serialize(G.CreateSnapshot(i))).ToArray(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray(), G.CardMovements, Events = G.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray(), Commands = CommandJson.Serialize(G.AcceptedCommands) });
        private string Dump() => JsonSerializer.Serialize(new { G.State.TurnNumber, G.State.CurrentSeat, G.State.Phase, P, Receipt = Root?.ShiDengAi, Charge = Charge(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray() });
        public static Scene Start(bool grow, string hero = Hero)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(grow, hero));
            ShanheStartingCard[] own = grow ? [new(CardKind.DrawTwo, Suit.Club, 3), new(CardKind.Nullification, Suit.Spade, 4), new(CardKind.FiveGrains, Suit.Diamond, 5)] :
                [new(CardKind.IronChain, Suit.Club, 3), new(CardKind.Slash, Suit.Spade, 4), new(CardKind.BaguaFormation, Suit.Heart, 5)];
            if (grow && hero == Overseas)
                own = [.. own, new(CardKind.DrawTwo, Suit.Spade, 10)];
            var setup = new ShanheBattleSetup(643, 1, "shi-deng-ai-native", hero, 4, 0, 0, 0, 0, [Driver, WatchSkill], own, [],
                [new(Peer, Hp: 8) { StartingHand = [new(CardKind.Peach, Suit.Club, 6), new(CardKind.Peach, Suit.Diamond, 7)] }, new(Peer, Hp: 8) { StartingHand = [new(CardKind.Peach, Suit.Club, 8), new(CardKind.Peach, Suit.Diamond, 9)] }],
                [new(Peer, Hp: 8) { StartingHand = [new(CardKind.Peach, Suit.Club, 10)] }], new string('a', 64));
            var game = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId,
                ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 16 }, registry);
            var s = new Scene(game, registry); s.Accept(new StartGameCommand()); return s;
        }
    }
    private sealed class Fixture(bool grow, string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-deng-ai", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, hero);
            var growTrigger = grow ? """,{"id":"fill-after-full","window":"turnStartBeforeNormalFlow","subject":"owner","turnOwnerScope":"anyLiving","priority":-10,"optional":false,"isSkillInvocation":false,"effects":[{"op":"discardOwnedZoneCards","target":"owner","zones":["hand"]}]}""" : "";
            var fullWatch = grow ? """{"id":"full-paid","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-deng-ai.tuntian.full"],"optional":false,"isSkillInvocation":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"chooseOption","target":"owner","resultBind":"full-paid","options":[{"id":"full-paid"}]}]},""" : "";
            var equipmentWatch = grow ? "" : """{"id":"equipment-paid","window":"cardUseTargetsFinalized","ownerRelation":"actor","cardCategories":["equipment"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"equipment-paid","options":[{"id":"equipment-paid"}]}]},""";
            var historyChild = grow ? "" : """,{"op":"selectTarget","target":"owner","targetKind":"otherLiving"},{"op":"useVirtualSlash","target":"selectedTarget"},{"op":"chooseOption","target":"owner","resultBind":"history-after","options":[{"id":"history-after"}]}""";
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
              {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":30,"priority":0}],"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}{{growTrigger}}],
                "activations":[{"id":"draw-and-drop","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"draw","target":"owner","amount":2},{"op":"discardOwnedZoneCards","target":"owner","zones":["hand"]}]}]},
              {"id":"{{Quiet}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]},{"id":"no-play","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]},
              {"id":"{{WatchSkill}}","revision":1,"triggers":[{{fullWatch}}{{equipmentWatch}}
                {"id":"reward-paid","window":"cardsGained","subject":"owner","destinationZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-deng-ai.zaoxian.obtain"],"optional":false,"isSkillInvocation":false,"usageScope":"game","usageLimit":1,"effects":[{"op":"chooseOption","target":"owner","resultBind":"reward-paid","options":[{"id":"reward-paid"}]}]},
                {"id":"cost-paid","window":"cardsMoved","subject":"owner","sourceZones":["equipment"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-deng-ai.jixi.discard"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"cost-paid","options":[{"id":"cost-paid"}]}{{historyChild}}]}]}
            ]}
            """;
            var optionLabels = new Dictionary<string, string> { ["reward-paid"] = "继续原凿险", ["cost-paid"] = "继续原急袭" };
            if (grow) optionLabels["full-paid"] = "继续原摸牌";
            else { optionLabels["equipment-paid"] = "继续原装备"; optionLabels["history-after"] = "继续原历史"; }
            var presentations = new Dictionary<string, object> { [Driver] = new { name = "真实失牌驱动", description = "保留普通回合与真实失牌。" }, [Quiet] = new { name = "安静同桌", description = "不干扰原生主流程。" },
                [WatchSkill] = new { name = "已付原生子窗", description = "保留原付款与恢复边界。", optionLabels } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = presentations }));
            foreach (var (id, p) in catalog.Programs) builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = p, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Peer, "真实同桌", "", Quiet, "wei", 8));
            var stockSuit = hero == Peak ? Suit.Club : Suit.Heart;
            builder.AddDeck(new(Deck, "固定实体摸牌堆", 0, 0, [])
            { PhysicalCards = Enumerable.Range(0, 100).Select(_ => new ContentDeckPhysicalCard("standard:peach", stockSuit, 7)).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "势邓艾实际原生流程", 4, 4, new Dictionary<string, int>(), Deck, GeneralPoolIds: [hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
