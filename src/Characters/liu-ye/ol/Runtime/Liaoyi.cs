using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeSkills;

namespace CardGame.Core;

[ProgramRuntimeModule]
[ProgramPassiveFactRequirements(Skill, ProgramTrackedFact.ActualCardUseHistory)]
internal sealed class Liaoyi(IProgramRuntimeFrames frames, IProgramRuntimeEvents events,
    IProgramTurnQueries turn, IActualCardUseHistoryQueries history, IKernelSkillRuntimeStateAccess state)
{
    private const string Skill = "ol:liaoyi", Trigger = "first-target", Choice = "liaoyi";
    private const int Order = 924355;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill) return;
        if (program.Activations.Count != 0 || program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not [
            { Id: Trigger, Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Target, OnlyDesignatedCardTargets: true,
                Optional: true, IsSkillInvocation: true, UsageScope: null, UsageLimit: null, MarkerCost: null,
                CardKinds.Count: 0, CardCategories.Count: 0,
                Condition.Kind: SkillProgramTriggerConditionKind.Always, Effects: [
                    { Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner, ChooserRef: null,
                        ResultBind: Choice, Options: [{ Id: "draw" }, { Id: "nullify" }] },
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner,
                        Amount: 1, AwaitMovementTriggers: true,
                        Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: Choice, OptionId: "draw" } },
                    { Op: SkillProgramEffectOp.NullifyCurrentCardEffect, Target: SkillProgramEffectTarget.Owner,
                        Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: Choice, OptionId: "nullify" } }
                ] }])
            throw new InvalidOperationException($"{path}: Liaoyi requires a designated target's optional draw or own-effect nullification.");
    }

    private static string Usage(int actor) => FormattableString.Invariant($"actor-{actor}");

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, SkillProgramEffectOp.NullifyCurrentCardEffect)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) => gate.SkillId != Skill ||
        gate.Trigger.Id == Trigger && FirstTarget(gate.OwnerSeat, gate.Context);

    private bool FirstTarget(int owner, ProgramSkillWindowContext context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, CardUse: { } use,
                HistoryPoint: { } point } || use.EventTargetSeat != owner || use.ActorSeat != turn.TurnOwnerSeat ||
            point.ActualTurn != turn.TurnNumber || point.TurnOwnerSeat != use.ActorSeat ||
            state._skillRuntimeState.GetUsage(owner, Skill, Usage(use.ActorSeat), SkillUsageScope.Game) != 0)
            return false;

        // Count declarations independently from invocation. Declining spends the
        // first opportunity of this actual turn, without spending the game limit.
        foreach (var fact in history.ReadCardUseFacts(point, CardUseHistoryView.Finalizations))
        {
            if (fact.Type != CardActionType.Use || fact.ActorSeat != use.ActorSeat || fact.ActionId is not { } id)
                continue;
            if (ActualCardUseTargets.WasPrincipalTarget(history, fact, owner))
                return id == use.CardActionId;
        }
        return false;
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, Order)]
    internal void RecordChoice(ProgramOptionChosenEvent chosen)
    {
        if (chosen.SkillId != Skill) return;
        if (chosen.BindingId != Trigger || chosen.ResultBind != Choice || chosen.OptionId is not ("draw" or "nullify") ||
            frames.Top is not ProgramSkillFrame { SkillId: Skill, TriggerId: Trigger, InstructionIndex: 1,
                WindowContext: { CardUse: { } use } context,
                ChoiceBindings: [{ Name: Choice } result] } frame || frame.Id != chosen.FrameId ||
            chosen.OwnerSeat != frame.OwnerSeat || chosen.ChooserSeat != frame.OwnerSeat ||
            result.ChooserSeat != frame.OwnerSeat || result.OptionId != chosen.OptionId || !FirstTarget(frame.OwnerSeat, context))
            throw new InvalidOperationException("Liaoyi lost its original user, first target or accepted choice.");

        var key = Usage(use.ActorSeat);
        if (!state._skillRuntimeState.TryConsumeUsage(frame.OwnerSeat, Skill, key, SkillUsageScope.Game, 1))
            throw new InvalidOperationException("Liaoyi has already been used against this actor.");
        events.AdvanceFact(new SkillUsageConsumedEvent(frame.OwnerSeat, Skill, key, SkillUsageScope.Game, 1));
    }

    [ProgramAiChoice(SkillProgramEffectOp.ChooseOption, SkillId = Skill)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var kind = frame.WindowContext!.CardUse!.EffectiveKind;
        var prevent = CoreNativeCardClassificationsRuntime.IsSlashCard(kind) ||
            RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(kind) ||
            CoreNativeCardClassificationsRuntime.IsDelayedCard(kind) ||
            kind is CardKind.Dismantlement or CardKind.Snatch or CardKind.BorrowedSword;
        return prompt.Choices.Single(c => c.Parameters["option-id"] == (prevent ? "nullify" : "draw"));
    }
}
