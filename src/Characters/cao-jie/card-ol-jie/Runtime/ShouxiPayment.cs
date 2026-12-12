using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed partial class OlJieShouxi
{
    private const string Select = "ol-jie-shouxi-card", Confirm = "ol-jie-shouxi-confirm";

    private IEnumerable<Card> Available(int seat)
    {
        var hand = CardLocation.Hand(seat);
        return zones.CardsAt(hand).Where(card =>
            !moves.IsSelfHandCategoryDiscardForbidden(seat, card, hand, OwnedCardMoveIntent.Discard));
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, IReadOnlyList<int> selected)
    {
        var cards = Available(frame.OwnerSeat).ToArray();
        if (selected.Distinct().Count() != selected.Count || selected.Except(cards.Select(c => c.Id)).Any() ||
            !cards.Any(c => ChangeParticipantMarkerDescriptor.IsDamageCard(c.Kind))) return [];
        PromptChoice Choice(string action, string label, int? id = null) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{selected.Count}.{id}")), label,
                id.HasValue ? [id.Value] : [], [], new Dictionary<string, string> { ["program-action"] = action });
        var choices = cards.Where(c => !selected.Contains(c.Id))
            .Select(c => Choice(Select, $"选择【{snapshots.Snapshot(c).DisplayName}】", c.Id)).ToList();
        if (cards.Any(c => selected.Contains(c.Id) && ChangeParticipantMarkerDescriptor.IsDamageCard(c.Kind)))
            choices.Add(Choice(Confirm, $"弃置已选的{selected.Count}张手牌"));
        return choices.ToArray();
    }

    private void Offer(ProgramSkillFrame frame, IReadOnlyList<int> selected)
    {
        var choices = Options(frame, selected);
        if (choices.Length == 0)
            throw new InvalidOperationException("Shouxi requires a discardable damage card in hand.");
        if (choices is [{ Cards.Count: 0 }])
        {
            Pay(frame, selected);
            return;
        }

        frames.ReplaceTop(frame with { ShouxiSelection = new(selected) });
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"请选择要弃置的手牌，须包含至少一张伤害牌（已选{selected.Count}张）。",
            choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Confirm) is { } done) return done;
        var hand = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).ToDictionary(c => c.Id);
        return prompt.Choices.Where(c => ChangeParticipantMarkerDescriptor.IsDamageCard(hand[c.Cards.Single()].Kind))
            .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(hand[c.Cards.Single()], players.At(frame.OwnerSeat))).First();
    }

    [ProgramAnswer(Select, Confirm)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, TriggerId: Retaliate, InstructionIndex: 1,
                ShouxiSelection: { Issued: false, Cards: var selected }, WindowContext: { } context } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } pending ||
            pending.PlayerSeat != frame.OwnerSeat || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            context.Window != SkillProgramTriggerWindow.CardUseTargetsFinalized || !players.At(frame.OwnerSeat).IsAlive ||
            Options(frame, selected).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Targets.Count != 0 || !supplied.Cards.SequenceEqual(choice.Cards) ||
            !supplied.Parameters.OrderBy(p => p.Key).SequenceEqual(choice.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Shouxi requires its original private hand selection.");
        prompts.Clear();
        if (choice.Cards is [var id]) Offer(frame, [.. selected, id]);
        else Pay(frame, selected);
    }

    private void Pay(ProgramSkillFrame frame, IReadOnlyList<int> selected)
    {
        if (frame.WindowContext is not { } context || Original(context, frame.OwnerSeat) is not { } use ||
            use.ShouxiRefills.Any(r => r.Seat == frame.OwnerSeat))
            throw new InvalidOperationException("Shouxi must pay once against the original use.");
        var grant = new ShouxiRefill(frame.OwnerSeat, frame.SkillInstanceId, frame.GameplayHash);
        frames.Replace(use.Id, use with { ShouxiRefills = [.. use.ShouxiRefills, grant] });
        ProgramStageRuntime.Issue(frames, frame with
        {
            ShouxiSelection = new(selected, Issued: true),
            PendingMovementContinuation = new(frame.OwnerSeat, zones.Count(CardLocation.Hand(frame.OwnerSeat)), null)
        }, active => discards.MoveProgram(active, frame.OwnerSeat, selected,
            ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(Skill)));
        ResumePayment(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool ResumePayment(long id)
    {
        if (frames.Top is not ProgramSkillFrame { ShouxiSelection.Issued: true,
                PendingMovementContinuation: { } payment, InstructionIndex: 1 } frame || frame.Id != id) return false;
        if (payment.SubjectSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Shouxi lost the payer's discard.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frames.ActiveProgram(id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool ReturnMovement(ProgramSkillFrame frame) =>
        frame.ShouxiSelection is { Issued: true } && ResumePayment(frame.Id);
}
