using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;
using WencanNode = CardGame.Core.ProgramStageNode<CardGame.Core.XiZhengWencan, CardGame.Core.WencanResolution, CardGame.Core.WencanStage>;

namespace CardGame.Core;

public enum WencanStage { NextTarget, ChoosingBranch, ChoosingCards, Settling }

public sealed record WencanResolution(int Turn, int PlayPhase, IReadOnlyList<int> Targets)
{
    public WencanStage Stage { get; init; }
    public int Cursor { get; init; }
    public int? FirstCardId { get; init; }
    public long? DiscardBatchId { get; init; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WencanResolution? Wencan { get; init; }
}

internal sealed class ResolveXiZhengWencanDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveXiZhengWencan;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry(), new ReadTargetSet(1, 2)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IXiZhengWencan>().Begin(frame);
}

[ProgramSelectionModule(ProgramSelectionStage.Relationships, 87431, SkillProgramEffectOp.ResolveXiZhengWencan)]
internal sealed class WencanSelection : IProgramSelectionCandidateFilter
{
    public bool Apply(ProgramSelectionContext context, ProgramSelectionCandidates candidates, IProgramSelectionQueries queries)
    {
        var participants = queries.Get<IProgramSelectionSourceQuery>().Participants().ToDictionary(player => player.Seat);
        var targets = candidates.Targets;
        var singles = targets.Select(seat => (IReadOnlyList<int>)Array.AsReadOnly(new[] { seat }));
        var pairs = targets.SelectMany(first => targets
            .Where(second => CanPair(participants[first], participants[second]))
            .Select(second => (IReadOnlyList<int>)Array.AsReadOnly(new[] { first, second })));
        candidates.TargetSequences = Array.AsReadOnly(singles.Concat(pairs).ToArray());
        return targets.Length > 0;
    }

    internal static bool CanPair(ProgramSelectionParticipant first, ProgramSelectionParticipant second) =>
        first.Seat != second.Seat && first.IsAlive && second.IsAlive &&
        first.Hp is { } firstHp && second.Hp is { } secondHp && firstHp != secondHp;
}

[ProgramSelectionValidator(ProgramSelectionValidationStage.BeforeDistinctSuits, 87431, SkillProgramEffectOp.ResolveXiZhengWencan)]
internal sealed class WencanSelectionValidator : IProgramSelectionValidator
{
    public CommandError? Validate(ProgramSelectionValidationRequest request, IProgramSelectionQueries queries)
    {
        if (request.Targets is not [var first, var second])
            return null;
        var participants = queries.Get<IProgramSelectionSourceQuery>().Participants();
        return first >= 0 && first < participants.Count && second >= 0 && second < participants.Count &&
            WencanSelection.CanPair(participants[first], participants[second]) ? null :
            new(CommandErrorCode.InvalidTarget, "文灿选择两名角色时，两人的体力值须不同。");
    }
}

