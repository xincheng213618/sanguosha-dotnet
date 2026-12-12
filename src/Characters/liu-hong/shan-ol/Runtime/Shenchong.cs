using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class GrantShenchongDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.GrantShenchong;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantSkills,
        static (_, context) => context.PublicControlValue(5));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnStartBeforeNormalFlow),
            new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.OtherLiving)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<GrantShenchongDescriptor>>().Begin(frame);

    [ProgramCatalogValidation(925110)]
    internal static void Validate(IReadOnlyDictionary<string, SkillProgram> programs)
    {
        const SkillProgramEffectOp grant = SkillProgramEffectOp.GrantShenchong, settle = SkillProgramEffectOp.SettleShenchong;
        foreach (var program in programs.Values)
        {
            if (program.Id != Shenchong.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is grant or settle)) &&
                !program.Activations.Any(a => a.Effects.Any(e => e.Op is grant or settle))) continue;
            if (program.Id != Shenchong.Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
                !programs.ContainsKey(Shenchong.Feiyang) || !programs.ContainsKey(Shenchong.Bahu) ||
                program.Triggers is not [
                    { Id: "grant", Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
                      Subject: SkillProgramTriggerSubject.Owner, Optional: true, IsSkillInvocation: true,
                      UsageScope: SkillUsageScope.Game, UsageLimit: 1, DynamicUsageLimit: null, MarkerCost: null,
                      Condition.Kind: SkillProgramTriggerConditionKind.Always,
                      Effects: [
                          { Op: SkillProgramEffectOp.SelectTarget, TargetKind: SkillProgramTargetKind.OtherLiving,
                            Condition.Kind: SkillProgramConditionKind.Always },
                          { Op: grant, Target: SkillProgramEffectTarget.Owner }] },
                    { Id: "return", Window: SkillProgramTriggerWindow.OwnerDied, Subject: SkillProgramTriggerSubject.Owner,
                      Optional: false, IsSkillInvocation: false, UsageLimit: null, MarkerCost: null,
                      Condition.Kind: SkillProgramTriggerConditionKind.Always,
                      Effects: [{ Op: settle, Target: SkillProgramEffectTarget.Owner }] }])
                throw new InvalidOperationException("Shenchong requires its limited grant, both skills and the death return.");
        }
    }
}

internal sealed class SettleShenchongDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SettleShenchong;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.DiscardOwnedZoneCards,
        static (_, _) => { });
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.OwnerDied)];
    public override bool AllowsDeadTarget(in ProgramEffectContinuationContext context) =>
        context.Frame.WindowContext?.Window == SkillProgramTriggerWindow.OwnerDied;
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<SettleShenchongDescriptor>>().Begin(frame);
}

internal sealed record ShenchongGrant(int Recipient, string Instance, string GameplayHash);

public sealed partial class CharacterState
{
    // The promise lasts until the issuer dies, even if either granted skill was already lost.
    internal ShenchongGrant? ShenchongRecipient { get; set; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shenchong(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramTurnQueries turn, IProgramSkillAcquisitions skills,
    CoreGameEngineProgramSkillChangesEntries changes, ICardZoneQueries zones, IOwnedCardMoveQueries moves,
    INativeLogicalDiscardOperations discards, IProgramMovementWindows windows)
    : IProgramFrameOperation<GrantShenchongDescriptor>, IProgramFrameOperation<SettleShenchongDescriptor>
{
    internal const string Skill = "shan:shenchong", Feiyang = "shan:feiyang", Bahu = "shan:bahu";
    private const int Order = 925110;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, SkillProgramEffectOp.GrantShenchong)]
    internal bool MayGrant(ProgramTriggerLegalityContext gate) =>
        turn.TurnOwnerSeat == gate.OwnerSeat && gate.Owner is { IsAlive: true, ShenchongRecipient: null } &&
        players.Players.Any(p => p.IsAlive && p.Seat != gate.OwnerSeat);

