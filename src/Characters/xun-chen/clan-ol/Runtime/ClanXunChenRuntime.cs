using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class ClanXunChenRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IKernelAdvanceRulesAndPublishStateOperations publish, IProgramContentQueries content, IKernelContentRegistryAccess registry,
    IMatchParticipantStateAccess participants, IProgramTurnQueries turn, IActualCardUseHistoryQueries uses,
    ICardZoneQueries zones, ICardZoneEntryQueries zoneEntries, ICardMovementHistoryQueries movementHistory,
    IProgramBoundCardMovementOperations movements, IProgramBoundCardFacts boundCards, INativeGivenCardOperations givenCards,
    INativeMaterialClaims nativeClaims, IProgramMovementWindows movementWindows,
    CoreGameEngineAlternatingSuitAndCompletedTopEntries completedMaterials, CoreGameEngineNationalSkillsEntries skills,
    CoreGameEngineProgramSkillChangesEntries skillChanges, CoreGameEnginePrepPoisonOutcomesEntries hpCosts,
    CoreGameEngineHpChangeProgramsEntries hpWindows, CoreGameEngineSkillOwnershipWindowsEntries skillWindows,
    CoreGameEngineTreatedWoundedEntries wounded, CoreGameEngineProgramLifecycleEntries lifecycle) : IClanXunChenCompletion
{
    private const string Sankuang = "clan:xun-chen-sankuang";
    private const string Beishi = "clan:xun-chen-beishi";
    private const string Daojie = "clan:xun-chen-daojie";
    private const string ProgramAction = "clan-xun-chen-completion";
    private const string DaojieBinding = "first-ordinary-support-trick";

    private readonly Dictionary<(int Seat, CardUseCategories Category), long> _roundFirstUses = [];
    private readonly Dictionary<int, int> _firstCounterparts = [];

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 78230)]
    private void ResetRound(RoundStartedEvent round) => _roundFirstUses.Clear();

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 78231)]
    private void ObserveActualUse(ActualCardActionRecordedEvent accepted)
    {
        if (!content.HasTriggerOperation(SkillProgramEffectOp.ResolveClanXunChenCompletion) ||
            accepted.Action.Type != CardActionType.Use && !accepted.IsSelfNativeResponseUse)
            return;

        var action = accepted.Action;
        var category = Category(action.EffectiveKind);
        if (category != CardUseCategories.None)
            _roundFirstUses.TryAdd((action.ActorSeat, category), action.ActionId);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 78230, SkillProgramEffectOp.ResolveClanXunChenCompletion)]
    private bool CanComplete(ProgramTriggerLegalityContext gate)
    {
        if (gate.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCompleted } context ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.Action.ActorSeat != gate.OwnerSeat)
            return false;

        return gate.SkillId switch
        {
            Sankuang => CanExchange(window.Action),
            Daojie => !HasSkill(gate.Owner, Sankuang) || !CanExchange(window.Action)
                ? CanRecoverTrick(window) : false,
            _ => false
        };
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 78231, SkillProgramEffectOp.Recover)]
    private bool CanHeal(ProgramTriggerLegalityContext gate)
    {
        return gate.SkillId != Beishi || wounded.IsRuleWounded(gate.Owner);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, 78230)]
    private void CollectBeishi(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        foreach (var (owner, counterpart) in _firstCounterparts)
        {
            var player = participants.At(owner);
            if (!player.IsAlive || LastHandDeparture(batch, counterpart) is not { } occurrence) continue;
            var source = lifecycle.CollectProgramTriggerCandidates(player, SkillProgramTriggerWindow.CardsMoved)
                .FirstOrDefault(candidate => candidate.SkillId == Beishi);
            if (source is not null) candidates.Add(source with { OccurrenceIndex = occurrence });
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, 78230, ProgramTriggerProofMatch.Decision)]
    private bool? ProveBeishi(MovementTriggerProofRequest request)
    {
        if (request.Candidate.SkillId != Beishi) return null;
        var context = request.Context;
        return _firstCounterparts.TryGetValue(request.Owner.Seat, out var counterpart) &&
            context.SourceSeat == counterpart && LastHandDeparture(request.Batch, counterpart) is { } occurrence &&
            context.MovementIndex == occurrence && context.OccurrenceIndex == occurrence;
    }

    private static int? LastHandDeparture(CardMovementBatchContext batch, int source)
    {
        var hand = CardLocation.Hand(source);
        if (!batch.SourceCounts.Any(count => count.Location == hand && count.CountBefore > 0 && count.CountAfter == 0))
            return null;
        for (var index = 0; index < batch.Movements.Count; index++)
            if (batch.Movements[index].From == hand && batch.Movements[index].To != hand)
                return index;
        return null;
    }

    private static CardUseCategories Category(CardKind kind) => CardUseCategoryCatalog.Get(kind) switch
    {
        CardUseCategories.DelayedTrick => CardUseCategories.InstantTrick,
        var category => category
    };

    private bool CanExchange(CardActionContext action) =>
        _roundFirstUses.GetValueOrDefault((action.ActorSeat, Category(action.EffectiveKind))) == action.ActionId &&
        participants.Players.Any(player => player.IsAlive && player.Seat != action.ActorSeat);

    private bool CanRecoverTrick(ProgramCardTriggerWindowFrame window)
    {
        var action = window.Action;
        // The Guandu activity counts a non-damage delayed trick toward the first-use slot.
        // Classic identity restricts both the slot and the recovery to ordinary tricks.
        var guandu = registry._contentRegistry.Generals.GetValueOrDefault(participants.At(action.ActorSeat).General.Id)
            ?.RulesetId == "guandu-activity-2026";
        bool IsDaojieTrick(CardKind kind) => guandu && kind is (CardKind.Indulgence or CardKind.SupplyShortage) ||
            CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(kind) &&
            !RuntimeSkills.RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(kind);
        if (!IsDaojieTrick(action.EffectiveKind) || FindUseMaterial(window) is null) return false;
        var point = new CardUseHistoryPoint(turn.TurnNumber, turn.TurnOwnerSeat, uses.CardUseHistoryCursor,
            CurrentActionId: action.ActionId);
        var first = uses.ReadCardUseFacts(point, CardUseHistoryView.ActualUses).FirstOrDefault(fact =>
            fact.ActorSeat == action.ActorSeat && fact.EffectiveKind is { } kind && IsDaojieTrick(kind));
        return first?.ActionId == action.ActionId || action.Type == CardActionType.Use && first?.NativeUseId == window.ParentFrameId;
    }

    private bool HasSkill(CharacterState owner, string skillId) => skills.EnabledRuntimeSkillGrants(owner)
        .Any(grant => grant.SkillId == skillId && skills.HasRuntimeSkillInstance(owner, skillId, grant.SkillInstanceId));

    private bool HasLiveSource(CardConversionSource source)
    {
        var owner = participants.At(source.OwnerSeat);
        return owner.IsAlive && skills.HasRuntimeSkillInstance(owner, source.SkillId, source.SkillInstanceId);
    }

    private ClanXunChenMaterial? FindUseMaterial(ProgramCardTriggerWindowFrame window)
    {
        var action = window.Action;
        if (CardUseCategoryCatalog.Get(action.EffectiveKind) == CardUseCategories.DelayedTrick ||
            action.PhysicalCards is not [var cost] || !zones.TryGetLocation(cost.CardId, out var current) ||
            zoneEntries.CurrentEntry(current, cost.CardId) is not > 0)
            return null;

        if (!completedMaterials.AvailableCompletedTopCosts(action, window.ParentFrameId).Contains(cost.CardId))
            return null;

        var entry = zoneEntries.CurrentEntry(current, cost.CardId)!.Value;
        if (action.Type == CardActionType.Response)
        {
            var last = movementHistory.Last(move => move.CardId == cost.CardId && move.Sequence == entry);
            if (last is null || last.Reason != CardMoveReasons.ResponseFinished && last.Reason != CardMoveReasons.NullificationFinished &&
                last.Reason != CardMoveReasons.Respond && last.Reason != CardMoveReasons.Nullification)
                return null;
        }
        return new(cost.CardId, current, entry);
    }

    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(frame.SkillId, frame.TriggerId!, frame.OwnerSeat, frame.SkillInstanceId);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.ClanXunChen is not null || frame.InstructionIndex != 1 ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCompleted } context ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.Action.ActorSeat != frame.OwnerSeat || uses.FindAction(window.Action.ActionId) is null)
            throw new InvalidOperationException("The clan completion lost its own original completed action.");

        var material = FindUseMaterial(window);
        var owner = participants.At(frame.OwnerSeat);
        var exchange = frame.SkillId == Sankuang && CanExchange(window.Action);
        var clan = CanRecoverTrick(window) && (frame.SkillId == Daojie || HasSkill(owner, Daojie));
        if (!exchange && !clan) return SkillProgramStepOutcome.Continue;
        var clanSource = clan ? new CardConversionSource(Daojie, DaojieBinding, frame.OwnerSeat,
            frame.SkillId == Daojie ? frame.SkillInstanceId : skills.EnabledRuntimeSkillGrants(owner)
                .First(grant => grant.SkillId == Daojie && skills.HasRuntimeSkillInstance(owner, Daojie, grant.SkillInstanceId)).SkillInstanceId) : null;
        var state = new ClanXunChenResolution(window.Id, window.Action.ActionId, turn.TurnNumber, Source(frame), frame.GameplayHash,
            material, exchange, clan, clanSource);
        if (exchange && clan)
        {
            Offer(Store(frame, state with { Stage = ClanXunChenStage.Order }));
            return SkillProgramStepOutcome.AwaitChoice;
        }

        return StartNext(Store(frame, state)) ? SkillProgramStepOutcome.AwaitChoice : SkillProgramStepOutcome.Continue;
    }

    private ProgramSkillFrame Store(ProgramSkillFrame frame, ClanXunChenResolution? receipt)
    {
        var updated = frame with { ClanXunChen = receipt };
        frames.ReplaceTop(updated);
        return updated;
    }

    private bool IsOriginal(ProgramSkillFrame frame) => frame.ClanXunChen is { } state && frame.InstructionIndex == 1 &&
        state.GameplayHash == frame.GameplayHash && state.Source == Source(frame) && state.TurnNumber == turn.TurnNumber &&
        frames.ParentOf(frame.Id) is ProgramCardTriggerWindowFrame window && window.Id == state.WindowId &&
        window.Action.ActionId == state.ActionId && window.Action.ActorSeat == frame.OwnerSeat &&
        frame.WindowContext is { Window: SkillProgramTriggerWindow.CardUseCompleted, ParentFrameId: var id } && id == window.Id;

    private bool StillThere(ClanXunChenMaterial? material) => material is { } card &&
        zoneEntries.CurrentEntry(card.Location, card.CardId) == card.EntrySequence;
}
