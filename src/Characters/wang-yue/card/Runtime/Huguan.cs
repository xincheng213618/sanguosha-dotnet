namespace CardGame.Core;

internal sealed class HuguanCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => "card:huguan";
    public bool AllowsSingleActionInstance => true;
    public bool RequiresPlayPhaseOrdinals => true;

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        const HandLimitTurnRequirements turn = HandLimitTurnRequirements.PositiveTurn |
            HandLimitTurnRequirements.NoTurnEnded | HandLimitTurnRequirements.NoTurnReturned;
        if (trigger is not { Id: "huguan-first-red", Window: SkillProgramTriggerWindow.CardUseCommitted,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Observer, IncludeResponseUses: true,
                SingleActionInstance: true, Optional: true, IsSkillInvocation: true, UsageScope: null,
                Condition.Kind: SkillProgramTriggerConditionKind.CardActionCardIsRed,
                CardKinds.Count: 0, CardCategories.Count: 0, EvaluateConditionAtResolution: false } ||
            trigger.Effects is not [{ Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner,
                Condition.Kind: SkillProgramConditionKind.Always, ResultBind: "suit", Options.Count: 4 } choice, _, _, _, _])
            throw new InvalidOperationException("Huguan requires a four-suit choice on an observed red use.");

        foreach (var suit in new[] { Suit.Spade, Suit.Heart, Suit.Club, Suit.Diamond })
        {
            var option = suit.ToString().ToLowerInvariant();
            if (!choice.Options.Any(o => o.Id == option && o.Condition.Kind == SkillProgramConditionKind.Always) ||
                !trigger.Effects.Any(e => e is
                {
                    Op: SkillProgramEffectOp.GrantHandLimitExemption, Target: SkillProgramEffectTarget.Actor,
                    Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "suit" },
                    HandLimitExemption: { RelationId: "huguan", CardsBind: null,
                        Spec: { Expiry: HandLimitExemptionExpiry.ActualTurnOpen, TurnRequirements: turn,
                            Until.Count: 0, Match: { EffectiveSuits: [var face], CardKinds.Count: 0,
                                IsRed: null, Mark: null, PrintedRank: null } } }
                } && face == suit && e.Condition.OptionId == option))
                throw new InvalidOperationException("Each Huguan option must exempt its declared suit for the card user this turn.");
        }
    }
}

[ProgramRuntimeModule]
internal sealed class Huguan(RuntimeEntries.CoreGameEngineActualPlayPhaseCardUsesEntries playUses)
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 924263, SkillProgramEffectOp.GrantHandLimitExemption)]
    private bool FirstOwnPlayUse(ProgramTriggerLegalityContext gate) =>
        gate.SkillId != "card:huguan" || gate.Context.CardUse is { } use &&
        playUses.IsCurrentPlayPhaseUse(use.ActorSeat, use.CardActionId, 1);
}
