using CardGame.Core.RuntimeEntries;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed record XiayongQuotaAdmission(long ActionId, int ActorSeat);

public sealed partial record CardUseFrame
{
    internal XiayongQuotaAdmission? XiayongQuota { get; init; }
}

[ProgramRuntimeModule]
internal sealed class CardShiYanLiangXiayongQuotaRuntime(IProgramTurnQueries turn, IProgramPhaseQueries phase,
    IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills,
    IActualTurnDamageRecipients damage, IProgramRuntimeFrames frames)
{
    private const string XiayongSkillId = "card:shi-xiayong";

    [ProgramTargetRule(ProgramTargetRulePoint.QuotaAllowance, 64230)]
    internal bool AllowsQuota(ProgramTargetQuotaQuery query) => AllowsQuota(query.ActorSeat, query.TargetSeat);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 5)]
    internal void CaptureDeclaredQuota(CardUseDeclaredEvent declared)
    {
        if (!HasOwnTurnSkill(declared.SourceSeat) || frames.Find(declared.ResolutionId) is not CardUseFrame
            { Action: { Type: CardActionType.Use } action, XiayongQuota: null } use ||
            use.SourceSeat != declared.SourceSeat || action.ActorSeat != declared.SourceSeat ||
            use.CardId != declared.CardId || use.CardKind != declared.CardKind ||
            action.EffectiveKind != CardKind.Alcohol && !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind))
            return;

        var targets = action.EffectiveDesignatedTargetSeats;
        var exempt = targets.Count != 0 ? targets.All(IsEligibleTarget) :
            action.EffectiveKind == CardKind.Alcohol && IsEligibleTarget(action.ActorSeat);
        if (exempt)
            frames.Replace(use.Id, use with { XiayongQuota = new(action.ActionId, action.ActorSeat) });
    }

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeSlashDebit, 64230)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeAlcoholDebit, 64230)]
    internal bool ExemptsDebit(long useId, int actorSeat) => frames.Find(useId) is CardUseFrame
        { Action: { Type: CardActionType.Use } action, XiayongQuota: { } admission } &&
        action.ActorSeat == actorSeat && admission.ActorSeat == actorSeat && admission.ActionId == action.ActionId;

    private bool AllowsQuota(int actorSeat, int targetSeat) => HasOwnTurnSkill(actorSeat) && IsEligibleTarget(targetSeat);

    private bool HasOwnTurnSkill(int actorSeat) => turn.TurnNumber > 0 && turn.TurnOwnerTurn == turn.TurnNumber &&
        turn.TurnOwnerSeat == actorSeat && turn.CurrentSeat == actorSeat &&
        phase.Phase is not (TurnPhase.NotStarted or TurnPhase.Finished) &&
        (uint)actorSeat < (uint)participants.Players.Count && participants.At(actorSeat).IsAlive &&
        skills.HasRuntimeSkill(participants.At(actorSeat), XiayongSkillId);

    private bool IsEligibleTarget(int seat) => (uint)seat < (uint)participants.Players.Count &&
        participants.At(seat).IsAlive && !damage.HasReceivedDamage(seat);
}
