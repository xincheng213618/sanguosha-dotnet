using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class IssueContestFactionSlashDescriptor : ProgramOwnerChoiceDescriptor<IssueContestFactionSlashDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.IssueContestFactionSlash;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(8));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "condition");
        var condition = reader.Condition();
        if (condition.Kind != SkillProgramConditionKind.PindianWon)
            throw new InvalidOperationException($"{reader.Path}: the Slash requires a won contest.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, condition);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting), new RequireOwnTurnBoundary(),
         new ReadSelectedTarget(), new ReadPindianResult(effect.Condition.SourceBind!)];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shuangren(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    IProgramPindianPolicyQueries contests, ICoreMatchOutcomeWinnerAccess outcome,
    CoreMatchSetupDefinitionsEntries setup, CoreGameEngineProgramTurnPhaseEntries slashes)
    : IProgramFrameOperation<IssueContestFactionSlashDescriptor>
{
    private const string Skill = "card:shuangren", Trigger = "contest", Result = "result", Select = "shuangren-targets";
    private const int Order = 926600;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.IssueContestFactionSlash;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: Trigger, Window: SkillProgramTriggerWindow.PlayPhaseStarting, Subject: SkillProgramTriggerSubject.Owner,
               TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: true, UsageLimit: null,
               Effects: [
                   { Op: SkillProgramEffectOp.SelectTarget, TargetKind: SkillProgramTargetKind.OtherLivingWithHand,
                     Condition.Kind: SkillProgramConditionKind.Always },
                   { Op: SkillProgramEffectOp.StartPindian, OpponentReference.Kind: ProgramParticipantRef.SelectedTarget,
                     ResultBind: Result, Visibility: SkillProgramCardSetVisibility.Public },
                   { Op: SkillProgramEffectOp.GrantTurnCardActionProhibition, CurrentPlayPhase: true,
                     ActionTypes: [CardActionType.Use],
                     CardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash],
                     Condition.Kind: SkillProgramConditionKind.PindianNotWon, Condition.SourceBind: Result },
                   { Op: Op, Condition.SourceBind: Result }
               ] }])
            throw new InvalidOperationException($"{path}: Shuangren requires the original opening contest and its two outcomes.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool CanContest(ProgramTriggerLegalityContext gate) =>
        contests.PindianOpponents(gate.OwnerSeat).Count > 0;

    // The contest names the recipients before issuing a single virtual Slash.
    [ProgramDistanceRule(ProgramDistanceStage.VirtualSlash, Order)]
    internal bool ContestDistance(ProgramSlashDistanceQuery query) =>
        query.Conversion is { SkillId: Skill, BindingId: Trigger } source && source.OwnerSeat == query.Actor.Seat &&
        query.PhysicalCardIds is [];

    // Once the native contest has returned, its result is owed even if its
    // issuing skill was lost during a reveal or a discard child.
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Returned(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: Trigger, InstructionIndex: >= 2 and <= 4,
            WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting } context,
            PindianResultBindings: [{ Name: Result, NativePindianFrameId: > 0 } result] } &&
        result.SourceSeat == frame.OwnerSeat && frame.SelectedTargetSeats.Contains(result.OpponentSeat) &&
        context.SourceSeat == frame.OwnerSeat && context.OwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id) is PlayPhaseStartingBoundaryFrame parent &&
        parent.Id == context.ParentFrameId && parent.OwnerSeat == frame.OwnerSeat &&
        (uint)parent.ItemIndex < (uint)parent.Items.Count && parent.Items[parent.ItemIndex].Candidate is { } candidate &&
        candidate.SkillId == Skill && candidate.BindingId == Trigger && candidate.OwnerSeat == frame.OwnerSeat &&
        candidate.SkillInstanceId == frame.SkillInstanceId && candidate.GameplayHash == frame.GameplayHash &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    private IEnumerable<PromptChoice> Choices(ProgramSkillFrame frame)
    {
        if (!Returned(frame) || frame.InstructionIndex != 4 || !frame.PindianResultBindings[0].SourceWon ||
            frame.SelectedTargetSeats is not [var opponent])
            throw new InvalidOperationException("Shuangren requires its original winning contest and Play opening.");
        if (outcome._winner != Winner.None) yield break;
        var legal = slashes.ProgramVirtualSlashTargets(new(Skill, Trigger, frame.OwnerSeat, frame.SkillInstanceId));
        if (!legal.Contains(opponent)) yield break;
        var faction = setup.GetEffectiveFactionId(players.At(opponent));

        PromptChoice Choice(params int[] targets) => new(new($"{Select}.{frame.Id}.{string.Join("-", targets)}"),
            $"对{string.Join("、", targets.Select(seat => players.At(seat).Name))}使用【杀】", [], targets,
            new Dictionary<string, string> { ["program-action"] = Select });

        yield return Choice(opponent);
        if (faction is null) yield break;
        foreach (var target in legal)
        {
            if (target == opponent || setup.GetEffectiveFactionId(players.At(target)) != faction) continue;
            yield return Choice(opponent, target);
            yield return Choice(target, opponent);
        }
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var choices = Choices(frame).ToArray();
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择拼点对手，可一并选择与其势力相同的一名角色。",
            [], choices.SelectMany(c => c.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => prompt.Choices
        .OrderByDescending(c => c.Targets.Sum(seat => facts.SamePublicTeam(players.At(frame.OwnerSeat), players.At(seat)) ? -1 : 1))
        .ThenBy(c => players.At(c.Targets[0]).Hp).First();

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Choices(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            supplied.Parameters.Count != 1 || supplied.Parameters.GetValueOrDefault("program-action") != Select)
            throw new InvalidOperationException("Shuangren requires the opponent and at most one legal faction partner.");

        prompts.Clear();
        frames.ReplaceTop(frame = frame with { SelectedTargetSeats = Array.AsReadOnly(choice.Targets.ToArray()) });
        if (slashes.BeginProgramVirtualSlash(frame, frame.SelectedTargetSeats) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
