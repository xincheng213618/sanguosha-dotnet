using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveDuanjinDescriptor : ProgramOwnerChoiceDescriptor<ResolveDuanjinDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveDuanjin;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(8));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.ActualCardUseHistory | ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
}

internal sealed record DuanjinResolution(long ActionId, int? Target = null, int? CardId = null,
    bool Claim = false, long? DiscardEntry = null);

public sealed partial record ProgramSkillFrame
{
    internal DuanjinResolution? Duanjin { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Duanjin(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, IActualCardUseHistoryQueries history,
    IProgramTurnQueries turn, ICardZoneQueries zones, ICardZoneEntryQueries entries, IOwnedCardMoveQueries restrictions,
    CoreGameEngineProgramCardPaymentsEntries payments, INativeLogicalDiscardOperations discards,
    IProgramBoundCardMovementOperations moves, IProgramChildWindows children, IMobileJiAlliance alliance)
    : IProgramFrameOperation<ResolveDuanjinDescriptor>
{
    private const string Skill = "mobile:duanjin", Trigger = "after-basic-use";
    private const string ChooseTarget = "duanjin-target", ChooseCard = "duanjin-card";
    private const int Order = 924550;
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveDuanjin;
    private static IReadOnlyList<CardZoneKind> Sources => [CardZoneKind.Hand, CardZoneKind.Equipment];

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Operation)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Operation))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not
            [{ Id: Trigger, Window: SkillProgramTriggerWindow.CardUseCompleted,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true, IncludeResponseUses: true,
               IsSkillInvocation: true, MarkerCost: null, UsageLimit: null, UsageScope: null, DynamicUsageLimit: null,
               CardCategories: [SkillProgramCardCategory.Basic], CardKinds.Count: 0,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Operation, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Duanjin requires an optional completed Basic use by the owner.");
    }

    // The completion cursor keeps later nested declarations out. ActualUses already
    // includes real response uses and omits cards merely played in response.
    private IEnumerable<CharacterState> Targets(int owner, ProgramSkillWindowContext context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use,
                HistoryPoint: { } point } || use.ActorSeat != owner || point.ActualTurn != turn.TurnNumber ||
            !CoreGameEngineProgramCardPaymentsRuntime.MatchesSkillProgramCardCategory(use.EffectiveKind, SkillProgramCardCategory.Basic))
            yield break;
        var used = history.ReadCardUseFacts(point, CardUseHistoryView.ActualUses).Select(f => f.DeclarerSeat).ToHashSet();
        foreach (var other in participants.Players)
        {
            if (!other.IsAlive || other.Seat == owner || !used.Contains(other.Seat)) continue;
            foreach (var zone in Sources)
            {
                var from = new CardLocation(zone, other.Seat);
                if (!zones.CardsAt(from).Any(c => !restrictions.IsForeignEquipmentDiscardPrevented(
                        owner, c, from, OwnedCardMoveIntent.Discard))) continue;
                yield return other;
                break;
            }
        }
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Operation)]
    internal bool HasTarget(ProgramTriggerLegalityContext gate) => Targets(gate.OwnerSeat, gate.Context).Any();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.SkillId != Skill || frame.TriggerId != Trigger || frame.InstructionIndex != 1 ||
            frame.Duanjin is not null || frame.WindowContext?.CardUse is not { } use || use.ActorSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Duanjin lost the completed Basic use.");
        var receipt = new DuanjinResolution(use.CardActionId);
        var targets = Options(frame, receipt);
        if (targets.Length == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { Duanjin = receipt });
        Publish(frame, receipt, targets);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, DuanjinResolution state)
    {
        if (state.Target is not { } other)
            return Targets(frame.OwnerSeat, frame.WindowContext!).Select(target => new PromptChoice(
                new(FormattableString.Invariant($"{ChooseTarget}.{frame.Id}.{target.Seat}")), target.Name,
                [], [target.Seat], new Dictionary<string, string> { ["program-action"] = ChooseTarget })).ToArray();
        if (!Targets(frame.OwnerSeat, frame.WindowContext!).Any(player => player.Seat == other)) return [];
        return payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, other, Sources, OwnedCardMoveIntent.Discard)
            .Select(option => option with
            {
                Id = new($"{ChooseCard}.{option.Id.Value}"),
                Parameters = new Dictionary<string, string>(option.Parameters) { ["program-action"] = ChooseCard }
            }).ToArray();
    }

    private void Publish(ProgramSkillFrame frame, DuanjinResolution state, PromptChoice[] options)
    {
        var skill = content.Skill(Skill);
        var message = state.Target is { } target ? $"选择弃置{participants.At(target).Name}的一张牌。"
            : "选择本回合使用过牌的一名其他角色。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
            options.SelectMany(c => c.Cards).ToArray(), options.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description),
            TargetSeat = state.Target, Choices = options
        }, participants.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => frame.Duanjin?.Target is null
        ? prompt.Choices.OrderByDescending(c => zones.Count(CardLocation.Equipment(c.Targets.Single()))).First()
        : prompt.Choices.OrderByDescending(c => c.Parameters["source-zone"] == nameof(CardZoneKind.Equipment)).First();

    [ProgramAnswer(ChooseTarget, ChooseCard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Duanjin: { CardId: null } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || frame.WindowContext?.CardUse?.CardActionId != state.ActionId ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } selected ||
            !selected.Cards.SequenceEqual(supplied.Cards) || !selected.Targets.SequenceEqual(supplied.Targets) ||
            !selected.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Duanjin requires its original choice and completed use.");
        prompts.Clear();
        if (state.Target is not { } target)
        {
            state = state with { Target = selected.Targets.Single() };
            frames.ReplaceTop(frame = frame with { Duanjin = state });
            var options = Options(frame, state);
            if (options.Length == 0) Finish(frame);
            else Publish(frame, state, options);
            return;
        }

        var from = new CardLocation(Enum.Parse<CardZoneKind>(selected.Parameters["source-zone"]), target);
        var slot = int.Parse(selected.Parameters["slot-index"], CultureInfo.InvariantCulture);
        var card = zones.CardsAt(from)[slot];
        var reason = ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(Skill);
        var paid = state with { CardId = card.Id, Claim = alliance.Active(frame.OwnerSeat, MobileJiGeneral.YueJin) };
        ProgramStageRuntime.Issue(frames, frame with { Duanjin = paid, PendingMovementContinuation = new(target, 0, null) },
            active => discards.MoveProgram(active, active.OwnerSeat, [card.Id], reason, (_, records) =>
            {
                var entry = records.SingleOrDefault(m => m.CardId == card.Id && m.From == from &&
                    m.Reason == reason && m.To == CardLocation.DiscardPile);
                if (entry is null) return;
                var current = frames.ActiveProgram(active.Id);
                frames.Replace(current.Id, current with { Duanjin = paid with { DiscardEntry = entry.Sequence } });
            }));
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Duanjin: { CardId: { } cardId } state } frame || frame.Id != id)
            return false;
        if (state.ActionId != frame.WindowContext?.CardUse?.CardActionId ||
            frame.PendingMovementContinuation is not { } payment ||
            payment.SubjectSeat != state.Target && payment.SubjectSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Duanjin lost its original discard return.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(id);
        if (state.Claim && participants.At(frame.OwnerSeat).IsAlive && state.DiscardEntry is { } sequence &&
            entries.CurrentEntry(CardLocation.DiscardPile, cardId) == sequence)
        {
            var card = zones.CardsAt(CardLocation.DiscardPile).Single(c => c.Id == cardId);
            ProgramStageRuntime.Issue(frames, frame with
            {
                Duanjin = state with { Claim = false }, PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
            }, active => moves.Move(card, CardLocation.DiscardPile, CardLocation.Hand(active.OwnerSeat),
                new("skill-program.mobile:duanjin.obtain"), disclosure: CardMovementDisclosure.FaceUp));
            Resume(id);
            return true;
        }
        Finish(frame);
        return true;
    }

    private void Finish(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame with { Duanjin = null, PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Return(ProgramSkillFrame frame) => frame.Duanjin is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool DrainPaid(ProgramSkillFrame frame) => frame.Duanjin?.CardId is not null;
}
