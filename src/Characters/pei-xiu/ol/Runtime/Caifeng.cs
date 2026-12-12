using System.Text.Json.Serialization;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_CurrentTurnUseKinds;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    // Discard reactions can change the appearance or location of the materials.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CaifengExcludedSuits { get; init; }
}

[ProgramRuntimeModule]
internal sealed class CaifengRuntime(IMatchParticipantStateAccess players, IProgramTurnQueries turn,
    IProgramPhaseQueries phase, IProgramRuntimeFrames frames, IProgramBoundCardFacts cards)
{
    internal const string Skill = "ol:caifeng", Activation = "exchange";

    // Both action projection and command submission run this gate against the live map.
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeOwnerFacts, 925420, SkillProgramEffectOp.ResolveOlCaifeng)]
    internal bool CanStart(ProgramActivationLegalityContext context) => CanExchange(context.Owner);

    private bool CanExchange(CharacterState owner) =>
        phase.Phase == TurnPhase.Play && turn.CurrentSeat == owner.Seat && turn.TurnOwnerSeat == owner.Seat &&
        turn.TurnOwnerTurn == turn.TurnNumber && owner is { IsAlive: true,
            PeiXiuJourney: { Exchanged: false, Visited: >= 0 and < PeiXiuMap.AllCities } journey } &&
        journey.Turn == turn.TurnNumber;

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 925420)]
    internal void Reserve(ProgramSkillStartedEvent started)
    {
        if (started.SkillId != Skill || started.ActivationId != Activation) return;
        var owner = players.At(started.OwnerSeat);
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, ActivationId: Activation,
                InstructionIndex: 0, SelectedCardIds.Count: > 0, CaifengExcludedSuits: null } frame ||
            frame.Id != started.FrameId || frame.OwnerSeat != started.OwnerSeat || !CanExchange(owner))
            throw new InvalidOperationException("Caifeng requires an unused exchange on the current map.");

        var remaining = frame.SelectedCardIds.ToHashSet();
        var mask = 0;
        foreach (var card in cards.Hand(owner.Seat).Concat(cards.Equipment(owner.Seat)))
            if (remaining.Remove(card.Id))
                mask |= ActualTurnSuitBit(cards.EffectiveSuit(owner.Seat, card));
        if (remaining.Count != 0)
            throw new InvalidOperationException("Caifeng requires the selected hand or equipment cards.");
        frames.ReplaceTop(frame with { CaifengExcludedSuits = mask });
        owner.PeiXiuJourney = owner.PeiXiuJourney! with { Exchanged = true };
    }
}

internal sealed class ResolveOlCaifengDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveOlCaifeng;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.EstimateCaifeng());
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    [ProgramCatalogValidation(925420)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != CaifengRuntime.Skill &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveOlCaifeng)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveOlCaifeng))) return;
        if (program.Id != CaifengRuntime.Skill || program.Triggers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Activations is not [{ Id: CaifengRuntime.Activation, MinCards: 1, MaxCards: int.MaxValue,
                SourceZones: [CardZoneKind.Hand, CardZoneKind.Equipment], MinTargets: 0, MaxTargets: 0,
                TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: null,
                MarkerCost: null, CardCountExpression: null, SelectedCardsSameSuit: false, SelectedCardsDistinctSuits: false,
                CardKinds.Count: 0, CardSuits.Count: 0, CardCategories.Count: 0, EquipmentSlots.Count: 0,
                Condition.Kind: SkillProgramConditionKind.Always, Effects: [
                    { Op: SkillProgramEffectOp.DiscardSelected, Target: SkillProgramEffectTarget.Owner,
                        Amount: 0, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.ResolveOlCaifeng, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Caifeng requires one unrestricted hand/equipment discard followed by one exchange per map.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (targetSeat != frame.OwnerSeat || frame is not { SkillId: CaifengRuntime.Skill,
                ActivationId: CaifengRuntime.Activation, InstructionIndex: 2, CaifengExcludedSuits: >= 0 and <= 15,
                SelectedCardPayment: { InstructionIndex: 1, Operation: SkillProgramEffectOp.DiscardSelected,
                    MovementCommitted: true, ActiveChildFrameId: null } paid,
                SelectedCardPaymentResult: { InstructionIndex: 1, Operation: SkillProgramEffectOp.DiscardSelected,
                    Completed: true } result } || paid.RecipientSeat != targetSeat ||
            paid.LastCompletedChildFrameId != result.LastChildFrameId || !paid.CardIds.SequenceEqual(frame.SelectedCardIds))
            throw new InvalidOperationException("Caifeng requires the completed discard of the original selection.");

        // Resolve both piles after all discard reactions. A mixed gain is one
        // physical request, with no public reveal of any draw-pile materials.
        var zones = host.GetCapability<ICardZoneQueries>();
        var excluded = frame.CaifengExcludedSuits.Value;
        var candidates = zones.CardsAt(CardLocation.DrawPile).Concat(zones.CardsAt(CardLocation.DiscardPile))
            .Where(card => card.Suit != Suit.None && (excluded & ActualTurnSuitBit(card.Suit)) == 0 &&
                !paid.CardIds.Contains(card.Id))
            .Select(card => card.Id).ToArray();
        if (candidates.Length == 0) return SkillProgramStepOutcome.Continue;
        var count = Math.Min(paid.CardIds.Count, candidates.Length);
        var random = host.GetCapability<IMatchRandomSource>();
        for (var i = 0; i < count && i + 1 < candidates.Length; ++i)
        {
            var next = i + random.Next(candidates.Length - i);
            (candidates[i], candidates[next]) = (candidates[next], candidates[i]);
        }
        var chosen = candidates[..count];
        var disclosure = chosen.Any(id => zones.GetLocation(id) == CardLocation.DrawPile)
            ? CardMovementDisclosure.FaceDown : CardMovementDisclosure.FaceUp;
        host.GetCapability<IProgramBoundCardMovementOperations>().MoveMultipleSources(chosen,
            CardLocation.Hand(targetSeat), new("skill-program.ol:caifeng.obtain"), disclosure);
        return host.GetCapability<IBoundCardMovementContinuationHost>().AwaitBoundCardMovements(frame.Id, targetSeat);
    }
}

internal sealed partial class ProgramAiEstimateContext
{
    internal void EstimateCaifeng()
    {
        // Price only the offered exchange size, without inspecting either pile.
        _ownerDraw += _publicContext.ActivationCardCount ?? 1;
    }
}
