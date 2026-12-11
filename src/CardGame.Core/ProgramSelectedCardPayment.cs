namespace CardGame.Core;

/// <summary>
/// The selected physical cards paid by one already-advanced program instruction.
/// This belongs to the program frame so a paused movement window cannot pay it again.
/// </summary>
public sealed record ProgramSelectedCardPayment(
    int InstructionIndex,
    SkillProgramEffectOp Operation,
    IReadOnlyList<int> CardIds,
    int RecipientSeat,
    bool MovementCommitted = false,
    long? ActiveChildFrameId = null,
    long? LastCompletedChildFrameId = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CardLocation? PlacementSourceLocation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HappyWeiYanGainRequestSettlement? GainRequestSettlement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProgramStepMovementResult? Movement { get; init; }
    internal EquipmentPlacementMovements? PlacementMovements { get; init; }
}

/// <summary>The actual last transfer of a selected entity, captured before movement observers run.</summary>
public sealed record ProgramStepMovementResult(int CardId, CardLocation From, CardLocation To,
    long BatchId, long Sequence, bool Delivered);

/// <summary>The result returned to the parent after its movement windows finish.</summary>
public sealed record ProgramSelectedCardPaymentResult(
    int InstructionIndex,
    SkillProgramEffectOp Operation,
    long? LastChildFrameId,
    bool Completed);
