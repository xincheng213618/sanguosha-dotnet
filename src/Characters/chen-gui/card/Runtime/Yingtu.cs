using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class SelectOppositeGainNeighborDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SelectOppositeGainNeighbor;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardsGained), new SelectSingleTarget()];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<SelectOppositeGainNeighborDescriptor>>().Begin(frame);
}

internal sealed class PrepareReceivedEquipmentUseDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.PrepareReceivedEquipmentUse;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.UseBoundCardByTarget,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new ReadCardSet("gift"), new CreateNumberBinding("use-equipment"),
         new CreateCardSet("equipment", 1, false, AlreadyMoved: true, CardOwner: SkillProgramEffectTarget.SelectedTarget)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<PrepareReceivedEquipmentUseDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Yingtu(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramCardSetBindings bindings,
    CoreGameEngineTableOrderEntries order, CoreGameEngineSkillProgramsEntries uses)
    : IProgramFrameOperation<SelectOppositeGainNeighborDescriptor>, IProgramFrameOperation<PrepareReceivedEquipmentUseDescriptor>
{
    private const string Skill = "card:yingtu";
    private const SkillProgramEffectOp Neighbor = SkillProgramEffectOp.SelectOppositeGainNeighbor;
    private const SkillProgramEffectOp Prepare = SkillProgramEffectOp.PrepareReceivedEquipmentUse;

    [ProgramCatalogValidation(927700)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Neighbor or Prepare)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Neighbor or Prepare))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not [
            { Id: "relay", Window: SkillProgramTriggerWindow.CardsGained, Subject: SkillProgramTriggerSubject.Owner,
              DestinationZones: [CardZoneKind.Hand], MovementOccurrence: SkillProgramMovementOccurrence.PerOtherHandGainBatch,
              GainPhaseQualification: SkillProgramGainPhaseQualification.OutsideOwnerDraw,
              Optional: true, UsageLimit: 1, UsageScope: SkillUsageScope.Turn, NamedUsageGroup: null,
              Condition.Kind: SkillProgramTriggerConditionKind.Always,
              Effects: [
                  { Op: Neighbor },
                  { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Amount: 1, AwaitMovementTriggers: true,
                    ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.EventTarget,
                    Zones: [CardZoneKind.Hand, CardZoneKind.Equipment], Destination: SkillProgramCardDestination.OwnerHand,
                    GiveBy: null, Condition.Kind: SkillProgramConditionKind.Always },
                  { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Amount: 1, AwaitMovementTriggers: true,
                    ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.Owner,
                    Zones: [CardZoneKind.Hand, CardZoneKind.Equipment], Destination: SkillProgramCardDestination.SelectedTargetHand,
                    TargetReference.Kind: ProgramParticipantRef.SelectedTarget, ResultBind: "gift", RevealBeforeMove: false,
                    GiveBy: ProgramGiveActor.MaterialOwner, Condition.Kind: SkillProgramConditionKind.Always },
                  { Op: Prepare },
                  { Op: SkillProgramEffectOp.UseBoundCardByTarget, Target: SkillProgramEffectTarget.SelectedTarget,
                    SourceBind: "equipment", Condition: { Kind: SkillProgramConditionKind.Expression, Expression:
                    { Op: "==", Args: [{ Op: "number", Name: "use-equipment" }, { Op: "int", Literal: 1 }] } } }
              ] }])
            throw new InvalidOperationException($"{path}: Yingtu needs a neighbor gain, one acquisition and the opposite neighbor's gift.");
    }

    private int? Opposite(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardsGained, TargetSeat: { } gainer,
            MovementBatch: { TurnNumber: > 0, MovementTiming: { } timing } batch, MovementIndex: { } index } ||
            gainer == owner || !players.At(gainer).IsAlive || timing.Phase == TurnPhase.Draw && timing.PhaseActorSeat == gainer ||
            batch.Movements[index].To != CardLocation.Hand(gainer) ||
            cards.Hand(gainer).Count == 0 && cards.Equipment(gainer).Count == 0) return null;
        var previous = order.GetAdjacentLivingSeat(owner, -1);
        var next = order.GetAdjacentLivingSeat(owner, 1);
        return gainer == previous ? next : gainer == next ? previous : null;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 927700, Neighbor)]
    private bool CanOffer(ProgramTriggerLegalityContext gate) => Opposite(gate.OwnerSeat, gate.WindowContext) is not null;

    private ProgramSkillFrame Active(ProgramSkillFrame supplied, int index)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, TriggerId: "relay", WindowContext: { } context } ||
            frame.InstructionIndex != index || frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frames.ParentOf(frame.Id) is not CardsMovedTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.Batch != context.MovementBatch || window.Candidates.ElementAtOrDefault(window.CandidateIndex) is not { } current ||
            current.SkillId != Skill || current.SkillInstanceId != frame.SkillInstanceId || current.OwnerSeat != frame.OwnerSeat ||
            current.OccurrenceIndex != context.MovementIndex)
            throw new InvalidOperationException("Yingtu requires the original gain and movement cursor.");
        return frame;
    }

    SkillProgramStepOutcome IProgramFrameOperation<SelectOppositeGainNeighborDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = Active(supplied, 1);
        if (frame.SelectedTargetSeats.Count != 0 || Opposite(frame.OwnerSeat, frame.WindowContext) is not { } recipient)
            throw new InvalidOperationException("The gainer must be one of the two living neighbors.");
        frames.ReplaceTop(frame with { SelectedTargetSeats = Array.AsReadOnly(new[] { recipient }) });
        return SkillProgramStepOutcome.Continue;
    }

    SkillProgramStepOutcome IProgramFrameOperation<PrepareReceivedEquipmentUseDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = Active(supplied, 4);
        if (frame.SelectedTargetSeats is not [var recipient] ||
            frame.CardSetBindings.SingleOrDefault(b => b.Name == "gift") is not
                { CardIds: [var card], SourceLocations: [var location] } gift)
            throw new InvalidOperationException("Yingtu requires the exact card moved by the preceding Give.");
        // A hand gift stays private unless it can actually be used as equipment.
        var canUse = uses.CanUseReceivedEquipment(gift, recipient);
        frames.ReplaceTop(ProgramExpressionCapturedNumbers.Bind(frame, "use-equipment", canUse ? 1 : 0));
        if (canUse)
            bindings.SetProgramCardSet(frame.Id, "equipment", [card], SkillProgramCardSetVisibility.Public, [location]);
        return SkillProgramStepOutcome.Continue;
    }
}

[ProgramRuntimeModule]
internal sealed class Congshi(IMatchParticipantStateAccess players, IProgramBoundCardFacts cards)
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 927702, SkillProgramEffectOp.Draw)]
    private bool MostEquipment(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != "card:congshi") return true;
        if (gate.WindowContext is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } ||
            !players.At(use.ActorSeat).IsAlive) return false;
        var count = cards.Equipment(use.ActorSeat).Count;
        return players.Players.All(p => !p.IsAlive || cards.Equipment(p.Seat).Count <= count);
    }
}
