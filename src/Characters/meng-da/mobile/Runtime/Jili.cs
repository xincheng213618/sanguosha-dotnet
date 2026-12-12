using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record JiliMaterial(int Id, CardLocation Source, long Entry);
internal sealed record JiliSettlement(TurnTargetPrediction Prediction, IReadOnlyList<JiliMaterial> Selected);

public sealed partial record ProgramSkillFrame
{
    internal JiliSettlement? Jili { get; init; }
}

internal sealed class SettleTurnTargetCountDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SettleTurnTargetCount;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader),
            DrawProgramOperationDescriptor.Amount(reader, 20), reader.Condition());
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IJiliSettlement>().Begin(frame, effect.Amount);

    [ProgramCatalogValidation(924480)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp predict = SkillProgramEffectOp.PredictTurnTargetCount;
        const SkillProgramEffectOp settle = SkillProgramEffectOp.SettleTurnTargetCount;
        if (program.Id != "mobile:jili" &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is predict or settle)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is predict or settle))) return;
        if (program.Id != "mobile:jili" || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not [
                { Id: "predict", Window: SkillProgramTriggerWindow.OtherActualTurnStarted, Optional: true,
                  IsSkillInvocation: true, Effects: [{ Op: predict, Amount: 2, Target: SkillProgramEffectTarget.Owner }] },
                { Id: "settle", Window: SkillProgramTriggerWindow.TurnEnding, Optional: false,
                  TurnOwnerScope: SkillProgramTurnOwnerScope.OtherLiving, IsSkillInvocation: false,
                  Effects: [{ Op: settle, Amount: 4, Target: SkillProgramEffectTarget.Owner }] }] ||
            program.Triggers.Any(t => t is not { Subject: SkillProgramTriggerSubject.Owner, MarkerCost: null,
                UsageScope: null, UsageLimit: null, DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always }))
            throw new InvalidOperationException($"{path}: Jili requires a private 0..2 prediction and its issued ending.");
    }
}

