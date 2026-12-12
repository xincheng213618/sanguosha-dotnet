using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class ResolveZelieDescriptor : ProgramOwnerChoiceDescriptor<ResolveZelieDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveZelie;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectTargets,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeLogicalDiscard |
        ProgramTrackedFact.NativeDrawInvocation | ProgramTrackedFact.ActualTurnReturn);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsMoved)];
}

internal sealed record ZelieFieldLoss(int Index, int Seat, bool ClanMember);

public sealed partial record CardMovementBatchContext
{
    [JsonIgnore]
    internal IReadOnlyList<ZelieFieldLoss>? ZelieFieldLosses { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Zelie(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramTriggerQueries triggers, IProgramContentQueries content, IMatchParticipantStateAccess players,
    IProgramTurnQueries turn, ICardZoneQueries zones, IKernelContentRegistryAccess registry) : IProgramFrameOperation<ResolveZelieDescriptor>
{
    internal const int Order = 924820;
    internal const string Skill = "clan:zelie", Binding = "last-field";
    private const string Target = "zelie-target";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveZelie;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.CardsMoved, Subject: SkillProgramTriggerSubject.Owner,
               SourceZones: [CardZoneKind.Equipment, CardZoneKind.Judgment], MovementOccurrence: SkillProgramMovementOccurrence.PerOwnerBatch,
               Optional: true, IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: null,
               DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Zelie requires a single optional last-field departure.");
    }

    // Wu commandery Lu kinship follows the person, including other editions, independently of faction.
    private bool Member(GeneralDefinition general) => registry._contentRegistry.Generals.GetValueOrDefault(general.Id) is
        { CharacterId: "character:lu-xun" or "character:lu-kang" or "character:lu-ji" or "character:lu-kai" or
            "character:lu-jing" or "character:lu-yu-sheng" or "character:lu-tan" } or
        // This legacy definition has its character id only in the outer module metadata.
        { CharacterId: null, Id: "classic:lu-xun" };

    // Freeze both field zones at the end of the atomic move. A later child may refill either zone.
    [ProgramPipelineHook(ProgramPipelinePhase.CompleteMovementBatch, Order)]
    internal CardMovementBatchContext Capture(CardMovementBatchBuilder _, CardMovementBatchContext batch)
    {
        if (!content.HasTriggerOperation(Op) || batch.TurnNumber < 1) return batch;
        List<ZelieFieldLoss>? losses = null;
        for (var index = batch.Movements.Count - 1; index >= 0; --index)
        {
            var move = batch.Movements[index];
            if (move.From is not { Zone: CardZoneKind.Equipment or CardZoneKind.Judgment, OwnerSeat: { } seat } ||
                move.From == move.To || losses?.Any(item => item.Seat == seat) == true ||
                zones.Count(CardLocation.Equipment(seat)) != 0 || zones.Count(CardLocation.Judgment(seat)) != 0) continue;
            var player = players.At(seat);
            if (!player.IsAlive) continue;
            var member = player.GeneralSelected && Member(player.General) ||
                player.SecondaryGeneralSelected && player.SecondaryGeneral is { } secondary && Member(secondary);
            (losses ??= []).Add(new(index, seat, member));
        }
        if (losses is null) return batch;
        losses.Reverse();
        return batch with { ZelieFieldLosses = losses.AsReadOnly() };
    }

    private static bool IsLoss(ProgramTriggerCandidate candidate) => candidate.SkillId == Skill && candidate.BindingId == Binding;

    [ProgramPipelineHook(ProgramPipelinePhase.ExcludeOrdinaryMovementCandidate, Order)]
    internal bool ExcludeOrdinary(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger) => IsLoss(candidate);

    [ProgramPipelineHook(ProgramPipelinePhase.CollectMovementCandidates, Order)]
    internal void Collect(CardMovementBatchContext batch, List<ProgramTriggerCandidate> candidates)
    {
        if (batch.ZelieFieldLosses is not { } losses) return;
        foreach (var loss in losses)
        foreach (var owner in players.Players.Where(p => p.IsAlive && (p.Seat == loss.Seat || loss.ClanMember)))
        foreach (var candidate in triggers.CollectProgramTriggerCandidates(owner.Seat, SkillProgramTriggerWindow.CardsMoved))
            if (IsLoss(candidate)) candidates.Add(candidate with { OccurrenceIndex = loss.Index });
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CreateMovementContext, Order)]
    internal ProgramSkillWindowContext? Context(CardsMovedTriggerWindowFrame window, ProgramTriggerCandidate candidate)
    {
        if (!IsLoss(candidate)) return null;
        var index = candidate.OccurrenceIndex;
        return new(SkillProgramTriggerWindow.CardsMoved, window.Id, candidate.OwnerSeat,
            SourceSeat: window.Batch.Movements[index].From.OwnerSeat, TargetSeat: candidate.OwnerSeat,
            OccurrenceIndex: index, Facts: triggers.CaptureProgramTriggerFacts(candidate.OwnerSeat)
                with { MovedCardCount = 1, MovementTiming = window.Batch.MovementTiming },
            MovementBatch: window.Batch, MovementIndex: index);
    }

