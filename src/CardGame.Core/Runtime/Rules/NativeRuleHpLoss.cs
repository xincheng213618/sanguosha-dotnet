using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface INativeRuleHpLossFrame;

internal interface INativeRuleHpLoss : IProgramRuntimeOperations
{
    bool Begin(ResolutionFrame owner, int targetSeat, int amount, string sourceSkillId);
}

public abstract partial record ResolutionFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? NativeRuleHpLossTargetSeat { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class NativeRuleHpLoss(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreNativeDyingEntries dying, CoreGameEngineHpChangeProgramsEntries health, IProgramRuntimeEvents events)
    : INativeRuleHpLoss
{
    public bool Begin(ResolutionFrame owner, int targetSeat, int amount, string sourceSkillId)
    {
        if (owner is not INativeRuleHpLossFrame || frames.Top?.Id != owner.Id ||
            owner.NativeRuleHpLossTargetSeat is not null || (uint)targetSeat >= (uint)participants.Players.Count ||
            amount <= 0 || string.IsNullOrWhiteSpace(sourceSkillId))
            throw new InvalidOperationException("Native HP loss requires its live rule producer and a positive amount.");

        var target = participants.At(targetSeat);
        if (!target.IsAlive || !target.HasHpValue)
            return false;

        frames.ReplaceTop(owner with { NativeRuleHpLossTargetSeat = targetSeat });
        var before = target.Hp;
        target.Hp = checked(before - amount);
        health.RecordHpChange(owner.Id, null, targetSeat, before, target.Hp, HpChangeKind.Loss);
        events.AdvanceFact(new ProgramSkillHpLostEvent(owner.Id, sourceSkillId, targetSeat, amount, target.Hp));
        if (target.Hp <= 0)
        {
            dying.BeginNativeRuleHpLossDying(owner.Id, targetSeat);
            return true;
        }
        if (health.TryBeginHpChangedProgramWindow(owner.Id, PostEventContinuation.NativeRuleHpLoss))
            return true;

        frames.ReplaceTop(frames.Top! with { NativeRuleHpLossTargetSeat = null });
        return false;
    }
}
