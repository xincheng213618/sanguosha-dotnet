using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed record JixuGrant(ActualDiscardRecoveryPhaseKey Phase, string Skill, string Instance,
    string Hash, IReadOnlyList<int> Targets);

public sealed partial class CharacterState
{
    internal List<JixuGrant>? JixuGrants { get; set; }
}

internal sealed partial class Jixu
{
    private void Grant(ProgramSkillFrame frame, ActualDiscardRecoveryPhaseKey phase, IReadOnlyList<int> targets)
    {
        var owner = players.At(frame.OwnerSeat);
        var grants = owner.JixuGrants ??= [];
        if (grants.Any(g => g.Phase == phase && g.Instance == frame.SkillInstanceId && g.Skill == frame.SkillId))
            throw new InvalidOperationException("Jixu cannot award the same phase twice.");
        grants.Add(new(phase, frame.SkillId, frame.SkillInstanceId, frame.GameplayHash, targets));
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void End(ActualPhaseEndedEvent ending)
    {
        if (ending.Phase.Kind == ActualDiscardRecoveryPhaseKind.Play)
            players.At(ending.Phase.ActorSeat).JixuGrants?.RemoveAll(g => g.Phase == ending.Phase);
    }

    [ProgramViewContributor(ProgramViewContribution.VisibleSkillEffect, Order)]
    internal ActivePlayerEffectSnapshot? ShowTargets(VisiblePlayerSkills skills)
    {
        var owner = players.At(skills.Seat);
        if (!owner.IsAlive || owner.JixuGrants is not { Count: > 0 } grants ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase || phase.ActorSeat != skills.Seat)
            return null;
        var active = grants.Where(g => g.Phase == phase).ToArray();
        if (active.Length == 0) return null;
        string Explain(JixuGrant grant)
        {
            var names = string.Join("、", grant.Targets.Select(s => players.At(s).Name));
            return grant.Skill == Boundary
                ? $"本阶段使用【杀】的次数上限+{grant.Targets.Count}，可追加猜错的角色（{names}）为目标。"
                : $"本阶段使用【杀】时追加猜错的角色（{names}）为目标。";
        }
        return new(active[0].Skill, content.SkillName(active[0].Skill), string.Concat(active.Select(Explain)),
            skills.Seat, ActivePlayerEffectExpiry.PlayPhaseEnd);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, Order)]
    internal void Quota(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query != SkillRuleQuery.SlashLimit || players.At(seat).JixuGrants is not { Count: > 0 } grants ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase || phase.ActorSeat != seat) return;
        foreach (var grant in grants.Where(g => g.Phase == phase && g.Skill == Boundary))
            CoreGameEngineRuleQueriesRuntime.AddFiniteContribution(contributions, $"issued:{seat}:{grant.Instance}", grant.Targets.Count);
    }

    // The phase benefit was issued when the votes were disclosed. A subsequent
    // loss of the skill cannot transfer it to a replacement skill instance.
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, Order)]
    internal void Collect(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseTargetsFinalized || action.Type != CardActionType.Use ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind)) return;
        candidates.RemoveAll(c => c.SkillId is Original or Boundary && c.TriggerId == "append");
        var owner = action.ActorSeat;
        if (players.At(owner).JixuGrants is not { Count: > 0 } grants || !players.At(owner).IsAlive ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase || phase.ActorSeat != owner) return;
        foreach (var grant in grants.Where(g => g.Phase == phase))
        {
            var context = actions.CreateCardActionProgramContext(action, window, 0, owner, owner,
                triggers.CaptureProgramTriggerFacts(owner));
            candidates.Add(new(owner, owner, grant.Skill, "append", grant.Hash, grant.Instance, 0, context));
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.InstanceException, Order)]
    internal bool Issued(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        Find(candidate, context) is not null;

    private JixuGrant? Find(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context)
    {
        if (candidate is not { SkillId: Original or Boundary, BindingId: "append" } ||
            context is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, CardUse: { } identity } ||
            candidate.OwnerSeat != context.OwnerSeat || players.At(candidate.OwnerSeat).JixuGrants is not { Count: > 0 } grants ||
            frames.Find(identity.ParentCardUseFrameId) is not CardUseFrame { Action: { } action } use ||
            action.ActionId != identity.CardActionId || action.ActorSeat != candidate.OwnerSeat ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind)) return null;
        var phase = phases.Current();
        return grants.SingleOrDefault(g => g.Phase == phase && g.Skill == candidate.SkillId &&
            g.Instance == candidate.SkillInstanceId && g.Hash == candidate.GameplayHash);
    }

    private int[] Additional(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context, out CardUseFrame? use)
    {
        use = null;
        if (Find(candidate, context) is not { } grant ||
            !extra.TryGetDesignatedExtraTargetUse(candidate.OwnerSeat, context, out var current, out var window) ||
            !extra.DesignatedExtraTargetCandidateMatches(candidate, context, window)) return [];
        use = current;
        return grant.Targets.Where(seat => !current.TargetSeats.Contains(seat) &&
            extra.CanBeDistanceFreeDesignatedTarget(current, players.At(seat))).ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Append)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Additional(gate.Candidate, gate.Context, out _).Length > 0;

    SkillProgramStepOutcome IProgramFrameOperation<AppendMistakenSlashTargetsDescriptor>.Begin(ProgramSkillFrame frame)
    {
        if (frame is not { InstructionIndex: 1, TriggerId: "append", WindowContext: { } context } ||
            frames.Top?.Id != frame.Id || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId)
            throw new InvalidOperationException("Jixu needs the original finalized Slash action.");
        var added = Additional(new(frame.OwnerSeat, frame.SkillId, frame.TriggerId, frame.SkillInstanceId,
            frame.GameplayHash, 0), context, out var use);
        if (use is null || added.Length == 0) return SkillProgramStepOutcome.Continue;
        var targets = Array.AsReadOnly(use.TargetSeats.Concat(added).ToArray());
        var action = extra.CloneDesignatedExtraTargetAction(use.Action!, targets);
        var updated = use with { TargetSeats = targets, Action = action, TargetsAdjusted = true,
            Enhancements = use.Enhancements | CurrentCardEnhancement.ExtraTarget };
        roles.UpdateProgramRoleCardUse(updated, action);
        foreach (var target in added)
            events.AdvanceFact(new ProgramCardUseTargetAddedEvent(frame.Id, frame.SkillId, frame.OwnerSeat, use.Id, target));
        refresh.RefreshCurrentUseAddedTargetCandidates(updated, added);
        return SkillProgramStepOutcome.Continue;
    }
}
