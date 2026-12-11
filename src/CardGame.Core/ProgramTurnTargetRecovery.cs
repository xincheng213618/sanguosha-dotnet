using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial class SkillProgramEffect
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TurnTargetRecoveryTriggerId { get; internal init; }
}

public sealed partial class SkillProgramTrigger
{
    internal bool IssuedTurnTargetRecoveryOnly { get; set; }
}

internal sealed class GrantTurnTargetRecoveryTriggerDescriptor : TurnEffectProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantTurnTargetRecoveryTrigger;
    public override ISkillProgramEffectHandler Handler { get; } = new GrantTurnTargetRecoveryTriggerHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "triggerId", "condition");
        var target = reader.RequiredEnum<SkillProgramEffectTarget>("target");
        if (target != SkillProgramEffectTarget.SelectedTarget)
            throw new InvalidOperationException($"A current-turn recovery trigger requires selectedTarget at {reader.Path}.");

        var effect = new SkillProgramEffect(Op, target, 0, reader.Condition())
        {
            TurnTargetRecoveryTriggerId = reader.RequiredIdentifier("triggerId")
        };
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => WithSelectedTarget(effect);

    internal static void ValidateBindings(string path, IReadOnlyList<SkillProgramActivation> activations,
        IReadOnlyList<SkillProgramTrigger> triggers)
    {
        var effects = activations.SelectMany(activation => activation.Effects)
            .Concat(triggers.SelectMany(trigger => trigger.Effects));
        foreach (var effect in effects.Where(effect => effect.Op == SkillProgramEffectOp.GrantTurnTargetRecoveryTrigger))
        {
            var continuation = triggers.SingleOrDefault(trigger => trigger.Id == effect.TurnTargetRecoveryTriggerId);
            if (continuation is not { Window: SkillProgramTriggerWindow.AfterHpRecovered,
                    Subject: SkillProgramTriggerSubject.Owner, Optional: false, IsSkillInvocation: false,
                    HpChangeOccurrence: SkillProgramHpChangeOccurrence.PerEvent, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                    MarkerCost: null, UsageScope: null, ChoiceGroup: null, Invocation: null } ||
                continuation.Effects.Any(step => step.Op == SkillProgramEffectOp.GrantTurnTargetRecoveryTrigger))
                throw new InvalidOperationException($"A current-turn recovery grant at {path} requires an unconditional mandatory afterHpRecovered continuation.");

            continuation.IssuedTurnTargetRecoveryOnly = true;
        }
    }
}

internal sealed class GrantTurnTargetRecoveryTriggerHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.GrantTurnTargetRecoveryTrigger;

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host)
    {
        host.GetCapability<ITurnTargetRecoveryTriggers>().Grant(frame, targetSeat, effect.TurnTargetRecoveryTriggerId!);
        return SkillProgramStepOutcome.Continue;
    }
}

internal sealed record TurnTargetRecoveryGrant(long ProgramId, int InstructionIndex, int TurnNumber,
    int TargetSeat, ProgramTriggerCandidate Candidate);

internal interface ITurnTargetRecoveryTriggers : IProgramRuntimeOperations
{
    void Grant(ProgramSkillFrame frame, int targetSeat, string triggerId);
    IReadOnlyList<ProgramTriggerCandidate>? Capture(int targetSeat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class TurnTargetRecoveryRuntime(ICoreGameEngineHpChangeProgramsPendingHpChangesAccess state,
    IProgramRuntimeFrames frames, IProgramContentQueries content, IProgramTurnQueries turn,
    IMatchParticipantStateAccess participants) : ITurnTargetRecoveryTriggers
{
    public void Grant(ProgramSkillFrame frame, int targetSeat, string triggerId)
    {
        var active = frames.ActiveProgram(frame.Id);
        var owner = active.OwnerSeat;
        if (targetSeat < 0 || targetSeat >= participants.Players.Count || owner == targetSeat ||
            !participants.At(owner).IsAlive || !participants.At(targetSeat).IsAlive ||
            active.SelectedTargetSeats is not [var selected] || selected != targetSeat ||
            turn.TurnNumber < 1 || turn.TurnNumber != turn.TurnOwnerTurn || turn.TurnOwnerSeat != owner)
            throw new InvalidOperationException("A turn recovery trigger requires one other living target during its living owner's actual turn.");

        var program = content.Skill(active.SkillId).Program;
        var continuation = program?.Triggers.SingleOrDefault(trigger => trigger.Id == triggerId);
        if (program is null || program.GameplayHash != active.GameplayHash ||
            continuation is not { IssuedTurnTargetRecoveryOnly: true } ||
            ProgramInstructionResolver.Default.Resolve(active, program).GetPausedInstruction(active.InstructionIndex).Effect
                is not { Op: SkillProgramEffectOp.GrantTurnTargetRecoveryTrigger, TurnTargetRecoveryTriggerId: var declared } ||
            declared != triggerId)
            throw new InvalidOperationException("A turn recovery trigger lost its active grant declaration.");

        var candidate = new ProgramTriggerCandidate(owner, active.SkillId, continuation.Id, active.SkillInstanceId,
            active.GameplayHash, continuation.Priority);
        var grant = new TurnTargetRecoveryGrant(active.Id, active.InstructionIndex, turn.TurnNumber, targetSeat, candidate);
        var existing = state._turnTargetRecoveryGrants.SingleOrDefault(item =>
            item.ProgramId == active.Id && item.InstructionIndex == active.InstructionIndex);
        if (existing is null)
            state._turnTargetRecoveryGrants.Add(grant);
        else if (existing != grant)
            throw new InvalidOperationException("A turn recovery trigger grant changed its original target or declaration.");
    }

    public IReadOnlyList<ProgramTriggerCandidate>? Capture(int targetSeat)
    {
        if (state._turnTargetRecoveryGrants.Count == 0 || turn.TurnNumber != turn.TurnOwnerTurn) return null;
        var candidates = state._turnTargetRecoveryGrants.Where(grant => grant.TurnNumber == turn.TurnNumber &&
            grant.TargetSeat == targetSeat && grant.Candidate.OwnerSeat == turn.TurnOwnerSeat &&
            participants.At(grant.Candidate.OwnerSeat).IsAlive).Select(grant => grant.Candidate).Distinct().ToArray();
        return candidates.Length == 0 ? null : Array.AsReadOnly(candidates);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 82201)]
    internal void Expire(IGameEvent payload)
    {
        if (payload is TurnEndedEvent ended)
            state._turnTargetRecoveryGrants.RemoveAll(grant => grant.TurnNumber == ended.TurnNumber &&
                grant.Candidate.OwnerSeat == ended.ActorSeat);
        else if (payload is TurnStartedEvent started)
            state._turnTargetRecoveryGrants.RemoveAll(grant => grant.TurnNumber < started.TurnNumber);
    }
}
