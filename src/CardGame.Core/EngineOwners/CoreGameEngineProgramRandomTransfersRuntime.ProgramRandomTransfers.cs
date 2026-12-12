#nullable enable

namespace CardGame.Core.EngineOwners;
internal sealed partial class CoreGameEngineProgramRandomTransfersRuntime
{
    internal bool DoesProgramFrozenSuitMatchChoice(ProgramSkillFrame frame, string cardBind, string choiceBind)
    {
        var card = _coreProgramLifecycleOperations.GetProgramCardSet(frame, cardBind);
        var choice = frame.ChoiceBindings.Single(item => item.Name == choiceBind);
        // An owner's paid discard keeps its private binding even though the move is public.
        if (card.CardIds.Count != 1 || card.FrozenRevealedSuit is not { } suit ||
            card.Visibility != SkillProgramCardSetVisibility.Public &&
            (frame.TriggerId is not null || card.SourceLocations is not [{ Zone: CardZoneKind.DiscardPile }]))
            throw new InvalidOperationException("A suit comparison requires a frozen reveal or paid discard.");
        return string.Equals(char.ToLowerInvariant(suit.ToString()[0]) + suit.ToString()[1..], choice.OptionId, StringComparison.Ordinal);
    }

    internal SkillProgramStepOutcome TransferProgramRandomOwnedCard(ProgramSkillFrame frame, int targetSeat, string resultBind)
    {
        var active = _coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id);
        if (active.TriggerId is not null || active.SkillId != frame.SkillId || active.SkillInstanceId != frame.SkillInstanceId || active.SelectedTargetSeats.Count != 1 || active.SelectedTargetSeats[0] != targetSeat || active.CardSetBindings.Any(binding => binding.Name == resultBind) || !_coreTableSeatQueriesOperations.IsValidPlayerSeat(targetSeat) || targetSeat == frame.OwnerSeat || !_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat].IsAlive || !_coreMatchParticipantsPlayersAccess._players[targetSeat].IsAlive)
            throw new InvalidOperationException("A random card transfer requires one current living program target.");
        var hand = _corePhysicalOwnedCardQueriesOperations.GetHand(_coreMatchParticipantsPlayersAccess._players[frame.OwnerSeat]).OrderBy(card => card.Id).ToArray();
        if (hand.Length == 0)
            throw new InvalidOperationException("A random card transfer requires an owner hand card.");
        var card = hand[_randomOperations._random.Next(hand.Length)];
        var revealPolicy = _characterZhouYuMobileOperations.Value.RandomTransferRevealPolicy(active, resultBind);
        if (revealPolicy == SkillProgramRandomTransferRevealPolicy.RecipientAfterGain)
            return _characterZhouYuMobileOperations.Value.BeginRecipientRandomTransfer(active, targetSeat, resultBind, card);
        if (revealPolicy is not null)
            throw new InvalidOperationException("Unknown random transfer reveal policy.");
        var snapshot = _coreSnapshotValueProjectionOperations.ToSnapshot(card);
        var reason = new CardMoveReason($"skill-program.{(frame.SkillId)}.transferRandomOwnedCard");
        _coreRuntimeOperations.ReplaceRuntimeTop(active with { PendingMovementContinuation = new ProgramMovementContinuation(targetSeat, 0, null) });
        _coreRuntimeOperations.ReplaceRuntimeTop(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id)with { PendingMovementContinuation = null, PublicHandRevealSelection = new("random-hand-transfer", frame.InstructionIndex, 0, card.Id, card.Kind, CardLocation.Hand(frame.OwnerSeat), CardLocation.Hand(targetSeat), frame.OwnerSeat, frame.OwnerSeat, resultBind, card.Suit) });
        _kernelCoreGameEngineRuleProgressionOperations.AdvanceEventRulesAndQueueFact(new ProgramCardsRevealedEvent(frame.Id, frame.SkillId, CoreGameEngineProgramLifecycleRuntime.GetProgramBindingId(frame), frame.OwnerSeat, resultBind, Array.AsReadOnly(new[] { snapshot })));
        if (_publicHandRevealWindows.Begin(frame.Id, "random-hand-transfer"))
            return SkillProgramStepOutcome.AwaitChild;
        ContinueRandomTransferAfterPublicReveal(_coreProgramLifecycleOperations.GetActiveProgramFrame(frame.Id));
        return SkillProgramStepOutcome.AwaitChild;
    }

    [PublicHandRevealReturn("random-hand-transfer")]
    internal void ContinueRandomTransferAfterPublicReveal(ProgramSkillFrame frame)
    {
        var r = frame.PublicHandRevealSelection ?? throw new InvalidOperationException("Random transfer lost its accepted original entity.");
        if (r.ReturnKey != "random-hand-transfer" || r.InstructionIndex != frame.InstructionIndex || r.ActorSeat != frame.OwnerSeat || r.From != CardLocation.Hand(frame.OwnerSeat))
            throw new InvalidOperationException("Random transfer changed its native payment owner.");
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PublicHandRevealSelection = null });
        if (_cardZonesOperations._cardZones.GetLocation(r.CardId) != r.From || !_coreMatchParticipantsPlayersAccess._players[r.To.OwnerSeat!.Value].IsAlive)
        {
            _coreProgramLifecycleOperations.CancelProgramBindingAndCleanup(frame, "展示后原赠牌或受赠人已失效。");
            return;
        }

        var card = _coreAdvancedLifecycleOperations.GetAdvancedCard(r.CardId);
        var targetSeat = r.To.OwnerSeat.Value;
        var resultBind = r.ResultBind!;
        var reason = new CardMoveReason($"skill-program.{(frame.SkillId)}.transferRandomOwnedCard");
        _coreRuntimeOperations.ReplaceRuntimeTop(frame = frame with { PendingMovementContinuation = new(targetSeat, 0, null) });
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Hand(frame.OwnerSeat), CardLocation.Processing, reason, disclosure: CardMovementDisclosure.FaceUp);
        _corePhysicalMovementFacadesOperations.MoveCard(card, CardLocation.Processing, CardLocation.Hand(targetSeat), reason);
        _coreProgramLifecycleOperations.SetProgramCardSet(frame.Id, resultBind, [card.Id], SkillProgramCardSetVisibility.Public, [CardLocation.Hand(targetSeat)], card.Suit);
        if (!_coreCardMovementProgramsOperations.TryBeginCardsMovedProgramWindow())
            _coreRuntimeOperations.ReturnRuntimeProgramMovement(frame.Id);
    }
}