    private static bool Original(CardMovementBatchContext batch, int index, int source, int owner) =>
        (uint)index < (uint)batch.Movements.Count && batch.Movements[index].From.OwnerSeat == source &&
        batch.ZelieFieldLosses?.Any(loss => loss.Index == index && loss.Seat == source &&
            (loss.ClanMember || source == owner)) == true;

    [ProgramTriggerProof(ProgramTriggerProofPhase.MovementOwner, Order, ProgramTriggerProofMatch.Decision)]
    internal bool? Prove(MovementTriggerProofRequest request)
    {
        var candidate = request.Candidate;
        if (!IsLoss(candidate)) return null;
        return request.Context is { MovementIndex: { } index, SourceSeat: { } source } context &&
            index == candidate.OccurrenceIndex && context.OccurrenceIndex == index && context.TargetSeat == candidate.OwnerSeat &&
            frames.Find(context.ParentFrameId) is CardsMovedTriggerWindowFrame parent && parent.Batch == request.Batch &&
            parent.Candidates.ElementAtOrDefault(parent.CandidateIndex) == candidate &&
            Original(request.Batch, index, source, candidate.OwnerSeat);
    }

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1, WindowContext:
            { SourceSeat: { } source, MovementIndex: { } index, MovementBatch: { } batch } context } &&
        frames.ParentOf(frame.Id) is CardsMovedTriggerWindowFrame parent && parent.Id == context.ParentFrameId &&
        parent.Batch == batch && batch.TurnNumber == turn.TurnNumber && Original(batch, index, source, frame.OwnerSeat) &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    private PromptChoice[] Options(ProgramSkillFrame frame) => players.Players.Where(p => p.IsAlive)
        .Select(p => new PromptChoice(new(FormattableString.Invariant($"{Target}.{frame.Id}.{p.Seat}")), p.Name,
            [], [p.Seat], new Dictionary<string, string> { ["program-action"] = Target })).ToArray();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame)) throw new InvalidOperationException("Zelie lost the original field departure.");
        var options = Options(frame);
        if (options.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择一名角色，本回合其下次摸牌或弃牌后再执行一次，数量为一张。",
            [], options.Select(c => c.Targets.Single()).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderByDescending(c => c.Targets.Single() == frame.OwnerSeat).First();

    [ProgramAnswer(Target)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Zelie needs one living player from the original offer.");
        prompts.Clear();
        var recipient = players.At(choice.Targets.Single());
        recipient.ZelieGrants.Add(new(frame.Id, turn.TurnNumber, new(Skill, Binding, frame.OwnerSeat, frame.SkillInstanceId)));
        frames.AdvanceProgram(frame.Id);
    }
}
