using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class CollectLucunDescriptor : ProgramOwnerChoiceDescriptor<CollectLucunDescriptor>, IInstancePileOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.CollectLucun;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

internal sealed class RemoveLucunDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RemoveLucun;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<RemoveLucunDescriptor>>().Begin(frame);
}

internal interface ILucunPile : IProgramRuntimeOperations
{
    bool CanStore(int owner);
    void PutHand(ProgramSkillFrame frame);
}

public sealed partial record ProgramSkillFrame
{
    internal int? LucunPayer { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class LucunPile(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IProgramBoundCardMovementOperations movement,
    CoreGameEnginePublicPileSourcesEntries piles, CoreGameEngineNationalSkillsEntries skills, IMatchRandomSource random)
    : ILucunPile, IProgramFrameOperation<CollectLucunDescriptor>, IProgramFrameOperation<RemoveLucunDescriptor>
{
    private const string Skill = "mou:lucun", Offer = "lucun-offer", Remove = "remove", Request = "request-collect";
    private const int Order = 924903;

    private string? Instance(int seat)
    {
        if ((uint)seat >= (uint)players.Players.Count || !players.At(seat).IsAlive) return null;
        var player = players.At(seat);
        return skills.GetOwnedSkillGrants(player).Where(g => g.SkillId == Skill)
            .OrderByDescending(g => skills.HasRuntimeSkillInstance(player, Skill, g.SkillInstanceId))
            .ThenBy(g => g.SkillInstanceId, StringComparer.Ordinal)
            .Select(g => g.SkillInstanceId).FirstOrDefault();
    }

    public bool CanStore(int owner) => Instance(owner) is not null;

    public void PutHand(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.SkillId != "mou:tuisheng" || frame.OwnerSeat != supplied.OwnerSeat ||
            frame.SkillInstanceId != supplied.SkillInstanceId || Instance(frame.OwnerSeat) is not { } instance)
            throw new InvalidOperationException("Tuisheng requires the original owner's Lucun pile.");
        var from = CardLocation.Hand(frame.OwnerSeat);
        var hand = zones.CardsAt(from).ToArray();
        if (hand.Length == 0) return;
        var pile = piles.EnsureForInstance(frame.OwnerSeat, Skill, instance, int.MaxValue);
        movement.MoveCards(hand, from, pile.Location, new("skill-program.mou:tuisheng.store"),
            disclosure: CardMovementDisclosure.FaceUp);
    }

    private PublicPersistentPileSource? Nonempty(int seat, string instance) =>
        piles.PublicPileSources(seat).SingleOrDefault(source => source.SkillId == Skill &&
            source.SkillInstanceId == instance && zones.Count(source.Location) > 0);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, SkillProgramEffectOp.RemoveLucun)]
    internal bool CanRemove(ProgramTriggerLegalityContext gate) => gate.SkillId == Skill &&
        gate.Trigger.Id == Remove && Nonempty(gate.OwnerSeat, gate.Candidate.SkillInstanceId) is not null;

    SkillProgramStepOutcome IProgramFrameOperation<RemoveLucunDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: Remove, InstructionIndex: 1,
            WindowContext.Window: SkillProgramTriggerWindow.AfterTurnEnded } ||
            frames.ParentOf(frame.Id)?.Id != frame.WindowContext.ParentFrameId ||
            Nonempty(frame.OwnerSeat, frame.SkillInstanceId) is not { } pile)
            throw new InvalidOperationException("Lucun's turn-end reward requires the current source's nonempty pile.");
        var cards = zones.CardsAt(pile.Location);
        var removed = cards[cards.Count == 1 ? 0 : random.Next(cards.Count)];
        movement.Move(removed, pile.Location, CardLocation.DiscardPile, new("skill-program.mou:lucun.remove"),
            disclosure: CardMovementDisclosure.FaceUp);
        // The executor drains the removal's children before the following native draw instruction.
        return SkillProgramStepOutcome.Continue;
    }

    private int[] LargestHands(ProgramSkillFrame frame)
    {
        if (frame.LucunTargets is not { Count: > 0 } targets || !players.At(frame.OwnerSeat).IsAlive) return [];
        if (targets.Distinct().Count() != targets.Count || targets.Any(s => (uint)s >= (uint)players.Players.Count))
            throw new InvalidOperationException("Lucun requires the original distinct target seats.");
        var living = targets.Where(s => players.At(s).IsAlive)
            .Select(s => (Seat: s, Count: zones.Count(CardLocation.Hand(s)))).ToArray();
        var maximum = living.Select(p => p.Count).DefaultIfEmpty().Max();
        return maximum == 0 ? [] : living.Where(p => p.Count == maximum).Select(p => p.Seat).ToArray();
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, int payer) => zones.CardsAt(CardLocation.Hand(payer))
        .Select(card => new PromptChoice(new(FormattableString.Invariant($"{Offer}.{frame.Id}.{payer}.{card.Id}")),
            card.DisplayName, [card.Id], [], new Dictionary<string, string> { ["program-action"] = Offer })).ToArray();

    // A requested Slash has no active Lucun program waiting for its return. Only its
    // matching native use can open a separate collection at completion.
    private CardActionContext? Requested(int owner, string instance, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } card } ||
            card.ActorSeat != owner || !players.At(owner).IsAlive ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(card.EffectiveKind)) return null;
        var parent = card.ParentCardUseFrameId == 0 ? frames.Top : frames.Find(card.ParentCardUseFrameId);
        if (parent is not CardUseFrame { Step: ResolutionFrameStep.Completed, Action: { Type: CardActionType.Use } action,
                RequestedSlashSource: { SkillId: Skill, BindingId: "use" } source } use ||
            source.OwnerSeat != owner || source.SkillInstanceId != instance || use.SourceSeat != owner ||
            action.ActorSeat != owner || action.ActionId != card.CardActionId || action.EffectiveKind != card.EffectiveKind ||
            action.EffectiveDesignatedTargetSeats.Count == 0) return null;
        return action;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924902, SkillProgramEffectOp.CollectLucun)]
    internal bool CanCollect(ProgramTriggerLegalityContext gate) => gate.Trigger.Id != Request ||
        Requested(gate.OwnerSeat, gate.Candidate.SkillInstanceId, gate.WindowContext) is not null;

    private bool CollectionStep(ProgramSkillFrame frame)
    {
        if (frame.SkillId != Skill || frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash) return false;
        if (frame.TriggerId != Request)
            return frame is { InstructionIndex: 2, ActivationId: "use", TriggerId: null } or
                { InstructionIndex: 2, ActivationId: "rescue", TriggerId: "rescue",
                    WindowContext.Window: SkillProgramTriggerWindow.DyingResponse };
        return frame is { InstructionIndex: 1, ActivationId: Request, WindowContext: { } context, LucunTargets: { } targets } &&
            frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
            Requested(frame.OwnerSeat, frame.SkillInstanceId, context) is { } action &&
            targets.SequenceEqual(action.EffectiveDesignatedTargetSeats.Distinct());
    }

    SkillProgramStepOutcome IProgramFrameOperation<CollectLucunDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.TriggerId == Request && frame.LucunTargets is null &&
            Requested(frame.OwnerSeat, frame.SkillInstanceId, frame.WindowContext) is { } action)
            frame = frame with { LucunTargets = Array.AsReadOnly(action.EffectiveDesignatedTargetSeats.Distinct().ToArray()) };
        if (!CollectionStep(frame) || frame.LucunPayer is not null)
            throw new InvalidOperationException("Lucun needs its completed use before collecting a card.");
        var candidates = LargestHands(frame);
        if (candidates.Length == 0)
        {
            frames.ReplaceTop(frame with { LucunTargets = null });
            return SkillProgramStepOutcome.Continue;
        }
        // Freeze the single tie-break on the authorizing use. Reopening the prompt never rolls again.
        var payer = candidates[candidates.Length == 1 ? 0 : random.Next(candidates.Length)];
        var choices = Choices(frame, payer);
        frames.ReplaceTop(frame with { LucunPayer = payer });
        var name = players.At(frame.OwnerSeat).Name;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, payer, $"选择一张手牌置于{name}的武将牌上，称为“赂”。",
            choices.Select(c => c.Cards.Single()).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices, TargetSeat = payer,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(payer).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(SkillProgramEffectOp.CollectLucun)]
    internal PromptChoice ChooseAi(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var payer = players.At(prompt.PlayerSeat);
        var hand = zones.CardsAt(CardLocation.Hand(payer.Seat)).ToDictionary(card => card.Id);
        return prompt.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(hand[c.Cards.Single()], payer)).First();
    }

    [ProgramAnswer(Offer)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { LucunPayer: { } payer } frame || !CollectionStep(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != payer || prompt.TargetSeat != payer || !LargestHands(frame).Contains(payer) ||
            Choices(frame, payer).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !supplied.Cards.SequenceEqual(choice.Cards) || supplied.Targets.Count != 0 ||
            !supplied.Parameters.SequenceEqual(choice.Parameters))
            throw new InvalidOperationException("Lucun requires one current hand card of the selected payer.");
        var from = CardLocation.Hand(payer);
        var paid = zones.CardsAt(from).Single(card => card.Id == choice.Cards.Single());
        var pile = piles.EnsurePublicPileSource(frame, int.MaxValue);
        prompts.Clear();
        frames.ReplaceTop(frame with { LucunPayer = null, LucunTargets = null });
        movement.Move(paid, from, pile.Location, new("skill-program.mou:lucun.collect"),
            disclosure: CardMovementDisclosure.FaceUp);
        frames.AdvanceProgram(frame.Id);
    }
}
