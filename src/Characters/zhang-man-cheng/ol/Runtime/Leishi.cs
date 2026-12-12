using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveLeishiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler, IProgramPhaseTriggerLimit
{
    public int PhaseLimit(CharacterState owner, int alivePlayerCount) => owner.KuangxinRevealCount;
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveLeishi;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.PublicCardRevealHistory | ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<ILeishi>().Begin(frame);

    [ProgramCatalogValidation(924316)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != LeishiRuntime.Skill &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveLeishi))) return;
        if (program.Id != LeishiRuntime.Skill || program.Activations.Count != 0 ||
            program.Triggers is not [{ Id: "revealed-use", Window: SkillProgramTriggerWindow.CardUseCompleted,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: true, IsSkillInvocation: true, IncludeResponseUses: true,
                UsageScope: SkillUsageScope.Phase, PhaseLimitProvider: ResolveLeishiDescriptor, CardKinds.Count: 0, CardCategories.Count: 0,
                Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [
                    { Op: SkillProgramEffectOp.StartJudgment, JudgmentReason: "skill.leishi", ResultBind: "judgment",
                        Visibility: SkillProgramCardSetVisibility.Public, Target: SkillProgramEffectTarget.Owner },
                    { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: "judgment", ExceptBind: null,
                        Destination: SkillProgramCardDestination.OwnerHand, AwaitMovementTriggers: true },
                    { Op: SkillProgramEffectOp.ResolveLeishi }
                ] }] || program.Triggers[0].Effects.Any(e => e.Condition.Kind != SkillProgramConditionKind.Always))
            throw new InvalidOperationException($"{path}: Leishi requires the optional completed use, public judgment and its original gain.");
    }
}

internal interface ILeishi : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class LeishiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramTurnQueries turn, IProgramPhaseQueries phase,
    IPublicCardRevealHistoryQueries history, IMatchParticipantStateAccess participants,
    ICardZoneQueries zones, IProgramCardSnapshotQueries snapshots, IProgramRuntimeEvents events,
    IPublicHandRevealWindows windows, IActualTurnNextJudgment nextJudgment,
    CoreGameEngineSkillProgramsEntries damage) : ILeishi
{
    internal const string Skill = "ol:leishi";
    private const string Strike = "leishi-strike", Show = "leishi-show";

    // Freeze the physical identity at completion. A later reveal during another
    // completion trigger cannot retroactively qualify this use.
    [ProgramPipelineHook(ProgramPipelinePhase.CollectIssuedCardTrigger, 924316)]
    internal void Collect(CardActionContext action, SkillProgramTriggerWindow window, List<ProgramCardTriggerCandidate> candidates)
    {
        if (window != SkillProgramTriggerWindow.CardUseCompleted ||
            !candidates.Exists(c => c.SkillId == Skill)) return;
        if (phase.Phase != TurnPhase.Play || action.ActorSeat != turn.CurrentSeat ||
            action.PhysicalCards is not [{ CardId: var id }] ||
            !history.Read().Any(fact => fact.ActualTurn == turn.TurnNumber && fact.TurnOwnerSeat == turn.TurnOwnerSeat &&
                fact.CardId == id && fact.Purpose == PublicCardRevealPurpose.Explicit))
            candidates.RemoveAll(candidate => candidate.SkillId == Skill);
    }

    private PromptChoice[] Options(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, TriggerId: "revealed-use", InstructionIndex: 3,
                WindowContext: { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } use } context } ||
            frames.Top?.Id != frame.Id || frames.ParentOf(frame.Id) is not ProgramCardTriggerWindowFrame parent ||
            context.ParentFrameId != parent.Id || use.CardActionId != parent.Action.ActionId ||
            parent.Action.ActorSeat != frame.OwnerSeat || parent.Action.PhysicalCards.Count != 1 ||
            CoreGameEngineCardActionsRuntime.GetCardActionWindow(parent) != context.Window ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frame.CardSetBindings.SingleOrDefault(binding => binding.Name == "judgment") is not
                { Visibility: SkillProgramCardSetVisibility.Public } result)
            throw new InvalidOperationException("Leishi lost the original completed use or its judgment.");
        if (result.IsEmptyJudgmentResult || !participants.At(frame.OwnerSeat).IsAlive) return [];
        if (result.CardIds.Count != 1 || result.FrozenRevealedSuit is not { } suit)
            throw new InvalidOperationException("Leishi requires the finalized judgment suit.");

        PromptChoice Choice(string action, int value, string label) =>
            new(new(FormattableString.Invariant($"{action}.{frame.Id}.{value}")), label,
                action == Show ? [value] : [], action == Strike ? [value] : [],
                new Dictionary<string, string> { ["program-action"] = action });
        if (suit == (parent.Action.EffectiveSuit ?? use.PublicSuit))
            return participants.Players.Where(player => player.IsAlive)
                .Select(player => Choice(Strike, player.Seat, player.Name)).ToArray();
        return zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Select(card => Choice(Show, card.Id,
            $"【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}")).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        var choices = Options(frames.ActiveProgram(frame.Id));
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var strike = choices[0].Targets.Count > 0;
        var message = strike ? "雷噬：花色相同，选择一名角色对其造成1点雷电伤害。" :
            "雷噬：花色不同，展示一张手牌。若本回合下次判定时它仍在手中，将用它判定。";
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), Choices = choices, IsPrivate = !strike,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer(Strike, Show)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(choice => choice.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            choice.Parameters["program-action"] != supplied.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("Leishi requires the original living target or a card still in the owner's hand.");
        prompts.Clear();
        if (choice.Targets is [var target])
        {
            damage.BeginProgramSkillDamage(frame, target, 1, nature: DamageNature.Thunder);
            return;
        }

        var card = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Single(c => c.Id == choice.Cards[0]);
        events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, "revealed-use", frame.OwnerSeat,
            "next-judgment", [snapshots.Snapshot(card)]));
        nextJudgment.Grant(frame, card.Id);
        if (!windows.Begin(frame.Id, PublicHandRevealReturnKind.Program))
            frames.AdvanceProgram(frame.Id);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveLeishi)]
    internal PromptChoice Choose(PendingDecision prompt)
    {
        if (prompt.Choices[0].Targets.Count > 0)
            return prompt.Choices.OrderBy(c => c.Targets[0] == prompt.PlayerSeat)
                .ThenBy(c => participants.At(c.Targets[0]).Hp).First();
        var hand = zones.CardsAt(CardLocation.Hand(prompt.PlayerSeat));
        var suits = hand.ToDictionary(card => card.Id, card => card.Suit);
        var counts = hand.GroupBy(card => card.Suit).ToDictionary(group => group.Key, group => group.Count());
        return prompt.Choices.MaxBy(choice => counts[suits[choice.Cards[0]]])!;
    }
}
