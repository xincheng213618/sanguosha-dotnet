using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

internal static class ShiLuSuChecks
{
    private const string Hero = "mobile:shi-lu-su", Haoshi = "mobile:shi-haoshi", Dimeng = "mobile:shi-dimeng",
        TestHero = "card:test-shi-lu-su", TestHaoshi = "card:test-shi-haoshi", TestDimeng = "card:test-shi-dimeng",
        EliteIHero = "card:elite-i-shi-lu-su", EliteIHaoshi = "card:elite-i-shi-haoshi", EliteIDimeng = "card:elite-i-shi-dimeng",
        EliteIiHero = "card:elite-ii-shi-lu-su", EliteIiHaoshi = "card:elite-ii-shi-haoshi",
        EliteHero = "card:elite-iii-shi-lu-su", EliteHaoshi = "card:elite-iii-shi-haoshi",
        Qizhou = "mobile:shi-qizhou", Shanxi = "mobile:shi-shanxi",
        Driver = "fixture:shi-lu-su-driver", Quiet = "fixture:shi-lu-su-quiet", Aggressor = "fixture:shi-lu-su-aggro", Watch = "fixture:shi-lu-su-watch",
        Peer = "fixture:shi-lu-su-peer", Foe = "fixture:shi-lu-su-foe", Deck = "fixture:shi-lu-su-deck";
    public static void ActualForeignHandUseTwoRefillsAndNextTurnExpiryCold()
    {
        CheckActualForeignHandRefillsAndExpiry(Hero, Haoshi, 3);

        var converted = Scene.Start(shared: true, wusheng: true); converted.Play(); converted.End(); converted.Play();
        var red = converted.V(1).Hand.Single().Id; converted.Cold(); converted.ConvertedSlash(red); converted.Play();
        var slash = converted.E<CardActionAcceptedEvent>().Select(e => e.Action).Single(a => a.PhysicalCards.Any(c => c.CardId == red));
        converted.Need(slash is { Type: CardActionType.Use, ActorSeat: 0, ProviderSeat: 1, EffectiveKind: CardKind.Slash } &&
            slash.ConversionChain is [{ SkillId: "standard:wusheng", OwnerSeat: 0 }] && slash.PhysicalCards.Single().From == CardLocation.Hand(1),
            "The beneficiary converts Lu Su's real red non-Slash with the beneficiary's own Wusheng; conversion ownership and physical provider stay distinct."); converted.Replay();

        var marked = Scene.Start(shared: true, shanxi: true); marked.Play(); marked.End(); marked.Play();
        var material = marked.V(1).Hand.Single().Id;
        marked.Native(marked.V(0).Hand.Single(c => c.Kind == CardKind.BaguaFormation).Id); marked.MarkYingji(1, material); marked.Play();
        marked.Need(marked.E<ShiHqYingjiMarkedEvent>().Single(e => e.CardId == material) is { Holder: 1, Origin: ShiHqMarkOrigin.SelectedHand, Source.OwnerSeat: 0 } &&
            marked.V(1).Hand.Single(c => c.Id == material).SkillMarkLabel?.Contains("应机", StringComparison.Ordinal) == true && marked.V(0).Equipment.Any(c => c.Kind == CardKind.BaguaFormation),
            "A genuine equipment entry lets the beneficiary's Qizhou mark Lu Su's authorized physical hand card without moving or impersonating it.");
        marked.Cold(); marked.MarkedDuel(material, 2); marked.Play();
        var duel = marked.E<CardUseAppearanceCapturedEvent>().Select(e => e.Action).Single(a => a.PhysicalCards.Any(c => c.CardId == material));
        var spent = marked.E<ShiHqShanxiUsedEvent>().Single();
        marked.Need(duel is { Type: CardActionType.Use, ActorSeat: 0, ProviderSeat: 1, EffectiveKind: CardKind.Duel } &&
            duel.ConversionChain is [{ SkillId: Shanxi, OwnerSeat: 0 }] && duel.PhysicalCards.Single().From == CardLocation.Hand(1) &&
            spent is { Source.OwnerSeat: 0, Target: 2 } && spent.CardId == material && spent.ActionId == duel.ActionId &&
            marked.E<ProgramViewAsConvertedEvent>().Count(e => e.FrameId == spent.UseId && e.SkillId == Shanxi && e.OutputKind == CardKind.Duel && e.PhysicalCardIds.SequenceEqual([material])) == 1 &&
            marked.G.CardMovements.Count(m => m.CardId == material && m.From == CardLocation.Hand(1) && m.To == CardLocation.Processing) == 1 &&
            marked.E<ShiLsUsePaymentCapturedEvent>().Count(e => e.UseId == spent.UseId && e.ActionId == duel.ActionId) == 1 && marked.E<ShiLsRefillIssuedEvent>().Length == 1 && marked.V(1).HandCount == 3,
            "The beneficiary's own Shanxi pays one real foreign marked material, preserves actor/provider/original Hand source, and completes the native Duel and Haoshi payment once.");
        marked.Need(marked.G.GetHumanLegalActions().All(a => a.ConversionSource?.SkillId != Shanxi || !a.TargetSeats.Contains(2)) &&
            marked.G.GetHumanLegalActions().Any(a => a.ConversionSource?.SkillId == Shanxi && a.TargetSeats.SequenceEqual([3])),
            "The real foreign-material native Duel consumes only its original Play target; another living target remains legal."); marked.Cold(); marked.Replay();
    }

