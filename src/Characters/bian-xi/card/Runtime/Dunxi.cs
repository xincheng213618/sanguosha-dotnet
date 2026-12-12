using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.NativeActionAppearance)]
internal sealed class Dunxi(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    IProgramTurnQueries turn, IProgramPhaseQueries phase, CoreGameEngineNationalSkillsEntries skills,
    CoreGameEngineProgramMarkerPaymentsEntries payments,
    ISoleTargetAssignment assignments, INativeRuleHpLoss hpLoss,
    ICoreGameEngineStrategicProgramsStrategicEndPlayTurnAccess play)
{
    private const string Skill = "card:dunxi";
    private const int Order = 924273;
    private static bool Marked(CharacterState player) => player.Markers.GetValueOrDefault(PlayerMarkerKind.Dun) > 0;

    [ProgramPipelineHook(ProgramPipelinePhase.RequiresVirtualSlashAction, Order)]
    internal bool NeedsSlash(int actorSeat) =>
        Marked(players.At(actorSeat)) || skills.HasRuntimeSkill(players.At(actorSeat), Skill);

    // The mark belongs to the holder. Its payment outlives the issuing skill.
    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedSoleTarget, Order)]
    internal CardActionContext? Redirect(CardUseFrame use)
    {
        var actor = players.At(use.SourceSeat);
        if (!actor.IsAlive || !Marked(actor)) return null;
        return assignments.TryAssignRandom(use, Skill, () =>
            payments.PayProgramMarkerCost(actor, new(PlayerMarkerKind.Dun, 1), Skill, "mark-damage-target"));
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CanOpenNativeCardTargetsFinalizedTrigger, Order)]
    internal bool HasPenalty(CardActionContext action)
    {
        var parent = frames.Top is ProgramCardTriggerWindowFrame window ? frames.Find(window.ParentFrameId) : frames.Top;
        return parent is CardUseFrame { SoleTargetAssignment: { SkillId: Skill, Changed: false } receipt } use &&
            receipt.UseId == use.Id && receipt.ActionId == action.ActionId && receipt.ActorSeat == action.ActorSeat;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.OpenNativeCardTargetsFinalizedTrigger, Order)]
    internal void LoseHp(ProgramCardTriggerWindowFrame parent)
    {
        if (frames.Top != parent || frames.Find(parent.ParentFrameId) is not CardUseFrame
            { SoleTargetAssignment: { SkillId: Skill, Changed: false } receipt } ||
            receipt.UseId != parent.ParentFrameId || receipt.ActionId != parent.Action.ActionId ||
            receipt.ActorSeat != parent.Action.ActorSeat)
            throw new InvalidOperationException("Dunxi lost the original sole target assignment.");
        // The dispatcher ends Play after the issuing card and any dying windows have returned.
        if (turn.CurrentSeat == receipt.ActorSeat && phase.Phase == TurnPhase.Play)
            play._strategicEndPlayTurn = turn.TurnNumber;
        if (!hpLoss.Begin(parent, receipt.ActorSeat, 1, Skill))
            frames.Advance(parent.Id);
    }
}
