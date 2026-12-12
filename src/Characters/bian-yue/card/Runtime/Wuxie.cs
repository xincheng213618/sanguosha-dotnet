using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ExchangeHandsWithOwnerDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ExchangeHandsWithOwner;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded), new ReadTargetSet(1, 1)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ExchangeHandsWithOwnerDescriptor>>().Begin(frame);
}

internal sealed class BottomHandDamageCardsDescriptor : ProgramOwnerChoiceDescriptor<BottomHandDamageCardsDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.BottomHandDamageCards;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectAndMoveOwnedCard,
        static (_, context) => context.PublicControlValue(0));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded), new ReadTargetSet(1, 1)];
}

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<int>? WuxieBottomOrder { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Wuxie(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements, DeferredRuntime<CoreGameEngineProgramHandExchangesRuntime> exchanges)
    : IProgramFrameOperation<ExchangeHandsWithOwnerDescriptor>, IProgramFrameOperation<BottomHandDamageCardsDescriptor>
{
    private const string Skill = "card:wuxie", Action = "wuxie-bottom";
    private const SkillProgramEffectOp Exchange = SkillProgramEffectOp.ExchangeHandsWithOwner;
    private const SkillProgramEffectOp Bottom = SkillProgramEffectOp.BottomHandDamageCards;

    [ProgramCatalogValidation(928301)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Exchange or Bottom)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Exchange or Bottom))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "swap", Window: SkillProgramTriggerWindow.AfterTurnEnded, Subject: SkillProgramTriggerSubject.Owner,
               TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: true, UsageLimit: null,
               Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [
                 { Op: SkillProgramEffectOp.SelectTargets, Target: SkillProgramEffectTarget.Owner,
                   TargetKind: SkillProgramTargetKind.OtherLiving, MinimumTargets: 1, MaximumTargets: 1,
                   TargetSetExpression: null, ValueExpression: null, Condition.Kind: SkillProgramConditionKind.Always },
                 { Op: Exchange }, { Op: Bottom }
               ] }])
            throw new InvalidOperationException($"{path}: Wuxie must exchange with one other player at the owner's actual turn end.");
    }

    private bool Current(ProgramSkillFrame frame, int step) =>
        frame is { SkillId: Skill, TriggerId: "swap", SelectedTargetSeats: [var other],
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded } context } &&
        frame.InstructionIndex == step && frame.OwnerSeat != other && cards.IsValidSeat(other) &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        context.OwnerSeat == frame.OwnerSeat && frames.ParentOf(frame.Id) is DeferredTurnEndFrame parent &&
        context.ParentFrameId == parent.Id && parent.OwnerSeat == frame.OwnerSeat;

    SkillProgramStepOutcome IProgramFrameOperation<ExchangeHandsWithOwnerDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frames.Top?.Id != frame.Id || !Current(frame, 2) || frame.WuxieBottomOrder is not null ||
            frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("Wuxie lost the owner or selected participant.");
        return exchanges.Value.ExchangeProgramSelectedTargetHands(frame, [frame.OwnerSeat, frame.SelectedTargetSeats[0]],
            CardMovementDisclosure.FaceDown);
    }

    SkillProgramStepOutcome IProgramFrameOperation<BottomHandDamageCardsDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frames.Top?.Id != frame.Id || !Current(frame, 3) || frame.WuxieBottomOrder is not null ||
            frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("Wuxie must finish the exchange and its movement triggers first.");
        return Place(frame, []);
    }

    private Card[] DamageCards(int seat) => cards.Hand(seat)
        .Where(card => ChangeParticipantMarkerDescriptor.IsDamageCard(card.Kind)).ToArray();

    private static PromptChoice Choice(ProgramSkillFrame frame, Card card, int position) =>
        new(new(FormattableString.Invariant($"{Action}.{frame.Id}.{position}.{card.Id}")),
            $"第{position}张 · {card.DisplayName}", [card.Id], [],
            new Dictionary<string, string> { ["program-action"] = Action });

    // Prompt one slot at a time. Even a large exchanged hand needs no permutations.
    private SkillProgramStepOutcome Place(ProgramSkillFrame frame, IReadOnlyList<int> order)
    {
        var owner = frame.OwnerSeat;
        var hand = DamageCards(owner);
        if (hand.Length == 0) return SkillProgramStepOutcome.Continue;
        var remaining = hand.Where(c => !order.Contains(c.Id)).ToArray();
        if (remaining.Length > 1)
        {
            frames.ReplaceTop(frame with { WuxieBottomOrder = order });
            var choices = remaining.Select(card => Choice(frame, card, order.Count + 1)).ToArray();
            var skill = content.Skill(Skill);
            var text = $"请从牌堆底向上安排伤害牌，选择第{order.Count + 1}张。";
            prompts.Set(new(DecisionKind.ProgramTrigger, owner, text, remaining.Select(c => c.Id).ToArray(), [], owner)
            {
                PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
                SkillPrompt = new(Skill, skill.Name, skill.Name, text)
            }, players.At(owner).IsHuman);
            return SkillProgramStepOutcome.AwaitChoice;
        }

        frames.ReplaceTop(frame with { WuxieBottomOrder = null });
        var ordered = order.Select(id => hand.Single(c => c.Id == id)).Append(remaining.Single()).ToArray();
        moves.MoveCards(ordered, CardLocation.Hand(owner), CardLocation.DrawPile,
            new("skill-program.card:wuxie.bottom"), disclosure: CardMovementDisclosure.FaceDown);
        moves.PlaceAtBottom(ordered.Select(c => c.Id).ToArray());
        return movements.AwaitBoundCardMovements(frame.Id, owner);
    }

    [ProgramAiChoice(Bottom)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) => prompt.Choices.First();

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { WuxieBottomOrder: { } order, PendingMovementContinuation: null } frame ||
            !Current(frame, 3) || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            supplied.Cards is not [var id] || supplied.Targets.Count != 0 || supplied.Parameters.Count != 1 ||
            supplied.Parameters.GetValueOrDefault("program-action") != Action)
            throw new InvalidOperationException("Wuxie requires an order from the original owner.");
        var hand = DamageCards(frame.OwnerSeat);
        if (hand.Length < order.Count + 2 || order.Distinct().Count() != order.Count ||
            order.Any(chosen => !hand.Any(card => card.Id == chosen)) || order.Contains(id) ||
            hand.SingleOrDefault(c => c.Id == id) is not { } card || supplied.Id != Choice(frame, card, order.Count + 1).Id)
            throw new InvalidOperationException("Only a remaining damage card can occupy this slot.");
        prompts.Clear();
        if (Place(frame, Array.AsReadOnly(order.Append(id).ToArray())) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 928301)]
    internal bool KeepIssued(ProgramSkillFrame frame) => Current(frame, 2) || Current(frame, 3);
}
