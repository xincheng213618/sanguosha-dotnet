namespace CardGame.Core;

// These capabilities are implemented by the shared window/completion runtimes.
// Callers keep their pending state on the original frame while the existing
// movement scheduler owns child windows and their typed returns.
internal interface IProgramMovementWindows : IProgramRuntimeOperations
{
    bool Begin(long? instructionFrameId = null, int? subjectSeat = null);
    bool BeginAfterAutomaticDiscard(int ownerSeat, int turnNumber, int paidCount, int quotaMultiplier, long beforePayment);
}

internal interface IProgramMovementReturns : IProgramRuntimeOperations
{
    void ReturnMovement(long frameId);
}

// The active native instruction owns batches it pays before opening its own
// movement children. Its original frame route resumes after each child.
internal interface INativeMovementSettlementFrame : IProgramChildResolutionFrame
{
}

public abstract partial record ResolutionFrame
{
    internal virtual bool OwnsNativeMovementSettlement => this is INativeMovementSettlementFrame;
}
