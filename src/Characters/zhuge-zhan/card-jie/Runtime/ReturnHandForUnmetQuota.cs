using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ReturnHandForUnmetQuotaDescriptor : ProgramOwnerChoiceDescriptor<ReturnHandForUnmetQuotaDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ReturnHandForUnmetQuota;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(0));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding), new RequireOwnTurnBoundary()];
}

internal enum UnmetQuotaStep { ChooseCards, Placed, ChooseTarget, OwnerLoss, OtherLoss }
internal sealed record UnmetQuotaReturn(int Unmet, int Count, IReadOnlyList<int> Ordered,
    UnmetQuotaStep Step = UnmetQuotaStep.ChooseCards, int? Target = null);

public sealed partial record ProgramSkillFrame
{
    internal UnmetQuotaReturn? UnmetQuota { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ReturnHandForUnmetQuota(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    ICardZoneQueries zones, IProgramBoundCardMovementOperations moves, IProgramChildWindows children,
    CoreGameEngineQuotaTopProgramsEntries quota, IKernelCreateProgramSkillHostOperations host,
    ICoreMatchOutcomeWinnerAccess outcome) : IProgramFrameOperation<ReturnHandForUnmetQuotaDescriptor>
{
    private const int Order = 925830;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ReturnHandForUnmetQuota;
    private const string Select = "return-hand-quota";

    private bool Current(ProgramSkillFrame frame) =>
        frame is { WindowContext: { Window: SkillProgramTriggerWindow.TurnEnding } context, TriggerId: not null } &&
        frames.Top?.Id == frame.Id && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        content.Skill(frame.SkillId).Program is { } program && program.GameplayHash == frame.GameplayHash &&
        ProgramInstructionResolver.Default.Resolve(frame, program).GetPausedInstruction(frame.InstructionIndex).Effect.Op == Op;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame) || frame.UnmetQuota is not null || !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("The hand return must begin at its owner's original ending trigger.");
        // Freeze all three criteria before the first hand card leaves. The draw
        // during preparation is independent of this compulsory ending effect.
        int unmet = 3 - quota.ComputeTurnCriterionQuota(frame.OwnerSeat);
        int count = Math.Min(unmet, zones.Count(CardLocation.Hand(frame.OwnerSeat)));
        if (count == 0 && unmet != 3) return SkillProgramStepOutcome.Continue;
        var draft = new UnmetQuotaReturn(unmet, count, [],
            count > 0 ? UnmetQuotaStep.ChooseCards : UnmetQuotaStep.ChooseTarget);
        frames.ReplaceTop(frame = frame with { UnmetQuota = draft });
        return Offer(frame, draft);
    }

