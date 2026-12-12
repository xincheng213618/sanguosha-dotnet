using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed record DeclaredQuotaExemption(long ActionId, int ActorSeat);

public sealed partial record CardUseFrame
{
    internal DeclaredQuotaExemption? TargetQuotaExemption { get; init; }
}

[ProgramRuntimeModule]
internal sealed class DeclaredTargetQuotaRuntime(IProgramTargetQuotaQueries quotas, IProgramRuntimeFrames frames)
{
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 5)]
    internal void CaptureDeclaredQuota(CardUseDeclaredEvent declared)
    {
        if (frames.Find(declared.ResolutionId) is not CardUseFrame
            { Action: { Type: CardActionType.Use } action, TargetQuotaExemption: null } use ||
            use.SourceSeat != declared.SourceSeat || action.ActorSeat != declared.SourceSeat ||
            use.CardId != declared.CardId || use.CardKind != declared.CardKind ||
            action.EffectiveKind != CardKind.Alcohol && !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind))
            return;

        var targets = action.EffectiveDesignatedTargetSeats;
        if (targets.Count == 0 && action.EffectiveKind == CardKind.Alcohol) targets = [action.ActorSeat];
        if (quotas.ExemptsDeclaredUse(action.ActorSeat, targets))
            frames.Replace(use.Id, use with { TargetQuotaExemption = new(action.ActionId, action.ActorSeat) });
    }

    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeSlashDebit, 64230)]
    [ProgramCardUsePayment(ProgramCardUsePaymentStage.BeforeAlcoholDebit, 64230)]
    internal bool ExemptsDebit(long useId, int actorSeat) => frames.Find(useId) is CardUseFrame
        { Action: { Type: CardActionType.Use } action, TargetQuotaExemption: { } admission } &&
        action.ActorSeat == actorSeat && admission.ActorSeat == actorSeat && admission.ActionId == action.ActionId;
}
