using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

internal sealed class IssueJiuxianDuelDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.IssueJiuxianDuel;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "sourceBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            sourceBind: reader.RequiredIdentifier("sourceBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry(), new ReadCardSet(effect.SourceBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IChenTaiJiuxian>().ChooseDuelTarget(frame);
}

internal interface IChenTaiJiuxian : IProgramRuntimeOperations
{
    SkillProgramStepOutcome ChooseDuelTarget(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ChenTaiJiuxian(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, ICardZoneQueries zones, ICoreMatchOutcomeWinnerAccess outcome,
    IKernelContentRegistryAccess content, INativeProgramDuelUses duels) : IChenTaiJiuxian
{
    private const string Skill = "card:jiuxian";
    private const string Activation = "jiuxian";
    private const string DamageTrigger = "jiuxian-damage";
    private const string Recast = "recast";
    private const string TargetAnswer = "chen-tai-jiuxian-target";
    private const int RecastInstruction = 2, DuelInstruction = 3;
    private const int Order = 87430;

    [ProgramCatalogValidation(Order)]
    internal static void ValidateProgram(string path, SkillProgram program)
    {
        var hasDuel = program.Activations.Any(binding => binding.Effects.Any(effect => effect.Op == SkillProgramEffectOp.IssueJiuxianDuel)) ||
            program.Triggers.Any(binding => binding.Effects.Any(effect => effect.Op == SkillProgramEffectOp.IssueJiuxianDuel));
        if (!hasDuel && program.Id != Skill)
            return;
        if (program.Id != Skill || program.Activations is not
            [{
                Id: Activation, MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0, UsesPerTurn: null, UsesPerPhase: 1,
                Effects:
                [
                    { Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                        NumberExpression: SkillProgramNumberExpression.HandHalfCeiling, ResultBind: Recast } selection,
                    { Op: SkillProgramEffectOp.RecastBoundCards, SourceBind: Recast } recast,
                    { Op: SkillProgramEffectOp.IssueJiuxianDuel, SourceBind: Recast }
                ]
            }] || !selection.Zones.SequenceEqual([CardZoneKind.Hand]) || !RecastBoundCardsDescriptor.IsOptionalUnlimited(recast) ||
            program.Triggers is not
            [{ Id: DamageTrigger, Optional: true, IsSkillInvocation: false, Window: SkillProgramTriggerWindow.AfterDamageApplied,
                Subject: SkillProgramTriggerSubject.DamageSource, DamageOccurrence: SkillProgramDamageOccurrence.PerDamage,
                Effects:
                [
                    { Op: SkillProgramEffectOp.SelectTarget },
                    { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.SelectedTarget, Amount: 1 }
                ]
            }])
            throw new InvalidOperationException($"{path}: Jiuxian requires its original recast, native Duel and damage benefit.");
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, SkillProgramEffectOp.IssueJiuxianDuel)]
    internal bool CanStart(ProgramActivationLegalityContext context) =>
        zones.CardsAt(CardLocation.Hand(context.OwnerSeat)).Count > 0 && LegalDuelTargets(context.OwnerSeat).Length > 0;

    public SkillProgramStepOutcome ChooseDuelTarget(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!IsDuelInstruction(frame) || frame.SelectedTargetSeats.Count != 0 || frame.NativeProgramDuelChild is not null)
            throw new InvalidOperationException("Jiuxian must issue its Duel from the original paid instruction.");
        if (!HasPaidRecast(frame) || outcome._winner != Winner.None || !participants.At(frame.OwnerSeat).IsAlive)
            return SkillProgramStepOutcome.Continue;
        var seats = LegalDuelTargets(frame.OwnerSeat);
        if (seats.Length == 0)
            return SkillProgramStepOutcome.Continue;

        var skill = content._contentRegistry.GetSkill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择这张【决斗】的目标。", [], seats, frame.OwnerSeat)
        {
            PromptId = prompts.NextId(),
            SkillPrompt = new(Skill, skill.Name, "救陷 · 决斗", skill.Description),
            Choices = seats.Select(seat => new PromptChoice(TargetChoiceId(frame.Id, seat),
                $"对{participants.At(seat).Name}使用【决斗】", [], [seat],
                new Dictionary<string, string> { ["program-action"] = TargetAnswer })).ToArray()
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer(TargetAnswer)]
    internal void AnswerDuelTarget(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame frame || !IsDuelInstruction(frame) ||
            prompts.Current?.PlayerSeat != frame.OwnerSeat || !HasPaidRecast(frame) ||
            frame.NativeProgramDuelChild is not null || frame.SelectedTargetSeats.Count != 0 ||
            selected.Targets is not [var target] || selected.Cards.Count != 0 ||
            selected.Id != TargetChoiceId(frame.Id, target) || !LegalDuelTargets(frame.OwnerSeat).Contains(target))
            throw new InvalidOperationException("Jiuxian requires the original paid target choice and a currently legal Duel.");
        prompts.Clear();
        frames.ReplaceTop(frame = frame with { SelectedTargetSeats = Array.AsReadOnly(new[] { target }) });
        duels.Begin(frame, Source(frame), frame.SelectedTargetSeats);
    }

