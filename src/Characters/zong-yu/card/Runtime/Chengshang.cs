using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class ObtainAllMatchingUseCardsDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ObtainAllMatchingUseCards;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.ActualCardUseSuit | ProgramTrackedFact.ActualCardUseRank);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ObtainAllMatchingUseCardsDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Chengshang(IProgramRuntimeFrames frames, IProgramContentQueries content,
    IKernelSkillRuntimeStateAccess state, IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements) : IProgramFrameOperation<ObtainAllMatchingUseCardsDescriptor>
{
    private const string Skill = "card:chengshang", Binding = "match-use";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ObtainAllMatchingUseCards;

    [ProgramCatalogValidation(927500)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: Binding, Window: SkillProgramTriggerWindow.CardUseCompleted, Optional: true,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
               SingleActionInstance: true, IsSkillInvocation: true, UsageScope: SkillUsageScope.Phase, UsageLimit: 1,
               NamedUsageGroup: null, Condition: { Kind: SkillProgramTriggerConditionKind.All, Children: [
                   { Kind: SkillProgramTriggerConditionKind.CardActionActorIsCurrentTurn },
                   { Kind: SkillProgramTriggerConditionKind.CardActionPhaseIsPlay },
                   { Kind: SkillProgramTriggerConditionKind.Not, Children: [{ Kind: SkillProgramTriggerConditionKind.CardUseCausedDamage }] }
               ] }, Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Chengshang requires a single non-damaging use in the owner's Play phase.");
    }

    private (Suit Suit, int Rank)? Appearance(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use,
                Facts: { CardActionActorIsCurrentTurn: true, CardActionPhaseIsPlay: true } facts } ||
            facts.CardUseCausedDamage == true || context.OwnerSeat != owner || use.ActorSeat != owner ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Action: { } action } window ||
            action.ActionId != use.CardActionId || action.ActorSeat != owner || action.EffectiveKind != use.EffectiveKind ||
            action.Type == CardActionType.Response && window.CompletedResponseReturn is not { IsCommitted: false } ||
            !ActualCardUseTargets.PrincipalTargets(action).Any(seat => seat != owner) ||
            action.EffectiveSuit is not { } suit || suit == Suit.None || action.EffectiveRank is not int rank || rank <= 0)
            return null;
        return (suit, rank);
    }

    // Check the use, never the hidden stock, before offering the owner's choice.
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 927500, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Appearance(gate.OwnerSeat, gate.WindowContext) is not null;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var program = content.Skill(Skill).Program!;
        if (frame is not { SkillId: Skill, TriggerId: Binding, InstructionIndex: 1, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || program.GameplayHash != frame.GameplayHash ||
            Appearance(frame.OwnerSeat, context) is not { } used)
            throw new InvalidOperationException("Chengshang lost the original completed use.");

        var matches = cards.CardsAt(CardLocation.DrawPile).Reverse()
            .Where(card => card.Suit == used.Suit && card.Rank == used.Rank).ToArray();
        // Every match has a positive rank. Only a receipt in the owner's hand consumes the phase use.
        var received = matches.Length != 0 && moves.MoveCardsAndSumReceivedRanks(matches, CardLocation.DrawPile,
            CardLocation.Hand(frame.OwnerSeat), new("skill-program.card:chengshang.obtain"), null,
            CardMovementDisclosure.FaceDown) > 0;
        if (!received)
        {
            var trigger = program.Triggers.Single();
            var key = ProgramTriggerUsageRules.Id(trigger,
                new(frame.OwnerSeat, Skill, Binding, frame.SkillInstanceId, frame.GameplayHash, trigger.Priority));
            if (!state._skillRuntimeState.ClearUsage(frame.OwnerSeat, Skill, key, SkillUsageScope.Phase))
                throw new InvalidOperationException("Chengshang has no phase use to release.");
        }
        return matches.Length == 0 ? SkillProgramStepOutcome.Continue : movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
