namespace CardGame.Core;
internal sealed class MouWujingDrawDescriptor : MouZhugeOperationDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.MouWujingDraw;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeTrueUseProcessingEntry);
}
public sealed record MouWujingAllowanceGrantedEvent(int OwnerSeat, long BatchId) : IGameEvent;
