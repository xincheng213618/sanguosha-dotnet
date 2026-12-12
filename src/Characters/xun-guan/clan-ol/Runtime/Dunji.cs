using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal (int Turn, long Action) FirstBlackUse { get; set; }
}

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DunjiHolder { get; init; }
}

public sealed record DunjiSubstitute(int CardId, long Entry);

public sealed partial record CardUseFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DunjiSubstitute? Dunji { get; init; }
}

internal sealed class ResolveDunjiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveDunji;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualCardUseHistory |
        ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Gift,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted), new RequireCardActionActor()];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IDunji>().Begin(frame);

    [ProgramCatalogValidation(924294)]
    private static void Validate(string path, SkillProgram program)
    {
        if (program.Id is not ("clan:dunji" or "clan:yunying") && !program.Triggers.Any(t =>
            t.Effects.Any(e => e.Op is SkillProgramEffectOp.ResolveDunji or SkillProgramEffectOp.UseBlackHandSlash or
                SkillProgramEffectOp.RefillYunying))) return;
        if (program.Triggers is [{ Optional: false } t] && (program.Id, t.Id) switch
            {
                ("clan:dunji", "first-black") => t is { Window: SkillProgramTriggerWindow.CardUseCommitted,
                    IncludeResponseUses: true, OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Effects: [{ Op: SkillProgramEffectOp.ResolveDunji }] },
                ("clan:yunying", "ending") => t is { Window: SkillProgramTriggerWindow.TurnEnding,
                    Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
                    Effects: [{ Op: SkillProgramEffectOp.UseBlackHandSlash }, { Op: SkillProgramEffectOp.RefillYunying }] },
                _ => false
            }) return;
        throw new InvalidOperationException($"{path}: Dunji requires a committed use and Yunying an ordered ending-phase Slash and refill.");
    }
}

internal sealed class DunjiCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => "clan:dunji";

    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Window: SkillProgramTriggerWindow.CardUseCommitted, Optional: false, IncludeResponseUses: true,
            OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Subject: null, UsageScope: null, UsageLimit: null,
            Condition.Kind: SkillProgramTriggerConditionKind.Always, Effects: [{ Op: SkillProgramEffectOp.ResolveDunji }] })
            throw new InvalidOperationException("Dunji observes the actor's first black use in every actual turn.");
    }
}

