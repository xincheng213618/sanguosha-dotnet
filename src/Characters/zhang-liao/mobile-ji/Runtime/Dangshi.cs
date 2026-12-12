using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveDangshiDescriptor : ProgramOwnerChoiceDescriptor<ResolveDangshiDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveDangshi;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(7));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.ActualRound | ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
}

internal enum DangshiStep { Target, Branch, Cards, Moving, Damage }
internal sealed record DangshiChoice(long ActionId, DangshiStep Step, int Count, int? Target, IReadOnlyList<int> Selected);

public sealed partial record ProgramSkillFrame
{
    internal DangshiChoice? Dangshi { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Dangshi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTriggerUsageQuery usage,
    IMobileJiAlliance alliance, ICardZoneQueries zones, CoreGameEngineProgramCardPaymentsEntries payments,
    INativeLogicalDiscardOperations discards, IProgramChildWindows children, CoreGameEngineSkillProgramsEntries damage)
    : IProgramFrameOperation<ResolveDangshiDescriptor>
{
    private const int Order = 924680;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveDangshi;
    private const string Skill = "mobile:dangshi", Binding = "after-damage-card";
    private const string Target = "dangshi-target", Discard = "dangshi-discard", Hit = "dangshi-damage", Card = "dangshi-card";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.CardUseCompleted,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true, IncludeResponseUses: false,
               IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: null, DynamicUsageLimit: null,
               CardCategories.Count: 0, CardKinds.Count: 0, RequireNoCardConversion: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Dangshi requires an optional completed use by the actor.");
    }

