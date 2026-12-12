using System.Globalization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramSelectionModule(ProgramSelectionStage.PhaseLimit, 927601, SkillProgramEffectOp.RecastChosenPlayersCard)]
internal sealed class AnliaoAllowance : IProgramSelectionPhaseLimitProvider
{
    public int? GetLimit(ProgramSelectionContext context, IProgramSelectionQueries queries)
    {
        var people = queries.Get<ISelectionParticipantQueries>();
        var factions = queries.Get<IProgramDrawFacts>();
        return people.Seats.Count(seat => people.IsAlive(seat) && factions.EffectiveFaction(seat) == "qun");
    }
}

[ProgramSelectionModule(ProgramSelectionStage.OrdinaryTarget, 927601, SkillProgramEffectOp.RecastChosenPlayersCard)]
internal sealed class AnliaoHolder : IProgramSelectionTargetFilter
{
    public bool Allows(ProgramSelectionContext context, int targetSeat, IProgramSelectionQueries queries)
    {
        var people = queries.Get<ISelectionParticipantQueries>();
        return people.IsAlive(targetSeat) && (people.HandCount(targetSeat) != 0 || people.EquipmentCount(targetSeat) != 0);
    }
}

internal sealed class RecastChosenPlayersCardDescriptor : ProgramOwnerChoiceDescriptor<RecastChosenPlayersCardDescriptor>,
    IBoundRecastSource
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RecastChosenPlayersCard;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectAndMoveOwnedCard,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new RequireSelectedTargetKind(SkillProgramTargetKind.AnyLiving)];

    public int MaximumMaterials => 1;
    public bool Accepts(ProgramSkillFrame frame, ProgramSkillCardSetBinding source) =>
        frame is { SkillId: Anliao.Skill, ActivationId: "recast", TriggerId: null, InstructionIndex: 1,
            SelectedTargetSeats: [var target], SelectedCardIds.Count: 0 } &&
        source is { Name: Anliao.Bind, CardIds.Count: 1, IsReadOnlySnapshot: false,
            SourceLocations: [{ Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: var holder }] } &&
        holder == target && source.SelectionActorSeat == frame.OwnerSeat;
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Anliao(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, CoreGameEngineProgramCardPaymentsEntries payments, IProgramBoundCardFacts cards,
    IProgramCardSetBindings sets, IBoundCardsRecastHost recast)
    : IProgramFrameOperation<RecastChosenPlayersCardDescriptor>
{
    internal const string Skill = "card:anliao", Bind = "anliao-card";
    private const string Action = "anliao-recast";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.RecastChosenPlayersCard;

    [ProgramCatalogValidation(927601)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Triggers.Count != 0 || program.Activations is not
            [{ Id: "recast", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1,
               TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerGame: null, UsesPerPhase: 1,
               Condition.Kind: SkillProgramConditionKind.Always, Effects: [{ Op: Op }] }])
            throw new InvalidOperationException($"{path}: Anliao needs one living holder and the live faction allowance.");
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "recast", TriggerId: null,
                InstructionIndex: 1, SelectedTargetSeats: [var target], SelectedCardIds.Count: 0, BoundCardsRecast: null } ||
            !players.At(frame.OwnerSeat).IsAlive || !players.At(target).IsAlive ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash)
            throw new InvalidOperationException("Anliao lost its original recast target.");
        return payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, target,
            [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Transfer).Select(choice => choice with
            {
                Id = new($"{Action}.{choice.Id.Value}"),
                Parameters = new Dictionary<string, string>(choice.Parameters) { ["program-action"] = Action }
            }).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var choices = Choices(frame);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        int target = frame.SelectedTargetSeats.Single();
        var message = $"选择{(target == frame.OwnerSeat ? "你自己" : cards.Name(target))}的一张牌重铸。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
            choices.SelectMany(c => c.Cards).ToArray(), [target], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, message)
        }, cards.IsHuman(frame.OwnerSeat));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderByDescending(c => (c.Parameters["source-zone"] == nameof(CardZoneKind.Hand)) ==
            (frame.SelectedTargetSeats.Single() == frame.OwnerSeat)).First();

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current is not
                { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Choices(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Anliao requires the chosen holder's original legal card slot.");

        var location = new CardLocation(Enum.Parse<CardZoneKind>(choice.Parameters["source-zone"]), frame.SelectedTargetSeats.Single());
        int slot = int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture);
        int id = choice.Cards is [var visible] ? visible : cards.CardsAt(location)[slot].Id;
        prompts.Clear();
        sets.SetProgramCardSet(frame.Id, Bind, [id], SkillProgramCardSetVisibility.Public, [location],
            selectionActorSeat: frame.OwnerSeat);
        if (recast.RecastBoundCards(frames.ActiveProgram(frame.Id), Bind) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