    SkillProgramStepOutcome IProgramFrameOperation<GrantShenchongDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "grant", InstructionIndex: 2, SelectedTargetSeats: [var recipient],
                WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || context.OwnerSeat != frame.OwnerSeat ||
            context.SourceSeat != frame.OwnerSeat || turn.TurnOwnerSeat != frame.OwnerSeat ||
            players.At(frame.OwnerSeat) is not { IsAlive: true, ShenchongRecipient: null } owner ||
            recipient == frame.OwnerSeat || !players.At(recipient).IsAlive ||
            content.Skill(Skill).Program?.GameplayHash != frame.GameplayHash)
            throw new InvalidOperationException("Shenchong requires the original Preparation target.");

        owner.ShenchongRecipient = new(recipient, frame.SkillInstanceId, frame.GameplayHash);
        skills.Grant(frame, recipient, [Feiyang, Bahu]);
        return SkillProgramStepOutcome.Continue;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.IncludeTriggerCandidate, Order)]
    internal IReadOnlyList<ProgramTriggerCandidate> Include(CharacterState owner, SkillProgramTriggerWindow window,
        IReadOnlyList<ProgramTriggerCandidate> ordinary)
    {
        if (window != SkillProgramTriggerWindow.OwnerDied ||
            owner.ShenchongRecipient is null && !ordinary.Any(c => c.SkillId == Skill)) return ordinary;
        var candidates = ordinary.Where(c => c.SkillId != Skill || c.BindingId != "return").ToList();
        if (owner.ShenchongRecipient is { } grant)
        {
            var trigger = content.Skill(Skill).Program!.Triggers.Single(t => t.Id == "return");
            candidates.Add(new(owner.Seat, Skill, trigger.Id, grant.Instance, grant.GameplayHash, trigger.Priority));
        }
        return candidates.AsReadOnly();
    }

    private ProgramTriggerCandidate? Current(ProgramSkillWindowContext context) =>
        context.Window == SkillProgramTriggerWindow.OwnerDied &&
        frames.Find(context.ParentFrameId) is ProgramDeathTriggerWindowFrame window &&
        window.OwnerSeat == context.OwnerSeat && window.KillerSeat == context.SourceSeat &&
        context.TargetSeat == window.OwnerSeat && (uint)window.CandidateIndex < (uint)window.Candidates.Count &&
        frames.ParentOf(window.Id) is DeathFrame death && death.Id == window.DeathFrameId &&
        death.VictimSeat == window.OwnerSeat && death.KillerSeat == window.KillerSeat
            ? window.Candidates[window.CandidateIndex] : null;

    [ProgramIssuedTrigger(Order, ProgramIssuedTriggerMatch.Decision)]
    internal bool? Due(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate is not { SkillId: Skill, BindingId: "return" } ? null :
        Current(context) == candidate && context.OwnerSeat == candidate.OwnerSeat &&
        players.At(candidate.OwnerSeat) is { IsAlive: false, ShenchongRecipient: { } grant } &&
        grant.Instance == candidate.SkillInstanceId && grant.GameplayHash == candidate.GameplayHash &&
        content.Skill(Skill).Program?.GameplayHash == grant.GameplayHash;

    SkillProgramStepOutcome IProgramFrameOperation<SettleShenchongDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "return", InstructionIndex: 1, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || Current(context) is not { } candidate ||
            candidate.OwnerSeat != frame.OwnerSeat || candidate.SkillInstanceId != frame.SkillInstanceId ||
            candidate.GameplayHash != frame.GameplayHash || Due(candidate, context) != true ||
            players.At(frame.OwnerSeat).ShenchongRecipient is not { } grant)
            throw new InvalidOperationException("Shenchong requires its original issuer and exact death.");

        players.At(frame.OwnerSeat).ShenchongRecipient = null;
        if (players.At(grant.Recipient).IsAlive)
            changes.IssueSkillState(new(frame.Id, frame.InstructionIndex - 1,
                new(Skill, "return", frame.OwnerSeat, frame.SkillInstanceId)), grant.Recipient,
                new(SkillStateAction.Lose, SkillStateMatch.CharacterSkills));

        if (context.SourceSeat is not { } killer || !players.At(killer).IsAlive)
            return SkillProgramStepOutcome.Continue;
        var hand = CardLocation.Hand(killer);
        var ids = zones.CardsAt(hand)
            .Where(card => !moves.IsSelfHandCategoryDiscardForbidden(killer, card, hand, OwnedCardMoveIntent.Discard) &&
                !moves.IsForeignEquipmentDiscardPrevented(killer, card, hand, OwnedCardMoveIntent.Discard))
            .Select(card => card.Id).ToArray();
        if (ids.Length == 0) return SkillProgramStepOutcome.Continue;
        ProgramStageRuntime.Issue(frames, frame with
        {
            PendingMovementContinuation = new(killer, zones.Count(hand), null)
        }, active => discards.MoveProgram(active, killer, ids, new("skill-program.shan:shenchong.discard")));
        if (windows.Begin(frame.Id, killer)) return SkillProgramStepOutcome.AwaitChild;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        return SkillProgramStepOutcome.Continue;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, TriggerId: "return", InstructionIndex: 1 }) return false;
        if (frame.WindowContext is not { SourceSeat: { } killer } context ||
            frame.PendingMovementContinuation?.SubjectSeat != killer ||
            Current(context) is not { SkillId: Skill, BindingId: "return" } candidate ||
            candidate.OwnerSeat != frame.OwnerSeat || candidate.SkillInstanceId != frame.SkillInstanceId ||
            candidate.GameplayHash != frame.GameplayHash || players.At(frame.OwnerSeat).ShenchongRecipient is not null)
            throw new InvalidOperationException("Shenchong lost the killer's discard return.");
        if (windows.Begin(frame.Id, killer)) return true;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }
}
