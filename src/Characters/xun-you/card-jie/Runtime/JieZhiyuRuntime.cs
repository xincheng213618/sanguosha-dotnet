using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record JieZhiyuDiscard(int CardId, long Entry);
internal sealed record JieZhiyuReceipt(JieZhiyuDiscard? Discard = null, bool SettlementStarted = false);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore]
    internal JieZhiyuReceipt? JieZhiyu { get; init; }
}

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualTurnReturn)]
internal sealed class JieZhiyuRuntime(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess participants, ICoreMatchOutcomeWinnerAccess outcome,
    CoreGameEngineProgramCategoryChallengesEntries colors, ICardZoneQueries zones, ICardZoneEntryQueries entries,
    CorePhysicalMovementFacadesEntries physical, IProgramMovementWindows movement, ICardJieQiceLimit limit)
{
    internal const string Skill = "card:jie-zhiyu";
    internal const string Trigger = "draw-reveal-and-punish-source";
    private const string RevealedHand = "revealed-hand";
    private const int Order = 921040;
    private const string SourceDiscardReason = "skill-program." + Skill + "." + nameof(SkillProgramEffectOp.SelectAndMoveOwnedCard);

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order)]
    internal void FreezeRevealedColor(ProgramCardsRevealedEvent shown)
    {
        if (shown is not { SkillId: Skill, BindingId: Trigger, Bind: RevealedHand } ||
            frames.Top is not ProgramSkillFrame frame || frame.Id != shown.FrameId || frame.OwnerSeat != shown.OwnerSeat ||
            !IsZhiyu(frame) || frame.JieZhiyu is not null ||
            Step(frame) is not { Op: SkillProgramEffectOp.RevealBoundCards, SourceBind: RevealedHand } ||
            frame.CardSetBindings.SingleOrDefault(binding => binding.Name == RevealedHand) is not { } hand ||
            !hand.CardIds.SequenceEqual(shown.Cards.Select(card => card.Id)) || !colors.AreProgramBoundCardsSameColor(frame, RevealedHand))
            return;

        frames.ReplaceTop(frame with { JieZhiyu = new() });
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, Order)]
    internal CardMovementBatchContext TrackSourceDiscard(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        if (batch.ParentFrameId is not { } parentId || frames.Find(parentId) is not ProgramSkillFrame frame ||
            frames.Top?.Id != parentId || !IsZhiyu(frame) ||
            frame.JieZhiyu is not { Discard: null, SettlementStarted: false } receipt ||
            frame.WindowContext?.SourceSeat is not { } source || batch.OriginSkillId != Skill ||
            batch.OriginSkillInstanceId != frame.SkillInstanceId || batch.OriginOwnerSeat != frame.OwnerSeat ||
            Step(frame) is not { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Destination: SkillProgramCardDestination.DiscardPile })
            return batch;

        foreach (var moved in batch.Movements)
        {
            if (moved.From != CardLocation.Hand(source) || moved.To != CardLocation.DiscardPile || moved.Reason.Value != SourceDiscardReason)
                continue;
            frames.ReplaceTop(frame with { JieZhiyu = receipt with { Discard = new(moved.CardId, moved.Sequence) } });
            break;
        }
        return batch;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.TriggerCompletion, Order)]
    internal bool ClaimAndGrant(ProgramSkillFrame frame)
    {
        if (!IsZhiyu(frame) || frame.JieZhiyu is not { SettlementStarted: false } receipt ||
            frames.Top?.Id != frame.Id || !participants.At(frame.OwnerSeat).IsAlive || outcome._winner != Winner.None)
            return false;

        frames.ReplaceTop(frame = frame with { JieZhiyu = receipt with { SettlementStarted = true } });
        limit.Grant(frame);
        if (receipt.Discard is not { } discarded || entries.CurrentEntry(CardLocation.DiscardPile, discarded.CardId) != discarded.Entry)
            return false;

        var card = zones.CardsAt(CardLocation.DiscardPile).Single(item => item.Id == discarded.CardId);
        physical.MoveCard(card, CardLocation.DiscardPile, CardLocation.Hand(frame.OwnerSeat),
            new("skill-program." + Skill + ".acquire-discard"), disclosure: CardMovementDisclosure.FaceUp);
        return movement.Begin(frame.Id, frame.OwnerSeat);
    }

    private static bool IsZhiyu(ProgramSkillFrame frame) => frame is
        { SkillId: Skill, TriggerId: Trigger, WindowContext.Window: SkillProgramTriggerWindow.AfterDamageApplied };

    private SkillProgramEffect Step(ProgramSkillFrame frame) => ProgramInstructionResolver.Default
        .Resolve(frame, content.Skill(Skill).Program!).GetPausedInstruction(frame.InstructionIndex).Effect;
}
