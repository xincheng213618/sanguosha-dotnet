using System.Globalization;

namespace CardGame.Core;

internal sealed partial class ZhengbiRuntime
{
    private void SelectMaterial(ProgramSkillFrame frame, ZhengbiResolution state, PromptChoice choice)
    {
        var giving = state.Stage == ZhengbiStage.Give;
        var target = state.Targets[state.Cursor];
        var holder = giving ? frame.OwnerSeat : target;
        var recipient = giving ? target : frame.OwnerSeat;
        var zone = Enum.Parse<CardZoneKind>(choice.Parameters["source-zone"]);
        var location = new CardLocation(zone, holder);
        var slot = int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture);
        var id = choice.Cards is [var visible] ? visible : zones.CardsAt(location)[slot].Id;
        if (state.Amount is < 1 or > 3 || state.Selected.Count >= state.Amount ||
            !(giving ? GiveZones : TakeZones).Contains(zone) ||
            entries.CurrentEntry(location, id) is not { } entry ||
            state.Selected.Any(item => item.CardId == id || item.Source.OwnerSeat != holder ||
                entries.CurrentEntry(item.Source, item.CardId) != item.Entry))
            throw new InvalidOperationException("Zhengbi requires the current original zone entries.");

        var selected = Array.AsReadOnly<ZhengbiMaterial>([.. state.Selected, new(id, location, entry)]);
        if (selected.Count < state.Amount)
        {
            frames.ReplaceTop(frame with { Zhengbi = state with { Selected = selected } });
            return;
        }

        // Each direction is one atomic move. Only the return is a Give. Both have an
        // explicit request result, even if every material remains in its original hand.
        var ids = selected.Select(card => card.CardId).ToArray();
        var before = movements.Sequence;
        var destination = CardLocation.Hand(recipient);
        var reason = new CardMoveReason(giving ? "skill-program.mobile:zhengbi.give" : "skill-program.mobile:zhengbi.take");
        var stage = giving ? ZhengbiStage.GiveChildren : ZhengbiStage.TakeChildren;
        var committed = frame with
        {
            Zhengbi = state with { Stage = stage, Selected = selected },
            PendingMovementContinuation = new(holder, 0, null)
        };
        void Settled(HappyWeiYanGainRequestSettlement result)
        {
            gains.ValidateHappyWeiYanGainRequestSettlement(result, frame.Id, ids, destination, before);
            var current = frames.ActiveProgram(frame.Id);
            if (current.Zhengbi is not { Settlement: null } receipt || receipt.Stage != stage ||
                result.Reason != reason || result.Movements.Any(move =>
                    !selected.Any(card => card.CardId == move.CardId && card.Source == move.From)) ||
                result.RetainedGains.Any(gain =>
                    !selected.Any(card => card.CardId == gain.Plan.CardId && card.Source == gain.Plan.From)))
                throw new InvalidOperationException("Zhengbi lost the original direction or movement sources.");
            frames.Replace(frame.Id, current with { Zhengbi = receipt with { Settlement = result } });
        }
        ProgramStageRuntime.Issue(frames, committed, active =>
        {
            if (giving)
                gains.MoveNativeGivenCards(active.Id, holder, recipient, ids, reason, Settled, CardMovementDisclosure.FaceDown);
            else
                moves.MoveProgramCardsFromMultipleSources(ids, destination, reason,
                    disclosure: CardMovementDisclosure.FaceDown, afterRequestSettled: Settled, producerFrameId: active.Id);
        });
    }
}