internal interface IJiliSettlement : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int drawBase);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JiliRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ITurnTargetPredictions predictions,
    IProgramOperationDraws draws, IProgramChildWindows children, ICardZoneQueries zones, ICardZoneEntryQueries entries,
    CoreNativeTargetLegalityEntries legality, CoreGameEngineProgramVirtualSlashOffersEntries slashes,
    CoreGameEngineProgramCardPaymentsEntries payments, CoreHappyWeiYanGainDestinationsEntries gains,
    IBoundCardMovementContinuationHost movements, ICoreAiBrainsAiBrainsAccess brains,
    DeferredRuntime<CorePlayerViewProjectionRuntime> views) : IJiliSettlement
{
    private const string Give = "jili-give", Slash = "jili-slash", Decline = "jili-decline";
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.SettleTurnTargetCount;
    private static CardMoveReason Reward => new("skill-program.mobile:jili.draw");

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int drawBase)
    {
        frame = frames.ActiveProgram(frame.Id);
        var p = predictions.Claim(frame);
        if (p.Actual == p.Number && p.Number == 0) return SkillProgramStepOutcome.Continue;
        frame = frame with { Jili = new(p, []) };
        frames.ReplaceTop(frame);
        if (p.Actual < p.Number)
            return draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, drawBase - p.Number, Reward);
        return Offer(frame);
    }

    [ProgramNativeDrawReturn(Operation)]
    internal void DrawReturned(ProgramSkillFrame frame, NativeDrawOutcome outcome)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.Jili?.Prediction is not { } p || p.Actual >= p.Number || frame.NativeDraw is not null ||
            outcome.RecipientSeat != frame.OwnerSeat || outcome.RequestedCount != 4 - p.Number ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Operation, Reward) != outcome)
            throw new InvalidOperationException("Jili lost the draw from its issued prediction.");
        frames.ReplaceTop(frame with { Jili = null });
        if (!children.Begin(frame.Id, PostEventContinuation.Program))
            frames.AdvanceProgram(frame.Id);
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, JiliSettlement state)
    {
        var p = state.Prediction;
        var owner = frame.OwnerSeat;
        if (p.Actual == p.Number)
            return payments.BuildOwnedCardPaymentChoices(frame.Id, owner, owner,
                [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Transfer,
                canSelect: (_, card) => !card.IsGeneralWeapon && state.Selected.All(m => m.Id != card.Id),
                destination: SkillProgramCardDestination.SelectedTargetHand, destinationSeat: p.Actor)
                .Select(c => c with
                {
                    Id = new(FormattableString.Invariant($"{Give}.{state.Selected.Count}.{c.Id.Value}")),
                    Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Give }
                }).ToArray();
        if (p.Actual <= p.Number || !legality.CanUseVirtualSlashTarget(players.At(owner), players.At(p.Actor),
            CardKind.Slash, physicalSuit: Suit.None, effectiveColor: null, effectiveRank: 0, physicalCardIds: [],
            ignoreDistance: true, countsTowardLimit: false)) return [];
        PromptChoice Option(string action, string label, int[] targets) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{p.Actor}")), label, [], targets,
                new Dictionary<string, string> { ["program-action"] = action });
        return [Option(Slash, $"对{players.At(p.Actor).Name}使用【杀】", [p.Actor]), Option(Decline, "放弃", [])];
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame)
    {
        var state = frame.Jili!;
        var p = state.Prediction;
        var choices = Choices(frame, state);
        if (choices.Length == 0) return Complete(frame, state);
        var skill = content.Skill(frame.SkillId);
        var message = p.Actual == p.Number
            ? $"积戾：交给{players.At(p.Actor).Name}{p.Number}张牌（已选{state.Selected.Count}张）。"
            : $"积戾：是否视为对{players.At(p.Actor).Name}使用一张无距离限制的普通【杀】？";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = p.Actor,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        var p = frame.Jili!.Prediction;
        if (p.Actual == p.Number)
            return decision.Choices.OrderBy(c =>
            {
                var id = c.Cards.Single();
                var card = zones.CardsAt(zones.GetLocation(id)).Single(c => c.Id == id);
                return CoreNativeAiDecisionsRuntime.GetKeepValue(card, players.At(frame.OwnerSeat));
            }).First();
        var view = views.Value.CreateSnapshot(frame.OwnerSeat);
        var attack = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, false, false) { TargetDamage = 1 };
        var want = brains._aiBrains[frame.OwnerSeat].ScoreProgramTarget(view, p.Actor, attack) > 0;
        return decision.Choices.Single(c => c.Parameters["program-action"] == (want ? Slash : Decline));
    }

    [ProgramAnswer(Give, Slash, Decline)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Jili: { } state } frame ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            prompt.SkillPrompt?.SkillId != frame.SkillId || frames.ParentOf(frame.Id)?.Id != state.Prediction.SettlementWindow ||
            Choices(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Cards.SequenceEqual(supplied.Cards) ||
            choice.Parameters["program-action"] != supplied.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("Jili requires the original ending choice.");
        prompts.Clear();
        if (choice.Parameters["program-action"] != Give)
        {
            frames.ReplaceTop(frame = frame with { Jili = null });
            if (choice.Parameters["program-action"] == Slash)
                slashes.BeginOfferedProgramVirtualSlash(frame, frame.OwnerSeat, state.Prediction.Actor,
                    standardZeroEntityAttackCompletion: true);
            else frames.AdvanceProgram(frame.Id);
            return;
        }

        var id = choice.Cards.Single();
        var from = zones.GetLocation(id);
        var entry = entries.CurrentEntry(from, id) ?? throw new InvalidOperationException("Missing Jili card entry.");
        state = state with { Selected = Array.AsReadOnly<JiliMaterial>([.. state.Selected, new(id, from, entry)]) };
        frame = frame with { Jili = state };
        frames.ReplaceTop(frame);
        var step = state.Selected.Count == state.Prediction.Number ? Complete(frame, state) : Offer(frame);
        if (step == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(frame.Id);
    }

    private SkillProgramStepOutcome Complete(ProgramSkillFrame frame, JiliSettlement state)
    {
        if (state.Selected.Any(m => entries.CurrentEntry(m.Source, m.Id) != m.Entry))
            throw new InvalidOperationException("The selected Jili payment left its original zone.");
        frames.ReplaceTop(frame with { Jili = null });
        if (state.Selected.Count == 0) return SkillProgramStepOutcome.Continue;

        // Commit the entire payment together, even when fewer than X cards remain.
        gains.MoveNativeGivenCards(frame.Id, frame.OwnerSeat, state.Prediction.Actor,
            state.Selected.Select(m => m.Id).ToArray(), new("skill-program.mobile:jili.give"),
            disclosure: CardMovementDisclosure.FaceDown);
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
