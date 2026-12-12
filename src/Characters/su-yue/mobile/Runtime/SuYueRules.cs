using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal static class SuYueRules
{
    internal const string GrantedSkill = "mobile:luocai";
    internal const int Capacity = 13;
    internal const string MaterialBind = "zhudian-materials";

    // The original instruction issues a number or a card partition. Both
    // entry paths must consume the same result and await its movement children.
    internal static void ValidateBindings(string path, string id, IReadOnlyList<SkillProgramActivation> activations,
        IReadOnlyList<SkillProgramTrigger> triggers)
    {
        static bool UsesOperation(IReadOnlyList<SkillProgramEffect> effects) =>
            effects.Any(e => e.Op is SkillProgramEffectOp.ResolveZhudian or SkillProgramEffectOp.ResolveLuocai);
        if (!activations.Any(a => UsesOperation(a.Effects)) && !triggers.Any(t => UsesOperation(t.Effects))) return;
        if (activations is not [{ MaxCards: 0, MaxTargets: 0, UsesPerTurn: null, UsesPerPhase: 1,
                UsesPerGame: null } active])
            throw new InvalidOperationException($"Invalid skill program at {path}: expected one cardless phase activation.");
        if (id == "mobile:zhudian" && active.Id == "zhudian" && triggers.Count == 0 &&
            active.Effects is [
                { Op: SkillProgramEffectOp.ResolveZhudian, ResultBind: { } result },
                { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, AwaitMovementTriggers: true,
                    AmountExpression: { Op: "number", Name: var amount } }] && amount == result)
            return;
        if (id == GrantedSkill && active.Id == "luocai" && IsCollection(active.Effects) &&
            triggers is [{ Id: "first-damage", Window: SkillProgramTriggerWindow.AfterDamageApplied,
                Subject: SkillProgramTriggerSubject.Owner, Optional: true,
                DamageOccurrence: SkillProgramDamageOccurrence.PerDamage } damage] && IsCollection(damage.Effects))
            return;
        throw new InvalidOperationException($"Invalid skill program at {path}: unexpected pile or reveal continuation.");
    }

    private static bool IsCollection(IReadOnlyList<SkillProgramEffect> effects) => effects is [
        { Op: SkillProgramEffectOp.ResolveLuocai },
        { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: ResolveLuocaiDescriptor.Taken,
            Destination: SkillProgramCardDestination.OwnerHand, ExceptBind: null,
            Condition.Kind: SkillProgramConditionKind.Always, AwaitMovementTriggers: true },
        { Op: SkillProgramEffectOp.MoveBoundCards, SourceBind: ResolveLuocaiDescriptor.Shown,
            Destination: SkillProgramCardDestination.DiscardPile, ExceptBind: ResolveLuocaiDescriptor.Taken,
            Condition.Kind: SkillProgramConditionKind.Always, AwaitMovementTriggers: true }];

    internal static PublicPersistentPileSource Pile(int seat)
    {
        var instance = ZhudianGrants.Instance(seat);
        return new(seat, GrantedSkill, instance, Capacity,
            CoreGameEnginePublicPileSourcesRuntime.PublicPileIdentity(GrantedSkill, instance));
    }

    internal static CardLocation Location(int seat) => Pile(seat).Location;

    internal static IReadOnlyList<Card> Cards(ICardZoneQueries zones, int seat) =>
        zones.PublicPileCardsOrEmpty(Location(seat));

    internal static int Benefits(int count) => count switch
    {
        >= Capacity => 4,
        >= 9 => 3,
        >= 5 => 2,
        > 0 => 1,
        _ => 0
    };
}

internal sealed class ResolveZhudianDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler, IBoundRecastSource, IInstancePileOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveZhudian;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.GainCards, static (_, context) => context.PublicControlValue(3));

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "resultBind");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0, reader.Condition(),
            resultBind: reader.RequiredIdentifier("resultBind"));
    }

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequirePublicPileActivation(), new CreateNumberBinding(effect.ResultBind!)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IZhudian>().Start(frame);

    public int MaximumMaterials => SuYueRules.Capacity;

    // The binding on the original frame survives all recast payment and draw children.
    public bool Accepts(ProgramSkillFrame frame, ProgramSkillCardSetBinding source)
    {
        if (frame.TriggerId is not null || source.Name != SuYueRules.MaterialBind ||
            frame.Zhudian is not { Stage: ZhudianStage.Recasting } draft || draft.Instruction != frame.InstructionIndex ||
            source.CardIds.Count == 0 || !source.CardIds.SequenceEqual(draft.Ids))
            return false;
        return draft.FromSeat is { } seat
            ? source.SourceLocations.All(location => location == SuYueRules.Location(seat))
            : source.SourceLocations.All(location => location.OwnerSeat == frame.OwnerSeat &&
                location.Zone is CardZoneKind.Hand or CardZoneKind.Equipment);
    }
}
