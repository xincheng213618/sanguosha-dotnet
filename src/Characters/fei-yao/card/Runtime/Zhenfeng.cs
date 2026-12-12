namespace CardGame.Core;

internal sealed class ZhenfengContract : IProgramCommittedUseContract
{
    public string SkillId => "card:zhenfeng";
    public bool AllowsSingleActionInstance => true;

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Window: SkillProgramTriggerWindow.CardUseCommitted,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Observer, SingleActionInstance: true,
                IncludeResponseUses: true, Optional: true, IsSkillInvocation: true,
                UsageScope: SkillUsageScope.Turn, UsageLimit: 1, MarkerCost: null,
                CardKinds.Count: 0, CardCategories.Count: 0, EvaluateConditionAtResolution: false,
                Condition.Kind: SkillProgramTriggerConditionKind.All } ||
            trigger.Condition.Children is not [
                { Kind: SkillProgramTriggerConditionKind.CardActionActorIsCurrentTurn },
                { Kind: SkillProgramTriggerConditionKind.Not, Children: [
                    { Kind: SkillProgramTriggerConditionKind.CardActionActorIsOwner }] },
                { Expression: { } eligible }] || !RequiresEligibleHand(eligible) ||
            trigger.Effects is not [
                { Op: SkillProgramEffectOp.GuessMatchingHandCount, Amount: 5, ResultBind: "streak", OutcomeBind: "error" },
                { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, AwaitMovementTriggers: true,
                    AmountExpression: { Op: "number", Name: "streak" } } draw,
                { Op: SkillProgramEffectOp.UseVirtualSlash, TargetReference.Kind: ProgramParticipantRef.EventSource } attack,
                { Op: SkillProgramEffectOp.UseVirtualSlash, ActorReference.Kind: ProgramParticipantRef.EventSource } counter] ||
            !OnError(draw, "==", 0) || !OnError(attack, "==", 0) || !OnError(counter, ">", 1))
            throw new InvalidOperationException("Zhenfeng requires one matching-category prediction per turn and opposite Slash branches.");
    }

    private static bool RequiresEligibleHand(ProgramExpression eligibility) =>
        eligibility is { Op: "and", Args: [{ Op: "alive", Args: [{ Op: "eventSource" }] }, var comparison] } &&
        comparison is { Op: "<=", Args: [
            { Op: "handCount", Args: [{ Op: "eventSource" }] },
            { Op: "hp", Args: [{ Op: "eventSource" }] }] };

    private static bool OnError(SkillProgramEffect effect, string op, int value) =>
        effect.Condition.Expression is { Args: [{ Op: "number", Name: "error" }, { Op: "int" } constant] } expression &&
        expression.Op == op && constant.Literal == value;
}

[ProgramRuntimeModule]
internal sealed class Zhenfeng(IProgramTurnQueries turn)
{
    // An inserted phase can have an actor other than the actual turn owner.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 924280, SkillProgramEffectOp.GuessMatchingHandCount)]
    internal bool OnOwnTurn(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != "card:zhenfeng" || gate.Context.CardUse?.ActorSeat == turn.TurnOwnerSeat &&
        turn.TurnOwnerTurn == turn.TurnNumber;
}
