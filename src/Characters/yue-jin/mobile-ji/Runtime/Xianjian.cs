using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveXianjianDescriptor : ProgramOwnerChoiceDescriptor<ResolveXianjianDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveXianjian;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(8));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
}

// The original use owns both the successful branch and the pending placement.
// A nested Slash gets a different use even if it has the same actor and target.
internal sealed record XianjianUse(int Owner, int Holder, string Skill, string Instance, string Hash,
    bool Place, bool Both = false);

public sealed partial record CardUseFrame
{
    internal IReadOnlyList<XianjianUse> XianjianUses { get; init; } = [];
}

internal enum XianjianStep { Branch, Drawing, Discard, Slot, Moving }
internal sealed record XianjianWork(long UseId, int Holder, XianjianStep Step, int Count, IReadOnlyList<int> Selected);

public sealed partial record ProgramSkillFrame
{
    internal XianjianWork? Xianjian { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class Xianjian(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, IMobileJiAlliance alliance,
    IMarkedEquipment equipment, ICardZoneQueries zones, ICardZoneEntryQueries entries,
    CoreGameEngineCardActionsEntries cardActions, IProgramTriggerQueries triggers,
    CoreGameEngineProgramCardPaymentsEntries payments, INativeLogicalDiscardOperations discards,
    IProgramOperationDraws draws, IProgramChildWindows children)
    : IProgramFrameOperation<ResolveXianjianDescriptor>
{
    private const int Order = 924590;
    private const string Skill = "mobile:xianjian", Zherui = "mobile:zherui";
    private const string Draw = "xianjian-draw", Equip = "xianjian-equip",
        Discard = "xianjian-discard", Slot = "xianjian-slot";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveXianjian;
    private static CardMoveReason Reward => new("skill-program.mobile:xianjian.draw");

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp loss = SkillProgramEffectOp.ResolveZheruiLoss;
        if (program.Id is not (Skill or Zherui) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Op or loss)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Op or loss))) return;

        var primary = program.Id == Skill;
        var relation = primary ? SkillProgramCardActionOwnerRelation.Actor : SkillProgramCardActionOwnerRelation.Observer;
        bool Slash(SkillProgramTrigger t) => t.OwnerRelation == relation && !t.IncludeResponseUses &&
            t.CardCategories.Count == 0 && t.CardKinds.Count == 4 &&
            t.CardKinds.All(CoreNativeCardClassificationsRuntime.IsSlashCard) && t.CardKinds.Distinct().Count() == 4;
        if (program.Id is not (Skill or Zherui) || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers.Count != 3 ||
            program.Triggers.Any(t => t.MarkerCost is not null || t.UsageLimit is not null || t.UsageScope is not null ||
                t.DynamicUsageLimit is not null || t.Condition.Kind != SkillProgramTriggerConditionKind.Always ||
                t.Effects is not [{ Target: SkillProgramEffectTarget.Owner }] ||
                t.Effects[0].Op != (t.Id == "loss" ? loss : Op)) ||
            program.Triggers[0] is not { Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                RequireNoCardConversion: true, IsSkillInvocation: true } first ||
            first.Id != (primary ? "single" : "marked") || first.Optional != primary || !Slash(first) ||
            program.Triggers[primary ? 2 : 1] is not { Id: "place", Window: SkillProgramTriggerWindow.CardUseCompleted,
                Optional: false, IsSkillInvocation: false } place || !Slash(place) ||
            (primary ? program.Triggers[1] is not { Id: "other", Window: SkillProgramTriggerWindow.AfterDamageApplied,
                Subject: SkillProgramTriggerSubject.DamageSource, DamageOccurrence: SkillProgramDamageOccurrence.PerDamage,
                Optional: true, IsSkillInvocation: false }
             : program.Triggers[2] is not { Id: "loss", Window: SkillProgramTriggerWindow.CardsMoved,
                Subject: SkillProgramTriggerSubject.Owner, MovementOccurrence: SkillProgramMovementOccurrence.PerCard,
                SourceZones: [CardZoneKind.Equipment], Optional: false, IsSkillInvocation: true }))
            throw new InvalidOperationException($"{path}: Xianjian and Zherui require their original Slash, placement and damage bindings.");
    }

    private static bool RealSlash(CardActionContext action) =>
        action.Type == CardActionType.Use &&
        action.ConversionChain.Count == 0 && action.PhysicalCards is [var cost] &&
        cost.CardKind == action.EffectiveKind && CoreNativeCardClassificationsRuntime.IsSlashCard(cost.CardKind);

    // Once selected, placing this card is a continuation of the original invocation.
    // Losing the skill or acquiring a new instance must not cancel or duplicate it.
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, Order)]
    internal void CollectPlacement(CardActionContext action, SkillProgramTriggerWindow window,
        List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseCompleted || !RealSlash(action) ||
            frames.Top is not CardUseFrame use || use.Action?.ActionId != action.ActionId) return;
        candidates.RemoveAll(c => c.SkillId is Skill or Zherui && c.TriggerId == "place" &&
            Issued(use, c.OwnerSeat, c.SkillId, c.SkillInstanceId, c.GameplayHash) is not { Place: true });
        foreach (var r in use.XianjianUses)
        {
            if (!r.Place || !participants.At(r.Owner).IsAlive || !CanPlace(r.Holder) || Available(use) is null ||
                candidates.Any(c => c.OwnerSeat == r.Owner && c.SkillId == r.Skill &&
                    c.SkillInstanceId == r.Instance && c.TriggerId == "place")) continue;
            int target = action.TargetSeats is [var only] ? only : -1;
            var context = cardActions.CreateCardActionProgramContext(action, window, 0, r.Owner, target,
                triggers.CaptureProgramTriggerFacts(r.Owner) with { CardUseCausedDamage = use.CausedDamage });
            candidates.Add(new(r.Owner, target, r.Skill, "place", r.Hash, r.Instance, 0, context));
        }
    }

    [ProgramTriggerProof(ProgramTriggerProofPhase.InstanceException, Order)]
    internal bool RetainPlacement(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        candidate.SkillId is Skill or Zherui && candidate.BindingId == "place" &&
        context is { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } card } &&
        context.OwnerSeat == candidate.OwnerSeat &&
        frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
        window.Action.ActionId == card.CardActionId && window.Continuation == ProgramCardContinuation.CompletedSlash &&
        frames.ParentOf(window.Id) is CardUseFrame use && use.Action?.ActionId == card.CardActionId &&
        Issued(use, candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId, candidate.GameplayHash)
            is { Place: true };

    private CardUseFrame? Original(ProgramSkillWindowContext context)
    {
        if (context.Window == SkillProgramTriggerWindow.AfterDamageApplied)
            return context is { DamageFrameId: { } id, Amount: > 0 } &&
                frames.Find(id) is DamageFrame damage && damage.SourceSeat == context.OwnerSeat &&
                frames.Find(damage.ParentFrameId) is CardUseFrame use && use.Action is { } slash && RealSlash(slash) &&
                slash.ActorSeat == damage.SourceSeat && slash.TargetSeats.Contains(damage.TargetSeat) ? use : null;
        if (context.CardUse is not { } card) return null;
        return frames.OfType<CardUseFrame>().LastOrDefault(u => u.Action is { } a &&
            a.ActionId == card.CardActionId && RealSlash(a) && u.PhysicalCardIds is [var id] && id == a.PhysicalCards[0].CardId);
    }

    private bool CanPlace(int holder) => participants.At(holder).IsAlive && equipment.FreeSlots(holder).Count > 0;

    private Card? Available(CardUseFrame use)
    {
        if (use.PhysicalCardIds is not [var id] || use.NativeUseDiscardEntries is not [var entry] ||
            entry.CardId != id || entries.CurrentEntry(CardLocation.DiscardPile, id) != entry.Sequence) return null;
        return zones.CardsAt(CardLocation.DiscardPile).SingleOrDefault(c => c.Id == id);
    }

    private static XianjianUse? Issued(CardUseFrame use, int owner, string skill, string instance, string hash) =>
        use.XianjianUses.SingleOrDefault(r => r.Owner == owner && r.Skill == skill && r.Instance == instance && r.Hash == hash);

    private XianjianWork? Work(int owner, string skill, string instance, string hash, string binding,
        ProgramSkillWindowContext context)
    {
        if (!participants.At(owner).IsAlive || Original(context) is not { Action: { } action } use) return null;
        var prior = Issued(use, owner, skill, instance, hash);
        switch (binding)
        {
            case "single" when prior is null && skill == Skill && owner == action.ActorSeat &&
                action.TargetSeats is [var only] && participants.At(only).IsAlive:
                return new(use.Id, only, XianjianStep.Branch, 0, []);
            case "marked" when prior is null && skill == Zherui && action.TargetSeats.Count > 0 &&
                participants.At(action.ActorSeat).IsAlive && equipment.Has(action.ActorSeat, Skill):
                return new(use.Id, action.ActorSeat, XianjianStep.Branch, 0, []);
            case "place" when prior is { Place: true } && CanPlace(prior.Holder) && Available(use) is not null:
                return new(use.Id, prior.Holder, XianjianStep.Slot, 0, []);
            case "other" when prior is { Both: false } && skill == Skill && participants.At(prior.Holder).IsAlive &&
                frames.Find(context.DamageFrameId!.Value) is DamageFrame hit && hit.TargetSeat == prior.Holder &&
                (prior.Place || CanPlace(prior.Holder)) && alliance.Active(owner, MobileJiGeneral.ZhangLiao):
                return new(use.Id, prior.Holder, prior.Place ? XianjianStep.Drawing : XianjianStep.Slot, 0, []);
            default: return null;
        }
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        Work(gate.OwnerSeat, gate.SkillId, gate.Candidate.SkillInstanceId, gate.Candidate.GameplayHash,
            gate.Candidate.BindingId, gate.Context) is not null;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.Xianjian is not null || frame.InstructionIndex != 1 || frame.WindowContext is not { } context ||
            Work(frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, frame.GameplayHash, frame.TriggerId!, context)
                is not { } state)
            throw new InvalidOperationException("Xianjian requires its original physical Slash and eligible holder.");
        if (frame.TriggerId == "other") return Commit(frame, state, state.Step == XianjianStep.Slot);
        return Offer(frame, state);
    }

    private SkillProgramStepOutcome Commit(ProgramSkillFrame frame, XianjianWork state, bool place)
    {
        var use = (CardUseFrame)frames.Find(state.UseId)!;
        var prior = Issued(use, frame.OwnerSeat, frame.SkillId, frame.SkillInstanceId, frame.GameplayHash);
        if (prior is null && frame.TriggerId != "other")
            frames.Replace(use.Id, use with { XianjianUses = [.. use.XianjianUses,
                new(frame.OwnerSeat, state.Holder, frame.SkillId, frame.SkillInstanceId, frame.GameplayHash, place)] });
        else if (prior is { Both: false } && frame.TriggerId == "other" && prior.Place != place)
            frames.Replace(use.Id, use with { XianjianUses = use.XianjianUses.Select(r =>
                r == prior ? r with { Both = true, Place = true } : r).ToArray() });
        else throw new InvalidOperationException("Xianjian cannot repeat an accepted branch.");

        if (place)
        {
            frames.ReplaceTop(frame with { Xianjian = null });
            return SkillProgramStepOutcome.Continue;
        }
        frames.ReplaceTop(frame = frame with { Xianjian = state with { Step = XianjianStep.Drawing } });
        return draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, 1, Reward);
    }
}
