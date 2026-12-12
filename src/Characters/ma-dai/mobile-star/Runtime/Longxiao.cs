namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class Longxiao(IProgramSkillGrantQueries skills, IProgramContentQueries content,
    IMatchParticipantStateAccess participants, IProgramTriggerQueries triggers, IProgramTargetFacts facts)
{
    private const string Skill = "mobile:star-longxiao";
    private const int Order = 924375;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "maximum-hp", Window: SkillProgramTriggerWindow.AfterHealthChanged,
                Subject: SkillProgramTriggerSubject.Owner, Optional: false, IsSkillInvocation: true,
                HpChangeOccurrence: SkillProgramHpChangeOccurrence.PerEvent, EvaluateConditionAtResolution: false,
                UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, MarkerCost: null,
                Condition: { Kind: SkillProgramTriggerConditionKind.HealthChangeKindIs,
                    HealthChangeKind: HpChangeKind.MaximumHp },
                Effects: [{ Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                    NumberExpression: null, AmountExpression: null, SourceBind: null, ResultBind: null,
                    TargetReference: null, AwaitMovementTriggers: true, ReplacementSuits.Count: 0,
                    Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: Longxiao draws once per maximum HP change.");
    }

    private bool Active(CharacterState player) => player.IsAlive && content.HasSkill(Skill) &&
        skills.ActiveGrants(player.Seat).Any(grant => grant.SkillId == Skill);

    [ProgramPipelineHook(ProgramPipelinePhase.HealthChangeSubject, Order)]
    internal bool Observes(int target) => content.HasSkill(Skill) &&
        participants.Players.Any(player => player.Seat != target && Active(player));

    // The ordinary window already collected the changed player's own triggers.
    [ProgramPipelineHook(ProgramPipelinePhase.IncludeHealthChangeCandidates, Order)]
    internal IReadOnlyList<ProgramTriggerCandidate> Include(HpChangeContext change,
        IReadOnlyList<ProgramTriggerCandidate> ordinary)
    {
        if (change.Kind != HpChangeKind.MaximumHp || !content.HasSkill(Skill)) return ordinary;
        return ordinary.Concat(participants.Players
            .Where(player => player.Seat != change.TargetSeat && Active(player))
            .SelectMany(player => triggers.CollectProgramTriggerCandidates(player.Seat,
                SkillProgramTriggerWindow.AfterHealthChanged))
            .Where(candidate => candidate.SkillId == Skill)).ToArray();
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.HpChangeOwner, Order)]
    internal bool MatchesChange(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate is { SkillId: Skill, BindingId: "maximum-hp", OccurrenceIndex: 0 } &&
        context is { Window: SkillProgramTriggerWindow.AfterHealthChanged,
            HpChange: { Kind: HpChangeKind.MaximumHp, Amount: > 0 } change } &&
        context.OwnerSeat == candidate.OwnerSeat && context.ParentFrameId == change.Id &&
        context.TargetSeat == change.TargetSeat && context.SourceSeat == change.SourceSeat &&
        context.Amount == change.Amount;

    private bool FewerLostHp(CharacterState actor, CharacterState target) =>
        target.IsAlive && facts.UnambiguousHp(actor) is { } ownerHp &&
        facts.UnambiguousHp(target) is { } targetHp && actor.MaxHp - ownerHp > target.MaxHp - targetHp;

    [ProgramTargetRule(ProgramTargetRulePoint.PotentialSlashQuota, Order)]
    internal bool Potential(int seat)
    {
        var actor = participants.At(seat);
        return Active(actor) && participants.Players.Any(target => FewerLostHp(actor, target));
    }

    [ProgramTargetRule(ProgramTargetRulePoint.QuotaExemption, Order)]
    internal bool Allows(ProgramTargetQuotaQuery query)
    {
        if ((uint)query.ActorSeat >= participants.Players.Count ||
            (uint)query.TargetSeat >= participants.Players.Count) return false;
        var actor = participants.At(query.ActorSeat);
        return Active(actor) && FewerLostHp(actor, participants.At(query.TargetSeat));
    }
}
