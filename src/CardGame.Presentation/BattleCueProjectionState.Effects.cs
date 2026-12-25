using CardGame.Core;

namespace CardGame.Presentation;

public sealed partial class BattleCueProjectionState
{
    // Keep only the public facts needed when a room publishes an effect in multiple steps.
    // A matching payment id alone is ambiguous: it can represent a reveal or a color payment.
    private readonly Dictionary<long, FireReveal> _fireReveals = [];
    private readonly HashSet<int> _finishedFireDiscards = [];
    private readonly Dictionary<int, long> _baguaJudgments = [];
    private readonly Dictionary<int, long> _faceUpRevisions = [];
    private readonly Dictionary<long, (long Use, int Depth, bool Nullified)> _counterspells = [];
    private sealed record FireReveal(int Source, int Target, int Shown, int? Payment = null, bool Color = false);

    private void ClearEffects()
    {
        _fireReveals.Clear();
        _finishedFireDiscards.Clear();
        _baguaJudgments.Clear();
        _faceUpRevisions.Clear();
        _counterspells.Clear();
    }

    internal void ObserveEffect(IGameEvent fact)
    {
        switch (fact)
        {
            case NullificationRequestedEvent { WindowFrameId: > 0 } request:
                _counterspells[request.WindowFrameId] = (request.ResolutionId, request.ChainDepth, request.EffectCurrentlyNullified);
                if (_counterspells.Count > 64) _counterspells.Remove(_counterspells.Keys.Min());
                break;
            case NullificationResolvedEvent finished:
                _counterspells.Remove(finished.WindowFrameId);
                break;
            case FireAttackCardRevealedEvent reveal:
                _fireReveals[reveal.ResolutionId] = new(reveal.SourceSeat, reveal.TargetSeat, reveal.CardId);
                if (_fireReveals.Count > 64) _fireReveals.Remove(_fireReveals.Keys.Min());
                break;
            case CardsRevealedEvent { Cards: [var card] } paid
                when _fireReveals.TryGetValue(paid.ResolutionId, out var attack):
                _fireReveals[paid.ResolutionId] = attack with { Payment = card.Id };
                break;
            case ColorFireAttackPaidEvent color when _fireReveals.TryGetValue(color.CardUseFrameId, out var attack) &&
                attack.Source == color.SourceSeat && attack.Target == color.TargetSeat:
                _fireReveals[color.CardUseFrameId] = attack with { Color = true };
                break;
            case CardMovedEvent move when move.Reason == CardMoveReasons.FireAttackDiscardFinished &&
                move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile:
                if (_finishedFireDiscards.Count >= 64) _finishedFireDiscards.Clear();
                _finishedFireDiscards.Add(move.CardId);
                break;
            case JudgmentResolvedEvent { Reason: JudgmentReasons.BaguaDefense } judgment:
                if (judgment.Succeeded && judgment.CardId is > 0)
                    _baguaJudgments[judgment.TargetSeat] = judgment.ParentResolutionId;
                else _baguaJudgments.Remove(judgment.TargetSeat);
                break;
            case ResponseRequestedEvent request:
                _baguaJudgments.Remove(request.TargetSeat);
                break;
            case CardRespondedEvent response:
                _baguaJudgments.Remove(response.ResponderSeat);
                break;
            case CardUseFinishedEvent finished:
                _fireReveals.Remove(finished.ResolutionId);
                if (_baguaJudgments.Count > 0)
                    foreach (var seat in _baguaJudgments.Where(pair => pair.Value == finished.ResolutionId).Select(pair => pair.Key).ToArray())
                        _baguaJudgments.Remove(seat);
                break;
        }
    }

    // A paid response can itself be invalidated. Chain depth still increases but
    // the original effect is neither restored nor countered by this response.
    internal bool CounterspellUnchanged(NullificationRespondedEvent response) =>
        _counterspells.Remove(response.WindowFrameId, out var before) &&
        before == (response.ResolutionId, response.ChainDepth - 1, response.EffectNullified);

    internal FireAttackPaymentCue? FinishFireAttack(FireAttackResolvedEvent result)
    {
        var discarded = result.MatchingDiscardCardId is { } cost && _finishedFireDiscards.Remove(cost);
        if (!_fireReveals.Remove(result.ResolutionId, out var reveal) || result.SourceSeat != reveal.Source ||
            result.TargetSeat != reveal.Target || result.RevealedCardId != reveal.Shown) return null;
        if (result.MatchingDiscardCardId is null) return FireAttackPaymentCue.None;
        if (reveal.Color) return FireAttackPaymentCue.ColorDiscard;
        if (discarded) return FireAttackPaymentCue.Discard;
        return reveal.Payment == result.MatchingDiscardCardId ? FireAttackPaymentCue.Reveal : null;
    }

    // A red judgment may still be prevented. Wait for an accepted zero-card Dodge.
    internal bool ConsumeBagua(int seat) => _baguaJudgments.Remove(seat);

    internal bool? FaceChange(CharacterStateChangeContext change, long revision)
    {
        // Both opt-in windows can report the very same return to face up.
        if (change.Window == SkillProgramTriggerWindow.CharacterTurnedFaceUp)
        {
            _faceUpRevisions[change.TargetSeat] = revision;
            return false;
        }
        if (change.Window != SkillProgramTriggerWindow.CharacterTurnedOver ||
            change.TurnedOver is not { } turn || turn.IsFaceDown == turn.WasFaceDown) return null;
        return _faceUpRevisions.Remove(change.TargetSeat, out var prior) && prior == revision && !turn.IsFaceDown
            ? null : turn.IsFaceDown;
    }
}
