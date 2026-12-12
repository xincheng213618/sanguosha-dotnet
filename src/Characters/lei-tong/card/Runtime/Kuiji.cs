using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    internal int? KuijiPlacedCard { get; init; }
}

[ProgramSelectionModule(ProgramSelectionStage.CardSuit, 926800, SkillProgramEffectOp.PlaceSelfSupplyShortage)]
internal sealed class KuijiSuit : IProgramSelectionSuitProvider
{
    public Suit GetSuit(ProgramSelectionContext context, Card card, IProgramSelectionQueries queries) =>
        queries.Get<IProgramSelectionCardState>().EffectiveSuit(context.OwnerSeat, card);
}

internal sealed class PlaceSelfSupplyShortageDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.PlaceSelfSupplyShortage;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move,
        static (_, context) => context.PublicControlValue(-1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new ConsumeSelectedCards(1)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<PlaceSelfSupplyShortageDescriptor>>().Begin(frame);
}

internal sealed class ChooseKuijiTargetDescriptor : ProgramOwnerChoiceDescriptor<ChooseKuijiTargetDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseKuijiTarget;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(9));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [new SelectSingleTarget()];
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Kuiji(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramTargetFacts teams,
    ICoreMatchDefinitionModeDefinitionAccess mode, CoreActualTurnsEntries turns,
    ICoreJudgmentEffectiveCardsJudgmentEffectiveCardKindsAccess judgments,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements,
    IProgramRuntimeEvents events, CoreGameEngineSkillProgramsEntries damage)
    : IProgramFrameOperation<PlaceSelfSupplyShortageDescriptor>, IProgramFrameOperation<ChooseKuijiTargetDescriptor>
{
    private const string Skill = "card:kuiji", Action = "kuiji-target";
    private const SkillProgramEffectOp Place = SkillProgramEffectOp.PlaceSelfSupplyShortage;
    private const SkillProgramEffectOp Select = SkillProgramEffectOp.ChooseKuijiTarget;

    [ProgramCatalogValidation(926800)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Place or Select)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Place or Select))) return;
        if (program.Id != Skill || program.Activations is not
            [{ Id: "place", MinCards: 1, MaxCards: 1, MinTargets: 0, MaxTargets: 0,
               SourceZones: [CardZoneKind.Hand], CardCategories: [SkillProgramCardCategory.Basic],
               CardSuits: [Suit.Spade, Suit.Club], CardKinds.Count: 0, UsesPerPhase: 1, UsesPerGame: null, UsesPerTurn: null,
               Condition.Kind: SkillProgramConditionKind.Always,
               Effects: [{ Op: Place }, { Op: SkillProgramEffectOp.Draw, Amount: 1, Target: SkillProgramEffectTarget.Owner,
                   AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always }, { Op: Select }] }] ||
            program.Triggers is not
            [{ Id: "rescue", Window: SkillProgramTriggerWindow.DyingEntering, Subject: SkillProgramTriggerSubject.Any,
               Optional: true, UsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Select }, { Op: SkillProgramEffectOp.Recover, Target: SkillProgramEffectTarget.SelectedTarget,
                   Amount: 1, Condition.Kind: SkillProgramConditionKind.Always }] }])
            throw new InvalidOperationException($"{path}: Kuiji needs an actual self-placement, one draw and its own dying entry.");
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeCardCount, 926800, Place)]
    internal bool CanPlace(CharacterState owner) => owner.IsAlive && !owner.JudgmentAreaAbolished &&
        !turns.HasJudgmentEffectiveCard(owner, CardKind.SupplyShortage);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 926800)]
    internal bool Paid(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, ActivationId: "place", TriggerId: null, InstructionIndex: >= 1 and <= 3,
            SelectedCardIds: [var material], KuijiPlacedCard: { } placed } &&
        material == placed && frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    SkillProgramStepOutcome IProgramFrameOperation<PlaceSelfSupplyShortageDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "place", InstructionIndex: 1,
                SelectedCardIds: [var id], SelectedTargetSeats.Count: 0, KuijiPlacedCard: null } || !CanPlace(players.At(frame.OwnerSeat)) ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            cards.Hand(frame.OwnerSeat).SingleOrDefault(c => c.Id == id) is not { } card ||
            !CoreGameEngineProgramCardPaymentsRuntime.MatchesSkillProgramCardCategory(card.Kind, SkillProgramCardCategory.Basic) ||
            cards.EffectiveSuit(frame.OwnerSeat, card) is not (Suit.Spade or Suit.Club))
            throw new InvalidOperationException("Kuiji must place one black basic hand card into an available judgment area.");

        var judgment = CardLocation.Judgment(frame.OwnerSeat);
        moves.Move(card, CardLocation.Hand(frame.OwnerSeat), judgment, new("skill-program.card:kuiji.place"));
        if (cards.Location(id) != judgment)
            throw new InvalidOperationException("Kuiji did not deliver its material to the judgment area.");
        judgments._judgmentEffectiveCardKinds[id] = CardKind.SupplyShortage;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { KuijiPlacedCard = id });
        events.AdvanceFact(new DelayedCardPlacedEvent(frame.Id, id, CardKind.SupplyShortage, frame.OwnerSeat, frame.OwnerSeat));
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }

    // Link the dying window directly to the selected victim and the actual damage from this activation.
    private int? Victim(ProgramSkillWindowContext? context, int owner, string instance)
    {
        if (context is not { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: { } victim } ||
            frames.Find(context.ParentFrameId) is not ProgramLifecycleTriggerWindowFrame
                { Continuation: ProgramLifecycleContinuation.ResumeDyingEntry, ResumeDyingFrameId: { } dyingId } window ||
            window.OwnerSeat != victim || frames.ParentOf(window.Id) is not DyingFrame { DamageFrameId: { } damageId } dying ||
            dying.Id != dyingId || dying.VictimSeat != victim ||
            frames.ParentOf(dying.Id) is not DamageFrame { IsVirtual: false, Amount: > 0 } hit ||
            hit.Id != damageId || hit.TargetSeat != victim || hit.SourceSeat != owner ||
            frames.Find(hit.ParentFrameId) is not ProgramSkillFrame { SkillId: Skill, ActivationId: "place",
                InstructionIndex: 3, SelectedTargetSeats: [var chosen], AttackAttempt.DamageWasApplied: true } use ||
            chosen != victim || use.OwnerSeat != owner || use.SkillInstanceId != instance || !Paid(use))
            return null;
        return victim;
    }

    private int[] Targets(int owner, int? victim)
    {
        var identity = mode._modeDefinition.ModeKind == ContentModeKind.Identity;
        var living = players.Players.Where(p => p.IsAlive && p.HasHpValue);
        if (victim is null)
        {
            var group = living.Where(p => identity || teams.PublicTeamEnemy(owner, p)).ToArray();
            int? highest = group.Max(p => (int?)p.Hp);
            return group.Where(p => p.Seat != owner && p.Hp == highest).Select(p => p.Seat).ToArray();
        }

        var allies = living.Where(p => p.Seat != victim && (identity ? p.Hp < p.MaxHp :
            p.Seat == owner || teams.SamePublicTeam(players.At(owner), p))).ToArray();
        int? lowest = allies.Min(p => (int?)p.Hp);
        return allies.Where(p => p.Hp == lowest && p.Hp < p.MaxHp).Select(p => p.Seat).ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 926801, Select)]
    internal bool CanRescue(ProgramTriggerLegalityContext gate) =>
        Victim(gate.WindowContext, gate.OwnerSeat, gate.Candidate.SkillInstanceId) is { } victim &&
        Targets(gate.OwnerSeat, victim).Length > 0;

    private PromptChoice[] Options(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame.SkillId != Skill || !players.At(frame.OwnerSeat).IsAlive ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || frame.SelectedTargetSeats.Count != 0)
            throw new InvalidOperationException("Kuiji lost its original target choice.");
        int? victim = frame switch
        {
            { ActivationId: "place", TriggerId: null, InstructionIndex: 3 } when Paid(frame) => null,
            { TriggerId: "rescue", InstructionIndex: 1, WindowContext: { } context }
                when frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
                     Victim(context, frame.OwnerSeat, frame.SkillInstanceId) is { } seat => seat,
            _ => throw new InvalidOperationException("Kuiji needs its paid placement or a matching dying-entry window.")
        };
        var targets = Targets(frame.OwnerSeat, victim);
        if (targets.Length == 0) return [];
        var choices = targets.Select(seat => new PromptChoice(new($"{Action}.{frame.Id}.{seat}"), players.At(seat).Name, [],
            [seat], new Dictionary<string, string> { ["program-action"] = Action })).ToList();
        if (victim is null) choices.Add(new(new($"{Action}.{frame.Id}.pass"), "不造成伤害", [], [],
            new Dictionary<string, string> { ["program-action"] = Action }));
        return choices.ToArray();
    }

    SkillProgramStepOutcome IProgramFrameOperation<ChooseKuijiTargetDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var choices = Options(frame);
        if (choices.Length == 0 && frame.ActivationId == "place") return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(frame.SkillId);
        var text = frame.TriggerId == "rescue" ? "选择一名体力值最小的角色回复1点体力。" : "可以选择一名体力值最大的其他角色，对其造成2点伤害。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text, [],
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, text)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Select)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderByDescending(c => c.Targets.Count == 0 ? 0 :
            (c.Targets[0] == frame.OwnerSeat || teams.SamePublicTeam(players.At(frame.OwnerSeat), players.At(c.Targets[0]))) ==
                (frame.TriggerId == "rescue") ? 1 : -1).First();

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } option || supplied.Cards.Count != 0 ||
            !option.Targets.SequenceEqual(supplied.Targets) || !option.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Kuiji requires a current highest-HP opponent or lowest-HP beneficiary.");
        prompts.Clear();
        if (option.Targets.Count != 0)
        {
            frames.ReplaceTop(frame = frame with { SelectedTargetSeats = Array.AsReadOnly(option.Targets.ToArray()) });
            if (frame.ActivationId == "place")
            {
                damage.BeginProgramSkillDamage(frame, option.Targets.Single(), 2);
                return;
            }
        }
        frames.AdvanceProgram(frame.Id);
    }
}
