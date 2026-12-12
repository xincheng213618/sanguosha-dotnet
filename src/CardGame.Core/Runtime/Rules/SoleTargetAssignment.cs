using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record SoleTargetAssignment(long UseId, long ActionId, string SkillId, int ActorSeat,
    int OriginalSeat, int AssignedSeat) : IGameEvent
{
    public bool Changed => OriginalSeat != AssignedSeat;
}

public sealed partial record CardUseFrame
{
    internal SoleTargetAssignment? SoleTargetAssignment { get; init; }
}

public sealed partial record ProgramCardTriggerWindowFrame : INativeRuleHpLossFrame;

internal interface ISoleTargetAssignment : IProgramRuntimeOperations
{
    CardActionContext? TryAssignRandom(CardUseFrame use, string skillId, Action pay);
}

// Replace only the principal target. The use, payment, secondary role and
// conversion chain remain owned by the original native frame.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class SoleTargetAssignmentRuntime(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IMatchParticipantStateAccess participants, IMatchRandomSource random, ISoleTargetAlternatives targetsForUse,
    CoreGameEngineDesignatedExtraTargetsEntries targets, CoreGameEngineProgramCardUseRolesEntries roles,
    CoreGameEngineDirectedCardPolicyQueriesEntries policies) : ISoleTargetAssignment
{
    public CardActionContext? TryAssignRandom(CardUseFrame use, string skillId, Action pay)
    {
        if (frames.Top != use || use.Action is not { Type: CardActionType.Use } action ||
            use.SoleTargetAssignment is not null || use.TargetIndex != 0 ||
            ActualCardUseTargets.PrincipalTargets(action) is not [var original])
            return null;
        var alternatives = targetsForUse.LegalTargets(use);
        if (alternatives.Count == 0) return null;
        if (use.TargetSeats[0] != original || !alternatives.Contains(original) ||
            alternatives.Any(seat => !participants.At(seat).IsAlive))
            throw new InvalidOperationException("A random assignment requires one live principal target on the accepted use.");

        pay();
        var chosen = alternatives[random.Next(alternatives.Count)];
        var assignment = new SoleTargetAssignment(use.Id, action.ActionId, skillId, use.SourceSeat, original, chosen);
        use = use with { SoleTargetAssignment = assignment };
        if (assignment.Changed)
        {
            var seats = use.TargetSeats.ToArray();
            seats[0] = chosen;
            action = targets.CloneDesignatedExtraTargetAction(action, seats);
            var bypass = policies.HasCardArmorBypass(participants.At(use.SourceSeat), participants.At(chosen), use.CardKind);
            CardAttackState Redirect(CardAttackState attack) => attack.TargetSeat == original
                ? attack with { TargetSeat = chosen, IgnoresArmor = bypass } : attack;
            roles.UpdateProgramRoleCardUse(use with
            {
                TargetSeats = Array.AsReadOnly(seats),
                Action = action,
                TargetHandPreselection = null,
                TargetsAdjusted = true,
                CardAttack = use.CardAttack is { } attack ? Redirect(attack) : null,
                PreparedTargetAttacks = use.PreparedTargetAttacks is { } prepared
                    ? Array.AsReadOnly(prepared.Select(Redirect).ToArray()) : null,
                IgnoresArmor = bypass
            }, action);
        }
        else
            frames.ReplaceTop(use);
        events.AdvanceFact(assignment);
        return action;
    }
}
