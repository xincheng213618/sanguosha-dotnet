using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using CardGame.Core.RuntimeSkills;

namespace CardGame.Core;

internal sealed class ResolveQiangyongDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveQiangyong;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.PendingDamage;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualCardUseHistory);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.CaptureSelectedCards,
        static (_, context) => context.PublicControlValue(1));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "resultBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.BeforeDamageApplied),
            new CaptureSourceCard(effect.ResultBind!, int.MaxValue)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (targetSeat != frame.OwnerSeat || frame.WindowContext?.SourceSeat != targetSeat)
            throw new InvalidOperationException("Only the Slash user can initiate Qiangyong.");
        return host.GetCapability<IQiangyong>().Begin(frame);
    }

    [ProgramCatalogValidation(924290)]
    private static void Validate(string path, SkillProgram program)
    {
        foreach (var trigger in program.Triggers.Where(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveQiangyong)))
        {
            if (trigger.Subject != SkillProgramTriggerSubject.DamageSource || trigger.Optional ||
                trigger.Condition.Kind != SkillProgramTriggerConditionKind.All ||
                !trigger.Condition.Children.Any(c => c.Kind == SkillProgramTriggerConditionKind.DirectCardUseDamage) ||
                !trigger.Condition.Children.Any(c => c.Kind == SkillProgramTriggerConditionKind.DamageCardIsSlash) ||
                trigger.Effects is not [
                    { Op: SkillProgramEffectOp.ResolveQiangyong, ResultBind: { } bind },
                    { Op: SkillProgramEffectOp.MoveBoundCards, Destination: SkillProgramCardDestination.DiscardPile,
                        SourceBind: { } source, ExceptBind: null, AwaitMovementTriggers: true, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: SkillProgramEffectOp.IncreaseDamageToEmptyHand }] || bind != source)
                throw new InvalidOperationException($"{path}: Qiangyong requires a direct Slash, awaited discard and empty-hand check.");
        }
    }
}