internal interface IDunji : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class DunjiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess participants, IProgramTurnQueries turn, ICardZoneQueries zones,
    ICardZoneEntryQueries entries, IProgramBoundCardMovementOperations movements, INativeMaterialClaims claims,
    CoreGameEngineProgramAtomicCardMovesEntries atomic, IProgramMovementWindows windows,
    CoreGameEngineProgramLifecycleEntries lifecycle, CoreGameEngineNationalSkillsEntries skills) : IDunji
{
    private const string Target = "dunji-target", Exchange = "dunji-exchange";

    // A native use commits before its target-confirmation acceptance event. A Dodge or
    // Nullification uses the response admission instead and has no declaration of its own.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924297)]
    internal void Declare(CardUseDeclaredEvent declared)
    {
        if (frames.Find(declared.ResolutionId) is CardUseFrame { Action: { } action }) Record(action, turn.TurnNumber);
    }

    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 924298)]
    internal void Observe(ActualCardActionRecordedEvent accepted)
    {
        if (accepted.IsSelfNativeResponseUse || accepted.Action.Type == CardActionType.Use)
            Record(accepted.Action, accepted.ActualTurn);
    }

    private void Record(CardActionContext action, int number)
    {
        if (action.EffectiveIsRed != false || !content.HasTriggerOperation(SkillProgramEffectOp.ResolveDunji)) return;
        var actor = participants.At(action.ActorSeat);
        if (actor.FirstBlackUse.Turn != number)
            actor.FirstBlackUse = (number, action.ActionId);
    }

    [ProgramTargetWindow(ProgramTargetWindowStage.BeforeEquipmentPlacement, 924294)]
    internal bool BeforePlacement(CardUseFrame use) => use.Action is { EffectiveIsRed: false } action &&
        participants.At(action.ActorSeat) is { } owner && owner.FirstBlackUse == (turn.TurnNumber, action.ActionId) &&
        skills.HasRuntimeSkill(owner, "clan:dunji") && participants.Players.Any(HasHand);

    private bool HasHand(CharacterState player) => player.IsAlive && zones.Count(CardLocation.Hand(player.Seat)) > 0;

    private bool Available(ProgramCardTriggerWindowFrame window, CharacterState owner)
    {
        var action = window.Action;
        if (action.ActorSeat != owner.Seat || owner.FirstBlackUse != (turn.TurnNumber, action.ActionId) ||
            action.PhysicalCards.Count == 0) return false;
        if (action.Type == CardActionType.Response)
            return window.CompletedResponseReturn is { IsCommitted: true } && action.PhysicalCards.All(card =>
                zones.GetLocation(card.CardId) is { Zone: CardZoneKind.DiscardPile or CardZoneKind.Processing });
        return frames.Find(window.ParentFrameId) is CardUseFrame { Action: { } original, Dunji: null } use &&
            original.ActionId == action.ActionId && action.PhysicalCards.All(card =>
                zones.GetLocation(card.CardId) == CardLocation.Processing && !claims.HasRelinquishedMaterial(use.Id, card.CardId));
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 924294, SkillProgramEffectOp.ResolveDunji)]
    internal bool CanExchange(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext is { Window: SkillProgramTriggerWindow.CardUseCommitted } context &&
        frames.Find(context.ParentFrameId) is ProgramCardTriggerWindowFrame window &&
        Available(window, gate.Owner) && participants.Players.Any(HasHand);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        Prompt(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private IReadOnlyList<PromptChoice> Choices(ProgramSkillFrame frame) => frame.DunjiHolder is { } seat
        ? zones.CardsAt(CardLocation.Hand(seat)).Select(card => new PromptChoice(new($"{Exchange}.{frame.Id}.{card.Id}"),
            $"交换【{card.DisplayName}】", [card.Id], [], new Dictionary<string, string> { ["program-action"] = Exchange })).ToArray()
        : participants.Players.Where(HasHand).Select(player => new PromptChoice(new($"{Target}.{frame.Id}.{player.Seat}"),
            player.Name, [], [player.Seat], new Dictionary<string, string> { ["program-action"] = Target })).ToArray();

    private void Prompt(ProgramSkillFrame frame)
    {
        var actor = frame.DunjiHolder ?? frame.OwnerSeat;
        var skill = content.Skill(frame.SkillId);
        var choices = Choices(frame);
        if (choices.Count == 0) throw new InvalidOperationException("Dunji requires a legal mandatory exchange.");
        prompts.Set(new(DecisionKind.ProgramTrigger, actor, frame.DunjiHolder is null ?
            "遁迹：选择一名有手牌的角色。" : "遁迹：选择一张手牌交换本次使用的牌。",
            choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, participants.At(actor).IsHuman);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveDunji)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.DunjiHolder is not { } holder)
            return decision.Choices.FirstOrDefault(c => c.Targets.Contains(frame.OwnerSeat)) ?? decision.Choices[0];
        var hand = zones.CardsAt(CardLocation.Hand(holder));
        return decision.Choices.OrderBy(c => hand.Single(card => card.Id == c.Cards.Single()).Kind switch
        {
            CardKind.Peach => 3, CardKind.Dodge or CardKind.Nullification => 2, _ => 1
        }).First();
    }

    [ProgramAnswer(Target)]
    internal void ChooseTarget(PromptChoice choice) => Answer(choice, false);

    [ProgramAnswer(Exchange)]
    internal void ChoosePayment(PromptChoice choice) => Answer(choice, true);

    private void Answer(PromptChoice choice, bool paying)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: "clan:dunji", TriggerId: "first-black", InstructionIndex: 1 } frame ||
            frame.DunjiHolder.HasValue != paying || prompts.Current?.PlayerSeat != (frame.DunjiHolder ?? frame.OwnerSeat) ||
            !lifecycle.CanInvokeProgramSkill(frame) || !Choices(frame).Any(c => c.Id == choice.Id &&
                c.Cards.SequenceEqual(choice.Cards) && c.Targets.SequenceEqual(choice.Targets)))
            throw new InvalidOperationException("Dunji requires the original actor and a current exchange choice.");
        var window = CommittedUseWindow.Require(frames, frame);
        var owner = participants.At(frame.OwnerSeat);
        if (!Available(window, owner)) throw new InvalidOperationException("Dunji lost the original black use.");

        prompts.Clear();
        if (frame.DunjiHolder is not { } holder)
        {
            frames.ReplaceTop(frame = frame with { DunjiHolder = choice.Targets.Single() });
            Prompt(frame);
            return;
        }

        var hand = CardLocation.Hand(holder);
        var payment = zones.CardsAt(hand).Single(card => card.Id == choice.Cards.Single());
        var ids = window.Action.PhysicalCards.Select(card => card.CardId).ToArray();
        var native = window.Action.Type == CardActionType.Use;
        // One batch preserves the holder's hand-size transition. Losing a hand card
        // does not imply losing the last hand card when a replacement arrives with it.
        atomic.MoveProgramCardsFromMultipleSources([payment.Id, .. ids], hand, new("skill-program.clan:dunji.exchange"),
            (_, records) =>
            {
                var paid = records.Single(move => move.CardId == payment.Id);
                if (paid.From != hand || paid.To != CardLocation.Processing)
                    throw new InvalidOperationException("Dunji requires its actual replacement entry.");
                var deliveries = records.Where(move => move.CardId != payment.Id).ToArray();
                if (native)
                {
                    var use = (CardUseFrame)frames.Find(window.ParentFrameId)!;
                    frames.Replace(use.Id, use with { Dunji = new(payment.Id, paid.Sequence) });
                    claims.CaptureDelivery(use.Id, deliveries);
                }
                else if (window.CompletedResponseReturn?.Kind == ProgramCompletedResponseKind.Dodge &&
                         frames.Find(window.ParentFrameId) is CardUseFrame incoming)
                    frames.Replace(incoming.Id, incoming.WithResponseDelivery(window.Action, deliveries));
            }, destinationForCard: (card, _) => card.Id == payment.Id ? CardLocation.Processing : hand,
            disclosure: CardMovementDisclosure.FaceUp);
        if (!native)
            movements.Move(payment, CardLocation.Processing, CardLocation.DiscardPile, CardMoveReasons.ResponseFinished);
        owner.LastDunjiTarget = holder;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with
        {
            DunjiHolder = null, PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        if (windows.Begin(frame.Id, frame.OwnerSeat)) return;
        frames.ReplaceTop(frames.ActiveProgram(frame.Id) with { PendingMovementContinuation = null });
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, 924294)]
    internal void Finish(CardUseFinishedEvent completed)
    {
        if (frames.Find(completed.ResolutionId) is not CardUseFrame { Dunji: { } paid } use) return;
        frames.Replace(use.Id, use with { Dunji = null });
        if (entries.CurrentEntry(CardLocation.Processing, paid.CardId) != paid.Entry) return;
        var card = zones.CardsAt(CardLocation.Processing).Single(c => c.Id == paid.CardId);
        movements.Move(card, CardLocation.Processing, CardLocation.DiscardPile, CardMoveReasons.UseFinished);
    }
}
