using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class CardShiYanLiangXiayongQuotaRuntime(IProgramTurnQueries turn, IProgramPhaseQueries phase,
    IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills,
    IActualTurnDamageRecipients damage)
{
    private const string XiayongSkillId = "card:shi-xiayong";

    [ProgramTargetRule(ProgramTargetRulePoint.QuotaExemption, 64230)]
    internal bool AllowsQuota(ProgramTargetQuotaQuery query) =>
        HasOwnTurnSkill(query.ActorSeat) && IsEligibleTarget(query.TargetSeat);

    private bool HasOwnTurnSkill(int actorSeat) => turn.TurnNumber > 0 && turn.TurnOwnerTurn == turn.TurnNumber &&
        turn.TurnOwnerSeat == actorSeat && turn.CurrentSeat == actorSeat &&
        phase.Phase is not (TurnPhase.NotStarted or TurnPhase.Finished) &&
        (uint)actorSeat < (uint)participants.Players.Count && participants.At(actorSeat).IsAlive &&
        skills.HasRuntimeSkill(participants.At(actorSeat), XiayongSkillId);

    private bool IsEligibleTarget(int seat) => (uint)seat < (uint)participants.Players.Count &&
        participants.At(seat).IsAlive && !damage.HasReceivedDamage(seat);
}
