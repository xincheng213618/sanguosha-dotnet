using System.Globalization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class DiscardOneFromEachChainedDescriptor : ProgramOwnerChoiceDescriptor<DiscardOneFromEachChainedDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DiscardOneFromEachChained;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectAndMoveOwnedCard,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding), new RequireOwnTurnBoundary()];
}

internal sealed record FenmingSelection(IReadOnlyList<int> Targets, int Index = 0);

public sealed partial record ProgramSkillFrame
{
    internal FenmingSelection? Fenming { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Fenming(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, CoreGameEngineProgramCardPaymentsEntries payments, CoreGameEngineTableOrderEntries table,
    INativeLogicalDiscardOperations discards, IProgramChildWindows children, IProgramBoundCardFacts cards,
    ICoreMatchOutcomeWinnerAccess outcome) : IProgramFrameOperation<DiscardOneFromEachChainedDescriptor>
{
    private const int Order = 926900;
    private const string Skill = "card:fenming", Binding = "chained-discard", Action = "fenming-discard";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.DiscardOneFromEachChained;
    private static IReadOnlyList<CardZoneKind> Zones => [CardZoneKind.Hand, CardZoneKind.Equipment];

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.TurnEnding, Subject: SkillProgramTriggerSubject.Owner,
               Optional: true, TurnOwnerScope: SkillProgramTurnOwnerScope.Own, UsageLimit: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always, Effects: [{ Op: Op }] }])
            throw new InvalidOperationException($"{path}: Fenming requires the owner's optional ending trigger.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) => gate.Owner.IsChained &&
        players.Players.Any(p => p.IsAlive && p.IsChained && Zones.Any(zone =>
            cards.CardsAt(new(zone, p.Seat)).Any(card =>
                !cards.ForeignDiscardPrevented(gate.OwnerSeat, card, new(zone, p.Seat), OwnedCardMoveIntent.Discard))));

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.TurnEnding } context } &&
        context.OwnerSeat == frame.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (!Current(frame) || frame.Fenming is not null || !players.At(frame.OwnerSeat).IsAlive ||
            !players.At(frame.OwnerSeat).IsChained)
            throw new InvalidOperationException("Fenming must begin at the chained owner's ending.");
        // Membership is fixed on invocation. Each discard uses the holder's live cards after prior children.
        var targets = players.Players.Where(p => p.IsAlive && p.IsChained).Select(p => p.Seat)
            .OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
        var selection = new FenmingSelection(Array.AsReadOnly(targets));
        return OfferNext(frame, selection) ? SkillProgramStepOutcome.AwaitChoice : SkillProgramStepOutcome.Continue;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, int seat) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, seat, Zones, OwnedCardMoveIntent.Discard)
            .Select(choice => choice with
            {
                Id = new(FormattableString.Invariant($"{Action}.{seat}.{choice.Id.Value}")),
                Parameters = new Dictionary<string, string>(choice.Parameters) { ["program-action"] = Action }
            }).ToArray();

    private bool OfferNext(ProgramSkillFrame frame, FenmingSelection selection)
    {
        while (outcome._winner == Winner.None && players.At(frame.OwnerSeat).IsAlive &&
            selection.Index < selection.Targets.Count)
        {
            var seat = selection.Targets[selection.Index];
            if (players.At(seat).IsAlive && Options(frame, seat) is { Length: > 0 } choices)
            {
                frames.ReplaceTop(frame with { Fenming = selection });
                var skill = content.Skill(Skill);
                string message = $"弃置{(seat == frame.OwnerSeat ? "你自己" : cards.Name(seat))}的一张牌。";
                prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
                    choices.SelectMany(c => c.Cards).ToArray(), [seat], frame.OwnerSeat)
                {
                    PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
                    SkillPrompt = new(Skill, skill.Name, skill.Name, message)
                }, cards.IsHuman(frame.OwnerSeat));
                return true;
            }
            selection = selection with { Index = selection.Index + 1 };
        }
        frames.ReplaceTop(frame with { Fenming = null });
        return false;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderBy(choice => (choice.Parameters["source-zone"] == nameof(CardZoneKind.Hand)) ==
            (choice.Parameters["card-owner-seat"] == frame.OwnerSeat.ToString(CultureInfo.InvariantCulture)) ? 0 : 1).First();

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Fenming: { } selection, PendingMovementContinuation: null } frame ||
            !Current(frame) || !players.At(frame.OwnerSeat).IsAlive || (uint)selection.Index >= selection.Targets.Count ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Fenming lost the issuing ending and holder cursor.");
        var holder = selection.Targets[selection.Index];
        if (!players.At(holder).IsAlive || Options(frame, holder).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Fenming requires one legal card slot from the current holder.");

        var zone = Enum.Parse<CardZoneKind>(choice.Parameters["source-zone"]);
        var slot = int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture);
        var cardId = choice.Cards is [var visible] ? visible : cards.CardsAt(new(zone, holder))[slot].Id;
        prompts.Clear();
        var committed = frame with { PendingMovementContinuation = new(holder, 0, null) };
        ProgramStageRuntime.Issue(frames, committed, active =>
            discards.MoveProgram(active, active.OwnerSeat, [cardId], new("skill-program.card:fenming.discard")));
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Fenming: { } selection } frame || frame.Id != id) return false;
        if (!Current(frame) || (uint)selection.Index >= selection.Targets.Count ||
            frame.PendingMovementContinuation?.SubjectSeat != selection.Targets[selection.Index])
            throw new InvalidOperationException("Fenming lost the pending holder's discard.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null });
        if (!OfferNext(frame, selection with { Index = selection.Index + 1 })) frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Return(ProgramSkillFrame frame) => frame.Fenming is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepIssued(ProgramSkillFrame frame) => frame.Fenming is not null && Current(frame);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.PendingMovementContinuation is not null && KeepIssued(frame);
}
