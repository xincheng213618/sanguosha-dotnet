using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore]
    internal bool JieFumanGainStarted { get; init; }
}

[ProgramRuntimeModule]
internal sealed class JieFumanActivationRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    ICoreMatchOutcomeWinnerAccess outcome, ICardZoneQueries zones, IMatchRandomSource random,
    INativeLogicalDiscardMovement movement, IProgramMovementWindows windows, ICardJieFumanGifts gifts)
{
    internal const string Skill = "card:jie-fuman";
    internal const string Activation = "discard-to-gift-slash";
    internal const string GainReason = "skill-program." + Skill + ".gain-slash";

    [ProgramCatalogValidation(922100)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill)
            return;
        if (program.Activations is not [{ Id: Activation, MinCards: 1, MaxCards: 1, MinTargets: 1, MaxTargets: 1,
                TargetKind: SkillProgramTargetKind.AnyLiving, TargetPhaseLedgerId: Activation,
                Effects: [{ Op: SkillProgramEffectOp.ConsumeTargetPhaseLedger, StateId: Activation },
                    { Op: SkillProgramEffectOp.DiscardSelected, Target: SkillProgramEffectTarget.Owner, Amount: 0 }] } active] ||
            !active.SourceZones.SequenceEqual([CardZoneKind.Hand, CardZoneKind.Equipment]))
            throw new InvalidOperationException(path + ": Fuman requires its per-target Play quota and one exact owned discard.");
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.ActivationCompletion, 922100)]
    internal bool GiveRandomDiscardedSlash(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, ActivationId: Activation, TriggerId: null, JieFumanGainStarted: false,
                SelectedTargetSeats: [var recipient],
                SelectedCardPayment: { InstructionIndex: 2, Operation: SkillProgramEffectOp.DiscardSelected, MovementCommitted: true },
                SelectedCardPaymentResult: { InstructionIndex: 2, Operation: SkillProgramEffectOp.DiscardSelected, Completed: true } } ||
            frames.Top?.Id != frame.Id || !participants.At(recipient).IsAlive || outcome._winner != Winner.None)
            return false;

        var candidates = zones.CardsAt(CardLocation.DiscardPile)
            .Where(card => CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind)).ToArray();
        if (candidates.Length == 0)
            return false;

        frames.ReplaceTop(frame = frame with { JieFumanGainStarted = true });
        var card = candidates[random.Next(candidates.Length)];
        var hand = CardLocation.Hand(recipient);
        movement.Move(card, CardLocation.DiscardPile, hand, new(GainReason), received =>
        {
            if (received.To == hand)
                gifts.Grant(frame, received);
        }, CardMovementDisclosure.FaceUp);
        return windows.Begin(frame.Id, recipient);
    }
}

[ProgramSelectionModule(ProgramSelectionStage.AiHint, 922100, SkillProgramEffectOp.DiscardSelected)]
internal sealed class JieFumanSelectionAi : IProgramSelectionAiDecorator
{
    public SkillProgramAiHint Decorate(ProgramSelectionContext context, SkillProgramAiHint hint,
        IProgramSelectionQueries queries)
    {
        if (context.SkillId != JieFumanActivationRuntime.Skill)
            return hint;

        var hasDiscardedSlash = queries.Get<ICardZoneQueries>().CardsAt(CardLocation.DiscardPile)
            .Any(card => CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind));
        // A known gift is worth roughly one card to the selected seat. With an
        // empty Slash pool, the generic cost chooser may discard another kind.
        return hasDiscardedSlash
            ? hint with { TargetValueAdjustment = hint.TargetValueAdjustment + 7d }
            : hint with { ValueAdjustment = hint.ValueAdjustment - 16d };
    }
}