    public static void EliteIiiRefillsToFourForTheFirstTwoNativeUsesCold() =>
        CheckActualForeignHandRefillsAndExpiry(EliteHero, EliteHaoshi, 4);

    public static void EliteIiChecksCurrentHpOnlyWhenSharingCold()
    {
        CheckSharingEligibility(EliteIiHero, EliteIiHaoshi);
        CheckActualForeignHandRefillsAndExpiry(EliteIiHero, EliteIiHaoshi, 4);
    }

    public static void EarlyHaoshiUsesMaxHpAndVersionedRefillLimitsCold()
    {
        CheckSharingEligibility(TestHero, TestHaoshi);
        CheckSharingEligibility(EliteIHero, EliteIHaoshi);
        CheckActualForeignHandRefillsAndExpiry(TestHero, TestHaoshi, 5, TestDimeng, maxHpBonus: 2);
        CheckActualForeignHandRefillsAndExpiry(EliteIHero, EliteIHaoshi, 5, EliteIDimeng, maxHpBonus: 2);
    }

    private static void CheckSharingEligibility(string hero, string skill)
    {
        var blocked = Scene.Start(hero: hero);
        blocked.Play();
        blocked.End();
        blocked.Reach(() => blocked.P?.SkillPrompt?.SkillId == skill || blocked.G.State.TurnNumber > 1);
        blocked.Need(blocked.G.State.TurnNumber > 1 && blocked.E<ShiLsHandGrantEvent>().Length == 0,
            "Without another character at or below Lu Su's current HP there is no grant prompt.");

        var owner = Scene.Start(hero: hero, playerHp: 3);
        owner.Play();
        owner.End();
        owner.Reach(() => owner.P?.SkillPrompt?.SkillId == skill);
        owner.Answer(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        owner.Reach(() => owner.P?.Choices.Any(choice => Branch(choice) == "share") == true);
        owner.Need(owner.P!.Choices.SelectMany(choice => choice.Targets).SequenceEqual([1]) &&
            owner.V(1).Hp == owner.V(0).Hp && owner.V(1).MaxHp > owner.V(0).MaxHp,
            "Current HP equality permits the other character even with a higher maximum. Healthier seats are excluded.");
        owner.Cold();
        owner.Answer(choice => choice.Targets.SequenceEqual([1]));
        owner.Reach(() => owner.E<ShiLsHandGrantEvent>().Length != 0);
        owner.Need(owner.E<ShiLsHandGrantEvent>().Single().Beneficiary == 1,
            "The restored selection issues the original grant to the eligible seat.");
    }

    private static void CheckActualForeignHandRefillsAndExpiry(string hero, string skill, int refillCount,
        string dimeng = Dimeng, int maxHpBonus = 0)
    {
        var limitedByHp = skill is TestHaoshi or EliteIHaoshi or EliteIiHaoshi;
        var s = limitedByHp
            ? Scene.Start(shared: true, hero: hero, playerHp: 3, startingCards: [new(CardKind.Peach, Suit.Heart, 3)], sharedMaxHpBonus: maxHpBonus)
            : Scene.Start(shared: true, hero: hero);
        s.Play();
        if (maxHpBonus > 0)
            s.Need(s.V(1) is { Hp: 3, MaxHp: 5 }, "Lu Su's modified maximum differs from his current HP and the later fixed refill targets.");
        IReadOnlyList<ProgramPublicRuleStateSnapshot> Progress() =>
            s.V(1).SkillRuntimeStates?.SingleOrDefault(entry => entry.SkillId == skill)?.PublicRuleStates ?? [];
        s.Need((Progress().SingleOrDefault(state => state.StateId == "haoshi-refill-target")?.Value ?? 3) == refillCount,
            "The starting skill view has the edition's refill target before any grant is active.");
        s.End();
        s.Play();
        var grant = s.E<ShiLsHandGrantEvent>().Single();
        s.Need(grant.Source.OwnerSeat == 1 && grant.Source.SkillId == skill && grant.Beneficiary == 0 &&
            s.V(1).Skills!.Any(entry => entry.ContentId == dimeng),
            "The selected edition grants actual foreign-hand access from its own Haoshi and retains its exact Dimeng.");
        if (limitedByHp)
        {
            s.Native(s.V(0).Hand.Single(card => card.Kind == CardKind.Peach).Id);
            s.Play();
            s.Need(s.V(0).Hp > s.V(1).Hp, "The beneficiary recovers above Lu Su's HP after the grant.");
        }
        var id = s.V(1).Hand.Single().Id;
        s.Need(s.G.CreateSnapshot(0).Players.Single(p => p.Seat == 1).Hand.Select(c => c.Id).SequenceEqual([id]) &&
            s.G.CreateSnapshot(2).Players.Single(p => p.Seat == 1).Hand.Count == 0 && s.V(0).Hand.All(c => c.Id != id),
            "Only the beneficiary privately sees the foreign real hand; the entity remains Lu Su's hand.");
        s.Cold(); s.Native(id); s.Play();
        s.Need(s.V(1).HandCount == refillCount && s.E<ShiLsRefillIssuedEvent>() is [var first] &&
            first.GrantId == grant.GrantId && first.Requested == refillCount,
            "The genuine last foreign Hand use refills to this edition's exact count.");
        var a = s.E<CardUseAppearanceCapturedEvent>().Select(e => e.Action).Single(a => a.PhysicalCards.Any(c => c.CardId == id));
        s.Need(a is { Type: CardActionType.Use, ActorSeat: 0, ProviderSeat: 1, PhysicalCards.Count: 1 } && a.PhysicalCards[0].From == CardLocation.Hand(1) &&
            s.G.CardMovements.Any(m => m.CardId == id && m.From == CardLocation.Hand(1) && m.To == CardLocation.Processing), "Actual Use preserves the autonomous actor, real provider and original physical source.");
        foreach (var next in s.V(1).Hand.Select(c => c.Id).ToArray()) { s.Native(next); s.Play(); }
        s.Need(s.V(1).HandCount == refillCount && s.E<ShiLsRefillIssuedEvent>().Length == 2, "The second authorized empty-Hand payment refills exactly once.");
        s.Cold(); foreach (var next in s.V(1).Hand.Select(c => c.Id).ToArray()) { s.Native(next); s.Play(); }
        var refills = s.E<ShiLsRefillIssuedEvent>();
        var unlimited = skill == TestHaoshi;
        var expected = unlimited ? 3 : 2;
        s.Need(s.V(1).HandCount == (unlimited ? refillCount : 0) && refills.Length == expected &&
            refills.All(refill => refill.GrantId == grant.GrantId && refill.Requested == refillCount) &&
            s.G.CardMovements.Count(move => move.Reason.Value == "skill.mobile-shi-lu-su.haoshi.refill" &&
                move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(1)) == expected * refillCount,
            "Only the original test edition refills Lu Su's hand after the third authorized last-card payment.");
        s.Need((unlimited
                ? Progress().Single(state => state.StateId == "haoshi-refill-count").Value == 3 &&
                  Progress().All(state => state.StateId != "haoshi-refill")
                : Progress().Single(state => state.StateId == "haoshi-refill") is { Value: 2, Used: 2 }) &&
            (Progress().SingleOrDefault(state => state.StateId == "haoshi-refill-target")?.Value ?? 3) == refillCount,
            "The active player view reports the actual refill count and target without imposing a cap on the original test edition.");
        bool IsNextGrantOwnerTurn(EventEnvelope entry) => entry.Payload is TurnStartedEvent turn &&
            turn.ActorSeat == grant.Source.OwnerSeat && turn.TurnNumber > grant.Turn;
        s.End();
        s.Reach(() => s.G.Events.Any(IsNextGrantOwnerTurn));
        var expiry = s.G.Events.Single(entry => entry.Payload is ShiLsHandGrantExpiredEvent expired && expired.GrantId == grant.GrantId);
        var ownerTurn = s.G.Events.First(IsNextGrantOwnerTurn);
        var turnAfterExpiry = s.G.Events.FirstOrDefault(entry => entry.Sequence > expiry.Sequence && entry.Payload is TurnStartedEvent);
        s.Need(expiry.Payload is ShiLsHandGrantExpiredEvent { PreludeId: > 0 } && expiry.Sequence < ownerTurn.Sequence &&
            turnAfterExpiry == ownerTurn && s.G.CreateSnapshot(0).Players.Single(p => p.Seat == 1).Hand.Count == 0,
            "The original grant expires once on its prelude before the next actual turn starts for Lu Su.");
        s.Cold(); s.Replay();
    }

    public static void DimengDrawUsesTheOriginalLesserHandRecipientCold()
    {
        var s = Scene.Start();
        s.Play();
        var own = s.V(0).Hand.Select(card => card.Id).Order().ToArray();
        var other = s.V(1).Hand.Select(card => card.Id).Order().ToArray();
        var amount = s.V(0).MaxHp - s.V(0).Hp;
        s.Need(own.Length < other.Length && amount == 2, "The two original hands differ and Lu Su has lost two HP.");
        s.Skill();
        s.Answer(choice => Branch(choice) == "pair" && choice.Targets.SequenceEqual([0]));
        s.Answer(choice => Branch(choice) == "pair" && choice.Targets.SequenceEqual([1]));
        s.Reach(() => s.P?.Choices.Any(choice => Branch(choice) == "draw") == true);
        var exchange = s.E<ShiLsExchangeCompletedEvent>().Single();
        s.Need(s.V(0).Hand.Select(card => card.Id).Order().SequenceEqual(other) &&
            s.V(1).Hand.Select(card => card.Id).Order().SequenceEqual(own),
            "The accepted exchange delivers both original hands before the draw choice is made.");

        s.Cold();
        s.Answer(choice => Branch(choice) == "draw");
        s.Play();
        var draws = s.G.CardMovements.Where(move => move.Reason.Value == "skill.mobile-shi-lu-su.dimeng.draw").ToArray();
        s.Need(s.E<ShiLsBenefitBoundEvent>().SequenceEqual([new(exchange.FrameId, 1, amount, true)]) &&
            s.E<ProgramSkillResolvedEvent>().Count(fact => fact.FrameId == exchange.FrameId && fact.Completed) == 1 &&
            draws.Length == amount && draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(1)) &&
            s.V(0).Hand.Select(card => card.Id).Order().SequenceEqual(other) &&
            s.V(1).Hand.Select(card => card.Id).Order().SequenceEqual(own.Concat(draws.Select(move => move.CardId)).Order()),
            "The original lower hand after exchange receives Lu Su's full missing-HP draw on the paid frame.");
    }