    // The completion window retains the final designations, including targets that
    // Dodged or took no damage. Never infer them from the damage participants.
    private IEnumerable<int> Targets(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Action: { } action } ||
            action.ActionId != use.CardActionId || action.Type != CardActionType.Use ||
            action.ActorSeat != owner || use.ActorSeat != owner || use.EffectiveKind != action.EffectiveKind ||
            !ChangeParticipantMarkerDescriptor.IsDamageCard(action.EffectiveKind)) return [];
        return ActualCardUseTargets.PrincipalTargets(action).Where(seat => players.At(seat).IsAlive);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Targets(gate.OwnerSeat, gate.Context).Any();

    // The seat choosing the option owns the round entry, regardless of which
    // Dangshi issued it. A later death or a skill loss does not erase the choice.
    private int Cost(int owner) => alliance.Active(owner, MobileJiGeneral.LiDian) ? 3 :
        Math.Max(1, players.Players.Sum(p => usage.GetUsage(p.Seat, Skill, Discard, SkillUsageScope.Round)));

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1, Dangshi: null,
                WindowContext.CardUse: { } use } || frames.ParentOf(frame.Id)?.Id != frame.WindowContext.ParentFrameId)
            throw new InvalidOperationException("Dangshi lost its completed damage card.");
        var state = new DangshiChoice(use.CardActionId, DangshiStep.Target, Cost(frame.OwnerSeat), null, []);
        var options = Options(frame, state);
        if (options.Length == 0) return SkillProgramStepOutcome.Continue;
        Offer(frame, state, options);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private IReadOnlyList<PromptChoice> Payments(ProgramSkillFrame frame, int seat, DangshiChoice state) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, seat, seat, [CardZoneKind.Hand, CardZoneKind.Equipment],
            OwnedCardMoveIntent.Discard, canSelect: (_, card) => !state.Selected.Contains(card.Id));

    private PromptChoice[] Options(ProgramSkillFrame frame, DangshiChoice state)
    {
        PromptChoice Option(string action, string label, int target) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{target}")), label, [], [target],
                new Dictionary<string, string> { ["program-action"] = action });
        var targets = Targets(frame.OwnerSeat, frame.WindowContext);
        if (state.Step == DangshiStep.Target)
            return targets.Select(s => Option(Target, players.At(s).Name, s)).ToArray();
        if (state.Target is not { } seat || !targets.Contains(seat)) return [];
        var available = Payments(frame, seat, state);
        if (state.Step == DangshiStep.Branch)
        {
            var hit = Option(Hit, $"受到{players.At(frame.OwnerSeat).Name}造成的1点伤害", seat);
            return available.Count >= state.Count ? [Option(Discard, $"弃置{state.Count}张牌", seat), hit] : [hit];
        }
        if (state.Step != DangshiStep.Cards || state.Selected.Count >= state.Count ||
            available.Count + state.Selected.Count < state.Count) return [];
        return available.Select(c => c with
        {
            Id = new(FormattableString.Invariant($"{Card}.{state.Selected.Count}.{c.Id.Value}")),
            Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Card }
        }).ToArray();
    }

    private void Offer(ProgramSkillFrame frame, DangshiChoice state, PromptChoice[] options)
    {
        var chooser = state.Target ?? frame.OwnerSeat;
        var skill = content.Skill(Skill);
        var message = state.Step switch
        {
            DangshiStep.Target => $"选择此牌指定的一名目标，令其弃置{state.Count}张牌或受到1点伤害。",
            DangshiStep.Branch => $"弃置{state.Count}张牌，或受到{players.At(frame.OwnerSeat).Name}造成的1点伤害。",
            _ => $"请选择要弃置的牌（已选{state.Selected.Count}张，共需{state.Count}张）。"
        };
        frames.ReplaceTop(frame with { Dangshi = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, message,
            options.SelectMany(c => c.Cards).ToArray(), options.SelectMany(c => c.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, TargetSeat = state.Target, Choices = options,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(chooser).IsHuman);
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var state = frame.Dangshi!;
        if (state.Step == DangshiStep.Target)
            return prompt.Choices.OrderBy(c => c.Targets.Single() == frame.OwnerSeat)
                .ThenBy(c => players.At(c.Targets.Single()).Hp).First();
        var seat = state.Target!.Value;
        var player = players.At(seat);
        if (state.Step == DangshiStep.Branch)
        {
            var branch = state.Count <= 2 || player.Hp <= 1 ? Discard : Hit;
            return prompt.Choices.Single(c => c.Parameters["program-action"] == branch);
        }
        var cards = zones.CardsAt(CardLocation.Hand(seat)).Concat(zones.CardsAt(CardLocation.Equipment(seat)))
            .ToDictionary(c => c.Id);
        return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[c.Cards.Single()], player)).First();
    }

    [ProgramAnswer(Target, Discard, Hit, Card)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, TriggerId: Binding, Dangshi: { } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != (state.Target ?? frame.OwnerSeat) || prompt.TargetSeat != state.Target ||
            frame.WindowContext?.CardUse?.CardActionId != state.ActionId ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Dangshi requires its original target, branch or payment.");
        prompts.Clear();
        if (state.Step == DangshiStep.Target)
        {
            state = state with { Step = DangshiStep.Branch, Target = choice.Targets.Single() };
            var branches = Options(frame, state);
            if (branches is [var only] && only.Parameters["program-action"] == Hit) Deal(frame, state);
            else Offer(frame, state, branches);
            return;
        }

        var seat = state.Target!.Value;
        if (state.Step == DangshiStep.Branch)
        {
            if (choice.Parameters["program-action"] == Hit)
            {
                Deal(frame, state);
                return;
            }
            if (!usage.TryConsumeUsage(seat, Skill, Discard, SkillUsageScope.Round, int.MaxValue))
                throw new InvalidOperationException("Dangshi could not record its accepted discard choice.");
            state = state with { Step = DangshiStep.Cards };
        }
        else state = state with { Selected = [.. state.Selected, choice.Cards.Single()] };

        if (state.Selected.Count < state.Count)
        {
            Offer(frame, state, Options(frame, state));
            return;
        }
        ProgramStageRuntime.Issue(frames, frame with
        {
            Dangshi = state with { Step = DangshiStep.Moving },
            PendingMovementContinuation = new(seat, 0, null)
        }, active => discards.MoveProgram(active, seat, state.Selected, ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(Skill)));
        Resume(frame.Id);
    }

    private void Deal(ProgramSkillFrame frame, DangshiChoice state)
    {
        frames.ReplaceTop(frame = frame with { Dangshi = state with { Step = DangshiStep.Damage } });
        damage.BeginProgramSkillDamage(frame, state.Target!.Value, 1);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Dangshi: { } state } frame || frame.Id != id) return false;
        if (state.Step == DangshiStep.Moving)
        {
            if (frame.PendingMovementContinuation?.SubjectSeat != state.Target)
                throw new InvalidOperationException("Dangshi lost its paid discard.");
            if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        }
        else if (state.Step != DangshiStep.Damage) return false;
        else if (frame.AttackAttempt is not null) return true;
        frames.ReplaceTop(frames.ActiveProgram(id) with { Dangshi = null, PendingMovementContinuation = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.Dangshi is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Dangshi is { Step: DangshiStep.Moving or DangshiStep.Damage };
}
