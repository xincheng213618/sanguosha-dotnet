using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveJinlanDescriptor : ProgramOwnerChoiceDescriptor<ResolveJinlanDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveJinlan;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];

    [ProgramCatalogValidation(925410)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp op = SkillProgramEffectOp.ResolveJinlan;
        if (program.Id != Jinlan.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == op))) return;
        if (program.Id != Jinlan.Skill || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not
            [{ Id: "trace", Window: SkillProgramTriggerWindow.CardUseCompleted, Optional: true,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
               SingleActionInstance: true, IsSkillInvocation: true, SourceSkillId: null, SourceViewAsId: null,
               CardKinds.Count: 0, CardCategories.Count: 0, RequireNoCardConversion: null, MarkerCost: null,
               UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Jinlan requires an optional traversal after each completed use.");
    }
}

internal enum JinlanStep { Apply, Drawing, DrawChildren, RecoveryChildren }
internal sealed record JinlanResolution(PeiXiuJourney Journey, PeiXiuRoute Route, int Index = 0,
    JinlanStep Step = JinlanStep.Apply);

public sealed partial record ProgramSkillFrame
{
    internal JinlanResolution? Jinlan { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Jinlan(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramTurnQueries turn, CoreMatchLogEntries log,
    IProgramOperationDraws draws, CoreGameEngineProgramLifecycleEntries lifecycle, IProgramChildWindows children,
    ICoreMatchOutcomeWinnerAccess outcome, CoreGameEngineNationalSkillsEntries skills, IPeiXiuMapOpening opening,
    IProgramHealthChildQueries health, IProgramHealthChildOperations observers, IProgramRuntimePrompts prompts)
    : IProgramFrameOperation<ResolveJinlanDescriptor>
{
    internal const string Skill = "ol:jinlan";
    private const int Order = 925410;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveJinlan;
    private static CardMoveReason DrawReason => new("skill-program.ol:jinlan.draw");

    private (PeiXiuJourney Journey, PeiXiuRoute Route, Suit Suit)? Trace(CharacterState owner, ProgramSkillWindowContext? context)
    {
        if (!owner.IsAlive || turn.TurnOwnerSeat != owner.Seat || turn.TurnOwnerTurn != turn.TurnNumber ||
            owner.PeiXiuJourney is not { } journey ||
            journey.Turn != turn.TurnNumber || context is not { Window: SkillProgramTriggerWindow.CardUseCompleted,
                CardUse: { } use } || context.OwnerSeat != owner.Seat || use.ActorSeat != owner.Seat ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Action: { } action } window ||
            action.ActionId != use.CardActionId || action.ActorSeat != owner.Seat || action.EffectiveKind != use.EffectiveKind ||
            action.Type == CardActionType.Response && window.CompletedResponseReturn is not { IsCommitted: false } ||
            (action.EffectiveSuit ?? use.PublicSuit) is not { } suit || suit == Suit.None)
            return null;
        return journey.Map.Trace(journey.Position, journey.Visited, suit) is { } route ? (journey, route, suit) : null;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Trace(gate.Owner, gate.WindowContext) is not null;

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: "trace", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.CardUseCompleted } context } &&
        frame.OwnerSeat == context.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var owner = players.At(frame.OwnerSeat);
        if (!Current(frame) || frame.Jinlan is not null || Trace(owner, frame.WindowContext) is not { } state)
            throw new InvalidOperationException("Jinlan requires a completed suited use and an open road on the current map.");

        // A draw or recovery observer may itself use a card. Publish the new position and
        // all lit cities first, and settle only this traversal's rewards on its own cursor.
        var (journey, route, suit) = state;
        owner.PeiXiuJourney = journey with { Position = route.End, Visited = route.Visited };
        var cities = route.NewCities.Count == 0 ? "" : $"，点亮{string.Join("、", route.NewCities.Select(Describe))}";
        log.AddLog("SkillTriggered", $"{owner.Name} 的【尽览】在{journey.Map.Name}按{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(suit)}" +
            $"从第 {journey.Position} 格{Direction(suit)}，最终停在第 {route.End} 格{cities}。", owner.Seat);
        if (route.NewCities.Count == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame = frame with { Jinlan = new(journey, route) });
        return Settle(frame);
    }

    internal static string Direction(Suit suit) => suit switch
    {
        Suit.Spade => "向东", Suit.Heart => "向西", Suit.Club => "向南", Suit.Diamond => "向北",
        _ => throw new ArgumentOutOfRangeException(nameof(suit))
    };

    internal static string Describe(PeiXiuCity city) => city.Effect switch
    {
        PeiXiuEffect.Draw => $"{city.Name}（摸 {city.Amount} 张牌）",
        PeiXiuEffect.Recover => $"{city.Name}（回复 {city.Amount} 点体力）",
        PeiXiuEffect.Move => $"{city.Name}（{Direction(city.Direction)}至多 {city.Amount} 格）",
        _ => throw new ArgumentOutOfRangeException(nameof(city))
    };

    private SkillProgramStepOutcome Settle(ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        var state = frame.Jinlan!;
        while (true)
        {
            if (state.Step is JinlanStep.DrawChildren or JinlanStep.RecoveryChildren)
            {
                var movement = state.Step == JinlanStep.DrawChildren;
                if (movement && frame.PendingMovementContinuation?.SubjectSeat != owner.Seat)
                    throw new InvalidOperationException("Jinlan lost the city draw recipient.");
                if (children.Begin(frame.Id, movement ? PostEventContinuation.AwaitedProgramMovement : PostEventContinuation.Program))
                    return SkillProgramStepOutcome.AwaitChild;
                frame = frames.ActiveProgram(frame.Id);
                if (movement) frame = frame with { PendingMovementContinuation = null };
                state = state with { Index = state.Index + 1, Step = JinlanStep.Apply };
                frames.ReplaceTop(frame = frame with { Jinlan = state });
            }
            if (state.Step != JinlanStep.Apply || state.Index < 0 || state.Index > state.Route.NewCities.Count)
                throw new InvalidOperationException("Jinlan lost its ordered city cursor.");
            if (state.Index == state.Route.NewCities.Count || !owner.IsAlive || outcome._winner != Winner.None)
                break;

            var city = state.Route.NewCities[state.Index];
            if (city.Effect == PeiXiuEffect.Draw)
            {
                frames.ReplaceTop(frame = frame with { Jinlan = state with { Step = JinlanStep.Drawing } });
                return draws.BeginOperationProgramDraw(frame, owner.Seat, city.Amount, DrawReason);
            }
            if (city.Effect == PeiXiuEffect.Recover && owner.HasHpValue && owner.Hp < owner.MaxHp)
            {
                state = state with { Step = JinlanStep.RecoveryChildren };
                frames.ReplaceTop(frame with { Jinlan = state });
                lifecycle.RecoverProgramTargetTo(frame.Id, owner.Seat, owner.Seat,
                    SkillProgramNumberExpression.IntegerConstant, owner.Hp + city.Amount, true);
                frame = frames.ActiveProgram(frame.Id);
                continue;
            }
            // The atlas already applied any direction changes while tracing the route.
            state = state with { Index = state.Index + 1 };
        }

        frames.ReplaceTop(frame = frame with { Jinlan = null });
        return state.Route.Complete && owner.IsAlive && outcome._winner == Winner.None &&
            turn.TurnOwnerSeat == owner.Seat && turn.TurnOwnerTurn == turn.TurnNumber && turn.TurnNumber == state.Journey.Turn &&
            owner.PeiXiuJourney is { Visited: PeiXiuMap.AllCities } current && current.Turn == state.Journey.Turn &&
            current.Number == state.Journey.Number && current.Map == state.Journey.Map &&
            skills.HasRuntimeSkill(owner, Maozhu.Skill)
            ? opening.Open(frame) : SkillProgramStepOutcome.Continue;
    }

    [ProgramNativeDrawReturn(Op)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (!Current(frame) || frame.Jinlan is not { Step: JinlanStep.Drawing } state || frame.NativeDraw is not null ||
            frame.PendingMovementContinuation is not null || draw.RecipientSeat != frame.OwnerSeat ||
            state.Route.NewCities[state.Index] is not { Effect: PeiXiuEffect.Draw } city || draw.RequestedCount != city.Amount ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, DrawReason) != draw)
            throw new InvalidOperationException("Jinlan requires the original city draw.");
        frames.ReplaceTop(frame with { Jinlan = state with { Step = JinlanStep.DrawChildren },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Jinlan: { } } frame || frame.Id != id) return false;
        if (!Current(frame)) throw new InvalidOperationException("Jinlan lost its completed use window.");
        if (Settle(frame) == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.Jinlan?.Step == JinlanStep.DrawChildren && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Jinlan is not null && Current(frame);

    private ProgramSkillFrame? RecoveryRoot() => frames.OfType<ProgramSkillFrame>().LastOrDefault(frame =>
        frame.Jinlan?.Step == JinlanStep.RecoveryChildren && Current(frame) &&
        frames.ChildOf(frame.Id) is { } child && health.ProgramRecoveryChild(frame, child) &&
        health.PaidObserverSuffix(frame.Id));

    [ProgramDyingProof(ProgramDyingProofPhase.Runtime, Order)]
    internal bool OwnsDying()
    {
        if (health.ActiveDying is not { } dying || RecoveryRoot() is not { } root) return false;
        for (ResolutionFrame? cursor = dying; cursor is not null; cursor = frames.ParentOf(cursor.Id))
            if (cursor.Id == root.Id) return true;
        return false;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterResponseHealth, Order)]
    internal bool AdvanceHealthChildren() => prompts.Current is null && RecoveryRoot() is not null && observers.AdvanceObserverSubtree();
}
