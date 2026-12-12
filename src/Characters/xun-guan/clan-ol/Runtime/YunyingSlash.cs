using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class UseBlackHandSlashDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.UseBlackHandSlash;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Damage,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (targetSeat != frame.OwnerSeat || frame.TriggerId != "ending" || frame.SkillId != "clan:yunying")
            throw new InvalidOperationException("Yunying requires the original owner's ending trigger.");
        return host.GetCapability<IYunyingSlash>().ChooseTarget(frame);
    }
}

internal interface IYunyingSlash : IProgramRuntimeOperations
{
    SkillProgramStepOutcome ChooseTarget(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class YunyingSlash(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    IYunyingQueries queries, CoreNativeCardAppearanceEntries appearance, CoreGameEngineCardUseModulesEntries cards,
    CoreGameEngineCardConversionsEntries conversions, CoreProgramParticipantPhaseOperationsEntries permissions,
    CoreProgramCardLegalityEntries legality, IAppliedCardActionRestrictions restrictions,
    CoreGameEnginePlayCardHistoryEntries history, CoreNativeTargetLegalityEntries targets,
    CoreGameEngineProgramLifecycleEntries lifecycle, CoreNativeSlashUseEntries slashes) : IYunyingSlash
{
    private const string Action = "yunying-slash";
    private sealed record Offer(CardConversionSource Source, Card[] Materials, IReadOnlyList<int> Targets);

    private Offer? Prepare(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame.SkillId != "clan:yunying" || frame.TriggerId != "ending" ||
            frame.InstructionIndex != 1 || frame.GameplayHash != content.Skill(frame.SkillId).Program!.GameplayHash ||
            frame.WindowContext is not { Window: SkillProgramTriggerWindow.TurnEnding } context ||
            frames.ParentOf(frame.Id) is not TurnEndingBoundaryFrame parent || parent.Id != context.ParentFrameId)
            throw new InvalidOperationException("Yunying lost its ending-phase parent or Slash instruction.");
        var actor = participants.At(frame.OwnerSeat);
        if (!actor.IsAlive || !lifecycle.CanInvokeProgramSkill(frame) || frame.Yunying?.Slash != true) return null;

        // The entire black hand is one payment. A restriction on a required card cannot shrink it.
        var hand = CardLocation.Hand(actor.Seat);
        var materials = zones.CardsAt(hand)
            .Where(card => appearance.EffectiveSuit(actor, card, hand) is Suit.Spade or Suit.Club).ToArray();
        if (materials.Length == 0 || cards.IsTurnHandCardGroupRestricted(actor, materials) ||
            materials.Any(card => conversions.HasProgramCardIdentity(actor, card))) return null;

        var source = new CardConversionSource(frame.SkillId, frame.TriggerId, actor.Seat, frame.SkillInstanceId);
        var ids = materials.Select(card => card.Id).ToArray();
        var suit = history.CaptureUsedCardSuit(actor.Seat, ids, materials[0]);
        if (permissions.IsTurnPhysicalUseForbidden(actor.Seat, ids) ||
            restrictions.IsMaterialUseForbidden(actor.Seat, ids, suit) ||
            !legality.IsProgramViewAsAllowed(actor, CardKind.Slash, ids, source, forResponse: false)) return null;

        var seats = targets.GetVirtualSlashTargetSeats(actor, participants.Players, CardKind.Slash,
            physicalSuit: suit, effectiveColor: false, effectiveRank: materials is [{ Rank: > 0 } single] ? single.Rank : null,
            physicalCardIds: ids, ignoreDistance: true, conversionSource: source, countsTowardLimit: false);
        return seats.Count == 0 ? null : new(source, materials, seats);
    }

    private PromptChoice Choice(long id, int seat) =>
        new(new(FormattableString.Invariant($"{Action}.{id}.{seat}")),
            $"对{participants.At(seat).Name}使用【杀】", [], [seat],
            new Dictionary<string, string> { ["program-action"] = Action });

    public SkillProgramStepOutcome ChooseTarget(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame.Yunying is not null || queries.Conditions(frame.OwnerSeat) is not { } conditions)
            throw new InvalidOperationException("Yunying must begin with an eligible last exchange.");
        // A nested first-black use can replace the last holder while this Slash is resolving.
        frames.ReplaceTop(frame = frame with { Yunying = conditions });
        if (Prepare(frame) is not { } offer) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            "云影：将所有黑色手牌当作一张【杀】使用，请选择目标。", [], offer.Targets, frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description),
            Choices = offer.Targets.Select(seat => Choice(frame.Id, seat)).ToArray()
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(SkillProgramEffectOp.UseBlackHandSlash)]
    internal PromptChoice ChooseAi(PendingDecision decision) =>
        lifecycle.SelectAiProgramTargets(decision, SkillProgramTargetAiOrder.HostileThenHandCount);

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat ||
            choice.Cards.Count != 0 || choice.Targets is not [var seat] || Prepare(frame) is not { } offer ||
            !offer.Targets.Contains(seat) || choice.Id != Choice(frame.Id, seat).Id)
            throw new InvalidOperationException("Yunying requires a current legal target for the full black hand.");

        prompts.Clear();
        // Native attack completion resumes this exact program at the following instruction.
        slashes.ResolveSlashCore(participants.At(frame.OwnerSeat), participants.At(seat), offer.Materials[0],
            CardKind.Slash, frame.OwnerSeat, physicalCards: offer.Materials, countsTowardSlashLimit: false,
            conversionSource: offer.Source, programSkillCardUseFrameId: frame.Id);
    }
}