internal interface IXiZhengWencan : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class XiZhengWencan(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, ICardZoneQueries zones, IProgramChildWindows children,
    INativeLogicalDiscardOperations discards, CoreDirectedTurnCardPoliciesEntries directed,
    CoreGameEngineProgramCardPaymentsEntries payments, CoreNativeCardAppearanceEntries appearance,
    CoreGameEngineTableOrderEntries table, ICoreMatchOutcomeWinnerAccess outcome, IKernelContentRegistryAccess content,
    ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turn,
    ICoreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess phase) : IXiZhengWencan
{
    private const string Skill = "card:wencan", Activation = "wencan", AnswerAction = "xi-zheng-wencan";
    private const int Order = 87431;
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveXiZhengWencan;
    private readonly CardMoveReason _paymentReason = new("skill-program.card:wencan.discard");
    private readonly IReadOnlyList<CardZoneKind> _ownedZones = Array.AsReadOnly(new[] { CardZoneKind.Hand, CardZoneKind.Equipment });
    private readonly DirectedCardPolicyOptions _directedOptions = new() { RequiresEffectiveSource = false };

    private static class Stages
    {
        internal static readonly ProgramStagePlan<XiZhengWencan, WencanResolution, WencanStage> Plan = new(
            static frame => frame.Wencan, static receipt => receipt.Stage,
            [
                WencanNode.Run(WencanStage.NextTarget, static (runtime, frame, receipt) => runtime.Visit(frame, receipt)),
                WencanNode.Prompt(WencanStage.ChoosingBranch, static (runtime, frame, receipt) => runtime.Publish(frame, receipt)),
                WencanNode.Prompt(WencanStage.ChoosingCards, static (runtime, frame, receipt) => runtime.Publish(frame, receipt)),
                WencanNode.ChildrenTo(WencanStage.Settling, WencanStage.NextTarget,
                    static receipt => receipt with { Cursor = receipt.Cursor + 1, FirstCardId = null, DiscardBatchId = null }, clearMovement: true)
            ],
            withStage: static (frame, receipt, stage) => frame with { Wencan = receipt with { Stage = stage } },
            drain: static (runtime, frame, _) => runtime.Drain(frame));
    }

    private bool Drain(ProgramSkillFrame frame) => children.Begin(frame.Id, PostEventContinuation.AwaitedProgramMovement);

    [ProgramCatalogValidation(Order)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(activation => activation.Effects.Any(effect => effect.Op == Operation)) &&
            !program.Triggers.Any(trigger => trigger.Effects.Any(effect => effect.Op == Operation)))
            return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: Activation, MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 2,
                TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerTurn: null, UsesPerPhase: 1,
                Effects: [{ Op: Operation }] }])
            throw new InvalidOperationException($"{path}: Wencan requires an owner Play activation with one or two other participants.");
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!IsInstruction(frame) || frame.Wencan is not null || frame.PendingMovementContinuation is not null ||
            !IsPlay(frame) || frame.SelectedCardIds.Count != 0 || frame.SelectedTargetSeats.Count is < 1 or > 2 ||
            frame.SelectedTargetSeats.Distinct().Count() != frame.SelectedTargetSeats.Count ||
            frame.SelectedTargetSeats.Any(seat => seat == frame.OwnerSeat || seat < 0 || seat >= participants.Players.Count))
            throw new InvalidOperationException("Wencan requires its original accepted Play targets.");
        if (outcome._winner != Winner.None || !participants.At(frame.OwnerSeat).IsAlive ||
            !frame.SelectedTargetSeats.Any(seat => participants.At(seat).IsAlive))
            return SkillProgramStepOutcome.Continue;

        var targets = Array.AsReadOnly(frame.SelectedTargetSeats.OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray());
        frames.ReplaceTop(frame with { Wencan = new(turn._turnNumber, phase._cardUseDebitPhaseInstanceId, targets) });
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer(AnswerAction)]
    internal void Answer(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame { Wencan: { } receipt } frame || !IsInstruction(frame) ||
            !MatchesPlay(frame, receipt) || receipt.Stage is not (WencanStage.ChoosingBranch or WencanStage.ChoosingCards) ||
            prompts.Current?.PlayerSeat != receipt.Targets[receipt.Cursor] ||
            !participants.At(receipt.Targets[receipt.Cursor]).IsAlive ||
            Choices(frame, receipt).SingleOrDefault(choice => choice.Id == selected.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(selected.Cards) || !accepted.Targets.SequenceEqual(selected.Targets))
            throw new InvalidOperationException("Wencan requires the original live recipient and a legal choice.");
        var target = receipt.Targets[receipt.Cursor];
        prompts.Clear();
        if (receipt.Stage == WencanStage.ChoosingBranch && accepted.Parameters["branch"] == "discard")
        {
            frames.ReplaceTop(frame with { Wencan = receipt with { Stage = WencanStage.ChoosingCards } });
        }
        else if (receipt.Stage == WencanStage.ChoosingCards && receipt.FirstCardId is null)
        {
            frames.ReplaceTop(frame with { Wencan = receipt with { FirstCardId = accepted.Cards[0] } });
        }
        else
        {
            var committed = frame with { Wencan = receipt with { Stage = WencanStage.Settling },
                PendingMovementContinuation = new(target, 0, null) };
            if (receipt.FirstCardId is { } first)
                ProgramStageRuntime.Issue(frames, committed, current => discards.MoveProgram(current, target,
                    [first, accepted.Cards[0]], _paymentReason, (batch, _) => RecordDiscard(current.Id, batch)));
            else
                ProgramStageRuntime.Issue(frames, committed, current => directed.GrantDirectedCardPolicy(current,
                    current.OwnerSeat, target, [], DirectedTurnCardPolicyEffect.IgnoreDistance | DirectedTurnCardPolicyEffect.BypassUseLimit,
                    _directedOptions, issuanceSlot: receipt.Cursor));
        }

        Resume(frame.Id);
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (decision.Choices.FirstOrDefault(choice => choice.Parameters.GetValueOrDefault("branch") == "grant") is { } grant)
            return zones.CardsAt(CardLocation.Hand(decision.PlayerSeat)).Count < 4 ? grant : decision.Choices[0];
        return decision.Choices[0];
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { Wencan: { } receipt } frame || frame.Id != frameId)
            return false;
        if (!IsInstruction(frame) || !MatchesPlay(frame, receipt))
            throw new InvalidOperationException("Wencan lost its accepted Play instruction.");
        if (receipt.Stage == WencanStage.Settling &&
            (frame.PendingMovementContinuation?.SubjectSeat != receipt.Targets[receipt.Cursor] ||
             receipt.FirstCardId is not null && receipt.DiscardBatchId is not > 0))
            throw new InvalidOperationException("Wencan resumed before its selected payment returned.");
        ProgramStageRuntime.Run(frameId, frames, prompts, this, Stages.Plan);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame) => frame.Wencan is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool ContinueAcceptedTargets(ProgramSkillFrame frame) => IsInstruction(frame) && frame.Wencan is not null;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainAfterOwnerDeath(ProgramSkillFrame frame) =>
        IsInstruction(frame) && frame.Wencan?.Stage == WencanStage.Settling;

    private ProgramStageResult Visit(ProgramSkillFrame frame, WencanResolution receipt)
    {
        if (receipt.Cursor == receipt.Targets.Count || outcome._winner != Winner.None || !participants.At(frame.OwnerSeat).IsAlive)
        {
            frames.ReplaceTop(frame with { Wencan = null, PendingMovementContinuation = null });
            frames.AdvanceProgram(frame.Id);
            return ProgramStageResult.Yield;
        }

        var next = participants.At(receipt.Targets[receipt.Cursor]).IsAlive
            ? receipt with { Stage = WencanStage.ChoosingBranch }
            : receipt with { Cursor = receipt.Cursor + 1 };
        frames.ReplaceTop(frame with { Wencan = next });
        return ProgramStageResult.Continue;
    }

    private void RecordDiscard(long frameId, long batch)
    {
        var frame = frames.ActiveProgram(frameId);
        if (batch <= 0 || frame.Wencan is not { Stage: WencanStage.Settling, FirstCardId: not null, DiscardBatchId: null } receipt)
            throw new InvalidOperationException("Wencan received an unexpected native discard batch.");
        frames.ReplaceTop(frame with { Wencan = receipt with { DiscardBatchId = batch } });
    }

    private void Publish(ProgramSkillFrame frame, WencanResolution receipt)
    {
        var target = receipt.Targets[receipt.Cursor];
        var choices = Choices(frame, receipt);
        var skill = content._contentRegistry.GetSkill(Skill);
        var message = receipt.Stage == WencanStage.ChoosingBranch ? "选择弃牌或放宽郤正对你用牌的限制。"
            : receipt.FirstCardId is null ? "选择第一张要弃置的牌。" : "选择另一种花色的牌，两张牌将一同弃置。";
        prompts.Set(new(DecisionKind.ProgramTrigger, target, message,
            choices.SelectMany(choice => choice.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(),
            IsPrivate = true,
            SkillPrompt = new(Skill, skill.Name, "文灿", skill.Description),
            Choices = choices
        }, participants.At(target).IsHuman);
    }

    private IReadOnlyList<PromptChoice> Choices(ProgramSkillFrame frame, WencanResolution receipt)
    {
        var target = receipt.Targets[receipt.Cursor];
        var cards = payments.BuildOwnedCardPaymentChoices(frame.Id, target, target, _ownedZones, OwnedCardMoveIntent.Discard)
            .Select(choice => (Choice: choice, Suit: DiscardSuit(target, choice.Cards[0]))).Where(card => card.Suit != Suit.None).ToArray();
        var suitCount = cards.Select(card => card.Suit).Distinct().Count();
        if (receipt.Stage == WencanStage.ChoosingBranch)
        {
            var grant = Branch(frame, receipt, "grant", "本回合郤正对你使用牌无距离与次数限制");
            return suitCount >= 2 ? [Branch(frame, receipt, "discard", "弃置两张不同花色的牌"), grant] : [grant];
        }

        var first = receipt.FirstCardId is { } id ? cards.SingleOrDefault(card => card.Choice.Cards[0] == id).Suit : Suit.None;
        return cards.Where(card => receipt.FirstCardId is null ? suitCount >= 2 : first != Suit.None && card.Suit != first)
            .Select(card => card.Choice with { Parameters = Parameters("card") }).ToArray();
    }

    private Suit DiscardSuit(int target, int id)
    {
        var location = zones.GetLocation(id);
        return appearance.EffectiveSuit(participants.At(target), zones.CardsAt(location).Single(card => card.Id == id), location);
    }

    private static PromptChoice Branch(ProgramSkillFrame frame, WencanResolution receipt, string branch, string label) =>
        new(new(FormattableString.Invariant($"{AnswerAction}.{frame.Id}.{receipt.Cursor}.{branch}")),
            label, [], [], Parameters(branch));

    private static Dictionary<string, string> Parameters(string branch) => new()
        { ["program-action"] = AnswerAction, ["branch"] = branch };

    private static bool IsInstruction(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: null, ActivationId: Activation, InstructionIndex: 1 };

    private bool IsPlay(ProgramSkillFrame frame) =>
        turn._turnNumber > 0 && turn._currentSeat == frame.OwnerSeat && turn._phase == TurnPhase.Play;

    private bool MatchesPlay(ProgramSkillFrame frame, WencanResolution receipt) =>
        IsPlay(frame) && receipt.Turn == turn._turnNumber && receipt.PlayPhase == phase._cardUseDebitPhaseInstanceId &&
        receipt.Cursor >= 0 && receipt.Cursor <= receipt.Targets.Count &&
        (receipt.Cursor < receipt.Targets.Count || receipt.Stage == WencanStage.NextTarget);
}
