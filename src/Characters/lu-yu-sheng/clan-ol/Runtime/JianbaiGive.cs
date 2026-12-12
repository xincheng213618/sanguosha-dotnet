using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveJianbaiGiveDescriptor : ProgramOwnerChoiceDescriptor<ResolveJianbaiGiveDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveJianbaiGive;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];
}

internal sealed record JianbaiGift(int? Target = null, int? CardId = null, int Count = 0, bool Drawing = false);

public sealed partial record ProgramSkillFrame
{
    internal JianbaiGift? JianbaiGift { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JianbaiGive(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IActualTurnRetainedCards retained,
    CoreGameEngineProgramCardPaymentsEntries payments, IProgramBoundCardMovementOperations moves,
    IProgramChildWindows children, IProgramOperationDraws draws, ICoreMatchOutcomeWinnerAccess outcome)
    : IProgramFrameOperation<ResolveJianbaiGiveDescriptor>
{
    private const string ChooseTarget = "jianbai-target", ChooseCard = "jianbai-give";
    private const int Order = 924811;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveJianbaiGive;
    private static CardMoveReason Reward => new("skill-program.clan:jianbai.draw");

    private IReadOnlyList<RetainedCardSet> Kept(int owner, ProgramSkillWindowContext? context) =>
        context is { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } &&
        end.TurnOwnerSeat == context.SourceSeat ? retained.AtTurnEnd(owner, Jianbai.Skill, end) : [];

    private IEnumerable<CharacterState> Targets(int owner) => players.Players.Where(p => p.IsAlive && p.Seat != owner);
    private IEnumerable<Card> Owned(int owner) =>
        zones.CardsAt(CardLocation.Hand(owner)).Concat(zones.CardsAt(CardLocation.Equipment(owner)));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        Kept(gate.OwnerSeat, gate.Context).Count != 0 && Targets(gate.OwnerSeat).Any() &&
        Owned(gate.OwnerSeat).Any(c => !c.IsGeneralWeapon);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Jianbai.Skill, TriggerId: Jianbai.Give, InstructionIndex: 1, JianbaiGift: null } ||
            frames.ParentOf(frame.Id)?.Id != frame.WindowContext?.ParentFrameId)
            throw new InvalidOperationException("Jianbai requires the same actual turn-end window.");
        return Offer(frame, new());
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, JianbaiGift state)
    {
        var sets = Kept(frame.OwnerSeat, frame.WindowContext);
        if (sets.Count == 0 || state.CardId is not null) return [];
        var candidates = Targets(frame.OwnerSeat);
        if (state.Target is not { } target)
            return candidates.Select(p => new PromptChoice(new($"{ChooseTarget}.{frame.Id}.{p.Seat}"), p.Name,
                [], [p.Seat], new Dictionary<string, string> { ["program-action"] = ChooseTarget })).ToArray();
        if (!candidates.Any(p => p.Seat == target)) return [];
        return payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, frame.OwnerSeat,
            [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Transfer,
            canSelect: (_, card) => !card.IsGeneralWeapon,
            destination: SkillProgramCardDestination.SelectedTargetHand, destinationSeat: target)
            .Select(c => c with
            {
                Id = new($"{ChooseCard}.{target}.{c.Id.Value}"),
                Description = $"{c.Description}（摸{sets.Count(s => s.CardIds.Contains(c.Cards.Single()))}张牌）",
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = ChooseCard }
            }).ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, JianbaiGift state)
    {
        var choices = Options(frame, state);
        if (choices.Length == 0)
        {
            frames.ReplaceTop(frame with { JianbaiGift = null });
            return SkillProgramStepOutcome.Continue;
        }
        var label = state.Target is { } seat ? $"交给{players.At(seat).Name}一张牌，然后摸此牌本回合被保留次数的牌。"
            : "选择一名其他角色，交给其一张牌。";
        var skill = content.Skill(Jianbai.Skill);
        frames.ReplaceTop(frame with { JianbaiGift = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, label,
            choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = state.Target,
            SkillPrompt = new(Jianbai.Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (frame.JianbaiGift?.Target is null)
            return prompt.Choices.OrderBy(c => zones.Count(CardLocation.Hand(c.Targets.Single()))).First();
        var cards = Owned(frame.OwnerSeat).ToDictionary(c => c.Id);
        var kept = Kept(frame.OwnerSeat, frame.WindowContext);
        return prompt.Choices.OrderByDescending(c => kept.Count(set => set.CardIds.Contains(c.Cards.Single())))
            .ThenBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[c.Cards.Single()], players.At(frame.OwnerSeat))).First();
    }

    [ProgramAnswer(ChooseTarget, ChooseCard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Jianbai.Skill, TriggerId: Jianbai.Give,
                JianbaiGift: { CardId: null } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Jianbai.Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || prompt.TargetSeat != state.Target ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Jianbai requires the original eligible recipient and one current owned card.");
        prompts.Clear();
        if (state.Target is not { } target)
        {
            if (Offer(frame, state with { Target = choice.Targets.Single() }) == SkillProgramStepOutcome.Continue)
                frames.AdvanceProgram(frame.Id);
            return;
        }

        var id = choice.Cards.Single();
        var from = zones.GetLocation(id);
        var card = zones.CardsAt(from).Single(c => c.Id == id);
        var to = CardLocation.Hand(target);
        // Freeze the physical card's count before the Give opens movement children.
        var count = Kept(frame.OwnerSeat, frame.WindowContext).Count(set => set.CardIds.Contains(id));
        ProgramStageRuntime.Issue(frames, frame with
        {
            JianbaiGift = new(target, id, count), PendingMovementContinuation = new(target, 0, null)
        }, active => moves.Move(card, from, to, new("skill-program.clan:jianbai.give"),
            new(active.Id, active.OwnerSeat, target, [id], moves.Sequence),
            from.Zone == CardZoneKind.Hand ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.FaceUp));
        if (!zones.TryGetLocation(id, out var actual) || actual != to)
            frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { JianbaiGift = new(target, id, 0) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { JianbaiGift: { Target: { } target, CardId: not null } gift } frame ||
            frame.Id != id) return false;
        if (gift.Drawing) return frame.NativeDraw is not null;
        if (frame.PendingMovementContinuation?.SubjectSeat != target)
            throw new InvalidOperationException("Jianbai lost the paid gift.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
        if (gift.Count > 0 && players.At(frame.OwnerSeat).IsAlive && outcome._winner == Winner.None)
        {
            frames.ReplaceTop(frame = frame with { JianbaiGift = gift with { Drawing = true } });
            draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, gift.Count, Reward);
        }
        else Finish(frame);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.JianbaiGift is not null && Resume(frame.Id);

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame supplied, NativeDrawOutcome result)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.JianbaiGift is not { Drawing: true, Count: > 0 } gift || frame.NativeDraw is not null ||
            result.RequestedCount != gift.Count || result.RecipientSeat != frame.OwnerSeat ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != result)
            throw new InvalidOperationException("Jianbai lost its physical gift's native draw return.");
        Finish(frame);
    }

    private void Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { JianbaiGift = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Paid(ProgramSkillFrame frame) => frame.JianbaiGift?.CardId is not null;
}
