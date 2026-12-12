using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class CollectFendiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectFendi;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterDamageApplied)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<CollectFendiDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class FendiCollection(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IProgramBoundCardMovementOperations movements,
    IProgramMovementWindows windows) : IProgramFrameOperation<CollectFendiDescriptor>
{
    private const int Order = 925001;
    private const string Trigger = "collect";

    private IssuedMaterialRestriction? Issued(long useId, int actor, int target) =>
        frames.Find(useId) is CardUseFrame { MaterialRestriction: { Source.SkillId: Fendi.Skill } rule } use &&
        CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind) && use.SourceSeat == actor &&
        rule.Source.OwnerSeat == actor && rule.SubjectSeat == target && players.At(actor).IsAlive &&
        rule.GameplayHash == content.Skill(Fendi.Skill).Program!.GameplayHash ? rule : null;

    private int[] Available(IssuedMaterialRestriction rule) => rule.AllowedCardIds.Where(id =>
        zones.TryGetLocation(id, out var at) &&
        (at == CardLocation.Hand(rule.SubjectSeat) || at == CardLocation.DiscardPile)).ToArray();

    // The gain is part of the accepted reveal even if the skill has since been lost.
    // Only direct damage to that target can claim it, never a nested Slash or chain victim.
    [ProgramPipelineHook(ProgramPipelinePhase.IncludeDamageTriggerCandidates, Order)]
    internal void Include(GameEngine.IDamageAttempt attack, SkillProgramTriggerWindow window,
        List<DamageTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.AfterDamageApplied) return;
        candidates.RemoveAll(candidate => candidate.ProgramId == Fendi.Skill && candidate.ProgramTriggerId == Trigger);
        if (attack.IsSourceLess || !attack.DamageWasApplied ||
            Issued(attack.ResolutionId, attack.SourceSeat, attack.TargetSeat) is not { } rule ||
            Available(rule).Length == 0) return;
        var trigger = content.Skill(Fendi.Skill).Program!.Triggers.Single(t => t.Id == Trigger);
        candidates.Add(new(attack.SourceSeat, $"fendi:{attack.ResolutionId}", trigger.Priority, false,
            Fendi.Skill, Trigger, rule.Source.SkillInstanceId, rule.GameplayHash) { RetainsIssuedInvocation = true });
    }

    private IssuedMaterialRestriction? Resolve(ProgramSkillWindowContext? context, int owner, string instance) =>
        context is { Window: SkillProgramTriggerWindow.AfterDamageApplied, DamageFrameId: { } id, Amount: > 0 } &&
        frames.Find(context.ParentFrameId) is DamageTriggerWindowFrame window && window.ParentFrameId == id &&
        frames.Find(id) is DamageFrame { IsVirtual: false, AppliedHpAfter: not null } damage &&
        damage.SourceSeat == owner && damage.SourceSeat == context.SourceSeat &&
        damage.TargetSeat == context.TargetSeat && damage.Amount == context.Amount &&
        Issued(damage.ParentFrameId, owner, damage.TargetSeat) is { } rule && instance == rule.Source.SkillInstanceId
            ? rule : null;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, SkillProgramEffectOp.CollectFendi)]
    internal bool Matches(ProgramTriggerLegalityContext gate) =>
        Resolve(gate.Context, gate.OwnerSeat, gate.Candidate.SkillInstanceId) is { } rule &&
        rule.GameplayHash == gate.Candidate.GameplayHash && Available(rule).Length > 0;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Fendi.Skill, TriggerId: Trigger, InstructionIndex: 1 } ||
            frames.ParentOf(frame.Id)?.Id != frame.WindowContext?.ParentFrameId ||
            Resolve(frame.WindowContext, frame.OwnerSeat, frame.SkillInstanceId) is not { } rule ||
            frame.GameplayHash != rule.GameplayHash)
            throw new InvalidOperationException("Fendi requires the damage of its original Slash.");
        var ids = Available(rule);
        if (ids.Length == 0) return SkillProgramStepOutcome.Continue;

        var hand = CardLocation.Hand(frame.OwnerSeat);
        ProgramStageRuntime.Issue(frames, frame with
        {
            PendingMovementContinuation = new(frame.OwnerSeat, zones.Count(hand), null)
        }, _ => movements.MoveMultipleSources(ids, hand, new("skill-program.shan:fendi.gain"), CardMovementDisclosure.FaceUp));
        if (windows.Begin(frame.Id, frame.OwnerSeat)) return SkillProgramStepOutcome.AwaitChild;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        return SkillProgramStepOutcome.Continue;
    }
}
