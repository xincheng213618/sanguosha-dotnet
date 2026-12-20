namespace CardGame.Core;

public sealed record AnniversaryJiaozhaoDeclaredEvent(CardConversionSource Issuer, int DeclarerSeat,
    int CardId, long HandEntry, CardKind DeclaredKind, int TurnNumber, int PlayPhaseInstanceId,
    bool ExcludesOwner) : IGameEvent;

internal sealed partial class JiaozhaoActivationRuntime
{
    private const string RestrictedPrefix = "declared-restricted-";
    private readonly List<AnniversaryJiaozhaoDeclaredEvent> _declarations = [];
    private readonly HashSet<(int Owner, int Turn, int Phase)> _initialUses = [];

    private bool CanStartAnniversary(CardConversionSource source, int playPhaseInstanceId, int stage) =>
        (stage == 2 || !_initialUses.Contains((source.OwnerSeat, turn.TurnNumber, playPhaseInstanceId))) &&
        AnniversaryNames(source, playPhaseInstanceId, stage).Count > 0;

    private void BeginAnniversary(CardConversionSource source, int playPhaseInstanceId, int stage)
    {
        if (!CanStartAnniversary(source, playPhaseInstanceId, stage))
            throw new InvalidOperationException("矫诏在这个出牌阶段已无法发动。");
        if (stage < 2)
            _initialUses.Add((source.OwnerSeat, turn.TurnNumber, playPhaseInstanceId));
    }

    private IReadOnlyList<CardKind> AnniversaryNames(CardConversionSource source, int playPhaseInstanceId, int stage)
    {
        if (source is not { SkillId: AnniversarySkill, BindingId: Binding } ||
            (uint)source.OwnerSeat >= (uint)participants.Players.Count || !participants.At(source.OwnerSeat).IsAlive ||
            stage is < 0 or > 2 || phase.Phase != TurnPhase.Play ||
            playPhaseInstanceId <= 0 || playPhaseInstanceId != phaseId._cardUseDebitPhaseInstanceId ||
            turn.TurnNumber < 1 || turn.TurnNumber != turn.TurnOwnerTurn || turn.TurnOwnerSeat != source.OwnerSeat ||
            turn.CurrentSeat != source.OwnerSeat)
            return [];

        var usedCategories = _declarations.Where(item => item.Issuer.OwnerSeat == source.OwnerSeat &&
                item.TurnNumber == turn.TurnNumber && item.PlayPhaseInstanceId == playPhaseInstanceId)
            .Aggregate(CardUseCategories.None, (used, item) => used | CardUseCategoryCatalog.Get(item.DeclaredKind));
        if (stage < 2 && usedCategories != CardUseCategories.None)
            return [];

        return AllowedNames(AnniversarySkill)
            .Where(kind => stage < 2 || (usedCategories & CardUseCategoryCatalog.Get(kind)) == CardUseCategories.None)
            .ToArray();
    }

    private void IssueAnniversary(CardConversionSource source, int declarerSeat, int cardId, long handEntry,
        CardKind kind, int playPhaseInstanceId, int stage)
    {
        if ((uint)declarerSeat >= (uint)participants.Players.Count || !participants.At(declarerSeat).IsAlive ||
            (stage == 0 ? declarerSeat == source.OwnerSeat : declarerSeat != source.OwnerSeat) ||
            (stage < 2 && !_initialUses.Contains((source.OwnerSeat, turn.TurnNumber, playPhaseInstanceId))) ||
            !AnniversaryNames(source, playPhaseInstanceId, stage).Contains(kind) ||
            handEntries.CurrentHandEntry(source.OwnerSeat, cardId) != handEntry)
            throw new InvalidOperationException("矫诏需要合法的声明者和仍在原手牌区的展示牌。");

        var declaration = new AnniversaryJiaozhaoDeclaredEvent(source, declarerSeat, cardId, handEntry,
            kind, turn.TurnNumber, playPhaseInstanceId, ExcludesOwner: stage < 2);
        _declarations.Add(declaration);
        events.AdvanceFact(declaration);
    }

    [ProgramCardLegality(ProgramCardLegalityStage.ConfiguredConversionBan, 82031)]
    internal bool RequiresIssuedHandEntry(ProgramConfiguredViewAsQuery query) => query.Instance.SkillId == AnniversarySkill;

    [ProgramCardLegality(ProgramCardLegalityStage.IssuedSingleCardViewAs, 15)]
    internal IReadOnlyList<ProgramIssuedSingleCardViewAsMatch> FindIssuedConversion(ProgramIssuedSingleCardViewAsQuery query)
    {
        var holder = query.Holder.Seat;
        if (_declarations.Count == 0 || !query.Holder.IsAlive ||
            turn.TurnNumber != turn.TurnOwnerTurn || turn.TurnOwnerSeat != holder)
            return [];

        return _declarations.Where(item => item.Issuer.OwnerSeat == holder && item.CardId == query.Card.Id &&
                item.TurnNumber == turn.TurnNumber && handEntries.CurrentHandEntry(holder, item.CardId) == item.HandEntry)
            .Select(item => new ProgramIssuedSingleCardViewAsMatch(item.DeclaredKind, item.Issuer with
            {
                BindingId = (item.ExcludesOwner ? RestrictedPrefix : "declared-") + item.DeclaredKind
            }))
            .Distinct().ToArray();
    }

    [ProgramTargetRule(ProgramTargetRulePoint.ConvertedTargetProhibition, 15)]
    internal bool DenyOwnerTarget(ProgramConvertedTargetQuery query) =>
        query.Source.SkillId == AnniversarySkill && query.ActorSeat == query.TargetSeat &&
        query.Source.BindingId.StartsWith(RestrictedPrefix, StringComparison.Ordinal);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 89670)]
    internal void Expire(TurnEndedEvent ended)
    {
        _declarations.RemoveAll(item =>
            item.TurnNumber == ended.TurnNumber && item.Issuer.OwnerSeat == ended.ActorSeat);
        _initialUses.RemoveWhere(item => item.Turn == ended.TurnNumber && item.Owner == ended.ActorSeat);
    }
}