    private IEnumerable<PromptChoice> Choices(ProgramSkillFrame frame, UnmetQuotaReturn draft)
    {
        var action = new Dictionary<string, string> { ["program-action"] = Select };
        if (draft is { Step: UnmetQuotaStep.ChooseTarget, Unmet: 3, Target: null } && draft.Ordered.Count == draft.Count)
        {
            foreach (var other in players.Players)
                if (other.IsAlive && other.Seat != frame.OwnerSeat)
                    yield return new(new($"{Select}.{frame.Id}.seat.{other.Seat}"), other.Name, [], [other.Seat], action);
        }
        else if (draft is { Step: UnmetQuotaStep.ChooseCards, Unmet: >= 1 and <= 3, Count: > 0, Target: null } &&
            draft.Ordered.Count < draft.Count && draft.Count <= draft.Unmet)
        {
            foreach (var card in zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)))
                if (!draft.Ordered.Contains(card.Id))
                    yield return new(new($"{Select}.{frame.Id}.{draft.Ordered.Count}.{card.Id}"),
                        $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                        [card.Id], [], action);
        }
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, UnmetQuotaReturn draft)
    {
        var choices = Choices(frame, draft).ToArray();
        if (choices.Length == 0)
        {
            if (draft.Step != UnmetQuotaStep.ChooseTarget)
                throw new InvalidOperationException("The committed hand cards must remain selectable.");
            frames.ReplaceTop(frame with { UnmetQuota = null });
            return SkillProgramStepOutcome.Continue;
        }
        var text = draft.Step == UnmetQuotaStep.ChooseCards
            ? $"将{draft.Count}张手牌置于牌堆顶，先选的在最上方。请选择第{draft.Ordered.Count + 1}张。"
            : "三项均未达成，请选择一名其他角色，你与其依次各失去1点体力。";
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text,
            choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skill.Id, skill.Name, skill.Name, text)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        if (frame.UnmetQuota?.Step == UnmetQuotaStep.ChooseTarget)
            return prompt.Choices.OrderBy(c => facts.SamePublicTeam(owner, players.At(c.Targets.Single())))
                .ThenBy(c => players.At(c.Targets.Single()).Hp).First();
        var hand = zones.CardsAt(CardLocation.Hand(owner.Seat)).ToDictionary(c => c.Id);
        return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(hand[c.Cards.Single()], owner)).First();
    }

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { UnmetQuota: { } draft } frame || !Current(frame) ||
            !players.At(frame.OwnerSeat).IsAlive || prompts.Current is not { IsPrivate: true } pending ||
            pending.PlayerSeat != frame.OwnerSeat || pending.SkillPrompt?.SkillId != frame.SkillId ||
            Choices(frame, draft).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Expected the next private hand card or the original owner's other loss target.");
        prompts.Clear();
        if (choice.Targets is [var target])
        {
            IssueLoss(frame, draft with { Step = UnmetQuotaStep.OwnerLoss, Target = target }, frame.OwnerSeat);
            return;
        }

        draft = draft with { Ordered = Array.AsReadOnly<int>([.. draft.Ordered, choice.Cards.Single()]) };
        if (draft.Ordered.Count < draft.Count)
        {
            frames.ReplaceTop(frame = frame with { UnmetQuota = draft });
            Offer(frame, draft);
            return;
        }
        var source = CardLocation.Hand(frame.OwnerSeat);
        var hand = zones.CardsAt(source).ToDictionary(c => c.Id);
        var cards = draft.Ordered.Select(id => hand[id]).ToArray();
        ProgramStageRuntime.Issue(frames, frame with
        {
            UnmetQuota = draft with { Step = UnmetQuotaStep.Placed },
            PendingMovementContinuation = new(frame.OwnerSeat, hand.Count, null)
        }, active =>
        {
            moves.MoveCards(cards, source, CardLocation.DrawPile, new($"skill-program.{active.SkillId}.place-top"),
                disclosure: CardMovementDisclosure.FaceDown);
            moves.PlaceAtTop(draft.Ordered);
        });
        Resume(frame.Id);
    }

    private void IssueLoss(ProgramSkillFrame frame, UnmetQuotaReturn draft, int seat)
    {
        frames.ReplaceTop(frame with { UnmetQuota = draft });
        if (host.CreateProgramSkillHost().LoseHp(frame.Id, frame.SkillId, seat, 1) == SkillProgramStepOutcome.Continue)
            Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.UnmetQuota?.Step == UnmetQuotaStep.Placed && Resume(frame.Id);

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { UnmetQuota: { } draft } frame || frame.Id != id) return false;
        var placed = draft.Step == UnmetQuotaStep.Placed;
        if (!Current(frame) || draft.Ordered.Count != draft.Count ||
            (placed ? frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat :
                draft.Step is not (UnmetQuotaStep.OwnerLoss or UnmetQuotaStep.OtherLoss) ||
                draft.Unmet != 3 || draft.Target is null || draft.Target == frame.OwnerSeat))
            throw new InvalidOperationException("The ending effect lost its placed cards or its accepted loss pair.");
        if (children.Begin(id, placed ? PostEventContinuation.AwaitedProgramMovement : PostEventContinuation.Program))
            return true;
        frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
        if (outcome._winner == Winner.None)
        {
            if (placed && draft.Unmet == 3 && players.At(frame.OwnerSeat).IsAlive)
            {
                draft = draft with { Step = UnmetQuotaStep.ChooseTarget };
                frames.ReplaceTop(frame = frame with { UnmetQuota = draft });
                if (Offer(frame, draft) == SkillProgramStepOutcome.AwaitChoice) return true;
            }
            else if (draft is { Step: UnmetQuotaStep.OwnerLoss, Target: { } target } && players.At(target).IsAlive)
            {
                IssueLoss(frame, draft with { Step = UnmetQuotaStep.OtherLoss }, target);
                return true;
            }
        }
        frames.ReplaceTop(frame with { UnmetQuota = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Issued(ProgramSkillFrame frame) =>
        frame.UnmetQuota?.Step is UnmetQuotaStep.OwnerLoss or UnmetQuotaStep.OtherLoss;
}
