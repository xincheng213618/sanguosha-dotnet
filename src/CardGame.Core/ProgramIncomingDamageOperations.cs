namespace CardGame.Core;

internal abstract class IncomingDamageDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.Damage;
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.BeforeDamageApplied)];

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "condition");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0, r.Condition());
    }

    public abstract SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host);
}

internal sealed class BlockDamageParticipantsRecoveryForTurnDescriptor : IncomingDamageDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.BlockDamageParticipantsRecoveryForTurn;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnCardActionProhibition,
        static (_, _) => { });

    public override SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<IIncomingDamageEffects>().BlockRecovery(frame);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed class DeferDamageTargetMaxHpLossDescriptor : IncomingDamageDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DeferDamageTargetMaxHpLoss;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChangeMaximumHp,
        static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "amount", "condition");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), DrawProgramOperationDescriptor.Amount(r, 20),
            r.Condition());
    }

    public override SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<IIncomingDamageEffects>().DeferMaxHpLoss(frame, effect.Amount);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed class ClaimIncomingDamageCardsDescriptor : IncomingDamageDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ClaimIncomingDamageCards;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ClaimDamageCards,
        static (_, _) => { });

    public override SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host)
    {
        var attack = host.GetCapability<IIncomingDamageEffects>().Current(frame);
        return host.GetCapability<IProgramDamageCardClaims>().ClaimIncoming(frame, attack,
            new($"skill-program.{frame.SkillId}.ClaimDamageCards"))
            ? host.GetCapability<IBoundCardMovementContinuationHost>().AwaitBoundCardMovements(frame.Id, frame.OwnerSeat)
            : SkillProgramStepOutcome.Continue;
    }
}
