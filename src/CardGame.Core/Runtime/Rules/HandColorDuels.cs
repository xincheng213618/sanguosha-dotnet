using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IHandColorDuels : IProgramRuntimeOperations
{
    GameEngine.ProgramOrdinaryTrickUseOption? Option(ProgramSkillFrame frame, Card card, CardConversionSource source);
}

// A color choice and its Duel series are shared by identity and activity bindings.
// Only the native use issued by this exact instruction may credit its damage.
[ProgramRuntimeModule, ProgramCapability]
internal sealed class HandColorDuels(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    ICurrentHandEntryQueries entries, CoreNativeCardAppearanceEntries appearance,
    CoreProgramParticipantPhaseOperationsEntries permissions, CoreProgramCardLegalityEntries legality,
    IAppliedCardActionRestrictions restrictions, CoreGameEngineProgramOrdinaryTrickUsesEntries tricks,
    ICoreAiBrainsAiBrainsAccess brains, DeferredRuntime<CorePlayerViewProjectionRuntime> views) : IHandColorDuels
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveWushuangLiantao;

    public GameEngine.ProgramOrdinaryTrickUseOption? Option(ProgramSkillFrame frame, Card card, CardConversionSource source)
    {
        if (frame.WushuangB is not { Operation: Operation, Stage: "duels" } series ||
            entries.CurrentHandEntry(frame.OwnerSeat, card.Id) is not { } entry || entry > series.Before)
            return null;
        var owner = players.At(frame.OwnerSeat);
        var suit = appearance.EffectiveSuit(owner, card);
        int[] ids = [card.Id];
        if (permissions.IsTurnPhysicalUseForbidden(owner.Seat, ids) ||
            restrictions.IsMaterialUseForbidden(owner.Seat, ids, suit) ||
            !legality.IsProgramViewAsAllowed(owner, CardKind.Duel, ids, source, forResponse: false)) return null;
        return tricks.BuildProgramOrdinaryTrickUseOptions(owner, CardKind.Duel, suit, enforceUsePermission: true,
            actualEffectiveColor: CoreGameEnginePublicPileColorsRuntime.SuitColor(suit), hasActualColor: true,
            physicalCardIds: ids, conversionSource: source).FirstOrDefault(o => o.TargetSeats.SequenceEqual([series.TargetSeat]));
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 61203)]
    internal void Observe(IGameEvent payload)
    {
        if (payload is DamageAppliedEvent { SourceLess: false, SourceCardUseResolutionId: { } id, Amount: > 0 } damage &&
            frames.Find(id) is CardUseFrame { WushuangBReturn: { OutputKind: CardKind.Duel } use } &&
            use.CardUseFrameId == id && frames.Find(use.ProgramFrameId) is ProgramSkillFrame
                { WushuangB: { Operation: Operation, Stage: "using" } r } frame &&
            r.ChildUseId == id && frame.InstructionIndex == use.InstructionIndex && frame.GameplayHash == use.GameplayHash &&
            frame.OwnerSeat == damage.SourceSeat && r.TargetSeat == damage.TargetSeat)
        {
            frames.Replace(frame.Id, frame with { WushuangB = r with { Damage = r.Damage + damage.Amount } });
        }
        if (payload is not PlayerDyingEvent dying) return;
        foreach (var parent in frames.OfType<ProgramSkillFrame>())
        {
            if (parent.WushuangB is { Operation: Operation, Stage: "duels" or "using" or "attack-cleanup" } series &&
                (dying.VictimSeat == parent.OwnerSeat || dying.VictimSeat == series.TargetSeat))
                frames.Replace(parent.Id, parent with { WushuangB = series with { EnteredDying = true } });
        }
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        // The target has no access to the unrevealed hand.
        if (frame.WushuangB?.Stage == "color") return decision.Choices[0];
        var view = views.Value.CreateSnapshot(frame.OwnerSeat);
        var brain = brains._aiBrains[frame.OwnerSeat];
        var hit = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, false, false) { TargetDamage = 1 };
        return decision.Choices.OrderByDescending(c => brain.ScoreProgramTarget(view, c.Targets.Single(), hit)).First();
    }
}
