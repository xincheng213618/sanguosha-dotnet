namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class AnniversaryJieMingjian(IProgramRuntimeFrames frames, IProgramTurnQueries turn,
    IActualTurnDamageRecipients damageFacts, IActivePlayerTurnEffectQueries effects,
    ISelectionParticipantQueries players, IProgramTriggerQueries triggers)
{
    private const string Skill = "card:anniversary-jie-mingjian";
    private const string Huituo = "classic:huituo";
    private const string Judgment = "judge-for-damage-benefit";
    private const int Order = 924225;

    // Each gift issues one hand-limit and one Slash allowance. Use the hand-limit grant once per gift.
    private bool IsGift(TurnRuleModifier grant, int recipient) =>
        grant.Source is { SkillId: Skill, BindingId: "give-all-hand-next-turn" } &&
        grant.Query == SkillRuleQuery.HandLimit && grant.TurnNumber == turn.TurnNumber &&
        grant.TurnSeat == recipient && grant.AffectedSeat == recipient && recipient == turn.TurnOwnerSeat;

    private static string Opportunity(TurnRuleModifier grant, ProgramTriggerCandidate trigger) =>
        $"{Skill}:{grant.ParentFrameId}:{trigger.SkillInstanceId}";

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeDamageTriggerCandidates, Order)]
    internal void OfferHuituo(GameEngine.IDamageAttempt attack, SkillProgramTriggerWindow window,
        List<DamageTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.AfterDamageApplied || attack.IsSourceLess ||
            !attack.DamageWasApplied || frames.Top is not DamageFrame { AppliedHpAfter: not null } damage ||
            !damageFacts.IsFirstDamageDealtByTurnOwner(damage.Id))
            return;

        foreach (var grant in effects.RuleModifiers)
        {
            if (!IsGift(grant, attack.SourceSeat) || !players.IsAlive(grant.Source.OwnerSeat))
                continue;
            foreach (var trigger in triggers.CollectProgramTriggerCandidates(grant.Source.OwnerSeat, window))
            {
                if (trigger.SkillId != Huituo || trigger.BindingId != Judgment) continue;
                candidates.Add(new(trigger.OwnerSeat, Opportunity(grant, trigger), trigger.Priority, true,
                    Huituo, Judgment, trigger.SkillInstanceId, trigger.GameplayHash));
            }
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, Order, SkillProgramTriggerWindow.AfterDamageApplied)]
    internal bool MatchesGift(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate is not { SkillId: Huituo, BindingId: Judgment } || context.SourceSeat is not { } source ||
            context.DamageFrameId is not { } damageId || !damageFacts.IsFirstDamageDealtByTurnOwner(damageId) ||
            frames.Find(context.ParentFrameId) is not DamageTriggerWindowFrame window || window.ParentFrameId != damageId ||
            (uint)window.CandidateIndex >= (uint)window.Candidates.Count)
            return false;
        var current = window.Candidates[window.CandidateIndex];
        return current.ToProgramCandidate() == candidate && effects.RuleModifiers.Any(grant =>
            grant.Source.OwnerSeat == candidate.OwnerSeat && IsGift(grant, source) &&
            current.CandidateId == Opportunity(grant, candidate));
    }
}
