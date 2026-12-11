using CardGame.Core.EngineOwners;

namespace CardGame.Core;

public sealed record MobileJiaozhaoDeclaredEvent(CardConversionSource Issuer, int HolderSeat,
    int CardId, long HandEntry, CardKind DeclaredKind, int PlayPhaseInstanceId) : IGameEvent;

internal interface IMobileJiaozhaoDeclarations : IProgramRuntimeOperations
{
    IReadOnlyList<CardKind> AllowedNames();
    bool HasDeclaredInPhase(CardConversionSource source, int holderSeat, int playPhaseInstanceId);
    void Issue(CardConversionSource source, int holderSeat, int cardId, long handEntry, CardKind kind, int playPhaseInstanceId);
    IReadOnlyList<MobileJiaozhaoDeclaredEvent> LiveDeclarations(int issuerSeat);
}

[ProgramRuntimeModule, ProgramCapability]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory)]
internal sealed class MobileJiaozhaoDeclarations(IProgramEventHistoryQueries journal,
    IProgramEventBoundaryQueries boundaries, IProgramRuntimeEvents events, ICurrentHandEntryQueries handEntries,
    IMatchParticipantStateAccess participants, IProgramContentQueries content, IKernelMatchModeRulesAccess mode,
    IKernelContentRegistryAccess registry)
    : IMobileJiaozhaoDeclarations
{
    internal const string Skill = "card:mobile-jie-jiaozhao";
    private const string Binding = "reveal-and-declare";

    public IReadOnlyList<CardKind> AllowedNames() =>
        JiaozhaoCardNames.Allowed(content.Skill(Skill).Program!, registry._contentRegistry, mode._modeRules);

    public bool HasDeclaredInPhase(CardConversionSource source, int holderSeat, int playPhaseInstanceId) =>
        journal.Read<MobileJiaozhaoDeclaredEvent>().Any(row => row.Issuer == source &&
            row.HolderSeat == holderSeat && row.PlayPhaseInstanceId == playPhaseInstanceId);

    public void Issue(CardConversionSource source, int holderSeat, int cardId, long handEntry, CardKind kind, int playPhaseInstanceId)
    {
        if (source is not { SkillId: Skill, BindingId: Binding } || playPhaseInstanceId <= 0 ||
            (uint)holderSeat >= (uint)participants.Players.Count || !participants.At(holderSeat).IsAlive ||
            !AllowedNames().Contains(kind) || HasDeclaredInPhase(source, holderSeat, playPhaseInstanceId) ||
            handEntries.CurrentHandEntry(holderSeat, cardId) != handEntry)
            throw new InvalidOperationException("矫诏需要当前出牌阶段一张可声明的手牌。");

        events.AdvanceFact(new MobileJiaozhaoDeclaredEvent(source, holderSeat, cardId, handEntry, kind, playPhaseInstanceId));
    }

    public IReadOnlyList<MobileJiaozhaoDeclaredEvent> LiveDeclarations(int issuerSeat) =>
        CurrentDeclarations().Where(row => row.Issuer.OwnerSeat == issuerSeat && IsLive(row)).ToArray();

    [ProgramCardLegality(ProgramCardLegalityStage.ConfiguredConversionBan, 82030)]
    internal bool RequiresIssuedHandEntry(ProgramConfiguredViewAsQuery query) => query.Instance.SkillId == Skill;

    [ProgramCardLegality(ProgramCardLegalityStage.IssuedSingleCardViewAs, 10)]
    internal IReadOnlyList<ProgramIssuedSingleCardViewAsMatch> FindJiaozhao(ProgramIssuedSingleCardViewAsQuery query) =>
        CurrentDeclarations().Where(row => row.HolderSeat == query.Holder.Seat && row.CardId == query.Card.Id && IsLive(row))
            .Select(row => new ProgramIssuedSingleCardViewAsMatch(row.DeclaredKind,
                row.Issuer with { BindingId = $"declared-{row.DeclaredKind}" })).ToArray();

    [ProgramTargetRule(ProgramTargetRulePoint.ConvertedTargetProhibition, 10)]
    internal bool DenyDesignatedTarget(ProgramConvertedTargetQuery query) => query.Source.SkillId == Skill &&
        (query.ActorSeat == query.TargetSeat || boundaries.SinceLastBoundary(fact => fact is RoundStartedEvent)
            .OfType<ActualCardUseTargetsFinalizedEvent>().Any(fact => fact.Action.ConversionChain.Any(conversion => conversion.SkillId == Skill) &&
                fact.PrimaryTargets.Contains(query.TargetSeat)));

    [ProgramCardLegality(ProgramCardLegalityStage.LegalActionProjection, 82030)]
    internal LegalAction? FilterImplicitSelfTarget(ProgramLegalActionQuery query) =>
        query.Action.ConversionSource?.SkillId == Skill && query.Action.TargetSeats.Count == 0 &&
        query.EffectiveKind is CardKind.Peach or CardKind.Alcohol or CardKind.DrawTwo ? null : query.Action;

    private IEnumerable<MobileJiaozhaoDeclaredEvent> CurrentDeclarations() => journal.Read<MobileJiaozhaoDeclaredEvent>()
        .Reverse().DistinctBy(row => (row.Issuer.OwnerSeat, row.HolderSeat));

    private bool IsLive(MobileJiaozhaoDeclaredEvent row) => participants.At(row.HolderSeat).IsAlive &&
        handEntries.CurrentHandEntry(row.HolderSeat, row.CardId) == row.HandEntry;
}
