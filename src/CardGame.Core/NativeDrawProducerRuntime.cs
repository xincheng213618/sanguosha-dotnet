namespace CardGame.Core;

// Cursor ownership, observer order and once-only draw payment stay on the
// original ProgramSkillFrame. Dependencies capture ports, never match state.
[ProgramRuntimeModule,ProgramCapability]
internal sealed class NativeDrawProducerRuntime(IProgramRuntimeFrames frames,
    INativeDrawProducerQueries queries, INativeDrawProducerOperations operations,
    INativeDrawAttemptRuntime attempts, IGameStartingDrawOriginQueries starting,
    IPhysicalCardDrawOperations physicalDraws, IMatchParticipantStateAccess participants, ISelectionWoundedQueries wounded) : IProgramOperationDraws
{
    internal SkillProgramStepOutcome ExecuteProgramDrawInstruction(ProgramSkillFrame frame,
        DrawProgramInstruction instruction, int targetSeat, CardMoveReason reason)
    {
        if (instruction.Amount is ExpressionProgramAmount { Expression: SkillProgramNumberExpression.AssignedRecipientDraws })
        {
            if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding, Facts.AssignedDraws: { Count: > 0 } draws } ||
                frame.NativeDraw is not null || draws.Any(draw => draw.Count <= 0 || !queries.IsValidSeat(draw.Seat)) ||
                draws.Select(draw => draw.Seat).Distinct().Count() != draws.Count)
                throw new InvalidOperationException("An assigned draw requires distinct recipients and their frozen amounts.");
            frames.ReplaceTop(frame with { NativeDraw = new NativeDrawProducerReceipt(frame.InstructionIndex,
                draws[0].Count, null, instruction.Visibility, reason)
                { Recipients = draws.Select(draw => draw.Seat).ToArray(), AssignedDraws = draws } });
            return ContinueProgramNativeDraw(frame.Id)
                ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.Continue;
        }
        if (instruction.TargetReference is { } reference) targetSeat = queries.ResolveParticipant(frame, reference);
        var selected = instruction.Target == SkillProgramEffectTarget.SelectedTargets;
        var recipients = selected ? frame.SelectedTargetSeats : new[] { targetSeat };
        if (selected && (instruction.Amount is not FixedProgramAmount { Value: > 0 } ||
            recipients.Distinct().Count() != recipients.Count))
            throw new InvalidOperationException("The selected-target draw has invalid participants or amount.");
        if (selected && recipients.Count == 0)
        {
            if (!IsCommittedEmptyTargetDraw(frames.ActiveProgram(frame.Id), queries.ResolvePlan(frame),
                    ((FixedProgramAmount)instruction.Amount).Value))
                throw new InvalidOperationException("An empty draw requires its committed optional target selection.");
            return SkillProgramStepOutcome.Continue;
        }
        if (instruction.RecipientKind is { } filter)
        {
            if (!selected || filter != SkillProgramTargetKind.AnyWounded || !instruction.AwaitMovementTriggers)
                throw new InvalidOperationException("A draw recipient filter requires an awaited selected-target instruction.");
            // Sample the whole set after the preceding instruction and its children.
            // The native draw cursor retains this order even if an earlier recipient's
            // movement changes a later recipient's HP.
            recipients = recipients.Where(seat => queries.IsAlive(seat) && wounded.IsRuleWounded(seat)).ToArray();
            if (recipients.Count == 0) return SkillProgramStepOutcome.Continue;
        }
        var requested = instruction.Amount switch
        {
            BoundCardCountProgramAmount bound => queries.BoundCardCount(frame, bound.SourceBind),
            PhaseSkillUsageProgramAmount usage => queries.PhaseSkillUsage(frame, usage.UsageId),
            FixedProgramAmount fixedAmount => fixedAmount.Value,
            ExpressionProgramAmount expression => operations.ResolveDrawCount(frame, targetSeat, 0, expression.Expression),
            _ => throw new InvalidOperationException("Draw has an unsupported amount instruction.")
        };
        if (requested is null) return SkillProgramStepOutcome.Continue;
        if (!instruction.AwaitMovementTriggers && !queries.HasAttemptCapability && !starting.IsExactGameStartingDrawProgram(frame) && !starting.IsExactGameStartingGainDrawProgram(frame) && !queries.IsLiushiClearDraw(frame) &&
            !MobileZhugeJinComposition.IsHongyuanDrawCursor(frame, queries.ResolvePlan(frame)))
        {
            if (selected) operations.DrawSelectedTargets(frame.Id, requested.Value, reason);
            else operations.DrawProgramCards(frame.Id, targetSeat, requested.Value,
                instruction.ResultBind, instruction.Visibility, reason);
            return SkillProgramStepOutcome.Continue;
        }
        if (frames.ActiveProgram(frame.Id).NativeDraw is not null)
            throw new InvalidOperationException("A Draw instruction already owns an unfinished recipient cursor.");
        frames.ReplaceTop(frame with { NativeDraw = new NativeDrawProducerReceipt(frame.InstructionIndex,
            requested.Value, selected ? null : instruction.ResultBind, instruction.Visibility, reason)
            { Recipients = recipients } });
        return ContinueProgramNativeDraw(frame.Id)
            ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.Continue;
    }

    internal static bool IsOptionalRecipientSelection(SkillProgramEffect? effect, SkillProgramCondition drawCondition) => effect is
        { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
          MinimumTargets: 0, TargetKind: SkillProgramTargetKind.AnyLivingChained, SourceBind: null, ReplaceSelection: true } ||
        effect is { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
          TargetKind: SkillProgramTargetKind.OtherLiving, MinimumTargets: 0, MaximumTargets: 1,
          TargetAiOrder: SkillProgramTargetAiOrder.SupportDraw, SourceBind: null, NumberExpression: null,
          ValueExpression: null, TargetSetExpression: null, ReplaceSelection: null,
          Condition.Kind: SkillProgramConditionKind.Always } && drawCondition.Kind == SkillProgramConditionKind.Always ||
        effect is { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
          MinimumTargets: 0, MaximumTargets: > 0 and <= 8, TargetKind: SkillProgramTargetKind.AnyLiving,
          ReplaceSelection: null } &&
        (effect is { SourceBind: null, NumberExpression: SkillProgramNumberExpression.CurrentHandCount,
             TargetAiOrder: SkillProgramTargetAiOrder.SupportDraw } ||
         effect is { SourceBind.Length: > 0, NumberExpression: SkillProgramNumberExpression.BoundCardCount,
             TargetAiOrder: SkillProgramTargetAiOrder.Stable, TargetSetExpression: null }) &&
        (effect.Condition.Kind == SkillProgramConditionKind.Always ||
         effect.Condition.Kind == drawCondition.Kind &&
         (effect.Condition.Kind == SkillProgramConditionKind.BoundCardsSameColor &&
            !string.IsNullOrEmpty(effect.Condition.SourceBind) && effect.Condition.SourceBind == drawCondition.SourceBind ||
          effect.Condition.Kind == SkillProgramConditionKind.Expression && effect.Condition.Expression is { } expression &&
            drawCondition.Expression is { } paired && expression.StructurallyEquals(paired)));

    internal static bool AllowsOptionalRecoveryDraw(IReadOnlyList<SkillProgramEffect> effects, int index) =>
        index >= 2 && effects[index] is
            { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets,
              TargetKind: SkillProgramTargetKind.AnyWounded, Condition.Kind: SkillProgramConditionKind.Always } &&
        effects[index - 1] is
            { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.SelectedTargets,
              Condition.Kind: SkillProgramConditionKind.Always, TargetReference: null } &&
        effects[index - 2] is
            { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
              MinimumTargets: 0, MaximumTargets: > 0, Condition.Kind: SkillProgramConditionKind.Always,
              ReplaceSelection: null, TargetSetExpression: null };

    internal static bool IsCommittedEmptyTargetDraw(ProgramSkillFrame frame, ProgramExecutionPlan plan, int amount) =>
        BoundaryGuYongComposition.IsCommittedEmptyRecipientDraw(frame, plan, amount) ||
        MobileZhugeJinComposition.IsCommittedEmptyHongyuanDraw(frame, plan, amount) ||
        frame.SelectedTargetSeats.Count == 0 && frame.NativeDraw is null && frame.NamedBoundTargetSelection is null && amount > 0 &&
        frame.InstructionIndex >= 2 && frame.InstructionIndex <= plan.Instructions.Count &&
        plan.BindingId == (frame.TriggerId ?? frame.ActivationId) &&
        plan.Instructions[frame.InstructionIndex - 1] is
            { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.SelectedTargets,
                NumberExpression: null, SourceBind: null, ResultBind: null } draw &&
        (draw.AmountExpression is not null ? ProgramExpressionAmounts.IssuedAmount(frame) == amount : draw.Amount == amount) &&
        // The preceding selection was validated and committed by the ordinary
        // answer path on this same cursor. An unselected/default empty list is
        // not sufficient to turn an arbitrary multi-recipient draw into a no-op.
        (IsOptionalRecipientSelection(plan.Instructions[frame.InstructionIndex - 2], draw.Condition) ||
         AllowsOptionalRecoveryDraw(plan.Instructions, frame.InstructionIndex - 1));

    public SkillProgramStepOutcome BeginOperationProgramDraw(ProgramSkillFrame frame,
        int recipientSeat, int requestedCount, CardMoveReason reason)
    {
        if (frames.Top is not ProgramSkillFrame active || active.Id != frame.Id ||
            active.NativeDraw is not null || !queries.IsValidSeat(recipientSeat) || requestedCount < 0 ||
            active.InstructionIndex < 1)
            throw new InvalidOperationException("A native operation cannot issue an unowned or duplicate draw request.");
        var plan = queries.ResolvePlan(active);
        var operation = plan.Instructions[active.InstructionIndex - 1].Op;
        if (!queries.HasOperationReturn(operation))
            throw new InvalidOperationException("The native draw producer has no typed return handler.");
        frames.ReplaceTop(active with { NativeDraw = new NativeDrawProducerReceipt(active.InstructionIndex,
            requestedCount, null, SkillProgramCardSetVisibility.Private, reason)
            { Recipients = [recipientSeat], ReturnKind = NativeDrawAttemptReturnKind.ProgramOperation, Operation = operation } });
        ContinueProgramNativeDraw(frame.Id);
        // The operation's exact return handler owns its following stage even
        // when both the request decision and draw complete synchronously.
        return SkillProgramStepOutcome.AwaitChild;
    }

    internal static NativeDrawProducerReceipt? PendingOperationDraw(ProgramSkillFrame frame,
        SkillProgramEffectOp operation, CardMoveReason reason) =>
        frame.NativeDraw is { ReturnKind: NativeDrawAttemptReturnKind.ProgramOperation, Recipients: [_], RecipientIndex: 0 } paid &&
        paid.InstructionIndex == frame.InstructionIndex && paid.Operation == operation && paid.Reason == reason ? paid : null;

    internal static bool MatchesOperationAttempt(ProgramSkillFrame parent, NativeDrawAttemptFrame attempt,
        SkillProgramEffectOp operation, CardMoveReason reason) =>
        PendingOperationDraw(parent, operation, reason) is not null &&
        RuntimeSkills.RuntimeRules_Core_NativeDrawAttempts.MatchesIssuedAttempt(parent, attempt);

    internal static NativeDrawOutcome? CompletedOperationDraw(ProgramSkillFrame frame, int instructionIndex,
        SkillProgramEffectOp operation, CardMoveReason reason) => frame.NativeOperationDrawReturns
        .LastOrDefault(receipt => receipt.InstructionIndex == instructionIndex && receipt.Operation == operation && receipt.Reason == reason)
        ?.Outcome;

    [ProgramContinuation(ProgramContinuationKind.Resume, 0)]
    internal bool ResumeProgramNativeDraw(long id)
    {
        if (frames.Top is not ProgramSkillFrame { NativeDraw: not null } frame || frame.Id != id)
            return false;
        var yielded = ContinueProgramNativeDraw(id);
        // The cursor may finish synchronously. Its following instruction is still
        // dispatched by the ordinary executor, never by re-running this Draw.
        if (!yielded && frames.Top is ProgramSkillFrame { NativeDraw: null } active && active.Id == id)
            frames.AdvanceProgram(id);
        return true;
    }

    internal bool ContinueProgramNativeDraw(long id)
    {
        while (frames.Top is ProgramSkillFrame { NativeDraw: { } paid } frame && frame.Id == id)
        {
            if (paid.ActiveAttemptId is not null && !paid.AttemptReturned)
                throw new InvalidOperationException("A draw producer resumed before its exact request child returned.");
            if (paid.RecipientIndex >= paid.Recipients.Count)
            { frames.ReplaceTop(frame with { NativeDraw = null }); return false; }
            var seat = paid.Recipients[paid.RecipientIndex];
            if (!paid.RecipientApplied)
            {
                if (!paid.AttemptReturned && attempts.TryBegin(frame)) return true;
                if (queries.IsLiushiClearDraw(frame) && (!queries.IsAlive(frame.OwnerSeat) ||
                    !queries.CanInvokeProgramSkill(frame)))
                {
                    frames.ReplaceTop(frame with { NativeDraw = null });
                    operations.CancelBinding(frames.ActiveProgram(id), "摸牌付款前斩腕来源已失效。");
                    return true;
                }
                // Ordinary DrawCards still returns only actual DrawPile materials.
                // A replacement's obtained entities are intentionally excluded.
                var before = frame.FixedRecipient is null ? 0 : queries.PairBenefitSequence;
                var materialBefore = queries.MovementSequence;
                IReadOnlyList<int> drawn = Array.AsReadOnly(Array.Empty<int>());
                var divertedMaterialCount = 0;
                if (paid.Replacement is null && queries.IsAlive(seat) && queries.Winner == Winner.None &&
                    queries.CanApplyPrepDiscardImmediateDraw(frame))
                {
                    // Read the original instruction again after any draw-replacement window.
                    // Nested draws have their own cursor and never inherit its pile direction.
                    var fromBottom = paid.ReturnKind == NativeDrawAttemptReturnKind.ProgramInstruction &&
                        queries.ResolvePlan(frame).GetPausedInstruction(paid.InstructionIndex).Effect.FromBottom;
                    if (paid.ReturnKind == NativeDrawAttemptReturnKind.ProgramOperation || fromBottom)
                    {
                        var result = physicalDraws.DrawCardsWithResult(participants.At(seat), paid.RequestedCount, true, paid.Reason, fromBottom);
                        drawn = result.ActualDrawIds;
                        divertedMaterialCount = result.DivertedMaterialCount;
                    }
                    else
                        drawn = operations.DrawCards(seat, paid.RequestedCount, true, paid.Reason);
                }
                if (paid.ReturnKind == NativeDrawAttemptReturnKind.ProgramOperation)
                {
                    var outcome = new NativeDrawOutcome(seat, paid.RequestedCount, paid.ActiveAttemptId,
                        materialBefore, queries.MovementSequence, paid.Replacement)
                    { ActualDrawIds = drawn, DivertedPhysicalMaterialCount = divertedMaterialCount };
                    var active = frames.ActiveProgram(id);
                    frames.ReplaceTop(frame = active with
                    {
                        NativeDraw = null,
                        NativeOperationDrawReturns = active.NativeOperationDrawReturns
                            .Where(returned => returned.InstructionIndex == paid.InstructionIndex).Append(
                            new(paid.InstructionIndex, paid.Operation!.Value, paid.Reason, outcome)).ToArray()
                    });
                    operations.ReturnOperation(paid.Operation!.Value, frame, outcome);
                    return true;
                }
                operations.CaptureLiushiPayment(frame, paid.RequestedCount, materialBefore, queries.MovementSequence,
                    drawn.Count, paid.ActiveAttemptId, paid.Replacement is not null);
                frame = frames.ActiveProgram(id);
                frames.ReplaceTop(frame = frame with
                {
                    NativeDraw = paid = paid with { RecipientApplied = true },
                    InstructionDelivery = new(paid.InstructionIndex, SkillProgramEffectOp.Draw)
                });
                operations.CompleteDrawCards(id, seat, paid.ResultBind, paid.Visibility, paid.Reason, before, drawn);
                frame = frames.ActiveProgram(id);
            }
            // A recipient's observers finish before the next actual attempt.
            if (operations.BeginRecoveryReplacement(id) ||
                operations.BeginCharacterStateWindow(id) ||
                operations.BeginHpChangedWindow(id) ||
                operations.BeginCardsMovedWindow(id) || operations.BeginSkillsChangedWindow(id)) return true;
            frame = frames.ActiveProgram(id);
            var next = paid.RecipientIndex + 1;
            frames.ReplaceTop(frame with { NativeDraw = paid with { RecipientIndex = next,
                RequestedCount = paid.AssignedDraws is { } assigned && next < assigned.Count
                    ? assigned[next].Count : paid.RequestedCount,
                ActiveAttemptId = null, AttemptReturned = false, Replacement = null, RecipientApplied = false } });
        }
        return true;
    }
}