    public static void EarlyDimengSeparatesPairLimitAndLostHpCold()
    {
        var full = Scene.Start(hero: TestHero, playerHp: 3);
        full.Play();
        var prompt = full.P!.PromptId;
        full.Need(full.G.GetHumanLegalActions().All(a => a.ProgramSkillId != TestDimeng) &&
            !full.G.Submit(new UseProgramSkillCommand(0, TestDimeng, "exchange-hands", [], [], full.G.Revision, prompt)).Accepted &&
            full.P?.PromptId == prompt && full.E<ShiLsExchangeIssuedEvent>().Length == 0,
            "With four different hand counts, Lu Su at full HP cannot start the original test edition's exchange.");

        CheckEarlyDimeng(TestHero, TestDimeng, lost: 1, gap: 1);
        CheckEarlyDimeng(TestHero, TestDimeng, lost: 2, gap: 2);
        CheckEarlyDimeng(EliteIHero, EliteIDimeng, lost: 1, gap: 2);
    }

    private static void CheckEarlyDimeng(string hero, string skill, int lost, int gap)
    {
        var s = Scene.Start(hero: hero, playerHp: 3 - lost);
        s.Play();
        int[] Hand(int seat) => s.V(seat).Hand.Select(card => card.Id).Order().ToArray();
        int[] Pairs() => s.P!.Choices.Where(c => Branch(c) == "pair").SelectMany(c => c.Targets).Order().ToArray();
        s.Need(s.V(0).MaxHp == 3 && Enumerable.Range(0, 4).Select(i => s.V(i).HandCount).SequenceEqual([2, 4, 1, 0]),
            "The same four hands offer gaps of one, two and three for both editions.");
        var (first, second) = gap == 1 ? (0, 2) : (1, 0);
        var beforeFirst = Hand(first);
        var beforeSecond = Hand(second);
        s.Skill(skill);
        s.Need(s.P?.SkillPrompt?.SkillId == skill && Pairs().SequenceEqual(gap == 1 ? [0, 2, 3] : [0, 1, 2, 3]),
            "Only characters with at least one eligible partner can be selected first.");
        s.Answer(choice => Branch(choice) == "pair" && choice.Targets.SequenceEqual([first]));
        s.Cold();
        s.Need(Pairs().SequenceEqual([second]), "Only the partner at the exact limit remains after restoring the first choice.");
        s.Answer(choice => Branch(choice) == "pair" && choice.Targets.SequenceEqual([second]));
        s.Reach(() => s.P?.Choices.Any(choice => Branch(choice) == "draw") == true);
        var frame = s.E<ShiLsExchangeCompletedEvent>().Single().FrameId;
        s.Need(Hand(first).SequenceEqual(beforeSecond) && Hand(second).SequenceEqual(beforeFirst),
            "Both physical hands are exchanged before selecting a benefit.");

        var discard = s.Fork();
        s.Answer(choice => Branch(choice) == "draw" && choice.Targets.SequenceEqual([first]));
        s.Play();
        var draws = s.G.CardMovements.Where(move => move.Reason.Value == "skill.mobile-shi-lu-su.dimeng.draw").ToArray();
        s.Need(s.E<ShiLsBenefitBoundEvent>().SequenceEqual([new(frame, first, lost, true)]) &&
            draws.Length == lost && draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(first)),
            "The smaller hand after the exchange gains exactly Lu Su's lost HP in cards, even when the gap is larger.");
        s.Replay();

