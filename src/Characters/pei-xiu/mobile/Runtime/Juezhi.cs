using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int JuezhiRank { get; init; }
}

[ProgramRuntimeModule]
internal sealed class JuezhiSelection(IProgramRuntimeFrames frames, ICardZoneQueries zones)
{
    internal const string Skill = "mobile:juezhi", Activation = "exchange";

    // A discard observer may move a paid card or change a generated card's face.
    // Preserve only the requested rank on the issuing frame, before paying.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924345)]
    internal void Capture(ProgramSkillStartedEvent started)
    {
        if (started.SkillId != Skill || started.ActivationId != Activation) return;
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, ActivationId: Activation,
                TriggerId: null, InstructionIndex: 0, JuezhiRank: 0, SelectedCardIds.Count: >= 2,
                SelectedTargetSeats.Count: 0 } frame || frame.Id != started.FrameId || frame.OwnerSeat != started.OwnerSeat)
            throw new InvalidOperationException("Juezhi requires an initial selection on its original activation.");

        var selected = frame.SelectedCardIds.ToHashSet();
        var materials = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat))
            .Concat(zones.CardsAt(CardLocation.Equipment(frame.OwnerSeat)))
            .Where(card => selected.Contains(card.Id)).ToArray();
        if (materials.Length != frame.SelectedCardIds.Count)
            throw new InvalidOperationException("Juezhi requires distinct owned hand or equipment cards.");
        var rank = materials.Sum(card => card.Rank) % 13;
        frames.ReplaceTop(frame with { JuezhiRank = rank == 0 ? 13 : rank });
    }
}

internal sealed class ResolveJuezhiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveJuezhi;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.EstimateJuezhi());
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    [ProgramCatalogValidation(924345)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != JuezhiSelection.Skill &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveJuezhi)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveJuezhi))) return;
        if (program.Id != JuezhiSelection.Skill || program.Triggers.Count != 0 ||
            program.Activations is not [{ Id: JuezhiSelection.Activation, MinCards: 2, MaxCards: int.MaxValue,
                SourceZones: [CardZoneKind.Hand, CardZoneKind.Equipment], MinTargets: 0, MaxTargets: 0,
                TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null,
                MarkerCost: null, CardCountExpression: null, SelectedCardsSameSuit: false, SelectedCardsDistinctSuits: false,
                CardKinds.Count: 0, CardSuits.Count: 0, CardCategories.Count: 0, EquipmentSlots.Count: 0,
                Condition.Kind: SkillProgramConditionKind.Always, Effects: [
                    { Op: SkillProgramEffectOp.DiscardSelected, Target: SkillProgramEffectTarget.Owner,
                        Amount: 0, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.ResolveJuezhi, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Juezhi requires an unrestricted whole-selection discard of at least two hand or equipment cards followed by one rank search.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (targetSeat != frame.OwnerSeat || frame is not { SkillId: JuezhiSelection.Skill,
                ActivationId: JuezhiSelection.Activation, TriggerId: null, InstructionIndex: 2,
                JuezhiRank: >= 1 and <= 13, SelectedCardIds.Count: >= 2, SelectedTargetSeats.Count: 0,
                SelectedCardPayment: { InstructionIndex: 1, Operation: SkillProgramEffectOp.DiscardSelected,
                    MovementCommitted: true, ActiveChildFrameId: null } paid,
                SelectedCardPaymentResult: { InstructionIndex: 1, Operation: SkillProgramEffectOp.DiscardSelected,
                    Completed: true } result } || paid.RecipientSeat != targetSeat ||
            paid.LastCompletedChildFrameId != result.LastChildFrameId || !paid.CardIds.SequenceEqual(frame.SelectedCardIds))
            throw new InvalidOperationException("Juezhi requires the completed discard of the same selected cards.");

        var matches = host.GetCapability<ICardZoneQueries>().CardsAt(CardLocation.DrawPile)
            .Where(card => card.Rank == frame.JuezhiRank).ToArray();
        if (matches.Length == 0) return SkillProgramStepOutcome.Continue;
        var chosen = matches[host.GetCapability<IMatchRandomSource>().Next(matches.Length)];
        host.GetCapability<IProgramBoundCardMovementOperations>().Move(chosen, CardLocation.DrawPile,
            CardLocation.Hand(targetSeat), new("skill-program.mobile:juezhi.obtain"), disclosure: CardMovementDisclosure.FaceDown);
        return host.GetCapability<IBoundCardMovementContinuationHost>().AwaitBoundCardMovements(frame.Id, targetSeat);
    }
}

internal sealed partial class ProgramAiEstimateContext
{
    internal void EstimateJuezhi()
    {
        // The normal active chooser prices the two cheapest legal cards. Prefer
        // exchanging surplus cards without inspecting any unrevealed deck faces.
        _ownerDraw += 1;
        _otherAdjustment += Math.Clamp(_player.HandCount - _player.Hp, 0, 2) * 12d;
    }
}
