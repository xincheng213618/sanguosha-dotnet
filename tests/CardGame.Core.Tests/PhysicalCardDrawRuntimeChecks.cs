using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.EngineOwners;

internal static class PhysicalCardDrawRuntimeChecks
{
    public static void ActualGainsAndRecyclingOrder()
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 8 },
            StandardContentRegistry.Create());
        var player = game.ComposeNativePlayerViewMatchQueries().PlayerAt(0);
        var zones = new CardZoneStore(8);
        zones.LoadInitialDeck([new(1, CardKind.Slash, Suit.Spade, 1), new(2, CardKind.Dodge, Suit.Heart, 2),
            new(3, CardKind.Peach, Suit.Heart, 3), new(4, CardKind.Slash, Suit.Club, 4)]);
        var ports = new DrawPorts(zones) { SelectMaterials = true };
        var runtime = Create(zones, ports, new DeterministicRandom(1));
        var drawn = runtime.DrawCards(player, 3, log: true);
        Require(drawn.SequenceEqual([4]) && ports.CompletedIds.SequenceEqual(drawn) &&
                zones.GetLocation(4) == CardLocation.DiscardPile && zones.GetLocation(3) == CardLocation.OutsideGame,
            "Only a card that entered the hand counts as drawn, even if it immediately left.");
        Require(ports.Facts is [CardsDrawnEvent fact] && fact.Count == 1 && fact.PlayerSeat == player.Seat,
            "The draw event must report the actual hand gain.");

        ports.SelectMaterials = false;
        ports.Facts.Clear();
        Require(runtime.DrawCards(player, 1, log: false, CardMoveReasons.InitialDeal).SequenceEqual([2]) &&
                ports.Facts.Count == 0,
            "Initial dealing keeps the top card, bypasses bottom policy and emits no draw presentation fact.");
        Require(runtime.DrawOneToProcessing(CardMoveReasons.Reveal)?.Id == 1,
            "A reveal takes the top card to processing.");

        var recycledZones = new CardZoneStore(8);
        recycledZones.LoadInitialDeck([new(10, CardKind.Slash, Suit.Spade, 1), new(11, CardKind.Dodge, Suit.Heart, 2),
            new(12, CardKind.Peach, Suit.Heart, 3), new(13, CardKind.Slash, Suit.Club, 4)]);
        recycledZones.MoveAll(CardLocation.DrawPile, CardLocation.DiscardPile);
        var recycledPorts = new DrawPorts(recycledZones);
        var random = new DeterministicRandom(1);
        var recycling = Create(recycledZones, recycledPorts, random);
        Require(recycling.EnsureDrawPile() &&
                recycledZones.CardsAt(CardLocation.DrawPile).Select(card => card.Id).SequenceEqual([10, 12, 13, 11]),
            "The seeded shuffle must recycle the physical discard pile in deterministic order.");
        recycledZones.MoveAll(CardLocation.DrawPile, CardLocation.DiscardPile);
        recycledPorts.AllowsDiscardRecycling = false;
        var beforeEmpty = random.State;
        Require(!recycling.EnsureDrawPile() && random.State == beforeEmpty &&
                recycledZones.Count(CardLocation.DiscardPile) == 4,
            "Disabling recycling leaves both the discard pile and the random stream untouched.");
        HandGainOccurrencesKeepWholeAcquisitionsAndFrozenSources();
    }

    private static void HandGainOccurrencesKeepWholeAcquisitionsAndFrozenSources()
    {
        var catalogs = new[] { "ol-wang-can", "ol-tang-tang", "le-zhou-fei", "classic-li-dian" }
            .Select(CharacterFixtureContent.EmbeddedProgramBundle).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new GainProjectionPackage(catalogs));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7 }, registry);
        var sanwen = catalogs[0].Programs["ol:sanwen"];
        foreach (var hasOldWitness in new[] { false, true })
        {
            var f = new HandGainDrawPorts();
            f.Zones.Move(11, CardLocation.DrawPile, hasOldWitness ? CardLocation.Hand(0) : CardLocation.OutsideGame);
            f.AfterMove = count => { if (count == 1) f.Owner.SkillGrants.SetEnabled("gain-source", false); };
            var drawn = f.Draw.DrawCards(f.Owner, 2, log: false);
            var receipt = f.Batches.PendingBatches[^1].HandGains!.Single();
            Require(drawn.SequenceEqual([13, 12]) && f.Batches.PendingBatchCount == 2 &&
                    f.Batches.PendingBatchAt(0).HandGains is null &&
                    receipt.Incoming.Select(c => c.CardId).SequenceEqual(drawn) &&
                    receipt.NativeDrawInvocationId == 901 && receipt.NativeDrawAttemptId is null &&
                    receipt.PreviousHand.All(c => !drawn.Contains(c.CardId)) &&
                    receipt.PreviousHand.Select(c => c.CardId).SequenceEqual(hasOldWitness ? [11] : []) &&
                    receipt.InitialSources is [{ SkillInstanceId: "gain-instance" }] && receipt.Sources.Count == 0 &&
                    receipt.FirstOutsideDraw,
                "A real Draw2 retains both physical batches, coalesces only its gain occurrence on the last, and separates the initial source from completion-time eligibility.");
            var completed = f.Batches.PendingBatches[^1];
            var tang = CharacterTangTangOlRuntime.ProjectTangTangGains(completed);
            Require(tang.Select(gain => gain.CardId).SequenceEqual(hasOldWitness ? drawn : []) &&
                    ProgramExpressions.EvaluateBool(sanwen.Triggers.Single().Condition.Expression!, new GainRuleWorld(f, sanwen, completed.HandGains!.Single())) == false,
                "TangTang projects exactly the two acquisitions with an old same-color witness; Sanwen rejects the completion-time lost source.");
            var active = new HandGainDrawPorts(catalogs[0].Programs["ol:sanwen"]);
            active.Zones.Move(11, CardLocation.DrawPile, hasOldWitness ? CardLocation.Hand(0) : CardLocation.OutsideGame);
            active.Draw.DrawCards(active.Owner, 2, log: false);
            var ruleWorld = new GainRuleWorld(active, sanwen, active.Batches.PendingBatches[^1].HandGains!.Single());
            var candidates = ProgramExpressions.EvaluateCardSet(sanwen.Triggers.Single().Effects[0].CardSetExpression!, ruleWorld)!;
            ruleWorld.Accepted = candidates.Select(card => card.CardId).ToArray();
            var witnesses = ProgramExpressions.EvaluateCardSet(sanwen.Triggers.Single().Effects[2].CardSetExpression!, ruleWorld)!;
            Require(ProgramExpressions.EvaluateBool(sanwen.Triggers.Single().Condition.Expression!, ruleWorld) == hasOldWitness &&
                    (hasOldWitness ? candidates.Select(card => card.CardId).SequenceEqual(drawn) && witnesses.Select(card => card.CardId).SequenceEqual([11]) : candidates.Count == 0),
                "The real Sanwen projection normalizes effective Slash names and requires a pre-acquisition witness, not another new card.");
            if (hasOldWitness) f.Zones.Move(11, CardLocation.Hand(0), CardLocation.DiscardPile);
            f.Face = CardKind.Dodge;
            Require(receipt.PreviousHand.Count == (hasOldWitness ? 1 : 0) &&
                    receipt.PreviousHand.All(c => c.EffectiveKind == CardKind.Slash) &&
                    receipt.Incoming.All(c => c.EffectiveKind != CardKind.Dodge),
                "Later hand movement or effective-face changes do not refresh the completed occurrence.");
            var incoming = receipt.Incoming.ToList();
            var previous = receipt.PreviousHand.ToList();
            var sources = receipt.InitialSources.ToList();
            var rows = new List<HandGainOccurrence> { receipt with
                { Incoming = incoming, PreviousHand = previous, Sources = sources, InitialSources = sources } };
            var batch = f.Batches.PendingBatches[^1] with { HandGains = rows };
            incoming.Clear(); previous.Clear(); sources.Clear(); rows.Clear();
            var frozen = batch.HandGains!.Single();
            Require(frozen.Incoming.Count == 2 && frozen.PreviousHand.Count == (hasOldWitness ? 1 : 0) &&
                    frozen.Sources.Count == 1 && frozen.InitialSources.Count == 1,
                "Every exposed gain collection freezes its input, including both source snapshots.");
            CannotAppend(batch.HandGains, frozen);
            CannotAppend(frozen.Incoming, frozen.Incoming[0]);
            CannotAppend(frozen.PreviousHand, frozen.Incoming[0]);
            CannotAppend(frozen.Sources, frozen.Sources[0]);
            CannotAppend(frozen.InitialSources, frozen.InitialSources[0]);
        }

        var marking = new HandGainDrawPorts(catalogs[2].Programs["le:lingkong"]);
        marking.AfterMove = count => { if (count == 1) marking.Owner.SkillGrants.SetEnabled("gain-source", false); };
        marking.Draw.DrawCards(marking.Owner, 2, log: false);
        var markedBatch = marking.Batches.PendingBatches[^1];
        var movementWindows = game.GetRuntimeModule<CardsMovedWindowRuntime>();
        var firstWindow = movementWindows.CreateWindow(marking.Batches.PendingBatches[0]);
        var issuedWindow = movementWindows.CreateWindow(markedBatch)!;
        var candidate = issuedWindow.Candidates.Single(c => c.SkillId == "le:lingkong");
        issuedWindow = issuedWindow with { CandidateIndex = issuedWindow.Candidates.ToList().IndexOf(candidate) };
        var context = issuedWindow.Contexts![issuedWindow.CandidateIndex];
        var authorization = ProgramInvocations.Find(issuedWindow, candidate, context);
        Require(firstWindow?.Candidates.All(c => c.SkillId != "le:lingkong") != false &&
                markedBatch.HandGains is [{ Sources.Count: 0, InitialSources: [var initial], Incoming.Count: 2 }] &&
                candidate == initial && context.Window == SkillProgramTriggerWindow.CardsGained &&
                ReferenceEquals(context.MovementBatch, markedBatch) && authorization is { RetainOwnerDeath: true } &&
                markedBatch.HandGains[0].Incoming.Select(c => c.CardId).SequenceEqual([13, 12]),
            "The shared movement window freezes the initial source, canonical gain context and one declared invocation authorization after source loss.");
        var invocation = new ProgramSkillFrame(904, candidate.OwnerSeat, candidate.SkillId, candidate.BindingId,
            candidate.GameplayHash, 0, [], [])
        {
            TriggerId = candidate.BindingId, SkillInstanceId = candidate.SkillInstanceId, WindowContext = context,
            InvocationAuthorization = authorization! with { ProgramFrameId = 904 }
        };
        var ownerGain = markedBatch.HandGains!.Single();
        var foreignGain = ownerGain with { RecipientSeat = candidate.OwnerSeat + 1 };
        // HandGain reads only the supplied frame and context; unrelated world ports are deliberately absent.
        var gainWorld = new CardGame.Core.NativeOwners.ProgramExpressionWorld(null!, null!, null!, null!, null!, null!, null!,
            invocation with { WindowContext = context with { MovementBatch = markedBatch with { HandGains = [ownerGain, foreignGain] } } });
        Require(ReferenceEquals(gainWorld.HandGain(candidate.OwnerSeat), ownerGain) && gainWorld.HandGain(foreignGain.RecipientSeat) is null,
            "A gain expression reads its owner's frozen acquisition without exposing another recipient's private cards from the same batch.");
        Require(ProgramInvocations.Allows(invocation, issuedWindow) &&
                !new ProgramInvocationAuthorization(1, 2, SkillProgramTriggerWindow.CardsMoved, candidate).RetainOwnerDeath,
            "The original admitted gain invocation is authorized while equipment-departure authorizations retain the default stop-on-death policy.");
        foreach (var (name, changedFrame, changedWindow) in new[]
        {
            ("no ticket", invocation with { InvocationAuthorization = null }, issuedWindow),
            ("other program frame", invocation with { Id = invocation.Id + 1 }, issuedWindow),
            ("other binding", invocation with { TriggerId = "other" }, issuedWindow),
            ("other activation", invocation with { ActivationId = "other" }, issuedWindow),
            ("other instance", invocation with { SkillInstanceId = "other" }, issuedWindow),
            ("other content", invocation with { GameplayHash = "other" }, issuedWindow),
            ("other occurrence", invocation with { WindowContext = context with { OccurrenceIndex = context.OccurrenceIndex + 1 } }, issuedWindow),
            ("other context", invocation with { WindowContext = context with { Amount = context.Amount + 1 } }, issuedWindow),
            ("copied window identity", invocation, issuedWindow with { Id = issuedWindow.Id + 1 }),
            ("window advanced", invocation, issuedWindow with { CandidateIndex = issuedWindow.Candidates.Count }),
            ("window ticket removed", invocation, issuedWindow with { InvocationAuthorizations = [] })
        })
            Require(!ProgramInvocations.Allows(changedFrame, changedWindow), "A gain authorization cannot be borrowed by " + name + ".");

        var timing = new HandGainDrawPorts { Timing = new(1, TurnPhase.Draw, 0) };
        timing.Move(timing.Card(13), CardLocation.DrawPile, CardLocation.Hand(0), CardMoveReasons.Draw);
        Require(!timing.Batches.PendingBatches[^1].HandGains!.Single().FirstOutsideDraw,
            "The recipient's own Draw does not count as an outside-Draw gain.");
        timing.Timing = new(1, TurnPhase.Play, 1);
        timing.Move(timing.Card(12), CardLocation.DrawPile, CardLocation.Hand(0), CardMoveReasons.Draw);
        Require(timing.Batches.PendingBatches[^1].HandGains!.Single().FirstOutsideDraw,
            "An earlier owned Draw does not consume the first outside-Draw occurrence.");
        timing.Move(timing.Card(11), CardLocation.DrawPile, CardLocation.Hand(0), CardMoveReasons.Draw);
        Require(!timing.Batches.PendingBatches[^1].HandGains!.Single().FirstOutsideDraw,
            "The physical journal, rather than pending-window execution, identifies a later outside-Draw gain.");
        var transit = new HandGainDrawPorts();
        transit.Zones.Move(11, CardLocation.DrawPile, CardLocation.Hand(0));
        transit.Zones.Move(12, CardLocation.DrawPile, CardLocation.Hand(0));
        transit.Move(transit.Card(11), CardLocation.Hand(0), CardLocation.Processing, CardMoveReasons.Use);
        transit.Move(transit.Card(11), CardLocation.Processing, CardLocation.Hand(0), CardMoveReasons.Draw);
        var returned = transit.Batches.PendingBatches[^1];
        Require(!returned.HandGains!.Single().Incoming.Single().IsActualGain &&
                CharacterTangTangOlRuntime.ProjectTangTangGains(returned) is [{ CardId: 11, OtherHandCardId: 12 }],
            "A processing return is not a new acquisition, but TangTang retains its original physical-arrival benefit with another same-color hand witness.");
        transit.Move(transit.Card(13), CardLocation.DrawPile, CardLocation.Hand(0), CardMoveReasons.Draw);
        Require(transit.Batches.PendingBatches[^1].HandGains!.Single().FirstOutsideDraw,
            "Returning one's own processing material does not consume an outside-Draw acquisition.");

        foreach (var kind in new[] { NativeDrawReplacementSourceKind.OwnedHandOrEquipment,
                     NativeDrawReplacementSourceKind.DrawPileSlash })
        {
            var f = new HandGainDrawPorts();
            f.Zones.Move(11, CardLocation.DrawPile, CardLocation.Hand(0));
            var from = kind == NativeDrawReplacementSourceKind.OwnedHandOrEquipment ? CardLocation.Hand(1) : CardLocation.DrawPile;
            if (from != CardLocation.DrawPile)
                foreach (var id in new[] { 13, 12 }) f.Zones.Move(id, CardLocation.DrawPile, from);
            var reason = new CardMoveReason("fixture.typed-gain");
            foreach (var id in new[] { 13, 12 }) f.Move(f.Card(id), from, CardLocation.Hand(0), reason);
            var parent = new ProgramSkillFrame(100, 0, "fixture:replacement", "run", "hash", 1, [], []);
            var attempt = new NativeDrawAttemptFrame(902, new(902, parent.Id, 0, 2, CardMoveReasons.Draw,
                3, 1, null, 0), new(NativeDrawAttemptReturnKind.ProgramInstruction, 1, 0), 903);
            f.Gains.Complete(parent, attempt, new(0, parent.SkillId, "replacement-instance", "run", 1, reason, 0, 2)
                { SourceKind = kind, GainedIds = [13, 12] });
            Require(f.Batches.PendingBatchCount == 2 && f.Batches.PendingBatchAt(0).HandGains is null &&
                    f.Batches.PendingBatchAt(1).HandGains is [var gain] &&
                    gain.Incoming.Select(c => c.CardId).SequenceEqual([13, 12]) &&
                    gain.PreviousHand.Select(c => c.CardId).SequenceEqual([11]) &&
                    gain.NativeDrawAttemptId == attempt.Id && gain.NativeDrawInvocationId is null,
                "Both typed replacement protocols coalesce their exact gain materials without relabeling a replacement as a draw invocation.");
        }
    }

    private sealed class GainProjectionPackage(IReadOnlyList<SkillProgramCatalog> catalogs) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-hand-gain-projections", new(1, 0, 0), []);
        public void Register(IContentRegistryBuilder builder)
        {
            foreach (var catalog in catalogs)
                foreach (var (id, program) in catalog.Programs)
                    builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
        }
    }

    private static void CannotAppend<T>(IReadOnlyList<T> items, T item)
    {
        try { ((IList<T>)items).Add(item); throw new InvalidOperationException("A gain collection remained writable."); }
        catch (NotSupportedException) { }
    }

    private sealed class GainRuleWorld(HandGainDrawPorts ports, SkillProgram program, HandGainOccurrence gain) : IProgramExpressionWorld
    {
        public IReadOnlyList<int> Accepted { get; set; } = [];
        public int? Participant(string name) => name == "owner" ? gain.RecipientSeat : null;
        public IReadOnlyList<int>? ParticipantSet(string name) => null;
        public int? Stat(string stat, int seat) => null;
        public bool? Flag(string flag, int seat) => null;
        public HandGainOccurrence? HandGain(int recipient) => recipient == gain.RecipientSeat ? gain : null;
        public bool? GainHasSource(int recipient, string moment) => HandGain(recipient) is null ? null :
            (moment == "initial" ? gain.InitialSources : gain.Sources).Any(source => source.SkillId == program.Id &&
                source.BindingId == program.Triggers.Single().Id && source.SkillInstanceId == "gain-instance" && source.GameplayHash == program.GameplayHash);
        public bool? CardAt(int id, int seat, CardZoneKind zone) => ports.Zones.GetLocation(id) == new CardLocation(zone, seat);
        public bool? CardCanDiscard(int seat, int id) => ports.Zones.GetLocation(id) == CardLocation.Hand(seat);
        public bool? CardInBinding(int id, string name) => name == "sanwen-accepted" ? Accepted.Contains(id) : null;
    }

    private sealed class HandGainDrawPorts : IPhysicalCardDrawPolicies, IPhysicalCardDrawMovement,
        IPhysicalCardDrawLogs, INativeDrawInvocationInvoices, IProgramRuntimeEvents,
        IProgramWindowCandidateQueries, IHandGainCardSnapshotQueries
    {
        private readonly MatchSkillBindingIndex _bindings;
        internal CharacterState Owner { get; } = new()
        {
            Seat = 0, Name = "Gain", IsHuman = true, Role = Role.Rebel, RoleRevealed = true,
            General = new("fixture:gain-owner", "Gain", "", []), GeneralSelected = true,
            GeneralRevealed = true, MaxHp = 4, Hp = 4
        };
        internal CardZoneStore Zones { get; } = new(2);
        internal CardMovementBatchStore Batches { get; } = new();
        private readonly List<CardMovementRecord> _movements = [];
        internal HandGainOccurrenceRuntime Gains { get; }
        internal PhysicalCardDrawRuntime Draw { get; }
        internal CardMovementTiming Timing { get; set; } = new(1, TurnPhase.Play, 1);
        internal CardKind? Face { get; set; }
        internal Action<int>? AfterMove { get; set; }

        internal HandGainDrawPorts(SkillProgram? program = null)
        {
            program ??= CharacterFixtureContent.EmbeddedProgramBundle("ol-wang-can").Programs["ol:sanwen"];
            _bindings = new(id => new ContentSkillDefinition(id, "Gain", "") { Program = program }, false);
            Owner.SkillGrants.Grant(new("gain-source", program.Id, "gain-instance", "acquired:fixture"));
            Zones.LoadInitialDeck([new(11, CardKind.Slash, Suit.Spade, 1), new(12, CardKind.FireSlash, Suit.Spade, 2),
                new(13, CardKind.Slash, Suit.Spade, 3)]);
            var history = new CardMovementHistoryQueries(_movements);
            Gains = new(new MatchNativeFactDemand(ProgramTrackedFact.HandGainOccurrence), Zones, history,
                new MatchParticipantStateAccess([Owner]), this, this, Batches, Batches);
            Draw = new(Zones, history, Zones, new DeterministicRandom(1), this, this, this, this, this);
        }
        internal Card Card(int id) => Zones.CardsAt(Zones.GetLocation(id)).Single(c => c.Id == id);
        public HandGainCardSnapshot Capture(int recipient, int id, int sequence, CardLocation from, bool actualGain) =>
            new(id, Card(id).Kind, Face ?? Card(id).Kind, Card(id).Suit, sequence, from, actualGain);
        public SkillBindingShard Shard(CharacterState owner) => _bindings.GetShard(owner);
        public SkillProgramTriggerFacts Capture(CharacterState owner) => throw new NotSupportedException();
        public IReadOnlyList<ProgramTriggerCandidate> Eligible(CharacterState owner, SkillProgramTriggerWindow window,
            SkillProgramTriggerFacts facts) => throw new NotSupportedException();
        public IReadOnlyList<ProgramTriggerCandidate> IncludeIssuedReturns(CharacterState owner, SkillProgramTriggerWindow window,
            IReadOnlyList<ProgramTriggerCandidate> ordinary) => throw new NotSupportedException();
        public bool DrawFromBottom(CharacterState player) => false;
        public Card MinimumDrawMaterial(CharacterState player, CardMoveReason reason, IReadOnlyList<Card> stock, Card ordinary) => ordinary;
        public bool TryChooseDrawMaterial(CharacterState player, CardMoveReason reason, IReadOnlyList<Card> stock, out Card? material)
        { material = null; return false; }
        public void ExcludeDeckEquipment(CardLocation location) { }
        public bool AllowsDiscardRecycling => false;
        public void HandleEmptyDrawPile() { }
        public void NotifyDeckRecycled() { }
        public void Move(Card card, CardLocation from, CardLocation to, CardMoveReason reason)
        {
            Zones.Move(card.Id, from, to);
            var move = new CardMovementRecord(_movements.Count + 1, 3, card.Id, card.Kind, from, to, reason)
                { MovementTiming = Timing };
            _movements.Add(move);
            Batches.AppendCompletedBatch(Gains.Capture(new(200 + _movements.Count, 100, null, 3, [move], [])
                { MovementTiming = Timing }));
            AfterMove?.Invoke(_movements.Count);
        }
        public void MoveAll(CardLocation from, CardLocation to, CardMoveReason reason) => throw new NotSupportedException();
        public NativeDrawInvocationDraft? Capture(int owner, int requested, CardMoveReason reason, CardConversionSource? producer) =>
            new(901, owner, requested, 3, 1, 1, null, 100, producer, reason, _movements.Count);
        public void Complete(NativeDrawInvocationDraft? draft, IReadOnlyList<int> actualIds)
        {
            if (draft is null || actualIds.Count == 0) return;
            Gains.Complete(new NativeDrawInvocationProof
            {
                InvocationId = draft.Id, ParentFrameId = draft.Parent, OwnerSeat = draft.Owner,
                ActualTurnNumber = draft.Turn, ActualTurnOwnerSeat = draft.TurnOwner, RequestedCount = draft.Requested,
                Reason = draft.Reason, SequenceBefore = draft.Before, SequenceAfter = _movements.Count,
                LastBatchId = Batches.PendingBatches[^1].Id,
                Materials = _movements.Where(m => actualIds.Contains(m.CardId))
                    .Select(m => new NativeDrawMaterial(m.CardId, m.CardKind, m.Sequence)).ToArray()
            });
        }
        public void AdvanceFact(IGameEvent fact) { }
        public void Add(string type, string message, int? actor = null) { }
    }

    private static PhysicalCardDrawRuntime Create(CardZoneStore zones, DrawPorts ports, DeterministicRandom random) =>
        new(zones, new CardMovementHistoryQueries(ports.Movements), zones, random, ports, ports, ports, ports, ports);

    private sealed class DrawPorts(CardZoneStore zones) : IPhysicalCardDrawPolicies,
        IPhysicalCardDrawMovement, IPhysicalCardDrawLogs, INativeDrawInvocationInvoices, IProgramRuntimeEvents
    {
        public bool AllowsDiscardRecycling { get; set; } = true;
        internal bool SelectMaterials { get; set; }
        internal List<CardMovementRecord> Movements { get; } = [];
        internal List<IGameEvent> Facts { get; } = [];
        internal IReadOnlyList<int> CompletedIds { get; private set; } = [];
        private int _choices;

        public bool DrawFromBottom(CharacterState supplied) => SelectMaterials;
        public Card MinimumDrawMaterial(CharacterState supplied, CardMoveReason reason, IReadOnlyList<Card> stock, Card ordinary)
            => SelectMaterials ? stock.Single(card => card.Id == 2) : ordinary;
        public bool TryChooseDrawMaterial(CharacterState supplied, CardMoveReason reason, IReadOnlyList<Card> stock, out Card? material)
        {
            material = SelectMaterials && _choices < 2 ? stock.Single(card => card.Id == 4 - _choices) : null;
            if (SelectMaterials) _choices++;
            return SelectMaterials;
        }
        public void ExcludeDeckEquipment(CardLocation location) { }
        public void HandleEmptyDrawPile() { }
        public void NotifyDeckRecycled() { }
        public void Move(Card card, CardLocation from, CardLocation to, CardMoveReason reason)
        {
            var actualTo = card.Id == 3 ? CardLocation.OutsideGame : to;
            zones.Move(card.Id, from, actualTo);
            Record(card, from, actualTo, reason);
            if (card.Id != 4) return;
            zones.Move(card.Id, actualTo, CardLocation.DiscardPile);
            Record(card, actualTo, CardLocation.DiscardPile, new("fixture.after-gain"));
        }
        public void MoveAll(CardLocation from, CardLocation to, CardMoveReason reason)
        {
            foreach (var card in zones.MoveAll(from, to)) Record(card, from, to, reason);
        }
        private void Record(Card card, CardLocation from, CardLocation to, CardMoveReason reason) =>
            Movements.Add(new(Movements.Count + 1, 1, card.Id, card.Kind, from, to, reason));
        public NativeDrawInvocationDraft? Capture(int owner, int requested, CardMoveReason reason, CardConversionSource? directProducer)
            => null;
        public void Complete(NativeDrawInvocationDraft? draft, IReadOnlyList<int> actualIds)
            => CompletedIds = actualIds.ToArray();
        public void AdvanceFact(IGameEvent fact) => Facts.Add(fact);
        public void Add(string type, string message, int? actor = null) { }
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
