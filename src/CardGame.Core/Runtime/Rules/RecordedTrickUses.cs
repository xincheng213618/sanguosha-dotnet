using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IRecordedTrickUses : IProgramRuntimeOperations
{
    IReadOnlyList<GameEngine.ProgramOrdinaryTrickUseOption> Options(int owner, CardKind? kind, int? excludedEquipmentId = null);
    void Issue(ProgramSkillFrame frame, GameEngine.ProgramOrdinaryTrickUseOption option, long? suspendedUse = null);
}

// A recorded name creates an independent, colorless use. Its cost is already
// settled. The existing receipt shape also serves standalone Play activations.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class RecordedTrickUses(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreNativeCardUseEntries useCards, CoreNativeNullificationEntries nullification,
    CoreGameEngineProgramOrdinaryTrickUsesEntries ordinaryTricks, INativeCursorSuspensions nativeCursors)
    : IRecordedTrickUses
{
    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(frame.SkillId, frame.TriggerId ?? frame.ActivationId, frame.OwnerSeat, frame.SkillInstanceId);

    public IReadOnlyList<GameEngine.ProgramOrdinaryTrickUseOption> Options(int owner, CardKind? kind, int? excludedEquipmentId = null)
    {
        if (kind is not null) return Choices(owner, kind, excludedEquipmentId);
        // These two tricks have explicit-only target builders. A free name choice
        // must still expose them when registered and permitted by the mode.
        return [.. Choices(owner, null, excludedEquipmentId),
            .. Choices(owner, CardKind.UnexpectedAssault, excludedEquipmentId),
            .. Choices(owner, CardKind.WumiaoFlood, excludedEquipmentId)];
    }

    private IReadOnlyList<GameEngine.ProgramOrdinaryTrickUseOption> Choices(int owner, CardKind? kind, int? excludedEquipmentId) =>
        ordinaryTricks.BuildProgramOrdinaryTrickUseOptions(participants.At(owner), kind, Suit.None,
            enforceUsePermission: true, actualEffectiveColor: null, hasActualColor: true, physicalCardIds: [],
            excludedEquipmentId: excludedEquipmentId);

    public void Issue(ProgramSkillFrame frame, GameEngine.ProgramOrdinaryTrickUseOption option, long? suspendedUse = null)
    {
        if (!ReferenceEquals(frames.Top, frame) || frame.HistoricalTrickResponse is not
            { ChildUseId: null, AwaitingAttackCleanup: false } pending || pending.Kind != option.EffectiveCardKind ||
            (frame.TriggerId is null) != (suspendedUse is null) ||
            !Options(frame.OwnerSeat, pending.Kind).Any(o => o.Id == option.Id && o.ActionKind == option.ActionKind &&
                o.TargetCardId == option.TargetCardId && o.TargetSeats.SequenceEqual(option.TargetSeats) &&
                o.RequiredCardKind == option.RequiredCardKind))
            throw new InvalidOperationException("A recorded trick needs its original legal option and active issuer.");
        if (suspendedUse is { } incoming)
            nativeCursors.Suspend(incoming, frame.Id, NativeCursorScope.AttackAndContinuations);
        var card = new Card(0, option.EffectiveCardKind, Suit.None, 0);
        var useId = useCards.BeginCardUse(card, frame.OwnerSeat, option.TargetSeats, option.EffectiveCardKind,
            physicalCardIds: [], standardZeroEntityAttackCompletion: true,
            designatedTargetSeats: option.EffectiveCardKind == CardKind.BorrowedSword
                ? option.TargetSeats.Where((_, position) => position % 2 == 0).ToArray() : null);
        var use = (CardUseFrame)frames.Find(useId)!;
        var receipt = new HistoricalTrickResponseReturn(frame.Id, frame.InstructionIndex, Source(frame), frame.GameplayHash,
            useId, use.Action?.ActionId);
        frames.Replace(frame.Id, frame with { HistoricalTrickResponse = pending with { ChildUseId = useId } });
        frames.ReplaceTop(use with { HistoricalTrickResponseReturn = receipt });
        nullification.BeginJizhiOrNullificationWindow(useId, card, frame.OwnerSeat, use.TargetSeats, option.ActionKind,
            option.TargetCardId, option.RequiredCardKind, option.EffectiveCardKind);
    }

    internal static bool MatchesIssuedUse(ProgramSkillFrame frame, CardUseFrame use) =>
        frame.HistoricalTrickResponse is { ChildUseId: { } child, AwaitingAttackCleanup: false } pending &&
        use.HistoricalTrickResponseReturn is { } receipt && receipt.ProgramId == frame.Id && receipt.Source == Source(frame) &&
        receipt.InstructionIndex == frame.InstructionIndex && receipt.GameplayHash == frame.GameplayHash &&
        child == use.Id && receipt.UseId == use.Id && use.CardId == 0 && use.PhysicalCardIds is { Count: 0 } &&
        use.UsesStandardZeroEntityAttackCompletion && use.CardKind == pending.Kind &&
        use.Action is { Type: CardActionType.Use, PhysicalCards.Count: 0 } action &&
        receipt.ActionId == action.ActionId && action.EffectiveKind == pending.Kind;

    [NativeUseReturn(78210)]
    internal bool ReturnTrick(CardUseFrame use)
    {
        if (use.HistoricalTrickResponseReturn is null) return false;
        if (frames.Top is not ProgramSkillFrame { HistoricalTrickResponse: { } pending } frame ||
            use.Step != ResolutionFrameStep.Completed || !MatchesIssuedUse(frame, use))
            throw new InvalidOperationException("The recorded trick lost its issuing program.");
        if (use.CardKind is CardKind.Duel or CardKind.FireAttack or CardKind.UnexpectedAssault or CardKind.QizhengXiangsheng or CardKind.WumiaoFlood &&
            use.CardAttack is { Active: true })
            frames.ReplaceTop(frame with { HistoricalTrickResponse = pending with { AwaitingAttackCleanup = true } });
        else CompleteTrick(frame);
        return true;
    }

    [NativeAttackReturn(NativeAttackReturnPhase.AfterCleanup, 78210)]
    internal bool ReturnTrickAttack(GameEngine.AttackCompletionReceipt completion)
    {
        if (frames.Top is not ProgramSkillFrame { HistoricalTrickResponse: { ChildUseId: { } child, AwaitingAttackCleanup: true } } frame ||
            child != completion.ResolutionId) return false;
        CompleteTrick(frame);
        return true;
    }

    private void CompleteTrick(ProgramSkillFrame frame)
    {
        if (frame.TriggerId is not null) nativeCursors.Release(frame.Id);
        frames.AdvanceProgram(frame.Id);
    }
}
