namespace CardGame.Core;

internal sealed class BindRandomOwnedZoneCardsDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.BindRandomOwnedZoneCards;
    public override ISkillProgramEffectHandler Handler { get; } = new BindRandomOwnedZoneCardsHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.CaptureSelectedCards, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "zone", "sampleDivisor", "resultBind");
        var zone = reader.RequiredEnum<CardZoneKind>("zone");
        var divisor = reader.RequiredInt("sampleDivisor");
        if (zone is not (CardZoneKind.WoodenOxGrain or CardZoneKind.BuquWound or CardZoneKind.Authority or
                CardZoneKind.Chunlao or CardZoneKind.PrivateReserve) || divisor < 2)
            throw new InvalidOperationException($"Invalid skill program at {reader.Path}: random selection requires an owned persistent zone and a sample divisor of at least two.");

        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), divisor, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind"), zones: [zone]);
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireActivationEntry(), new CaptureSourceCard(effect.ResultBind!, int.MaxValue, CardOwner: SkillProgramEffectTarget.Owner)];

    [ProgramCatalogValidation(7111)]
    private static void ValidateOpeningSample(string skillId, SkillProgram program)
    {
        if (program.Activations.Any(activation => activation.Effects.Skip(1)
                .Any(effect => effect.Op == SkillProgramEffectOp.BindRandomOwnedZoneCards)))
            throw new InvalidOperationException($"Skill program '{skillId}' must bind its random owned-zone sample as the opening activation instruction.");
    }
}

internal sealed class BindRandomOwnedZoneCardsHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.BindRandomOwnedZoneCards;

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        if (targetSeat != frame.OwnerSeat)
            throw new InvalidOperationException("A random owned-zone sample requires the original skill owner.");

        host.GetCapability<IBindRandomOwnedZoneCards>().Bind(frame, effect);
        return SkillProgramStepOutcome.Continue;
    }
}

internal interface IBindRandomOwnedZoneCards
{
    void Bind(ProgramSkillFrame frame, SkillProgramEffect effect);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class BindRandomOwnedZoneCardsRuntime(IProgramRuntimeFrames frames, ICardZoneQueries cards,
    IMatchRandomSource random, IProgramCardSetBindings bindings, IProgramContentQueries content) : IBindRandomOwnedZoneCards
{
    [ProgramActivationLegality(ProgramActivationLegalityPhase.BeforeOwnerFacts, 7111, SkillProgramEffectOp.BindRandomOwnedZoneCards)]
    private bool CanSample(ProgramActivationLegalityContext context) => context.Features.FirstInstruction is { } sample &&
        cards.Count(new CardLocation(sample.Zones.Single(), context.Owner.Seat)) > 0;

    public void Bind(ProgramSkillFrame supplied, SkillProgramEffect effect)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var paused = ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!)
            .GetPausedInstruction(frame.InstructionIndex).Effect;
        if (frame.OwnerSeat != supplied.OwnerSeat || frame.TriggerId is not null || frame.InstructionIndex != 1 ||
            paused.Op != SkillProgramEffectOp.BindRandomOwnedZoneCards || paused.Amount < 2 ||
            paused.Zones is not [var zone] || paused.ResultBind != effect.ResultBind ||
            paused.Amount != effect.Amount || !paused.Zones.SequenceEqual(effect.Zones) ||
            frame.CardSetBindings.Any(binding => binding.Name == paused.ResultBind))
            throw new InvalidOperationException("The random owned-zone sample does not match its original activation instruction.");

        var source = new CardLocation(zone, frame.OwnerSeat);
        var pool = cards.CardsAt(source).Select(card => card.Id).ToList();
        if (pool.Count == 0)
            throw new InvalidOperationException("The random owned-zone sample requires a nonempty source.");

        random.Shuffle(pool);
        var count = 1 + (pool.Count - 1) / paused.Amount;
        var selected = pool.Take(count).ToArray();
        bindings.SetProgramCardSet(frame.Id, paused.ResultBind!, selected, SkillProgramCardSetVisibility.Private,
            Enumerable.Repeat(source, selected.Length).ToArray(), selectionActorSeat: frame.OwnerSeat);
    }
}
