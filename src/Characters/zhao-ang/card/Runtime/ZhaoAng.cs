using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ExchangeViewedHandCardsDescriptor : ProgramOwnerChoiceDescriptor<ExchangeViewedHandCardsDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ExchangeViewedHandCards;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting), new ReadNumberBinding("lost")];
}

internal sealed record SushouSelection(IReadOnlyList<int> Viewed, IReadOnlyList<int> Take, IReadOnlyList<int> Return);

public sealed partial record ProgramSkillFrame
{
    internal SushouSelection? Sushou { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class ZhaoAng(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, IProgramCardSnapshotQueries snapshots,
    IMatchRandomSource random, DeferredRuntime<CoreGameEngineProgramHandExchangesRuntime> exchanges)
    : IProgramFrameOperation<ExchangeViewedHandCardsDescriptor>
{
    private const string Guard = "card:sushou", Rescue = "card:zhongjie", Action = "sushou-exchange";
    private const SkillProgramEffectOp Exchange = SkillProgramEffectOp.ExchangeViewedHandCards;

    [ProgramCatalogValidation(928200)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id == Rescue && (program.Activations.Count != 0 || program.Triggers is not [
            { Id: "rescue", Window: SkillProgramTriggerWindow.DyingEntering, Subject: SkillProgramTriggerSubject.Any,
              Optional: true, UsageScope: SkillUsageScope.Round, UsageLimit: 1, Condition.Kind: SkillProgramTriggerConditionKind.Always,
              Effects: [{ Op: SkillProgramEffectOp.SelectTarget, TargetKind: SkillProgramTargetKind.EventTarget },
                        { Op: SkillProgramEffectOp.Recover, Amount: 1, Target: SkillProgramEffectTarget.SelectedTarget,
                          Condition.Kind: SkillProgramConditionKind.Always },
                        { Op: SkillProgramEffectOp.Draw, Amount: 1, Target: SkillProgramEffectTarget.SelectedTarget,
                          Condition.Kind: SkillProgramConditionKind.Always, AwaitMovementTriggers: true }] }]))
            throw new InvalidOperationException($"{path}: Zhongjie requires one recovery and one draw for the original dying player.");
        if (program.Id != Guard && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Exchange)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Exchange))) return;
        if (program.Id != Guard || program.Activations.Count != 0 || program.Triggers is not [
            { Id: "own", TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Effects: [
                { Op: SkillProgramEffectOp.LoseHp, Amount: 1 },
                { Op: SkillProgramEffectOp.Draw, AmountExpression: { Op: "lostHp", Args: [{ Op: "owner" }] },
                  AwaitMovementTriggers: true }] },
            { Id: "other", TurnOwnerScope: SkillProgramTurnOwnerScope.OtherLiving, Effects: [
                { Op: SkillProgramEffectOp.LoseHp, Amount: 1 },
                { Op: SkillProgramEffectOp.CaptureNumber, ResultBind: "lost",
                  ValueExpression: { Op: "lostHp", Args: [{ Op: "owner" }] } },
                { Op: SkillProgramEffectOp.Draw, AmountExpression: { Op: "number", Name: "lost" },
                  AwaitMovementTriggers: true }, { Op: Exchange }] }] ||
            program.Triggers.Any(t => t is not { Window: SkillProgramTriggerWindow.PlayPhaseStarting, Optional: true,
                Subject: SkillProgramTriggerSubject.Owner, UsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always } ||
                t.Effects.Any(e => e is not { Target: SkillProgramEffectTarget.Owner, TargetReference: null,
                    Condition.Kind: SkillProgramConditionKind.Always })))
            throw new InvalidOperationException($"{path}: Sushou requires HP loss before drawing and a frozen limit on another player's Play.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 928200, SkillProgramEffectOp.Recover)]
    internal bool CausedByLoss(ProgramTriggerLegalityContext gate) => gate.SkillId != Rescue ||
        gate.WindowContext is { TargetSeat: { } victim } window &&
        frames.ParentOf(window.ParentFrameId) is DyingFrame dying && dying.VictimSeat == victim &&
        dying.Continuation is DyingContinuationKind.ProgramSkill or DyingContinuationKind.AttackHpLoss or
            DyingContinuationKind.NativeRuleHpLoss or DyingContinuationKind.SkillInvocation or DyingContinuationKind.WenhePoison;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 928201, SkillProgramEffectOp.LoseHp)]
    internal bool UniqueLargestHand(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Guard) return true;
        if (gate.WindowContext?.TargetSeat is not { } actor || !players.At(actor).IsAlive) return false;
        int count = cards.Hand(actor).Count;
        return players.Players.All(p => !p.IsAlive || p.Seat == actor || cards.Hand(p.Seat).Count < count);
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, 928201)]
    internal bool ContinueIssued(ProgramSkillFrame frame) =>
        frame is { SkillId: Guard or Rescue, InstructionIndex: >= 1 } && players.At(frame.OwnerSeat).IsAlive;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var actor = ExchangeActor(frame);
        if (frame.Sushou is not null)
            throw new InvalidOperationException("Sushou already has a private hand sample.");
        if (!players.At(actor).IsAlive || !players.At(frame.OwnerSeat).IsAlive)
            return SkillProgramStepOutcome.Continue;
        var hand = cards.Hand(actor);
        if (hand.Count < 2) return SkillProgramStepOutcome.Continue;
        var sample = random.Sample(hand, hand.Count / 2).Select(c => c.Id).ToArray();
        Offer(frame with { Sushou = new(Array.AsReadOnly(sample), [], []) });
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private int ExchangeActor(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Guard, TriggerId: "other", InstructionIndex: 4,
                NativeDraw: null, PendingMovementContinuation: null,
                WindowContext: { Window: SkillProgramTriggerWindow.PlayPhaseStarting, TargetSeat: { } actor } context } ||
            !cards.IsValidSeat(actor) || actor == frame.OwnerSeat || frames.ParentOf(frame.Id)?.Id != context.ParentFrameId ||
            frame.GameplayHash != content.Skill(Guard).Program!.GameplayHash)
            throw new InvalidOperationException("Sushou requires the original other player's Play after its draw.");
        return actor;
    }

    private static int Limit(ProgramSkillFrame frame) =>
        ProgramExpressionCapturedNumbers.Read(frame, "lost") ?? throw new InvalidOperationException("Missing Sushou draw count.");

    private IEnumerable<Card> Available(int seat, IReadOnlyList<int> selected) =>
        cards.Hand(seat).Where(c => !selected.Contains(c.Id));

    private PromptChoice[] Options(ProgramSkillFrame frame)
    {
        var selection = frame.Sushou!;
        int actor = ExchangeActor(frame);
        var held = cards.Hand(actor);
        if (selection.Viewed.Count != held.Count / 2 || selection.Viewed.Count == 0 ||
            selection.Viewed.Distinct().Count() != selection.Viewed.Count ||
            selection.Viewed.Any(id => !held.Any(c => c.Id == id)) ||
            selection.Take.Count > Limit(frame) || selection.Take.Count - selection.Return.Count is < 0 or > 1 ||
            selection.Take.Distinct().Count() != selection.Take.Count || selection.Take.Except(selection.Viewed).Any() ||
            selection.Return.Distinct().Count() != selection.Return.Count ||
            selection.Return.Any(id => cards.Location(id) != CardLocation.Hand(frame.OwnerSeat)))
            throw new InvalidOperationException("Sushou requires distinct pairs from the original sample and the owner's hand.");
        var take = selection.Take.Count == selection.Return.Count;
        var own = Available(frame.OwnerSeat, selection.Return).ToArray();
        var options = new List<PromptChoice>();
        PromptChoice Choice(string label, int? id = null) =>
            new(new(FormattableString.Invariant($"{Action}.{frame.Id}.{selection.Take.Count}.{selection.Return.Count}.{id}")),
                label, id.HasValue ? [id.Value] : [], [], new Dictionary<string, string> { ["program-action"] = Action });
        if (take)
        {
            options.Add(Choice(selection.Take.Count == 0 ? "不替换" : $"替换已选的{selection.Take.Count}张牌"));
            if (own.Length == 0 || selection.Take.Count >= Limit(frame)) return options.ToArray();
        }
        var candidates = take ? Available(actor, selection.Take).Where(c => selection.Viewed.Contains(c.Id)) : own;
        foreach (var card in candidates)
            options.Add(Choice($"{(take ? "获得" : "换出")}【{CoreGameEnginePublicPersistentPilesRuntime.PublicPileCardLabel(card)}】", card.Id));
        return options.ToArray();
    }

    private void Offer(ProgramSkillFrame frame)
    {
        frames.ReplaceTop(frame);
        var choices = Options(frame);
        var skill = content.Skill(Guard);
        var selection = frame.Sushou!;
        var text = selection.Take.Count == selection.Return.Count
            ? $"观看{cards.Name(frame.WindowContext!.TargetSeat!.Value)}的{selection.Viewed.Count}张手牌。已选{selection.Take.Count}对，至多替换{Limit(frame)}对。"
            : "请选择一张自己的手牌换出。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text,
            choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Guard, skill.Name, skill.Name, text)
        }, cards.IsHuman(frame.OwnerSeat));
    }

    [ProgramViewContributor(ProgramViewContribution.PrivateCards, 928201)]
    internal IEnumerable<CardSnapshot> Viewed(int viewer)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Guard, Sushou: { } selection,
                WindowContext.TargetSeat: { } actor } frame || viewer != frame.OwnerSeat ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Guard } prompt || prompt.PlayerSeat != viewer)
            return [];
        return cards.Hand(actor).Where(c => selection.Viewed.Contains(c.Id)).Select(snapshots.Snapshot);
    }

    [ProgramAiChoice(Exchange)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var selection = frame.Sushou!;
        var owner = players.At(frame.OwnerSeat);
        var give = Available(frame.OwnerSeat, selection.Return).MinBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(c, owner));
        if (selection.Take.Count > selection.Return.Count)
            return prompt.Choices.Single(c => c.Cards.Single() == give!.Id);
        var best = cards.Hand(frame.WindowContext!.TargetSeat!.Value)
            .Where(c => prompt.ValidCardIds.Contains(c.Id)).MaxBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(c, owner));
        return best is not null && give is not null &&
            CoreNativeAiDecisionsRuntime.GetKeepValue(best, owner) > CoreNativeAiDecisionsRuntime.GetKeepValue(give, owner)
            ? prompt.Choices.Single(c => c.Cards.Contains(best.Id)) : prompt.Choices.Single(c => c.Cards.Count == 0);
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Guard, TriggerId: "other", InstructionIndex: 4,
                Sushou: { } selection, WindowContext.TargetSeat: { } actor } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Guard } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } option || supplied.Targets.Count != 0 ||
            !option.Cards.SequenceEqual(supplied.Cards) || !option.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Sushou requires a current private hand choice.");
        prompts.Clear();
        if (option.Cards is [var id])
        {
            var next = selection.Take.Count == selection.Return.Count
                ? selection with { Take = [.. selection.Take, id] }
                : selection with { Return = [.. selection.Return, id] };
            Offer(frame with { Sushou = next });
            return;
        }
        frames.ReplaceTop(frame = frame with { Sushou = null });
        if (selection.Take.Count == 0)
        {
            frames.AdvanceProgram(frame.Id);
            return;
        }
        exchanges.Value.ExchangeEqualHandCards(frame, frame.OwnerSeat, selection.Return, actor, selection.Take);
    }
}
