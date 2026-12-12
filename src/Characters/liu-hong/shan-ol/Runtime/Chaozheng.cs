using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveChaozhengDescriptor : ProgramOwnerChoiceDescriptor<ResolveChaozhengDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveChaozheng;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(4));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.PublicCardRevealHistory);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting)];

    [ProgramCatalogValidation(925100)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp op = SkillProgramEffectOp.ResolveChaozheng;
        if (program.Id != Chaozheng.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == op))) return;
        if (program.Id != Chaozheng.Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers is not [{ Query: SkillRuleQuery.DiscussionVotes, Operation: SkillRuleOperation.Add, Value: 1 }] ||
            program.Triggers is not [{ Id: "discuss", Window: SkillProgramTriggerWindow.PlayPhaseStarting,
                Subject: SkillProgramTriggerSubject.Owner, Optional: true, IsSkillInvocation: true,
                Condition.Kind: SkillProgramTriggerConditionKind.Always, UsageScope: null,
                Effects: [{ Op: op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Chaozheng requires the owner's Play opening and a second vote.");
    }
}

internal enum ChaozhengStep { Commit, Reveal, Apply, Health, Draw, DrawChildren }
internal sealed record ChaozhengResolution(DiscussionBallot Ballot, ChaozhengStep Step,
    IReadOnlyList<int> Recipients, int DrawCount = 0, int Index = 0);

public sealed partial record ProgramSkillFrame
{
    internal ChaozhengResolution? Chaozheng { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Chaozheng(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IHandDiscussion discussions, IPublicHandRevealWindows reveals,
    IProgramOperationDraws draws, IProgramChildWindows children, ICoreMatchOutcomeWinnerAccess outcome,
    CoreGameEngineTableOrderEntries order, CoreGameEngineProgramLifecycleEntries lifecycle,
    CoreGameEnginePrepPoisonOutcomesEntries losses, IProgramHealthChildQueries health, IProgramHealthChildOperations observers,
    CoreNativeCardAppearanceEntries appearance) : IProgramFrameOperation<ResolveChaozhengDescriptor>
{
    internal const string Skill = "shan:chaozheng";
    private const string Choose = "chaozheng-opinion";
    private const int Order = 925100;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveChaozheng;
    private static CardMoveReason Reward => new("skill-program.shan:chaozheng.draw");

    private DiscussionBallot Participants(int owner) => discussions.Start(owner, players.Players.Select(p => p.Seat));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, Op)]
    internal bool Available(ProgramTriggerLegalityContext gate) =>
        Participants(gate.OwnerSeat).Participants is [var first, _, ..] && first == gate.OwnerSeat;

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: "discuss", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting } context } &&
        context.OwnerSeat == frame.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var ballot = Participants(frame.OwnerSeat);
        if (!Current(frame) || frame.Chaozheng is not null || ballot.Participants is not [var first, _, ..] ||
            first != frame.OwnerSeat)
            throw new InvalidOperationException("Chaozheng needs its own Play opening and at least one other participant.");
        var state = new ChaozhengResolution(ballot, ChaozhengStep.Commit, []);
        frames.ReplaceTop(frame = frame with { Chaozheng = state });
        Publish(frame, ballot);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, DiscussionBallot ballot) =>
        discussions.Choices(ballot).Select(card => new PromptChoice(
            new(FormattableString.Invariant($"{Choose}.{frame.Id}.{ballot.CurrentSeat}.{card.Id}")),
            $"展示【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(
                appearance.EffectiveSuit(players.At(ballot.CurrentSeat), card))}{card.RankText}", [card.Id], [],
            new Dictionary<string, string> { ["program-action"] = Choose })).ToArray();

    private void Publish(ProgramSkillFrame frame, DiscussionBallot ballot)
    {
        var choices = Choices(frame, ballot);
        if (choices.Length == 0) throw new InvalidOperationException("A discussion participant lost their hand.");
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, ballot.CurrentSeat,
            "选择一张手牌作为议事意见。所有人选定后同时展示。", choices.Select(c => c.Cards.Single()).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(ballot.CurrentSeat).IsHuman);
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Ai(PendingDecision decision, ProgramSkillFrame frame)
    {
        var ballot = frame.Chaozheng!.Ballot;
        var player = players.At(decision.PlayerSeat);
        // Use only this seat's hand. Other seats have an incentive to avoid the black outcome.
        var preferRed = decision.PlayerSeat != frame.OwnerSeat || player.Hp < player.MaxHp;
        var cards = discussions.Choices(ballot).ToDictionary(card => card.Id);
        return decision.Choices.OrderByDescending(choice =>
            (appearance.EffectiveSuit(player, cards[choice.Cards.Single()]) is Suit.Diamond or Suit.Heart) == preferRed)
            .ThenBy(choice => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[choice.Cards.Single()], player)).First();
    }

    [ProgramAnswer(Choose)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Chaozheng: { Step: ChaozhengStep.Commit } state } frame ||
            !Current(frame) || state.Ballot.Complete ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } decision ||
            decision.PlayerSeat != state.Ballot.CurrentSeat || supplied.Targets.Count != 0 ||
            supplied.Parameters.GetValueOrDefault("program-action") != Choose ||
            Choices(frame, state.Ballot).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards))
            throw new InvalidOperationException("Chaozheng requires the current participant's private selection.");
        var ballot = discussions.Commit(state.Ballot, decision.PlayerSeat, choice.Cards.Single());
        prompts.Clear();
        if (!ballot.Complete)
        {
            frames.ReplaceTop(frame = frame with { Chaozheng = state with { Ballot = ballot } });
            Publish(frame, ballot);
            return;
        }

        var owner = frame.OwnerSeat;
        var color = ballot.Opinions.Single(o => o.Seat == owner).Red;
        var count = color is null ? 0 : Math.Min(2, ballot.Opinions.Count(o => o.Red == color));
        int[] recipients = ballot.Result switch
        {
            true => ballot.Opinions.Where(o => o.Red == true).Select(o => o.Seat).ToArray(),
            false => players.Players.Where(p => p.Seat != owner && p.IsAlive)
                .OrderBy(p => order.RelativeTableOrder(owner, p.Seat)).Select(p => p.Seat).ToArray(),
            null => []
        };
        var resolved = new ChaozhengResolution(ballot, ChaozhengStep.Reveal, Array.AsReadOnly(recipients), count);
        frames.ReplaceTop(frame = frame with { Chaozheng = resolved });
        discussions.Reveal(frame, ballot);
        if (!reveals.Begin(frame.Id, PublicHandRevealReturnKind.Program)) Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Chaozheng: { } } frame || frame.Id != id) return false;
        if (!Current(frame)) throw new InvalidOperationException("Chaozheng lost its opening window.");
        while (true)
        {
            var state = frame.Chaozheng!;
            if (state.Step == ChaozhengStep.Commit)
            {
                if (prompts.Current is null) Publish(frame, state.Ballot);
                return true;
            }
            if (!state.Ballot.Complete || state.Index > state.Recipients.Count)
                throw new InvalidOperationException("Chaozheng requires a completed discussion and a current cursor.");
            if (state.Step == ChaozhengStep.Draw) return frame.NativeDraw is not null;
            if (state.Step == ChaozhengStep.DrawChildren)
            {
                if (frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat)
                    throw new InvalidOperationException("Chaozheng lost the draw recipient.");
                if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
                return Finish(frames.ActiveProgram(id) with { PendingMovementContinuation = null });
            }
            if (state.Step is ChaozhengStep.Reveal or ChaozhengStep.Health)
            {
                if (children.Begin(id, PostEventContinuation.Program)) return true;
                frame = frames.ActiveProgram(id);
                state = state with { Step = ChaozhengStep.Apply, Index = state.Index + (state.Step == ChaozhengStep.Health ? 1 : 0) };
                frames.ReplaceTop(frame = frame with { Chaozheng = state });
            }
            if (outcome._winner != Winner.None) return Finish(frame);
            if (state.Index == state.Recipients.Count)
            {
                if (state.DrawCount == 0 || !players.At(frame.OwnerSeat).IsAlive) return Finish(frame);
                frames.ReplaceTop(frame = frame with { Chaozheng = state with { Step = ChaozhengStep.Draw } });
                draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, state.DrawCount, Reward);
                return true;
            }
            var target = players.At(state.Recipients[state.Index]);
            var paid = state with { Step = ChaozhengStep.Health };
            if (!target.IsAlive || !target.HasHpValue || state.Ballot.Result == true)
            {
                frames.ReplaceTop(frame = frame with { Chaozheng = paid });
                if (target is { IsAlive: true, HasHpValue: true } && target.Hp < target.MaxHp)
                    lifecycle.RecoverProgramTargetTo(id, frame.OwnerSeat, target.Seat,
                        SkillProgramNumberExpression.IntegerConstant, target.Hp + 1, true);
            }
            else
            {
                var result = losses.ApplyProgramHpLoss(id, Skill, target.Seat, 1, (before, after, lost) =>
                {
                    if (lost != 1 || before - after != 1) throw new InvalidOperationException("Unexpected discussion loss.");
                    frames.ReplaceTop(frames.ActiveProgram(id) with { Chaozheng = paid });
                });
                if (result == SkillProgramStepOutcome.AwaitChild) return true;
            }
            frame = frames.ActiveProgram(id);
        }
    }

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (frame.Chaozheng is not { Step: ChaozhengStep.Draw } state || frame.NativeDraw is not null ||
            draw.RequestedCount != state.DrawCount || draw.RecipientSeat != frame.OwnerSeat ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reward) != draw)
            throw new InvalidOperationException("Chaozheng requires its original reward draw.");
        frames.ReplaceTop(frame with { Chaozheng = state with { Step = ChaozhengStep.DrawChildren },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) =>
        frame.Chaozheng?.Step == ChaozhengStep.DrawChildren && Resume(frame.Id);

    private bool Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { Chaozheng = null });
        frames.AdvanceProgram(frame.Id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Chaozheng is { Step: not ChaozhengStep.Commit } && Current(frame);

    private ProgramSkillFrame? ObserverRoot() => frames.OfType<ProgramSkillFrame>().LastOrDefault(frame =>
        frame.Chaozheng is { Step: ChaozhengStep.Health } state && Current(frame) &&
        state.Index < state.Recipients.Count && state.Recipients[state.Index] is var target &&
        frames.ChildOf(frame.Id) switch
        {
            DyingFrame dying => dying.ParentFrameId == frame.Id && dying.VictimSeat == target &&
                dying.KillerSeat is null && dying.Continuation == DyingContinuationKind.ProgramSkill &&
                health.LastPendingLoss(frame.Id, target) is { SourceSeat: null, Amount: 1 },
            HpChangedTriggerWindowFrame hp => ProgramChildWindowRuntime.MatchesHpChangedChild(frame.Id, hp, PostEventContinuation.Program) &&
                hp.Change.TargetSeat == target && health.PaidObserverSuffix(frame.Id),
            RecoveryReplacementFrame replacement => health.ProgramRecoveryChild(frame, replacement),
            _ => false
        });

    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, Order)]
    internal bool OwnsDying()
    {
        if (health.ActiveDying is not { } dying || ObserverRoot() is not { } root) return false;
        for (ResolutionFrame? cursor = dying; cursor is not null; cursor = frames.ParentOf(cursor.Id))
            if (cursor.Id == root.Id) return true;
        return false;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, Order)]
    internal bool AdvanceHealthChildren() => prompts.Current is null && ObserverRoot() is not null && observers.AdvanceObserverSubtree();
}
