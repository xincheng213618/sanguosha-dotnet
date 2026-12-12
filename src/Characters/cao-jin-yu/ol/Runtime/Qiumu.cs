using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveQiumuDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveQiumu;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DyingEntering)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IQiumu>().Begin(frame);

    [ProgramCatalogValidation(924304)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "ol:qiumu" &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveQiumu))) return;
        if (program.Id != "ol:qiumu" ||
            program.BooleanStates is not [{ Id: QiumuRuntime.Black, InitialValue: false, Visibility: SkillProgramStateVisibility.Public,
                ResetScope: SkillProgramStateResetScope.Game, ReacquirePolicy: SkillProgramStateReacquirePolicy.PreserveUntilGameEnd }] ||
            program.Triggers is not [{ Id: "rewrite", Window: SkillProgramTriggerWindow.DyingEntering, Optional: false,
                Subject: SkillProgramTriggerSubject.Any, Condition.Kind: SkillProgramTriggerConditionKind.Always,
                UsageScope: null, Effects: [{ Op: SkillProgramEffectOp.ResolveQiumu, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Qiumu requires its permanent public rewrite and mandatory dying-entry trigger.");
    }
}

internal interface IQiumu : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class QiumuRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess participants, IProgramTurnQueries turn, IActualCardUseHistoryQueries history,
    ICardZoneQueries zones, IProgramBoundCardMovementOperations movement, IProgramMovementWindows windows,
    CoreGameEngineProgramPersistentStateEntries states, CoreGameEngineNationalSkillsEntries skills,
    CoreGameEngineProgramSkillChangesEntries changes, CoreGameEngineProgramLifecycleEntries lifecycle,
    CoreNativeCardAppearanceEntries appearance) : IQiumu
{
    internal const string Black = ShanheXiashengComposition.QiumuBlack;
    private const string Action = "qiumu-rewrite";
    private sealed record Rewrite(string SkillId, string InstanceId, PromptChoice Choice);

    private bool WasTarget(int owner, int victim, bool red)
    {
        var point = new CardUseHistoryPoint(turn.TurnNumber, turn.TurnOwnerSeat, history.CardUseHistoryCursor);
        foreach (var fact in history.ReadCardUseFacts(point, CardUseHistoryView.Finalizations))
        {
            if (fact.ActorSeat != owner || fact.Type != CardActionType.Use || fact.NativeUseId is not { } use ||
                history.FindFinalizedUse(use) is not { } original || original.Action.EffectiveIsRed != red)
                continue;

            // Optional extra targets can be designated after the first finalized window.
            if (fact.PrimaryTargets?.Contains(victim) == true ||
                history.FindLatestAction(original.Action.ActionId) is { } latest &&
                latest.ActorSeat == owner && ActualCardUseTargets.PrincipalTargets(latest).Contains(victim))
                return true;
        }
        return false;
    }

    private IEnumerable<Rewrite> Options(CharacterState owner, string source)
    {
        foreach (var id in new[] { "ol:chunhui", "ol:xiasheng", "ol:qiumu" })
        {
            if (!skills.HasRuntimeSkill(owner, id)) continue;
            var instance = id == "ol:qiumu" ? source : skills.GetRuntimeSkillInstanceId(owner, id);
            if (states.GetProgramBooleanState2(owner.Seat, id, instance, Black)) continue;
            yield return new(id, instance, new(new($"{Action}.{owner.Seat}.{id}.{instance}"),
                $"将【{content.SkillName(id)}】中的“红色”改为“黑色”", [], [],
                new Dictionary<string, string> { ["program-action"] = Action, ["skill"] = id }));
        }
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 924304, SkillProgramEffectOp.ResolveQiumu)]
    internal bool Qualifies(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext is { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: { } victim } &&
        participants.At(victim) is { IsAlive: true, Hp: <= 0 } &&
        WasTarget(gate.OwnerSeat, victim, !states.GetProgramBooleanState2(gate.OwnerSeat, gate.SkillId,
            gate.Candidate.SkillInstanceId, Black)) && Options(gate.Owner, gate.Candidate.SkillInstanceId).Any();

    private CharacterState Victim(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: "ol:qiumu", TriggerId: "rewrite", InstructionIndex: 1,
                WindowContext: { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: { } seat } context } ||
            frames.Top?.Id != frame.Id || frames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame
                { Window: SkillProgramTriggerWindow.DyingEntering, Continuation: ProgramLifecycleContinuation.ResumeDyingEntry } parent ||
            parent.Id != context.ParentFrameId || frames.ParentOf(parent.Id) is not DyingFrame dying ||
            dying.VictimSeat != seat || dying.Id != parent.ResumeDyingFrameId ||
            participants.At(seat) is not { IsAlive: true, Hp: <= 0 } victim || !lifecycle.CanInvokeProgramSkill(frame))
            throw new InvalidOperationException("Qiumu must resolve on the original dying-entry window.");
        return victim;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        var victim = Victim(frame);
        var owner = participants.At(frame.OwnerSeat);
        var choices = Options(owner, frame.SkillInstanceId).Select(item => item.Choice).ToArray();
        if (choices.Length == 0) throw new InvalidOperationException("Qiumu has no remaining rewrite.");
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"秋暮：{victim.Name}进入濒死状态，选择一项技能改色。", [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), Choices = choices, TargetSeat = victim.Seat,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer(Action)]
    internal void RewriteSkill(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat ||
            choice.Cards.Count != 0 || choice.Targets.Count != 0 ||
            Options(participants.At(frame.OwnerSeat), frame.SkillInstanceId).SingleOrDefault(item =>
                item.Choice.Id == choice.Id && item.SkillId == choice.Parameters.GetValueOrDefault("skill")) is not { } rewrite)
            throw new InvalidOperationException("Qiumu requires one unchanged skill of the original owner.");
        var victim = Victim(frame);
        prompts.Clear();
        changes.SetProgramBooleanState2(frame, rewrite.SkillId, rewrite.InstanceId, Black, true);

        var hand = CardLocation.Hand(victim.Seat);
        var cards = zones.CardsAt(hand).Where(card => appearance.EffectiveSuit(victim, card, hand) is Suit.Spade or Suit.Club)
            .ToArray();
        if (victim.Seat != frame.OwnerSeat && cards.Length > 0)
        {
            var before = zones.Count(hand);
            movement.MoveCards(cards, hand, CardLocation.Hand(frame.OwnerSeat), new("skill-program.ol:qiumu.obtain"),
                disclosure: CardMovementDisclosure.FaceDown);
            frames.ReplaceTop(frames.ActiveProgram(frame.Id) with
            {
                PendingMovementContinuation = new(victim.Seat, before, null)
            });
            if (windows.Begin(frame.Id, victim.Seat)) return;
            frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        }
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveQiumu)]
    internal PromptChoice Choose(PendingDecision prompt) =>
        prompt.Choices.FirstOrDefault(choice => choice.Parameters["skill"] == "ol:xiasheng") ?? prompt.Choices[0];
}
