using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuDiscardRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal enum PeiXiuDiscardStep { Targets, Cards, Paid }
internal sealed record PeiXiuDiscard(PeiXiuDiscardStep Step, IReadOnlyList<int> Seats,
    IReadOnlyList<int> Cards, bool EarnedDraw = false);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuDiscard? MapDiscard { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuDiscardRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    CoreGameEngineProgramCardPaymentsEntries payments, IOwnedCardMoveQueries moves, ICardZoneQueries zones,
    INativeLogicalDiscardOperations discards, INativeLogicalDiscardFacts sources,
    IProgramBoundCardMovementOperations movement, IProgramChildWindows children, IPeiXiuDrawRewards draws)
    : IPeiXiuDiscardRewards, IProgramFrameOperation<DiscardOwnerAndDamageSourceDescriptor>
{
    internal const string Tianshui = "ol:map-tianshui";
    private const string Juchao = "ol:map-juchao", Linqiong = "ol:map-linqiong", Zangke = "ol:map-zangke";
    private const string Select = "map-discard-seat", Pick = "map-discard-card",
        Confirm = "map-discard-confirm", Cancel = "map-discard-pass";
    private const int Order = 925660;
    private const SkillProgramEffectOp PairOp = SkillProgramEffectOp.DiscardOwnerAndDamageSource;

    internal static bool Supports(string id) => id is Tianshui or Juchao or Linqiong;

    private static string? Skill(ProgramSkillFrame frame) =>
        frame.SkillId == Zangke ? Zangke : frame.MapReward?.SkillId;

    private static bool DamageSource(int owner, ProgramSkillWindowContext? context, out int other)
    {
        other = context?.SourceSeat ?? -1;
        return context is { Window: SkillProgramTriggerWindow.AfterDamageApplied, Amount: > 0,
            Facts.OtherDamageParticipantAlive: true } && context.TargetSeat == owner && context.OwnerSeat == owner &&
            other >= 0 && other != owner;
    }

    private bool Current(ProgramSkillFrame frame, string id) =>
        frames.Top?.Id == frame.Id && frame.WindowContext is { } context &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        (id == Zangke ? frame.SkillId == Zangke && DamageSource(frame.OwnerSeat, context, out _)
            : Supports(id) && frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
                MapReward: { GrantId.Length: > 0 } grant, MapDraw: null } && grant.SkillId == id &&
                context is { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } &&
                end.TurnOwnerSeat == frame.OwnerSeat && end.ActualTurn == grant.Turn);

    private bool CanDiscard(int actor, int seat) =>
        players.Players.Any(p => p.Seat == seat && p.IsAlive) &&
        new[] { CardLocation.Hand(seat), CardLocation.Equipment(seat) }.Any(from =>
            zones.CardsAt(from).Any(card => !moves.IsForeignEquipmentDiscardPrevented(actor, card, from,
                OwnedCardMoveIntent.Discard)));

    private bool CanDiscardPair(int owner, int other) =>
        owner != other && CanDiscard(owner, owner) && CanDiscard(owner, other);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, PairOp)]
    internal bool EligiblePair(ProgramTriggerLegalityContext gate) =>
        DamageSource(gate.OwnerSeat, gate.WindowContext, out var other) && CanDiscardPair(gate.OwnerSeat, other);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame, Zangke) || frame.MapDiscard is not null || frame.PendingMovementContinuation is not null ||
            frame.WindowContext?.SourceSeat is not { } other)
            throw new InvalidOperationException("The paired discard needs its original damage source.");
        return CanDiscardPair(frame.OwnerSeat, other)
            ? Offer(frame, Zangke, new(PeiXiuDiscardStep.Cards, [frame.OwnerSeat, other], []))
            : SkillProgramStepOutcome.Continue;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Supports(skillId) || !Current(frame, skillId) || !players.At(frame.OwnerSeat).IsAlive ||
            frame.MapDiscard is not null || frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("A map discard requires its original acquired skill.");
        return Offer(frame, skillId, new(PeiXiuDiscardStep.Targets, [], []));
    }

    private static int Chooser(ProgramSkillFrame frame, string id, PeiXiuDiscard state) =>
        state.Step == PeiXiuDiscardStep.Cards && id == Linqiong ? state.Seats[state.Cards.Count] : frame.OwnerSeat;

    private IReadOnlyList<PromptChoice> Materials(ProgramSkillFrame frame, string id, int holder) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, id == Linqiong ? holder : frame.OwnerSeat, holder,
            id == Tianshui ? [CardZoneKind.Hand] : [CardZoneKind.Hand, CardZoneKind.Equipment],
            OwnedCardMoveIntent.Discard);

    private PromptChoice[] Options(ProgramSkillFrame frame, string id, PeiXiuDiscard state)
    {
        if (state.Step == PeiXiuDiscardStep.Cards)
        {
            int holder = state.Seats[state.Cards.Count];
            if (!players.At(holder).IsAlive) return [];
            return Materials(frame, id, holder).Select(c => c with
            {
                Id = new($"{Pick}.{holder}.{c.Id.Value}"),
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Pick }
            }).ToArray();
        }

        PromptChoice Option(string action, string label, int? seat = null) =>
            new(new($"{action}.{frame.Id}.{state.Seats.Count}.{seat}"), label, [], seat is { } s ? [s] : [],
                new Dictionary<string, string> { ["program-action"] = action });

        if (id == Juchao && Materials(frame, id, frame.OwnerSeat).Count == 0) return [];
        var choices = players.Players.Where(p => p.IsAlive && (id != Juchao || p.Seat != frame.OwnerSeat) &&
                !state.Seats.Contains(p.Seat) && Materials(frame, id, p.Seat).Count > 0)
            .Select(p => Option(Select, p.Name, p.Seat)).ToList();
        if (id == Linqiong && state.Seats.Count > 0)
            choices.Add(Option(Confirm, $"令选中的{state.Seats.Count}名角色各弃一张牌"));
        if (choices.Count > 0) choices.Add(Option(Cancel, "放弃"));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, PeiXiuDiscard state)
    {
        var choices = Options(frame, id, state);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        int chooser = Chooser(frame, id, state);
        int? holder = state.Step == PeiXiuDiscardStep.Cards ? state.Seats[state.Cards.Count] : null;
        var text = holder is { } seat ? seat == chooser ? "选择自己要弃置的一张牌。" : $"选择{players.At(seat).Name}的一张牌弃置。"
            : state.Seats.Count == 0 ? skill.Description
            : $"已选择{string.Join("、", state.Seats.Select(s => players.At(s).Name))}，可继续选择或确认。";
        frames.ReplaceTop(frame with { MapDiscard = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, text, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = holder,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(chooser).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(PairOp)]
    internal PromptChoice ChoosePair(PendingDecision prompt, ProgramSkillFrame frame) => Choose(prompt, frame);

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var actor = players.At(prompt.PlayerSeat);
        if (frame.MapDiscard?.Step == PeiXiuDiscardStep.Targets)
            return prompt.Choices.FirstOrDefault(c => c.Targets is [var seat] && seat != actor.Seat &&
                    !facts.SamePublicTeam(actor, players.At(seat))) ??
                prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Confirm) ??
                prompt.Choices.Single(c => c.Parameters["program-action"] == Cancel);
        // Never inspect a foreign hand to select a discard.
        if (prompt.TargetSeat != actor.Seat) return prompt.Choices.First();
        var owned = zones.CardsAt(CardLocation.Hand(actor.Seat)).Concat(zones.CardsAt(CardLocation.Equipment(actor.Seat)))
            .ToDictionary(c => c.Id);
        return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[c.Cards.Single()], actor)).First();
    }

    [ProgramAnswer(Select, Pick, Confirm, Cancel)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapDiscard: { Step: not PeiXiuDiscardStep.Paid } state,
                PendingMovementContinuation: null } frame || Skill(frame) is not { } id || !Current(frame, id) ||
            !players.At(frame.OwnerSeat).IsAlive || prompts.Current is not { IsPrivate: true } prompt ||
            prompt.PlayerSeat != Chooser(frame, id, state) || prompt.SkillPrompt?.SkillId != id ||
            Options(frame, id, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Cards.SequenceEqual(supplied.Cards) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The map discard needs the original chooser, seats and materials.");
        prompts.Clear();
        switch (choice.Parameters["program-action"])
        {
            case Cancel:
                frames.ReplaceTop(frame with { MapDiscard = null });
                frames.AdvanceProgram(frame.Id);
                return;
            case Select:
                var target = choice.Targets.Single();
                state = id switch
                {
                    Linqiong => state with { Seats = Array.AsReadOnly<int>([.. state.Seats, target]) },
                    Juchao => new(PeiXiuDiscardStep.Cards, [frame.OwnerSeat, target], []),
                    _ => new(PeiXiuDiscardStep.Cards, [target], [])
                };
                break;
            case Confirm:
                // Resolve private decisions in seat order, independently of selection order.
                state = state with { Step = PeiXiuDiscardStep.Cards, Seats = Array.AsReadOnly(state.Seats
                    .OrderBy(s => (s - frame.OwnerSeat + players.Players.Count) % players.Players.Count).ToArray()) };
                break;
            case Pick:
                var seat = state.Seats[state.Cards.Count];
                var card = Resolve(seat, choice);
                state = state with { Cards = Array.AsReadOnly<int>([.. state.Cards, card.Id]) };
                if (state.Cards.Count == state.Seats.Count)
                {
                    Commit(frame, id, state, card);
                    return;
                }
                break;
        }
        if (Offer(frame, id, state) != SkillProgramStepOutcome.AwaitChoice)
            throw new InvalidOperationException("The map discard lost a pending target or payment.");
    }

    private Card Resolve(int seat, PromptChoice choice)
    {
        var location = new CardLocation(Enum.Parse<CardZoneKind>(choice.Parameters["source-zone"]), seat);
        int slot = int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture);
        return zones.CardsAt(location)[slot];
    }

    private void Commit(ProgramSkillFrame frame, string id, PeiXiuDiscard state, Card last)
    {
        if (state.Cards.Count == 0 || state.Cards.Distinct().Count() != state.Cards.Count ||
            state.Seats.Distinct().Count() != state.Seats.Count ||
            state.Seats.Where((seat, index) => !players.At(seat).IsAlive ||
                !Materials(frame, id, seat).Any(c => Resolve(seat, c).Id == state.Cards[index])).Any())
            throw new InvalidOperationException("Every payer needs their original legal card before the shared discard.");
        var reason = ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(id);
        int subject = state.Seats[0];
        ProgramStageRuntime.Issue(frames, frame with
        {
            MapDiscard = state with { Step = PeiXiuDiscardStep.Paid },
            PendingMovementContinuation = new(subject, zones.Count(CardLocation.Hand(subject)), null)
        }, active =>
        {
            if (id == Linqiong) DiscardTogether(active, state, reason);
            else if (id == Tianshui && !CoreNativeCardClassificationsRuntime.IsSlashCard(last.Kind))
                discards.MoveProgram(active, active.OwnerSeat, state.Cards, reason, (_, records) =>
                {
                    if (!records.Any(m => m.CardId == last.Id && m.From == CardLocation.Hand(subject) &&
                        m.To == CardLocation.DiscardPile)) return;
                    var paid = frames.ActiveProgram(active.Id);
                    frames.ReplaceTop(paid with { MapDiscard = paid.MapDiscard! with { EarnedDraw = true } });
                });
            else discards.MoveProgram(active, active.OwnerSeat, state.Cards, reason);
        });
        Resume(frame.Id);
    }

    private void DiscardTogether(ProgramSkillFrame frame, PeiXiuDiscard state, CardMoveReason reason)
    {
        // Each recipient discards their own card. All payments share one physical
        // movement batch while retaining each separate executor for discard rules.
        var drafts = state.Seats.Select((seat, i) =>
            discards.Capture(frame.OwnerSeat, seat, [state.Cards[i]], reason, frame.Id)).ToArray();
        var materials = state.Cards.Select((id, i) =>
        {
            var from = zones.GetLocation(id);
            var card = zones.CardsAt(from).Single(c => c.Id == id);
            return new NativeLogicalDiscardMaterial(id, from)
            {
                ExecutorSeat = state.Seats[i],
                EffectiveSuitAtPayment = sources.EffectiveSuitAtDiscardSource(card, state.Seats[i])
            };
        }).ToArray();
        movement.MoveMultipleSources(state.Cards, CardLocation.DiscardPile, reason, CardMovementDisclosure.FaceUp,
            nativeDiscard: new(frame.Id, sources.MovementSequence, reason, Array.AsReadOnly(materials)));
        foreach (var draft in drafts) discards.Complete(draft);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { MapDiscard: { Step: PeiXiuDiscardStep.Paid } state } frame ||
            frame.Id != frameId) return false;
        if (Skill(frame) is not { } id || !Current(frame, id) || state.Seats.Count != state.Cards.Count ||
            frame.PendingMovementContinuation?.SubjectSeat != state.Seats[0] || state.EarnedDraw && id != Tianshui)
            throw new InvalidOperationException("The map discard lost its original payment.");
        if (children.Begin(frameId, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(frameId) with { MapDiscard = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (state.EarnedDraw && draws.Draw(frame, 2) != SkillProgramStepOutcome.Continue) return true;
        frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapDiscard?.Step == PeiXiuDiscardStep.Paid && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapDiscard?.Step == PeiXiuDiscardStep.Paid;
}
