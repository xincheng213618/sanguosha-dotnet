using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class IssueRecastCardUseDescriptor : ProgramOwnerChoiceDescriptor<IssueRecastCardUseDescriptor>,
    ICountedPlayVirtualSlash
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.IssueRecastCardUse;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(8));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadCardSet(MapQixian.Equipment)];

    public bool CanIssueSlash(ProgramSkillFrame frame) =>
        MapQixian.Paid(frame) && frame.SelectedTargetSeats.Count == 1 && frame.HistoricalTrickResponse is null;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class MapQixian(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    IProgramTurnQueries turn, IProgramPhaseQueries phase, ICoreMatchOutcomeWinnerAccess outcome,
    CoreNativeTargetLegalityEntries legality, CoreGameEngineProgramTurnPhaseEntries slashes,
    IRecordedTrickUses tricks) : IProgramFrameOperation<IssueRecastCardUseDescriptor>
{
    private const string Skill = "ol:map-qixian", Activation = "recast", Select = "map-recast-use";
    internal const string Equipment = "equipment";
    private const int Order = 925720;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.IssueRecastCardUse;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: Activation, MinCards: 1, MaxCards: 1, MinTargets: 0, MaxTargets: 0,
               UsesPerTurn: 1, UsesPerPhase: null, UsesPerGame: null,
               SourceZones: [CardZoneKind.Hand, CardZoneKind.Equipment], CardCategories: [SkillProgramCardCategory.Equipment],
               Condition.Kind: SkillProgramConditionKind.Always,
               Effects: [
                   { Op: SkillProgramEffectOp.CaptureSelectedCards, ResultBind: Equipment },
                   { Op: SkillProgramEffectOp.RecastBoundCards, SourceBind: Equipment, MaximumCards: 0 },
                   { Op: Op, Target: SkillProgramEffectTarget.Owner }
               ] }])
            throw new InvalidOperationException($"{path}: Qixian needs one owned equipment recast before its card use.");
    }

    private static bool Original(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: Activation, TriggerId: null, SelectedCardIds: [var selected] } &&
        frame.CardSetBindings.SingleOrDefault(b => b.Name == Equipment) is
            { CardIds: [var card], SourceLocations: [var location] } && selected == card &&
        location.OwnerSeat == frame.OwnerSeat && location.Zone is CardZoneKind.Hand or CardZoneKind.Equipment;

    private static bool Returned(ProgramSkillFrame frame) =>
        frame is { BoundCardsRecast: null, PendingMovementContinuation: null } && Original(frame) &&
        NativeDrawProducerRuntime.CompletedOperationDraw(frame, 2, SkillProgramEffectOp.RecastBoundCards,
            CardMoveReasons.RecastDraw) is { RequestedCount: 1 } draw && draw.RecipientSeat == frame.OwnerSeat;

    internal static bool Paid(ProgramSkillFrame frame) => frame.InstructionIndex == 3 && Returned(frame);

    // The recast scheduler owns any unfinished cost or draw. Preserve only
    // the permission that remains after it returns to this activation.
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepPaidUse(ProgramSkillFrame frame) =>
        frame.InstructionIndex is 2 or 3 && Returned(frame);

    private IReadOnlyList<int> SlashTargets(CharacterState owner, CardConversionSource? source = null) =>
        legality.GetVirtualSlashTargetSeats(owner, players.Players, physicalSuit: Suit.None,
            physicalCardIds: [], conversionSource: source, countsTowardLimit: true);

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, Op)]
    internal bool CanStart(ProgramActivationLegalityContext gate) =>
        SlashTargets(gate.Owner).Count != 0 || tricks.Options(gate.OwnerSeat, CardKind.Dismantlement).Count != 0;

    // The equipment has already left its zone. Query both native target builders
    // now so a recast weapon or mount cannot provide reach to the resulting use.
    private IEnumerable<(PromptChoice Choice, GameEngine.ProgramOrdinaryTrickUseOption? Trick)> Options(ProgramSkillFrame frame)
    {
        if (!Paid(frame) || frame.HistoricalTrickResponse is not null || frame.SelectedTargetSeats.Count != 0 ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Qixian requires the original completed equipment recast.");
        var owner = players.At(frame.OwnerSeat);
        if (!owner.IsAlive || outcome._winner != Winner.None || turn.CurrentSeat != owner.Seat || phase.Phase != TurnPhase.Play)
            yield break;
        PromptChoice Choice(string id, CardKind kind, string text, IReadOnlyList<int> targets) =>
            new(new($"{Select}.{frame.Id}.{id}"), text, [], targets,
                new Dictionary<string, string> { ["program-action"] = Select, ["kind"] = kind.ToString() });
        foreach (var target in SlashTargets(owner, new(Skill, Activation, owner.Seat, frame.SkillInstanceId)))
            yield return (Choice($"slash.{target}", CardKind.Slash, $"对{players.At(target).Name}使用【杀】", [target]), null);
        foreach (var trick in tricks.Options(owner.Seat, CardKind.Dismantlement))
            yield return (Choice(trick.Id.Value, trick.EffectiveCardKind, trick.Description, trick.TargetSeats), trick);
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var choices = Options(frame).Select(o => o.Choice).ToArray();
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择使用【杀】或【过河拆桥】及其目标。",
            [], choices.SelectMany(c => c.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => prompt.Choices
        .OrderBy(c => facts.SamePublicTeam(players.At(frame.OwnerSeat), players.At(c.Targets[0])))
        .ThenByDescending(c => c.Parameters["kind"] == nameof(CardKind.Slash))
        .ThenBy(c => players.At(c.Targets[0]).Hp).First();

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(o => o.Choice.Id == supplied.Id) is not { Choice: { } choice } option ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Qixian requires the paid activation and its current legal target.");
        prompts.Clear();
        if (option.Trick is { } trick)
        {
            frames.ReplaceTop(frame = frame with { HistoricalTrickResponse = new(trick.EffectiveCardKind) });
            tricks.Issue(frame, trick);
            return;
        }
        frames.ReplaceTop(frame = frame with { SelectedTargetSeats = Array.AsReadOnly(choice.Targets.ToArray()) });
        if (slashes.BeginProgramVirtualSlash(frame, frame.SelectedTargetSeats) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
