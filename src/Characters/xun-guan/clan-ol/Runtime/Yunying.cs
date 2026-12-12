using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal int? LastDunjiTarget { get; set; }
}

public sealed record YunyingConditions(int Holder, bool Slash, bool Refill);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public YunyingConditions? Yunying { get; init; }
}

internal interface IYunyingQueries : IProgramSelectionQuery
{
    YunyingConditions? Conditions(int owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class YunyingRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants, IActualTurnHpChangeQueries health,
    IActualTurnCardLossQueries losses) : IYunyingQueries
{
    internal static CardMoveReason DrawReason => new("skill-program.clan:yunying.refill");

    [ProgramNativeDrawReturn(SkillProgramEffectOp.RefillYunying)]
    private void Refilled(ProgramSkillFrame frame, NativeDrawOutcome result)
    {
        if (frame is not { SkillId: "clan:yunying", TriggerId: "ending", InstructionIndex: 2, Yunying.Refill: true } ||
            result.RecipientSeat != frame.OwnerSeat || result.RequestedCount is < 1 or > 5 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex,
                SkillProgramEffectOp.RefillYunying, DrawReason) != result)
            throw new InvalidOperationException("Yunying lost its original refill request.");
        frames.AdvanceProgram(frame.Id);
    }

    public YunyingConditions? Conditions(int owner)
    {
        if (participants.At(owner).LastDunjiTarget is not { } holder) return null;
        var slash = health.Reduced(holder);
        var refill = losses.LostHandCard(holder);
        return slash || refill ? new(holder, slash, refill) : null;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924295, SkillProgramEffectOp.UseBlackHandSlash)]
    internal bool CanInvoke(ProgramTriggerLegalityContext gate) => Conditions(gate.OwnerSeat) is not null;
}

internal sealed class RefillYunyingDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RefillYunying;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.FirstActualTurnHpChange |
        ProgramTrackedFact.ActualTurnCardLoss | ProgramTrackedFact.ActualTurnDiscardEntries);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (frame is not { SkillId: "clan:yunying", TriggerId: "ending", InstructionIndex: 2, Yunying: { } conditions } ||
            targetSeat != frame.OwnerSeat || frame.WindowContext?.Window != SkillProgramTriggerWindow.TurnEnding)
            throw new InvalidOperationException("Yunying must resume the same ending-phase instruction.");
        if (!conditions.Refill) return SkillProgramStepOutcome.Continue;
        var count = host.GetCapability<IActualTurnDiscardEntries>().Current()
            .Count(card => card.EffectiveSuit is Suit.Spade or Suit.Club);
        var draw = Math.Min(count, 5) - host.GetCapability<ICardZoneQueries>().Count(CardLocation.Hand(targetSeat));
        return draw > 0
            ? host.GetCapability<IProgramOperationDraws>().BeginOperationProgramDraw(frame, targetSeat, draw,
                YunyingRuntime.DrawReason)
            : SkillProgramStepOutcome.Continue;
    }
}