internal interface IQiangyong : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class QiangyongRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    IActualCardUseHistoryQueries uses, IProgramTurnQueries turn, CoreGameEngineProgramAttackAttemptEntries attacks,
    IOwnedCardMoveQueries moves, IMatchRandomSource random, IProgramCardSetBindings bindings)
    : IQiangyong
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveQiangyong;
    private const string Action = "qiangyong-discard";

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924290, Operation)]
    internal bool IsUsersSlash(ProgramTriggerLegalityContext gate) =>
        attacks.CurrentDamageAttempt is { IsSourceLess: false, IsChainPropagation: false } attack &&
        attack.CardUserSeat == gate.OwnerSeat && attack.SourceSeat == gate.OwnerSeat &&
        uses.FindNativeUse(attack.ResolutionId) is { } use && use.ActualTurn == turn.TurnNumber &&
        use.TurnOwnerSeat == turn.TurnOwnerSeat;

    // ActualUses has one entry per declaration, independent of target count, Slash debits and refunds.
    private int SlashCount(int owner)
    {
        var point = new CardUseHistoryPoint(turn.TurnNumber, turn.TurnOwnerSeat, uses.CardUseHistoryCursor);
        return uses.ReadCardUseFacts(point, CardUseHistoryView.ActualUses).Count(use =>
            use.DeclarerSeat == owner && use.Type == CardActionType.Use && use.EffectiveKind is { } kind &&
            CoreNativeCardClassificationsRuntime.IsSlashCard(kind));
    }

    private sealed record Selection(string Bind, int Target, int Count, int[] Hand, PromptChoice[] Choices);

    private Selection Options(ProgramSkillFrame frame)
    {
        var program = content.Skill(frame.SkillId).Program!;
        if (frames.Top?.Id != frame.Id || frame.GameplayHash != program.GameplayHash || frame.InstructionIndex != 1 ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.BeforeDamageApplied, Amount: > 0,
                TargetSeat: { } target, Facts: { DirectCardUseDamage: true, DamageCardIsSlash: true } } context ||
            context.SourceSeat != frame.OwnerSeat || target == frame.OwnerSeat || !participants.At(target).IsAlive ||
            frames.ParentOf(frame.Id) is not BeforeDamageProgramWindowFrame { Prevented: false } pending ||
            pending.Id != context.ParentFrameId || pending.TargetSeat != target || pending.Amount != context.Amount ||
            ProgramInstructionResolver.Default.Resolve(frame, program).GetPausedInstruction(frame.InstructionIndex)
                .Effect is not { Op: Operation, ResultBind: { } bind } || frame.CardSetBindings.Any(set => set.Name == bind))
            throw new InvalidOperationException("Qiangyong requires the original pending Slash damage.");

        Card[] Eligible(CardLocation location) => zones.CardsAt(location)
            .Where(card => !moves.IsForeignEquipmentDiscardPrevented(frame.OwnerSeat, card, location, OwnedCardMoveIntent.Discard))
            .ToArray();
        var hand = Eligible(CardLocation.Hand(target)).Select(card => card.Id).ToArray();
        var equipment = Eligible(CardLocation.Equipment(target)).OrderBy(card => card.Id).ToArray();
        var count = Math.Min(SlashCount(frame.OwnerSeat), hand.Length + equipment.Length);
        var choices = new List<PromptChoice>();
        // Only enumerate public equipment. A hand component is a quantity until the choice is committed.
        for (var size = Math.Max(0, count - hand.Length); size <= Math.Min(count, equipment.Length); size++)
        foreach (var subset in RuntimeRules_Core_CardConversions.EnumerateCardCombinations(equipment, size))
        {
            var handCount = count - size;
            var labels = subset.Select(card => $"【{card.DisplayName}】");
            if (handCount > 0) labels = labels.Prepend($"{handCount}张手牌");
            var ids = subset.Select(card => card.Id).ToArray();
            choices.Add(new(new(FormattableString.Invariant($"{Action}.{frame.Id}.{handCount}.{string.Join("-", ids)}")),
                $"弃置{string.Join("和", labels)}", ids, [target], new Dictionary<string, string>
                {
                    ["program-action"] = Action,
                    ["hand-count"] = handCount.ToString(CultureInfo.InvariantCulture)
                }));
        }
        return new(bind, target, count, hand, choices.ToArray());
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var selection = Options(frame);
        if (selection.Choices is [var only])
        {
            Bind(frame, selection, only);
            return SkillProgramStepOutcome.Continue;
        }

        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            $"羌勇：选择弃置{participants.At(selection.Target).Name}的{selection.Count}张牌。",
            selection.Choices.SelectMany(choice => choice.Cards).Distinct().ToArray(), [selection.Target], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = selection.Choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    // The first public combination removes the largest possible number of hand cards.
    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame) => decision.Choices[0];

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Only the Slash user may choose the cards to discard.");
        var selection = Options(frame);
        if (selection.Choices.Length < 2 ||
            selection.Choices.SingleOrDefault(option => option.Id == choice.Id) is not { } legal ||
            !legal.Cards.SequenceEqual(choice.Cards) || !legal.Targets.SequenceEqual(choice.Targets))
            throw new InvalidOperationException("Qiangyong requires a current public equipment and hidden hand selection.");
        prompts.Clear();
        Bind(frame, selection, legal);
        frames.AdvanceProgram(frame.Id);
    }

    private void Bind(ProgramSkillFrame frame, Selection selection, PromptChoice choice)
    {
        var handCount = selection.Count - choice.Cards.Count;
        if (handCount > 0 && handCount < selection.Hand.Length) random.Shuffle(selection.Hand);
        var ids = selection.Hand.Take(handCount).Concat(choice.Cards).ToArray();
        bindings.SetProgramCardSet(frame.Id, selection.Bind, ids, SkillProgramCardSetVisibility.Private,
            ids.Select(zones.GetLocation).ToArray(), selectionActorSeat: frame.OwnerSeat);
    }
}