        discard.Answer(choice => Branch(choice) == "discard");
        var ids = discard.V(0).Hand.Select(card => card.Id).Order().Take(lost).ToArray();
        foreach (var id in ids)
            discard.Answer(choice => Branch(choice) == "add" && choice.Cards.SequenceEqual([id]));
        discard.Cold();
        discard.Answer(choice => Branch(choice) == "pay");
        discard.Reach(() => discard.P?.SkillPrompt?.SkillId == Watch);
        discard.Cold();
        discard.Answer(choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        discard.Play();
        var paid = discard.G.CardMovements.Where(move => move.Reason.Value == "skill.mobile-shi-lu-su.dimeng.discard").ToArray();
        discard.Need(discard.E<ShiLsBenefitBoundEvent>().SequenceEqual([new(frame, 0, lost, false)]) &&
            discard.E<ShiLsDiscardPaidEvent>() is [var payment] && payment.FrameId == frame && payment.Count == lost &&
            paid.All(move => move.From == CardLocation.Hand(0) && move.To == CardLocation.DiscardPile) &&
            paid.Select(move => move.CardId).Order().SequenceEqual(ids),
            "Lu Su pays the lost-HP discard exactly once, including across the restored movement observer.");
        discard.Replay();
    }

    private static string? Branch(PromptChoice c) => c.Parameters.GetValueOrDefault("branch");
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(i => G.CreateSnapshot(i).PendingDecision).FirstOrDefault(p => p is not null);
        public PlayerSnapshot V(int seat) => G.CreateSnapshot(seat).Players.Single(p => p.Seat == seat);
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public void Play() => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        public void End() => Accept(new EndPlayPhaseCommand(0, G.Revision, P!.PromptId));
        public void Skill(string skill = Dimeng) => Accept(new UseProgramSkillCommand(0, skill, "exchange-hands", [], [], G.Revision, P!.PromptId));
        public void Native(int id)
        {
            var a = G.GetHumanLegalActions().FirstOrDefault(a => a.CardId == id && a.Kind != LegalActionKind.Recast && a.ConversionSource is null);
            Need(a is not null, "Missing native foreign card action."); Accept(new PlayCardCommand(0, id, a!.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId));
        }
        public void ConvertedSlash(int id)
        {
            var a = G.GetHumanLegalActions().FirstOrDefault(a => a.CardId == id && a.ConversionSource is { SkillId: "standard:wusheng", OwnerSeat: 0 });
            Need(a is not null, "The beneficiary's own Wusheng must offer a real foreign red hand entity.");
            Accept(new PlayCardCommand(0, id, a!.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId) { ConversionSource = a.ConversionSource, AdditionalConversionSources = a.AdditionalConversionSources });
        }
        public void MarkYingji(int target, int id)
        {
            Reach(() => P?.SkillPrompt?.SkillId == Qizhou && P.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate"));
            Answer(c => c.Parameters.GetValueOrDefault("program-action") == "activate");
            Reach(() => P?.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "mobile-shi-he-qi" && Branch(c) == "target") == true);
            Answer(c => c.Targets.SequenceEqual([target]));
            Reach(() => P?.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "mobile-shi-he-qi" && Branch(c) == "card") == true);
            var frame = G.ResolutionStack.OfType<ProgramSkillFrame>().Last(f => f.ShiHeQi is not null);
            var slot = frame.ShiHeQi!.Materials.ToList().FindIndex(c => c.CardId == id);
            Need(slot >= 0, "The original Qizhou hand-slot receipt contains the authorized foreign entity.");
            Answer(c => c.Parameters.GetValueOrDefault("slot") == slot.ToString());
        }
        public void MarkedDuel(int id, int target)
        {
            var a = G.GetHumanLegalActions().FirstOrDefault(a => a.CardId == id && a.ConversionSource is { SkillId: Shanxi, OwnerSeat: 0 } && a.TargetSeats.SequenceEqual([target]));
            Need(a is not null, "The beneficiary's own Shanxi must offer the real authorized marked foreign hand entity.");
            Accept(new PlayCardCommand(0, id, a!.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId) { ConversionSource = a.ConversionSource, AdditionalConversionSources = a.AdditionalConversionSources });
        }
        public void Answer(Func<PromptChoice, bool> pick)
        { var p = P!; var c = p.Choices.FirstOrDefault(pick); Need(c is not null, "Missing exact original native choice."); Accept(new AnswerPromptCommand(p.PlayerSeat, p.PromptId, c!.Id, G.Revision)); }
        public void Reach(Func<bool> ready)
        {
            for (var step = 0; step < 400; step++)
            {
                if (ready()) return;
                if (P is { PlayerSeat: 0 } p)
                {
                    if (p.Kind == DecisionKind.SelectFaction) { Answer(_ => true); continue; }
                    if (p.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip")) { Answer(c => c.Parameters.GetValueOrDefault("program-action") == "skip"); continue; }
                    if (p.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying)
                    { Answer(c => c.Cards.Count == 0 && c.Parameters.GetValueOrDefault("conversion-skill-id") is null); continue; }
                    throw new InvalidOperationException("Unexpected Shi Lu Su native prompt. " + Dump());
                }
                Need(G.State.Winner == Winner.None, "Bounded fixture remains alive."); Accept(new AdvanceOneStepCommand(G.Revision));
            }
            Need(false, "Missing bounded native boundary.");
        }
        public Scene Fork()
        {
            var copy = new Scene(GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry), registry);
            Need(State() == copy.State(), "Cold recovery preserves original hand authorization and paid native continuation.");
            return copy;
        }
        public void Cold() => G = Fork().G;
        public void Replay() { var expected = State(); G = GameReplay.Replay(G.CreateCheckpoint().Options, G.AcceptedCommands, registry); Need(expected == State(), "Accepted native commands reproduce physical actor/provider payments and grants."); }
        public void Need(bool okay, string why) { if (!okay) throw new InvalidOperationException(why + " " + Dump()); }
        private void Accept(GameCommand c) { var result = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([c])).Single()); Need(result.Accepted, result.Error?.Message ?? "Rejected native Lu Su command."); }
        private string State() => JsonSerializer.Serialize(new { Views = Enumerable.Range(0, 4).Select(i => SnapshotJson.Serialize(G.CreateSnapshot(i))).ToArray(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray(), G.CardMovements, Events = G.Events.Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())).ToArray(), Commands = CommandJson.Serialize(G.AcceptedCommands) });
        private string Dump() => JsonSerializer.Serialize(new { G.State.TurnNumber, P, Grants = E<ShiLsHandGrantEvent>(), Refills = E<ShiLsRefillIssuedEvent>(), Frames = G.ResolutionStack.Select(f => JsonSerializer.Serialize(f, f.GetType())).ToArray() });
        public static Scene Start(bool shared = false, bool response = false, bool wusheng = false, bool shanxi = false, string hero = Hero,
            int? playerHp = null, ShanheStartingCard[]? startingCards = null, int sharedMaxHpBonus = 0)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(shanxi, response, hero));
            ShanheStartingCard[] own = shanxi ? [new(CardKind.BaguaFormation, Suit.Club, 2)] : shared ? [] : [new(CardKind.Slash, Suit.Spade, 5), new(CardKind.Peach, Suit.Heart, 3)];
            var foes = new[] { new ShanheCombatantDefinition(shared ? hero : Peer, MaxHpBonus: sharedMaxHpBonus, Hp: 3, ExtraSkillIds: shared ? [Quiet] : [])
                { StartingHand = shared ? [new(response ? CardKind.Dodge : CardKind.DrawTwo, Suit.Heart, 7)] : [new(CardKind.Dodge), new(CardKind.Dodge), new(CardKind.Peach), new(CardKind.Alcohol)] },
                new ShanheCombatantDefinition(Peer, Hp: 8) { StartingHand = [new(CardKind.Peach)] },
                new ShanheCombatantDefinition(response ? Foe : Peer, Hp: 8) { StartingHand = response ? [new(CardKind.Slash, Suit.Spade, 7)] : [] } };
            var setup = new ShanheBattleSetup(638, 1, "shi-lu-su-native", shared ? Foe : hero, playerHp ?? (shared ? 8 : 1), 0, 0, 0, 0, wusheng ? [Driver, Watch, "standard:wusheng"] : shanxi ? [Driver, Watch, Qizhou, Shanxi] : [Driver, Watch], startingCards ?? own, [], foes, [], new string('b', 64));
            var g = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
                ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 12 }, registry);
            var s = new Scene(g, registry); s.Accept(new StartGameCommand()); return s;
        }
    }
    private sealed class Fixture(bool shanxi, bool response, string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-lu-su", new(1, 0, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, Hero, hero);
            if (shanxi) CharacterFixtureContent.Register(b, "mobile:shi-he-qi");
            var responseObserver = response ? """
                ,{"id":"after-shared-dodge","window":"cardUseCompleted","includeResponseUses":true,"ownerRelation":"actor","cardKinds":["dodge"],"optional":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"completed-dodge","options":[{"id":"completed-dodge"}]}]}
                """ : "";
            var rules = $$"""
            {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
              {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":30,"priority":0}],"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}{{responseObserver}}]},
              {"id":"{{Quiet}}","revision":1,"modifiers":[{"id":"keep","query":"handLimit","operation":"add","value":30,"priority":0}],"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]},{"id":"no-play","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]},
              {"id":"{{Aggressor}}","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]},
              {"id":"{{Watch}}","revision":1,"triggers":[{"id":"paid-discard","window":"cardsMoved","subject":"owner","sourceZones":["hand"],"movementOccurrence":"perBatch","movementReasons":["skill.mobile-shi-lu-su.dimeng.discard"],"optional":false,"isSkillInvocation":false,"effects":[{"op":"chooseOption","target":"owner","resultBind":"paid","options":[{"id":"continue"}]}]}]}
            ]}
            """;
            var presentations = new Dictionary<string, object> { [Driver] = new { name = "保留真实出牌", description = "固定实际摸牌。", optionLabels = response ? new Dictionary<string, string> { ["completed-dodge"] = "继续原生闪使用完成" } : new Dictionary<string, string>() }, [Quiet] = new { name = "安静同桌", description = "保留真实结束阶段。" },
                [Aggressor] = new { name = "原生进攻者", description = "实际AI出杀。" }, [Watch] = new { name = "付款观察", description = "真实弃牌子结算。", optionLabels = new Dictionary<string, string> { ["continue"] = "继续" } } };
            var catalog = SkillProgramCatalog.Load(rules, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = presentations }));
            foreach (var (id, p) in catalog.Programs) b.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = p, ProgramPresentation = catalog.Presentations[id] });
            b.AddGeneral(new(Peer, "真实同桌", "", Quiet, "wei", 8)); b.AddGeneral(new(Foe, "真实进攻者", "", Aggressor, "wei", 8));
            b.AddDeck(new(Deck, "固定实体牌堆", 0, 0, []) { PhysicalCards = Enumerable.Range(0, 100).Select(_ => new ContentDeckPhysicalCard("standard:draw_two", Suit.Heart, 2)).ToArray() });
            b.AddMode(new(ShanheBattleSetup.BattleModeId, "势鲁肃原生共享手牌与交换", 4, 4, new Dictionary<string, int>(), Deck, GeneralPoolIds: [hero, Peer, Foe], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
