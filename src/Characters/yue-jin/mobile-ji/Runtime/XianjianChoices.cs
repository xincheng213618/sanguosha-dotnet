using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed partial class Xianjian
{
    private static int Chooser(ProgramSkillFrame frame, XianjianWork state) => state.Step switch
    {
        XianjianStep.Branch when frame.SkillId == Zherui => state.Holder,
        XianjianStep.Discard => state.Holder,
        _ => frame.OwnerSeat
    };

    private PromptChoice[] Options(ProgramSkillFrame frame, XianjianWork state)
    {
        if (!participants.At(state.Holder).IsAlive || frames.Find(state.UseId) is not CardUseFrame use) return [];
        PromptChoice Branch(string action, string label) => new(new($"{action}.{frame.Id}"), label, [], [state.Holder],
            new Dictionary<string, string> { ["program-action"] = action });
        switch (state.Step)
        {
            case XianjianStep.Branch:
                var draw = Branch(Draw, $"{participants.At(frame.OwnerSeat).Name}摸一张牌，{participants.At(state.Holder).Name}弃牌");
                return CanPlace(state.Holder)
                    ? [draw, Branch(Equip, "结算后将此【杀】置于空装备栏")] : [draw];
            case XianjianStep.Slot when Available(use) is not null:
                return equipment.FreeSlots(state.Holder).Select(slot => new PromptChoice(
                    new($"{Slot}.{frame.Id}.{slot}"), EquipmentCatalog.GetSlotName(slot) + "栏", [], [state.Holder],
                    new Dictionary<string, string> { ["program-action"] = Slot, ["slot"] = slot.ToString() })).ToArray();
            case XianjianStep.Discard when state.Selected.Count < state.Count:
                return payments.BuildOwnedCardPaymentChoices(frame.Id, state.Holder, state.Holder,
                    [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Discard,
                    canSelect: (_, card) => !state.Selected.Contains(card.Id)).Select(c => c with
                    {
                        Id = new(FormattableString.Invariant($"{Discard}.{state.Selected.Count}.{c.Id.Value}")),
                        Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Discard }
                    }).ToArray();
            default: return [];
        }
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, XianjianWork state)
    {
        var options = Options(frame, state);
        if (options.Length == 0)
        {
            if (state.Step == XianjianStep.Discard && state.Selected.Count > 0)
                return Move(frame, state, active => discards.MoveProgram(active, state.Holder, state.Selected,
                    ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(frame.SkillId)));
            frames.ReplaceTop(frame with { Xianjian = null });
            return SkillProgramStepOutcome.Continue;
        }
        var chooser = Chooser(frame, state);
        var skill = content.Skill(frame.SkillId);
        var message = state.Step switch
        {
            XianjianStep.Branch => "请选择【陷坚】的效果。",
            XianjianStep.Discard => $"请选择要弃置的牌（已选{state.Selected.Count}张，共需{state.Count}张）。",
            _ => $"请选择{participants.At(state.Holder).Name}的一个空装备栏放置“陷坚”。"
        };
        frames.ReplaceTop(frame with { Xianjian = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, message,
            options.SelectMany(c => c.Cards).ToArray(), [state.Holder], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description),
            TargetSeat = state.Holder, Choices = options
        }, participants.At(chooser).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var state = frame.Xianjian!;
        if (state.Step == XianjianStep.Discard)
        {
            var cards = zones.CardsAt(CardLocation.Hand(state.Holder)).Concat(zones.CardsAt(
                CardLocation.Equipment(state.Holder))).ToDictionary(c => c.Id);
            return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[c.Cards.Single()],
                participants.At(state.Holder))).First();
        }
        if (state.Step == XianjianStep.Branch && (frame.SkillId == Zherui ||
            !equipment.Has(state.Holder, Skill) && zones.Count(CardLocation.Equipment(state.Holder)) == 0))
            return prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Equip) ?? prompt.Choices[0];
        return prompt.Choices[0];
    }

    [ProgramAnswer(Draw, Equip, Slot, Discard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Xianjian: { } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt: { } skill } prompt ||
            prompt.PlayerSeat != Chooser(frame, state) || skill.SkillId != frame.SkillId ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Xianjian requires the original private choice.");
        prompts.Clear();
        var outcome = state.Step switch
        {
            XianjianStep.Branch => Commit(frame, state, choice.Parameters["program-action"] == Equip),
            XianjianStep.Discard => Offer(frame, state with { Selected = [.. state.Selected, choice.Cards.Single()] }),
            XianjianStep.Slot => Move(frame, state, active => equipment.Place(active,
                Available((CardUseFrame)frames.Find(state.UseId)!)!, CardLocation.DiscardPile, state.Holder,
                Enum.Parse<EquipmentSlot>(choice.Parameters["slot"]), Skill, "陷坚", new("skill-program.mobile:xianjian.place"))),
            _ => throw new InvalidOperationException("Xianjian is waiting on a child resolution.")
        };
        if (outcome == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(frame.Id);
    }

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.Xianjian is not { Step: XianjianStep.Drawing } state || frame.NativeDraw is not null ||
            outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 1 ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != outcome)
            throw new InvalidOperationException("Xianjian lost its draw return.");
        frames.ReplaceTop(frame with { Xianjian = state with { Step = XianjianStep.Discard } });
        Resume(frame.Id);
    }

    private SkillProgramStepOutcome Move(ProgramSkillFrame frame, XianjianWork state, Action<ProgramSkillFrame> move)
    {
        ProgramStageRuntime.Issue(frames, frame with
        {
            Xianjian = state with { Step = XianjianStep.Moving },
            PendingMovementContinuation = new(state.Holder, 0, null)
        }, move);
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Xianjian: { } state } frame || frame.Id != id) return false;
        if (state is { Step: XianjianStep.Discard, Count: 0 })
        {
            if (children.Begin(id, PostEventContinuation.Program)) return true;
            var count = zones.Count(CardLocation.Equipment(state.Holder)) + zones.Count(CardLocation.Judgment(state.Holder));
            if (Offer(frames.ActiveProgram(id), state with { Count = Math.Max(1, count) }) == SkillProgramStepOutcome.Continue)
                frames.AdvanceProgram(id);
            return true;
        }
        if (state.Step != XianjianStep.Moving) return false;
        if (frame.PendingMovementContinuation?.SubjectSeat != state.Holder)
            throw new InvalidOperationException("Xianjian lost its movement return.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frames.ActiveProgram(id) with { Xianjian = null, PendingMovementContinuation = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.Xianjian is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Xianjian is not null;
}
