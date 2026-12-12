using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using static CardGame.Core.Zelie;

namespace CardGame.Core;

internal sealed record ZelieGrant(long IssuedId, int Turn, CardConversionSource Source,
    long InvocationId = 0, long BatchId = 0, bool Draw = false);

public sealed partial class CharacterState
{
    internal List<ZelieGrant> ZelieGrants { get; } = [];
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore]
    internal NativeLogicalDiscardInvocationRecordedEvent? ZelieDeferredDiscard { get; init; }
}

[JsonDerivedType(typeof(ZelieFollowUpFrame), "clan-zelie-follow-up")]
public abstract partial record ResolutionFrame;

public sealed record ZelieFollowUpFrame(long Id, long ParentFrameId, int Recipient, long IssuedId, bool Paid = false)
    : ResolutionFrame(Id, ResolutionFrameKind.ZelieFollowUp, ResolutionFrameStep.ResolvingEffect), INativeMovementSettlementFrame;

[ProgramRuntimeModule]
internal sealed class ZelieFollowUp(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, ICoreMatchOutcomeWinnerAccess match, IProgramMovementWindows movement,
    INativeDrawAttemptRuntime attempts, IPhysicalCardDrawOperations draws, INativeLogicalDiscardOperations discards,
    ICardZoneQueries zones, IOwnedCardMoveQueries moves, ICardMovementBatchQueue batches)
{
    private const string Discard = "zelie-discard";
    private static CardMoveReason DrawReason => new("skill-program." + Skill + ".draw");
    private static CardMoveReason DiscardReason => new("skill-program." + Skill + ".discard");

    // The first completed instruction consumes all previously issued permissions for the recipient.
    // A grant issued from an instruction's own movement window cannot attach to that instruction.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Draw(NativeDrawInvocationRecordedEvent fact)
    {
        if (fact.ActualCount > 0) Bind(fact.OwnerSeat, fact.TurnNumber, fact.InvocationId, fact.LastBatchId, true);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order + 1)]
    internal void Discarded(NativeLogicalDiscardInvocationRecordedEvent fact)
    {
        if (fact.ActualCount <= 0) return;
        Bind(fact.ExecutorSeat, fact.TurnNumber, fact.InvocationId, fact.LastBatchId, false);
        if (frames.Top is not ProgramSkillFrame parent || parent.Id != fact.ParentFrameId ||
            !players.At(fact.ExecutorSeat).ZelieGrants.Any(g => g.InvocationId == fact.InvocationId)) return;
        for (var i = batches.PendingBatchCount - 1; i >= 0; --i)
            if (batches.PendingBatchAt(i).Id == fact.LastBatchId) return;
        // A participant can run out of legal cards after the first payment's movement children.
        // Keep the actual completed instruction on the original program until its next resume.
        frames.ReplaceTop(parent with { ZelieDeferredDiscard = fact });
    }

    private void Bind(int seat, int turn, long invocationId, long batchId, bool draw)
    {
        if (batchId <= 0) return;
        var grants = players.At(seat).ZelieGrants;
        for (var i = 0; i < grants.Count; ++i)
        {
            var grant = grants[i];
            if (grant.InvocationId == 0 && grant.Turn == turn && grant.IssuedId < invocationId)
                grants[i] = grant with { InvocationId = invocationId, BatchId = batchId, Draw = draw };
        }
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order + 2)]
    internal void Expire(ActualTurnCursorReturnedEvent returned)
    {
        foreach (var player in players.Players)
            player.ZelieGrants.RemoveAll(g => g.Turn <= returned.ActualTurn);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order)]
    internal void Retire(PlayerDiedEvent died) => players.At(died.VictimSeat).ZelieGrants.Clear();

    [ProgramPipelineHook(ProgramPipelinePhase.HasMovementFollowUp, Order)]
    internal bool Due(CardMovementBatchContext batch) =>
        players.Players.Any(p => p.ZelieGrants.Any(g => g.BatchId == batch.Id && g.Turn == batch.TurnNumber));

    [ProgramPipelineHook(ProgramPipelinePhase.AdvanceMovementFollowUp, Order)]
    internal bool Open(CardsMovedTriggerWindowFrame parent)
    {
        if (match._winner != Winner.None) return false;
        foreach (var player in players.Players)
        {
            var grant = player.ZelieGrants.FirstOrDefault(g => g.BatchId == parent.Batch.Id && g.Turn == parent.Batch.TurnNumber);
            if (grant is null) continue;
            Start(parent.Id, player.Seat, grant);
            return true;
        }
        return false;
    }

    // If a sequential payment ends early, its original owner closes the instruction after
    // draining the first movement. No second batch exists to carry that completion.
    private bool Shortened(ColdDamageReplacementFrame parent) =>
        match._winner == Winner.None && parent.CompletedDiscardInvocationId is { } id &&
        players.At(parent.SourceSeat).ZelieGrants.Any(g => !g.Draw && g.InvocationId == id);

    [NativeFrameRoute(typeof(ColdDamageReplacementFrame), 5769, typeof(ZelieFollowUp), nameof(Shortened))]
    internal void OpenShortened(ColdDamageReplacementFrame parent) =>
        Start(parent.Id, parent.SourceSeat, players.At(parent.SourceSeat).ZelieGrants.First(g =>
            !g.Draw && g.InvocationId == parent.CompletedDiscardInvocationId));

    [ProgramContinuation(ProgramContinuationKind.Resume, 1)]
    internal bool ResumeDiscard(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { ZelieDeferredDiscard: { } fact } parent ||
            parent.Id != frameId || fact.ParentFrameId != frameId) return false;
        var grant = players.At(fact.ExecutorSeat).ZelieGrants.FirstOrDefault(g =>
            !g.Draw && g.InvocationId == fact.InvocationId);
        if (grant is null || match._winner != Winner.None)
        {
            frames.ReplaceTop(parent with { ZelieDeferredDiscard = null });
            return false;
        }
        Start(frameId, fact.ExecutorSeat, grant);
        return true;
    }

    private void Start(long parentId, int seat, ZelieGrant grant)
    {
        if (frames.Top?.Id != parentId || grant.InvocationId <= grant.IssuedId)
            throw new InvalidOperationException("Zelie needs the original draw or discard instruction.");
        var frame = new ZelieFollowUpFrame(frames.NextId(), parentId, seat, grant.IssuedId);
        if (grant.Draw)
            frame = frame with { NativeDraw = new(0, 1, null, SkillProgramCardSetVisibility.Private, DrawReason)
                { Recipients = [seat], ReturnKind = NativeDrawAttemptReturnKind.NativeRule } };
        frames.Push(frame);
        Continue(frame);
    }

    private ZelieGrant Require(ZelieFollowUpFrame frame)
    {
        if (frames.ParentOf(frame.Id) is not { } parent || parent.Id != frame.ParentFrameId ||
            players.At(frame.Recipient).ZelieGrants.SingleOrDefault(g => g.IssuedId == frame.IssuedId) is not { } grant ||
            grant.InvocationId <= grant.IssuedId || grant.Draw != (frame.NativeDraw is not null) || grant.Source.SkillId != Skill ||
            parent switch
            {
                CardsMovedTriggerWindowFrame window => grant.Turn != window.Batch.TurnNumber || grant.BatchId != window.Batch.Id,
                ColdDamageReplacementFrame cold => grant.Draw || cold.SourceSeat != frame.Recipient ||
                    cold.CompletedDiscardInvocationId != grant.InvocationId,
                ProgramSkillFrame { ZelieDeferredDiscard: { } receipt } => grant.Draw ||
                    receipt.ParentFrameId != parent.Id || receipt.ExecutorSeat != frame.Recipient ||
                    receipt.InvocationId != grant.InvocationId || receipt.LastBatchId != grant.BatchId,
                _ => true
            })
            throw new InvalidOperationException("Zelie lost its issued permission or original movement batch.");
        return grant;
    }

    [NativeFrameRoute(typeof(ZelieFollowUpFrame), 0)]
    internal void Continue(ZelieFollowUpFrame supplied)
    {
        if (frames.Top is not ZelieFollowUpFrame frame || frame.Id != supplied.Id)
            throw new InvalidOperationException("Zelie needs its active follow-up frame.");
        if (frame.Paid)
        {
            Finish(frame);
            return;
        }
        var grant = Require(frame);
        var player = players.At(frame.Recipient);
        if (frame.NativeDraw is { } draw)
        {
            if (draw.ActiveAttemptId is not null && !draw.AttemptReturned)
                throw new InvalidOperationException("Zelie cannot resume before the draw attempt returns.");
            if (!draw.AttemptReturned && attempts.TryBegin(frame)) return;
            Pay(frame, grant, null);
            return;
        }
        var choices = Choices(frame);
        if (choices.Length == 0 || !player.IsHuman)
        {
            Pay(frame, grant, choices.FirstOrDefault());
            return;
        }
        const string instruction = "泽烈：请再弃置一张手牌或装备牌。";
        prompts.Set(new(DecisionKind.ProgramTrigger, player.Seat, instruction,
            choices.Select(c => c.Cards.Single()).ToArray(), [], player.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, "泽烈", "泽烈", instruction)
        }, isHuman: true);
    }

    private PromptChoice[] Choices(ZelieFollowUpFrame frame)
    {
        var seat = frame.Recipient;
        return zones.CardsAt(CardLocation.Hand(seat)).Concat(zones.CardsAt(CardLocation.Equipment(seat)))
            .Where(c => !moves.IsForeignEquipmentDiscardPrevented(seat, c, zones.GetLocation(c.Id), OwnedCardMoveIntent.Discard))
            .Select(c => new PromptChoice(new(FormattableString.Invariant($"{Discard}.{frame.Id}.{c.Id}")),
                c.DisplayName, [c.Id], [], new Dictionary<string, string> { ["program-action"] = Discard })).ToArray();
    }

    [ProgramAnswer(Discard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ZelieFollowUpFrame { Paid: false, NativeDraw: null } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.Recipient ||
            Choices(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Targets.Count != 0 || !supplied.Cards.SequenceEqual(choice.Cards) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Zelie requires one legal card belonging to the affected player.");
        var grant = Require(frame);
        prompts.Clear();
        Pay(frame, grant, choice);
    }

    private void Pay(ZelieFollowUpFrame frame, ZelieGrant grant, PromptChoice? choice)
    {
        var seat = frame.Recipient;
        var player = players.At(seat);
        player.ZelieGrants.Remove(grant);
        var paid = frame with { Paid = true, NativeDraw = null };
        frames.ReplaceTop(paid);
        if (player.IsAlive && match._winner == Winner.None)
        {
            if (frame.NativeDraw is { Replacement: null })
                draws.DrawCards(player, 1, log: true, DrawReason, grant.Source);
            else if (choice is not null)
            {
                var id = choice.Cards.Single();
                var location = zones.GetLocation(id);
                var card = zones.CardsAt(location).Single(c => c.Id == id);
                discards.Move(seat, seat, card, location, DiscardReason, parentFrameId: frame.Id);
            }
        }
        Finish(paid);
    }

    private void Finish(ZelieFollowUpFrame frame)
    {
        if (movement.Begin(frame.Id)) return;
        frames.Pop(frame.Id, frame.Kind);
        frames.Advance(frame.ParentFrameId);
    }
}