    [ProgramAiChoice(SkillProgramEffectOp.IssueJiuxianDuel)]
    internal PromptChoice ChooseDuelAi(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.Choices.MinBy(choice => zones.CardsAt(CardLocation.Hand(choice.Targets[0])).Count)!;

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool ResumeDuel(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { NativeProgramDuelChild: not null } frame ||
            frame.Id != frameId || !IsDuelInstruction(frame))
            return false;
        if (duels.TakeResult(frame) is not { } returned || returned.SourceSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Jiuxian's paid instruction lost its original Duel return.");
        return false;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepPaidDuel(ProgramSkillFrame frame) => frame is
        { SkillId: Skill, ActivationId: Activation, TriggerId: null, InstructionIndex: RecastInstruction or DuelInstruction } &&
        HasPaidRecast(frame);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainIssuedDuel(ProgramSkillFrame frame) => IsDuelInstruction(frame) && frame.NativeProgramDuelChild is not null;

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeDamageTriggerCandidates, Order)]
    internal void CollectDuelRecovery(GameEngine.IDamageAttempt attack, SkillProgramTriggerWindow window,
        List<DamageTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.AfterDamageApplied)
            return;
        candidates.RemoveAll(candidate => candidate.ProgramId == Skill && candidate.ProgramTriggerId == DamageTrigger);
        if (attack.IsSourceLess || !attack.DamageWasApplied || attack.EffectiveCardKind != CardKind.Duel ||
            FindDuelOwner(attack.ResolutionId, attack.SourceSeat, attack.TargetSeat) is not { } frame)
            return;
        var trigger = content._contentRegistry.GetSkill(Skill).Program!.Triggers.Single(trigger => trigger.Id == DamageTrigger);
        candidates.Add(new(frame.OwnerSeat, $"{DamageTrigger}:{attack.ResolutionId}", trigger.Priority, true,
            Skill, DamageTrigger, frame.SkillInstanceId, frame.GameplayHash) { RetainsIssuedInvocation = true });
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order)]
    internal bool MatchesDuelRecovery(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Skill || gate.Trigger.Id != DamageTrigger)
            return true;
        var context = gate.Context;
        return context is { Window: SkillProgramTriggerWindow.AfterDamageApplied, DamageFrameId: { } damageId, Amount: > 0 } &&
            frames.Find(context.ParentFrameId) is DamageTriggerWindowFrame window && window.ParentFrameId == damageId &&
            window.CandidateIndex >= 0 && window.CandidateIndex < window.Candidates.Count &&
            window.Candidates[window.CandidateIndex].ToProgramCandidate() == gate.Candidate &&
            frames.Find(damageId) is DamageFrame { AppliedHpAfter: not null, IsVirtual: false } damage &&
            damage.SourceSeat == gate.OwnerSeat && context.SourceSeat == damage.SourceSeat &&
            context.TargetSeat == damage.TargetSeat && context.Amount == damage.Amount &&
            FindDuelOwner(damage.ParentFrameId, damage.SourceSeat, damage.TargetSeat) is { } owner &&
            owner.SkillInstanceId == gate.Candidate.SkillInstanceId && owner.GameplayHash == gate.Candidate.GameplayHash;
    }

    private ProgramSkillFrame? FindDuelOwner(long useId, int sourceSeat, int targetSeat) =>
        frames.Find(useId) is CardUseFrame { CardId: 0, CardKind: CardKind.Duel, NativeProgramDuel: { } issuance,
            Action: { Type: CardActionType.Use } action, PhysicalCardIds.Count: 0 } use &&
        use.SourceSeat == sourceSeat && issuance.SourceSeat == sourceSeat &&
        action.EffectiveDesignatedTargetSeats is [var designated] && designated == targetSeat &&
        frames.ParentOf(useId) is ProgramSkillFrame { NativeProgramDuelChild: { Result: null } child } owner &&
        IsDuelInstruction(owner) && owner.OwnerSeat == sourceSeat && owner.Id == issuance.OwnerFrameId &&
        child.UseId == useId && child.SourceSeat == sourceSeat && owner.SelectedTargetSeats is [var selected] && selected == targetSeat &&
        action.ConversionChain is [var source] && source == Source(owner) ? owner : null;

    private int[] LegalDuelTargets(int source) => participants.Players
        .Where(target => target.Seat != source && target.IsAlive && duels.CanIssue(source, [target.Seat]))
        .Select(target => target.Seat).ToArray();

    private static bool HasPaidRecast(ProgramSkillFrame frame) =>
        frame.CardSetBindings.SingleOrDefault(binding => binding.Name == Recast) is { CardIds.Count: > 0 } paid &&
        paid.SourceLocations.All(location => location == CardLocation.Hand(frame.OwnerSeat)) &&
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, RecastInstruction,
            SkillProgramEffectOp.RecastBoundCards, CardMoveReasons.RecastDraw) is { } draw &&
        draw.RecipientSeat == frame.OwnerSeat && draw.RequestedCount == paid.CardIds.Count;

    private static bool IsDuelInstruction(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: Activation, TriggerId: null, InstructionIndex: DuelInstruction };

    private static CardConversionSource Source(ProgramSkillFrame frame) =>
        new(Skill, Activation, frame.OwnerSeat, frame.SkillInstanceId);

    private static ChoiceId TargetChoiceId(long frameId, int seat) =>
        new(FormattableString.Invariant($"{TargetAnswer}:{frameId}:{seat}"));
}
