using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class ResolveTuishengDescriptor : ProgramOwnerChoiceDescriptor<ResolveTuishengDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveTuisheng;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualRound);
    // The following native recovery already prices the missing HP. Save a
    // once-per-game reset at full HP instead of spending it on the first turn.
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(-1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindows([SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, SkillProgramTriggerWindow.DyingEntering])];
}

internal sealed record TuishengReset(int Round, IReadOnlyList<CardKind> PreviousNames);

public sealed partial record ProgramSkillFrame
{
    internal TuishengReset? TuishengReset { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Tuisheng(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramTurnQueries turn, IProgramTurnWindowEntryFacts rounds,
    ICardZoneQueries zones, IProgramBoundCardMovementOperations moves, IProgramMovementWindows windows,
    IMatchRandomSource random, ILucunPile pile) : IProgramFrameOperation<ResolveTuishengDescriptor>
{
    private const string Skill = "mou:tuisheng", Store = "tuisheng-store", Gain = "tuisheng-gain";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveTuisheng;

    [ProgramCatalogValidation(924910)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not [
                { Id: "preparation", Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
                  TurnOwnerScope: SkillProgramTurnOwnerScope.Own },
                { Id: "dying", Window: SkillProgramTriggerWindow.DyingEntering }
            ] || program.Triggers.Any(t => t is not
                { Subject: SkillProgramTriggerSubject.Owner, Optional: true, IsSkillInvocation: true,
                  UsageScope: SkillUsageScope.Game, UsageLimit: 1, NamedUsageGroup: "tuisheng",
                  MarkerCost: null, DynamicUsageLimit: null, RequiredPolarity: null, ChoiceGroup: null,
                  Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  Effects: [
                      { Op: Op, Target: SkillProgramEffectTarget.Owner, Condition.Kind: SkillProgramConditionKind.Always },
                      { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                        NumberExpression: null, AmountExpression: null, Condition.Kind: SkillProgramConditionKind.Always }
                  ] }))
            throw new InvalidOperationException($"{path}: Tuisheng must share one game use and recover one HP after either choice.");
    }

    private bool Current(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, InstructionIndex: 1, WindowContext: { } context } ||
            frames.Top?.Id != frame.Id || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            context.OwnerSeat != frame.OwnerSeat || !players.At(frame.OwnerSeat).IsAlive) return false;
        return (frame.TriggerId, context.Window) switch
        {
            ("preparation", SkillProgramTriggerWindow.TurnStartBeforeNormalFlow) => turn.TurnOwnerSeat == frame.OwnerSeat,
            ("dying", SkillProgramTriggerWindow.DyingEntering) =>
                frames.ParentOf(frame.Id) is ProgramLifecycleTriggerWindowFrame
                    { Continuation: ProgramLifecycleContinuation.ResumeDyingEntry, ResumeDyingFrameId: { } dyingId } parent &&
                frames.ParentOf(parent.Id) is DyingFrame dying && dying.Id == dyingId && dying.VictimSeat == frame.OwnerSeat,
            _ => false
        };
    }

    private static PromptChoice Choice(long id, string action, string label) =>
        new(new($"{action}.{id}"), label, [], [], new Dictionary<string, string> { ["program-action"] = action });

    private IEnumerable<PromptChoice> Options(ProgramSkillFrame frame, TuishengReset reset)
    {
        if (pile.CanStore(frame.OwnerSeat))
            yield return Choice(frame.Id, Store, "将所有手牌置为“赂”");
        yield return Choice(frame.Id, Gain, $"随机从弃牌堆获得{reset.Round}张重置前【赂存】使用过牌名的牌");
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame) || frame.TuishengReset is not null)
            throw new InvalidOperationException("Tuisheng requires its original Preparation or dying-entry window.");
        var owner = players.At(frame.OwnerSeat);
        // Only the names are reset. The current round's category uses stay spent.
        var reset = new TuishengReset(rounds.RoundNumber, Array.AsReadOnly(owner.LucunNames.ToArray()));
        frames.ReplaceTop(frame with { TuishengReset = reset });
        owner.LucunNames = [];
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "已重置【赂存】的牌名。选择一项，然后回复1点体力。",
            [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = Options(frame, reset).ToArray(),
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt) =>
        prompt.Choices.Single(c => c.Parameters["program-action"] == Gain);

    [ProgramAnswer(Store, Gain)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { TuishengReset: { } reset } frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || reset.Round != rounds.RoundNumber ||
            players.At(frame.OwnerSeat).LucunNames.Count != 0 || supplied.Cards.Count != 0 || supplied.Targets.Count != 0 ||
            Options(frame, reset).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            choice.Parameters["program-action"] != supplied.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("Tuisheng requires the owner's original reset and a current branch.");

        prompts.Clear();
        var before = zones.Count(CardLocation.Hand(frame.OwnerSeat));
        var sequence = moves.Sequence;
        ProgramStageRuntime.Issue(frames, frame with
        {
            TuishengReset = null, PendingMovementContinuation = new(frame.OwnerSeat, before, null)
        }, active =>
        {
            if (choice.Parameters["program-action"] == Store) pile.PutHand(active);
            else GainFromDiscard(active.OwnerSeat, reset);
        });
        if (moves.Sequence > sequence && windows.Begin(frame.Id, frame.OwnerSeat)) return;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }

    private void GainFromDiscard(int owner, TuishengReset reset)
    {
        if (reset.PreviousNames.Count == 0 || reset.Round <= 0) return;
        var cards = zones.CardsAt(CardLocation.DiscardPile)
            .Where(card => reset.PreviousNames.Contains(CoreGameEngineAlternativeViewAsCostsRuntime.ProgramBasicCardName(card.Kind)))
            .ToArray();
        if (cards.Length == 0) return;
        // The choice is random over distinct physical cards, including repeated names.
        if (cards.Length > reset.Round)
        {
            for (var i = 0; i < reset.Round; ++i)
            {
                var j = i + random.Next(cards.Length - i);
                (cards[i], cards[j]) = (cards[j], cards[i]);
            }
            cards = cards[..reset.Round];
        }
        moves.MoveCards(cards, CardLocation.DiscardPile, CardLocation.Hand(owner),
            new("skill-program.mou:tuisheng.gain"), disclosure: CardMovementDisclosure.FaceUp);
    }
}
