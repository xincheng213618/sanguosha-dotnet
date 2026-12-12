using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class RevealFendiDescriptor : ProgramOwnerChoiceDescriptor<RevealFendiDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RevealFendi;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(4));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized)];

    [ProgramCatalogValidation(925000)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp reveal = SkillProgramEffectOp.RevealFendi, collect = SkillProgramEffectOp.CollectFendi;
        if (program.Id != Fendi.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is reveal or collect)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is reveal or collect))) return;
        if (program.Id != Fendi.Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not [
                { Id: "reveal", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized, Optional: true,
                  OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IsSkillInvocation: true,
                  CardKinds: [CardKind.Slash, CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash],
                  Condition: { Kind: SkillProgramTriggerConditionKind.Compare, Comparison: SkillProgramComparisonOperator.Equal,
                    Left.Kind: SkillProgramTriggerValueKind.CardUseDesignatedTargetCount,
                    Right: { Kind: SkillProgramTriggerValueKind.IntegerConstant, Value: 1 } },
                  Effects: [{ Op: reveal, Target: SkillProgramEffectTarget.Owner }] },
                { Id: "collect", Window: SkillProgramTriggerWindow.AfterDamageApplied, Optional: false,
                  Subject: SkillProgramTriggerSubject.DamageSource, DamageOccurrence: SkillProgramDamageOccurrence.PerDamage,
                  Condition.Kind: SkillProgramTriggerConditionKind.Always,
                  IsSkillInvocation: false, Effects: [{ Op: collect, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Fendi needs the actor's Slash and its own damage return.");
    }
}

internal sealed record FendiSelection(long UseId, int TargetSeat, int Limit, IReadOnlyList<int> Hand,
    IReadOnlyList<int> Slots, bool Revealed = false);

public sealed partial record ProgramSkillFrame
{
    internal FendiSelection? FendiSelection { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Fendi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots,
    IProgramRuntimeEvents events, IPublicHandRevealWindows reveals)
    : IProgramFrameOperation<RevealFendiDescriptor>
{
    internal const string Skill = "shan:fendi";
    private const string Select = "fendi-slot", Show = "fendi-show";
    private const int Order = 925000;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, SkillProgramEffectOp.RevealFendi)]
    internal bool Available(ProgramTriggerLegalityContext gate) =>
        gate.Owner is { IsAlive: true, MaxHp: > 0 } &&
        gate.Context is { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
            CardUse: { ActorSeat: var actor, EffectiveKind: var kind, DesignatedTargetSeats: [var target] } } &&
        actor == gate.OwnerSeat && CoreNativeCardClassificationsRuntime.IsSlashCard(kind) &&
        target != actor && players.At(target).IsAlive && zones.Count(CardLocation.Hand(target)) > 0;

    private CardUseFrame Origin(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, TriggerId: "reveal", InstructionIndex: 1,
                WindowContext: { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                    CardUse: { DesignatedTargetSeats: [var target] } info } context } ||
            frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame window ||
            window.Id != context.ParentFrameId || window.Action.ActionId != info.CardActionId ||
            window.ParentFrameId != info.ParentCardUseFrameId ||
            CoreGameEngineCardActionsRuntime.GetCardActionWindow(window) != context.Window ||
            frames.Find(window.ParentFrameId) is not CardUseFrame { Action: { } action } use ||
            action.ActionId != info.CardActionId || action.EffectiveDesignatedTargetSeats is not [var seat] ||
            seat != target || use.SourceSeat != frame.OwnerSeat || !CoreNativeCardClassificationsRuntime.IsSlashCard(use.CardKind) ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Fendi lost the Slash or its sole designated target.");
        return use;
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var use = Origin(frame);
        var target = use.Action!.EffectiveDesignatedTargetSeats.Single();
        var hand = zones.CardsAt(CardLocation.Hand(target)).Select(card => card.Id).ToArray();
        var limit = Math.Min(hand.Length, players.At(frame.OwnerSeat).MaxHp);
        if (limit <= 0 || frame.FendiSelection is not null || use.MaterialRestriction is not null ||
            !players.At(target).IsAlive || target == frame.OwnerSeat)
            throw new InvalidOperationException("Fendi requires an unshown hand and a positive limit.");
        var state = new FendiSelection(use.Id, target, limit, Array.AsReadOnly(hand), []);
        frames.ReplaceTop(frame = frame with { FendiSelection = state });
        Publish(frame, state);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private static PromptChoice Choice(ProgramSkillFrame frame, FendiSelection state, int slot)
    {
        var action = slot < 0 ? Show : Select;
        return new(new(FormattableString.Invariant($"{action}.{frame.Id}.{state.Slots.Count}.{slot}")),
            slot < 0 ? $"展示已选的{state.Slots.Count}张手牌" : $"第{slot + 1}张手牌", [], [state.TargetSeat],
            new Dictionary<string, string> { ["program-action"] = action });
    }

    private static IEnumerable<int> AvailableSlots(FendiSelection state)
    {
        for (var i = 0; i < state.Hand.Count; i++)
            if (!state.Slots.Contains(i)) yield return i;
        if (state.Slots.Count != 0) yield return -1;
    }

    private void Publish(ProgramSkillFrame frame, FendiSelection state)
    {
        var skill = content.Skill(Skill);
        var choices = AvailableSlots(state).Select(slot => Choice(frame, state, slot)).ToArray();
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"分敌：选择要展示的手牌，已选{state.Slots.Count}张，至多{state.Limit}张。", [], [state.TargetSeat], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    // Restrict the target to a single unknown card without reading any hidden identity.
    [ProgramAiChoice(SkillProgramEffectOp.RevealFendi)]
    internal static PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame) =>
        decision.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Show) ?? decision.Choices[0];

    [ProgramAnswer(Select, Show)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { FendiSelection: { Revealed: false } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } pending ||
            pending.PlayerSeat != frame.OwnerSeat || Origin(frame) is not { MaterialRestriction: null } use ||
            use.Id != state.UseId || use.Action!.EffectiveDesignatedTargetSeats.Single() != state.TargetSeat ||
            state.Slots.Count >= state.Limit || state.Limit != Math.Min(players.At(frame.OwnerSeat).MaxHp, state.Hand.Count) ||
            state.Slots.Any(i => (uint)i >= (uint)state.Hand.Count) || state.Slots.Distinct().Count() != state.Slots.Count ||
            !players.At(state.TargetSeat).IsAlive || !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("Fendi requires its original hand selection.");

        var hand = zones.CardsAt(CardLocation.Hand(state.TargetSeat));
        var slot = AvailableSlots(state).SingleOrDefault(i => Choice(frame, state, i).Id == supplied.Id, -2);
        if (slot == -2 || supplied.Cards.Count != 0 || supplied.Targets is not [var seat] || seat != state.TargetSeat ||
            supplied.Parameters.GetValueOrDefault("program-action") != (slot < 0 ? Show : Select) ||
            !hand.Select(card => card.Id).SequenceEqual(state.Hand))
            throw new InvalidOperationException("The selected hand slot is no longer available.");
        prompts.Clear();
        if (slot >= 0)
        {
            state = state with { Slots = Array.AsReadOnly<int>([.. state.Slots, slot]) };
            if (state.Slots.Count < state.Limit)
            {
                frames.ReplaceTop(frame = frame with { FendiSelection = state });
                Publish(frame, state);
                return;
            }
        }

        var shown = state.Slots.Select(i => hand[i]).ToArray();
        var source = new CardConversionSource(Skill, "reveal", frame.OwnerSeat, frame.SkillInstanceId);
        frames.Replace(use.Id, use with
        {
            MaterialRestriction = new(source, frame.GameplayHash, state.TargetSeat,
                Array.AsReadOnly(shown.Select(card => card.Id).ToArray()))
        });
        frames.ReplaceTop(frame with { FendiSelection = state with { Revealed = true } });
        events.AdvanceFact(new CardsRevealedEvent(frame.Id, Array.AsReadOnly(shown.Select(card => snapshots.Snapshot(card)).ToArray())));
        if (!reveals.Begin(frame.Id, PublicHandRevealReturnKind.Program)) Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { FendiSelection: { Revealed: true } state } frame || frame.Id != id)
            return false;
        var use = Origin(frame);
        if (use.Id != state.UseId || use.MaterialRestriction is not { } rule || state.TargetSeat != rule.SubjectSeat ||
            rule.Source.SkillInstanceId != frame.SkillInstanceId || !rule.AllowedCardIds.SequenceEqual(state.Slots.Select(i => state.Hand[i])))
            throw new InvalidOperationException("Fendi lost its accepted reveal.");
        frames.ReplaceTop(frame with { FendiSelection = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal static bool Drain(ProgramSkillFrame frame) => frame.FendiSelection is { Revealed: true };
}
