using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal sealed record RetainedCardSet(int OwnerSeat, string SkillId, SkillProgramCardCategory Category,
    long ActionId, IReadOnlyList<int> CardIds);

public sealed partial record ActualTurnProgression
{
    // Retentions refer to physical entities, including after they change zones.
    // They never appear in the public skill usage or marker projections.
    internal IReadOnlyList<RetainedCardSet>? RetainedCardSets { get; init; }
}

internal interface IActualTurnRetainedCards : IProgramRuntimeOperations
{
    bool CanRetain(int seat, string skill, SkillProgramCardCategory category);
    void Retain(ProgramSkillFrame frame, SkillProgramCardCategory category, IReadOnlyList<int> ids);
    IReadOnlyList<RetainedCardSet> AtTurnEnd(int seat, string skill, CardUseHistoryPoint end);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ActualTurnRetainedCards(ICoreActualTurnProgressCurrentSeatPhaseTurnNumberTurnProgressionAccess turns,
    IProgramRuntimeFrames frames, ICardZoneQueries cards) : IActualTurnRetainedCards
{
    public bool CanRetain(int seat, string skill, SkillProgramCardCategory category)
    {
        var turn = turns._turnProgression;
        return turn.TurnNumber > 0 && turn.TurnNumber == turns._turnNumber &&
            turns._phase is not (TurnPhase.NotStarted or TurnPhase.Finished) &&
            turn.RetainedCardSets?.Any(r => r.OwnerSeat == seat && r.SkillId == skill && r.Category == category) != true;
    }

    public void Retain(ProgramSkillFrame frame, SkillProgramCardCategory category, IReadOnlyList<int> ids)
    {
        var turn = turns._turnProgression;
        if (frames.Top?.Id != frame.Id || frame.WindowContext is not
                { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } context ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame parent || parent.Id != context.ParentFrameId ||
            parent.Action.ActionId != use.CardActionId || use.ActorSeat != frame.OwnerSeat ||
            !CanRetain(frame.OwnerSeat, frame.SkillId, category) || ids.Count == 0 || ids.Distinct().Count() != ids.Count ||
            ids.Any(id => cards.GetLocation(id) is not { Zone: CardZoneKind.Hand or CardZoneKind.Equipment,
                OwnerSeat: { } seat } || seat != frame.OwnerSeat || parent.Action.PhysicalCards.Any(c => c.CardId == id)))
            throw new InvalidOperationException("A retention needs the original use and the owner's remaining physical cards.");
        turns._turnProgression = turn with
        {
            RetainedCardSets = [.. turn.RetainedCardSets ?? [], new(frame.OwnerSeat, frame.SkillId, category,
                use.CardActionId, Array.AsReadOnly(ids.ToArray()))]
        };
    }

    public IReadOnlyList<RetainedCardSet> AtTurnEnd(int seat, string skill, CardUseHistoryPoint end)
    {
        var turn = turns._turnProgression;
        if (turns._phase != TurnPhase.Finished || end.ActualTurn != turn.TurnNumber ||
            end.ActualTurn != turns._turnNumber || end.TurnOwnerSeat != turn.OwnerSeat ||
            end.TurnOwnerSeat != turns._currentSeat || turn.RetainedCardSets is null) return [];
        return turn.RetainedCardSets.Where(r => r.OwnerSeat == seat && r.SkillId == skill).ToArray();
    }
}
