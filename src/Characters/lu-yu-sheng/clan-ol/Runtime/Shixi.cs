using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using TrickOption = CardGame.Core.GameEngine.ProgramOrdinaryTrickUseOption;

namespace CardGame.Core;

internal sealed class RecordShixiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RecordShixi;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.CaptureNumber, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted), new RequireCardActionActor()];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<RecordShixiDescriptor>>().Begin(frame);
}

internal sealed class UseShixiDescriptor : ProgramOwnerChoiceDescriptor<UseShixiDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.UseShixi;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.UseSelectedCardsAs,
        static (_, context) => context.PublicControlValue(4));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry()];
}

internal sealed record ShixiName(Suit Suit, CardKind Kind);
internal sealed record ShixiPayment(ShixiName Name, TrickOption Option, IReadOnlyList<int> Cards);

public sealed partial class CharacterState
{
    internal IReadOnlyList<ShixiName> ShixiNames { get; set; } = [];
}

public sealed partial record ProgramSkillFrame
{
    internal ShixiPayment? Shixi { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shixi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    CoreNativeCardAppearanceEntries appearance, CoreGameEngineProgramAtomicCardMovesEntries movement,
    IRecordedTrickUses tricks, IProgramChildWindows children, CoreMatchLogEntries log)
    : IProgramFrameOperation<RecordShixiDescriptor>, IProgramFrameOperation<UseShixiDescriptor>
{
    private const int Order = 924800;
    private const SkillProgramEffectOp Record = SkillProgramEffectOp.RecordShixi, Use = SkillProgramEffectOp.UseShixi;
    private const string Skill = "clan:shixi", Choose = "shixi-use";

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Record or Use)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Record or Use))) return;
        if (program.Id != Skill || program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers is not
            [{ Id: "record", Window: SkillProgramTriggerWindow.CardUseCommitted, Optional: false,
               OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: false, IsSkillInvocation: false,
               MarkerCost: null, UsageLimit: null, UsageScope: null, DynamicUsageLimit: null,
               CardCategories.Count: 0, CardKinds.Count: 0, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Record, Target: SkillProgramEffectTarget.Owner }] }] ||
            program.Activations is not
            [{ Id: "use", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0, UsesPerTurn: null, UsesPerPhase: null,
               Effects: [{ Op: Use, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Shixi needs the owner's declaration and an unmetered Play activation.");
    }

    // A single-target trick is determined by its native targeting rule. Draw Two
    // targets its user. Borrowed Sword designates the wielder, not the Slash victim.
    private ShixiName? Name(CharacterState owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame { Action: { } action } ||
            action.ActorSeat != owner.Seat || action.ActionId != use.CardActionId || action.Type != CardActionType.Use ||
            action.EffectiveSuit is not { } suit || suit == Suit.None || owner.ShixiNames.Any(n => n.Suit == suit) ||
            action.EffectiveKind is not (CardKind.Duel or CardKind.FireAttack or CardKind.DrawTwo or CardKind.Snatch or
                CardKind.Dismantlement or CardKind.BorrowedSword or CardKind.QizhengXiangsheng or CardKind.UnexpectedAssault))
            return null;
        return new(suit, action.EffectiveKind);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Record)]
    internal bool CanRecord(ProgramTriggerLegalityContext gate) => Name(gate.Owner, gate.Context) is not null;

    SkillProgramStepOutcome IProgramFrameOperation<RecordShixiDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var owner = players.At(frame.OwnerSeat);
        if (frame is not { SkillId: Skill, TriggerId: "record", InstructionIndex: 1 } ||
            frames.ParentOf(frame.Id)?.Id != frame.WindowContext?.ParentFrameId ||
            Name(owner, frame.WindowContext) is not { } name)
            throw new InvalidOperationException("Shixi lost its original suited trick declaration.");
        owner.ShixiNames = [.. owner.ShixiNames, name];
        log.AddLog("SkillTriggered", $"{owner.Name} 的【拾昔】记录了{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(name.Suit)}【{CardCatalog.Get(name.Kind).DisplayName}】。", owner.Seat);
        return SkillProgramStepOutcome.Continue;
    }

    private IEnumerable<ShixiPayment> Options(CharacterState actor)
    {
        if (!actor.IsAlive || actor.ShixiNames.Count == 0) yield break;
        var hand = zones.CardsAt(CardLocation.Hand(actor.Seat));
        var equipment = zones.CardsAt(CardLocation.Equipment(actor.Seat));
        var bySuit = hand.Concat(equipment).ToLookup(card => appearance.EffectiveSuit(actor, card), card => card.Id);
        foreach (var name in actor.ShixiNames)
        {
            var ids = bySuit[name.Suit].ToArray();
            if (ids.Length == 0) continue;
            // The payment precedes use. A spent mount cannot supply range and
            // the caster cannot reveal a hand that the payment will empty.
            var mount = name.Kind == CardKind.Snatch ? equipment.FirstOrDefault(c =>
                ids.Contains(c.Id) && EquipmentCatalog.Get(c.Kind).Slot == EquipmentSlot.OffensiveHorse) : null;
            var emptyHand = name.Kind == CardKind.FireAttack && hand.All(c => ids.Contains(c.Id));
            foreach (var option in tricks.Options(actor.Seat, name.Kind, mount?.Id))
                if (!emptyHand || !option.TargetSeats.Contains(actor.Seat))
                    yield return new(name, option, ids);
        }
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, Use)]
    internal bool CanUse(ProgramActivationLegalityContext context) => Options(context.Owner).Any();

    private static PromptChoice Choice(ProgramSkillFrame frame, ShixiPayment payment)
    {
        var name = payment.Name;
        var option = payment.Option;
        return new(new(FormattableString.Invariant($"{Choose}.{frame.Id}.{name.Suit}.{option.Id.Value}")),
            $"将{payment.Cards.Count}张{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(name.Suit)}牌置入弃牌堆，{option.Description}",
            payment.Cards, option.TargetSeats, new Dictionary<string, string>
            {
                ["program-action"] = Choose, ["suit"] = name.Suit.ToString(), ["kind"] = name.Kind.ToString()
            });
    }

    private bool IsActivation(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: null, ActivationId: "use", InstructionIndex: 1,
            SelectedCardIds.Count: 0, SelectedTargetSeats.Count: 0, HistoricalTrickResponse: null } &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    SkillProgramStepOutcome IProgramFrameOperation<UseShixiDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!IsActivation(frame) || frame.Shixi is not null)
            throw new InvalidOperationException("Shixi needs the original Play activation.");
        var owner = players.At(frame.OwnerSeat);
        var options = Options(owner).Select(payment => Choice(frame, payment)).ToArray();
        if (options.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, "选择记录的锦囊与目标，将对应花色的所有手牌和装备牌置入弃牌堆。",
            options.SelectMany(c => c.Cards).Distinct().ToArray(), options.SelectMany(c => c.Targets).Distinct().ToArray(), owner.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Use)]
    internal PromptChoice ChooseUse(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderBy(c => c.Cards.Count).ThenByDescending(c => c.Parameters["kind"] == nameof(CardKind.DrawTwo))
            .ThenBy(c => c.Targets.Count == 0 ? 0 : players.At(c.Targets[0]).Hp).First();

    [ProgramAnswer(Choose)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Shixi: null } frame || !IsActivation(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(players.At(frame.OwnerSeat)).SingleOrDefault(p => Choice(frame, p).Id == supplied.Id) is not { } payment ||
            !payment.Cards.SequenceEqual(supplied.Cards) || !payment.Option.TargetSeats.SequenceEqual(supplied.Targets) ||
            !Choice(frame, payment).Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Shixi requires the entire original suit and a legal target option.");
        prompts.Clear();
        ProgramStageRuntime.Issue(frames, frame with
        {
            Shixi = payment, PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        }, active => movement.MoveProgramCardsFromMultipleSources(payment.Cards, CardLocation.DiscardPile,
            new("skill-program.clan:shixi.place"), producerFrameId: active.Id));
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Shixi: { } payment } frame || frame.Id != id) return false;
        if (!IsActivation(frame) || frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Shixi lost its original payment.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(id) with { Shixi = null, PendingMovementContinuation = null };
        var option = players.At(frame.OwnerSeat).IsAlive
            ? tricks.Options(frame.OwnerSeat, payment.Name.Kind).SingleOrDefault(o =>
                o.Id == payment.Option.Id && o.TargetSeats.SequenceEqual(payment.Option.TargetSeats) &&
                o.TargetCardId == payment.Option.TargetCardId)
            : null;
        if (option is null)
        {
            frames.ReplaceTop(frame);
            frames.AdvanceProgram(id);
            return true;
        }
        frames.ReplaceTop(frame = frame with { HistoricalTrickResponse = new(payment.Name.Kind) });
        tricks.Issue(frame, option);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) => frame.Shixi is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Drain(ProgramSkillFrame frame) =>
        frame.SkillId == Skill && (frame.Shixi is not null || frame.HistoricalTrickResponse?.ChildUseId is not null);
}
