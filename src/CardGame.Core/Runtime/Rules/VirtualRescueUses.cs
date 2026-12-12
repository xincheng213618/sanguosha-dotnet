using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IVirtualRescueUses : IProgramRuntimeOperations
{
    bool CanUse(int actor, int victim, CardKind kind);
    void Issue(ProgramSkillFrame program, CardKind kind);
}

// A dying response pays the same name and quota as a Play use, but Alcohol
// recovers HP here. The response stays open through the producer's next steps.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class VirtualRescueUses(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    CoreProgramAllHandBonusOperationEntries rescue, CoreGameEngineHandComparisonEntries comparisons,
    CoreGameEngineDeckEquipmentProgramsEntries equipment, CoreNativeDamagePoliciesEntries policies,
    CoreGameEngineCardUseModulesEntries permissions, CoreDirectedTurnCardPoliciesEntries directed,
    CoreNativeCardUseEntries cards, CoreNativeRecoveryCardsEntries recovery, CoreGameEngineCardUseLifecycleEntries lifecycle)
    : IVirtualRescueUses
{
    public bool CanUse(int actor, int victim, CardKind kind) =>
        players.At(actor).IsAlive && players.At(victim) is { IsAlive: true, Hp: <= 0 } target &&
        (kind == CardKind.Peach && rescue.CanUsePeachToRescue(actor, victim) ||
         kind == CardKind.Alcohol && actor == victim && !comparisons.HasSelfCardTargetProhibition(actor)) &&
        !IssuedMaterialRestrictions.ForbidsCardless(frames, actor) &&
        !permissions.IsCardUseForbidden(actor, kind, CardActionType.Use) &&
        !directed.IsDirectedCardTargetProhibited(actor, victim, kind) &&
        !policies.IsCardTargetProhibited(target, kind, Suit.None) && !equipment.HasBeneficiarySuitShield(actor, victim, Suit.None);

    public void Issue(ProgramSkillFrame program, CardKind kind)
    {
        if (!ReferenceEquals(frames.Top, program) || program.VirtualBasicDraft is not null ||
            program.CompletedRescueUseId is not null ||
            program.WindowContext is not { Window: SkillProgramTriggerWindow.DyingResponse, TargetSeat: { } victim } context ||
            frames.ParentOf(program.Id) is not DyingFrame dying || dying.Id != context.ParentFrameId ||
            dying.VictimSeat != victim || dying.ResponderSeat != program.OwnerSeat || !CanUse(program.OwnerSeat, victim, kind))
            throw new InvalidOperationException("The responding program must own the current rescue opportunity.");
        var source = players.At(program.OwnerSeat);
        var (amount, bonuses) = recovery.GetPeachRecovery(source, players.At(victim),
            allowDying: true, includeNativePeachPolicies: false);
        var id = cards.BeginCardUse(new(0, kind, Suit.None, 0), source.Seat, [victim], kind, physicalCardIds: []);
        if (frames.Top is not CardUseFrame use || use.Id != id)
            throw new InvalidOperationException("The recovery declaration lost its child use.");
        frames.Replace(program.Id, program with { VirtualBasicDraft = new(program.InstructionIndex, id) });
        frames.ReplaceTop(use with
        {
            VirtualBasicReturn = new(program.Id, program.InstructionIndex) { DyingFrameId = dying.Id }
        });
        lifecycle.BeginSimpleCardUse(id, new(0, SimpleCardUseEffect.Recovery, amount,
            bonuses.Select(b => new ProgramRecoveryPolicySource(b.SkillId, b.PolicyId)).ToArray()));
    }
}
