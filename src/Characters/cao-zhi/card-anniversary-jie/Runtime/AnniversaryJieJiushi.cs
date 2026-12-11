namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class AnniversaryJieJiushi(IProgramRuntimeFrames frames, IProgramSkillGrantQueries skills,
    ISelectionParticipantQueries players, IProgramTurnQueries turn, ITurnRuleModifierStore modifiers,
    IProgramRuntimeEvents events, INativeCardUseAdmission admission)
{
    private const string Skill = "card:anniversary-jie-jiushi";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924223, SkillProgramEffectOp.TurnOver)]
    internal bool WasFaceDownWhenHurt(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill || gate.Trigger.Id != "flip-back-after-damage") return true;
        return gate.Context is { Window: SkillProgramTriggerWindow.AfterDamageApplied, DamageFrameId: { } id } &&
            frames.Find(id) is DamageFrame { TargetWasFaceDownAtApplication: true, AppliedHpAfter: not null } damage &&
            damage.TargetSeat == gate.OwnerSeat && gate.Owner.IsFaceDown;
    }

    // All Wine paths, including a legacy zero-card rescue without an action,
    // converge here once, before the original use returns to its producer.
    [NativeUsePreparation(924223)]
    internal bool GrantSlashAfterWine(CardUseFrame use)
    {
        if (use.CardKind != CardKind.Alcohol || !players.IsAlive(use.SourceSeat) || turn.TurnNumber <= 0 ||
            (use.Action is null ? !admission.IsLegacyProducerUse(use) : use.Action.Type != CardActionType.Use))
            return false;
        var owner = use.SourceSeat;
        var skill = skills.ActiveGrants(owner).FirstOrDefault(item => item.SkillId == Skill);
        if (skill is null) return false;
        var granted = modifiers.GrantRuleModifier(turn.TurnNumber, turn.TurnOwnerSeat, use.Id, 0,
            new(Skill, "wine-slash-limit", owner, skill.SkillInstanceId),
            SkillRuleQuery.SlashLimit, SkillRuleOperation.Add, 1, [], owner,
            SkillProgramDamageModifierExpiration.CurrentTurnEnd, untilAffectedTurnEnd: true);
        events.AdvanceFact(new TurnRuleModifierGrantedEvent(granted));
        return false;
    }
}
