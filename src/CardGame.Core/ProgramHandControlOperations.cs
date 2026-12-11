namespace CardGame.Core;

internal interface IHandControlProgramHost
{
    SkillProgramStepOutcome ExecuteHandControl(SkillProgramEffect effect, ProgramSkillFrame frame);
}

public sealed record ProgramRevealedHandColor(int CardId, CardColor Color);

/// <summary>A serializable, instruction-owned selection over public counts and physical owned cards.</summary>
public sealed record ProgramHandControlDraft(
    SkillProgramEffectOp Operation,
    string Stage,
    int Maximum,
    IReadOnlyList<int> ParticipantSeats,
    int ParticipantIndex = 0,
    int? CardOwnerSeat = null,
    IReadOnlyList<int>? CandidateCardIds = null,
    IReadOnlyList<CardLocation>? CandidateLocations = null,
    IReadOnlyList<int>? RevealedCardIds = null,
    int ObtainedCount = 0)
{
    private readonly IReadOnlyList<ProgramRevealedHandColor>? _revealedColors;

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ProgramRevealedHandColor>? RevealedColors
    {
        get => _revealedColors;
        init => _revealedColors = value is null ? null : Array.AsReadOnly(value.ToArray());
    }
}

public sealed record ProgramHandCountInterventionEvent(long ResolutionId, string SkillId,
    int OwnerSeat, int TargetSeat, string Intervention) : IGameEvent;
public sealed record ProgramHandColorDiscardEvent(long ResolutionId, string SkillId,
    int OwnerSeat, bool IsRed, IReadOnlyList<int> CardIds) : IGameEvent;
public sealed record ProgramParticipantCardPlacedOnTopEvent(long ResolutionId, string SkillId,
    int OwnerSeat, int ParticipantSeat, CardZoneKind SourceZone) : IGameEvent;

internal abstract class HandControlDescriptor : ProgramOperationDescriptorBase
{
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.SelectTarget,
        static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "amount", "useMaximumHp", "stateId", "resultBind", "condition");
        var target = FilterBoundCardsProgramOperationDescriptor.Owner(r);
        var maximumHp = r.Has("useMaximumHp") && r.RequiredBool("useMaximumHp");
        if (r.Has("amount") || r.Has("useMaximumHp") && Op != SkillProgramEffectOp.DrawThenPutOwnedCardOnTopParticipants)
            throw new InvalidOperationException($"Invalid hand-control parameters at {r.Path}.");
        var policy = r.OptionalIdentifier("stateId");
        if (r.Has("stateId") && (Op != SkillProgramEffectOp.RevealHandColorDiscardAndTake || policy != "two-colors"))
            throw new InvalidOperationException($"Invalid hand-control color policy at {r.Path}: two-colors requires revealHandColorDiscardAndTake.");
        var colorCount = r.OptionalIdentifier("resultBind");
        if (colorCount is not null && (Op != SkillProgramEffectOp.RevealHandColorDiscardAndTake || policy is not null))
            throw new InvalidOperationException($"Invalid hand-control result at {r.Path}: the color-count result requires revealHandColorDiscardAndTake.");
        var effect = new SkillProgramEffect(Op, target, 0, r.Condition(), booleanValue: maximumHp,
            stateId: policy, resultBind: colorCount);
        RequireAlways(effect, r.Path);
        return effect;
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}
internal sealed class ChooseHandCountInterventionDescriptor : HandControlDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseHandCountIntervention;
    public override ISkillProgramEffectHandler Handler { get; } = new ChooseHandCountInterventionHandler();
}
internal sealed class RevealHandColorDiscardAndTakeDescriptor : HandControlDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RevealHandColorDiscardAndTake;
    public override ISkillProgramEffectHandler Handler { get; } = new RevealHandColorDiscardAndTakeHandler();
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        effect.ResultBind is { } bind ? [new CreateNumberBinding(bind)] : [];
}
internal sealed class DrawThenPutOwnedCardOnTopParticipantsDescriptor : HandControlDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawThenPutOwnedCardOnTopParticipants;
    public override ISkillProgramEffectHandler Handler { get; } = new DrawThenPutOwnedCardOnTopParticipantsHandler();
}
internal sealed class DrawTurnOwnerThenDiscardMaximumHandForDodgeDescriptor : HandControlDescriptor
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawTurnOwnerThenDiscardMaximumHandForDodge;
    public override ISkillProgramEffectHandler Handler { get; } = new DrawTurnOwnerThenDiscardMaximumHandForDodgeHandler();

    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "zones", "condition");
        IReadOnlyList<CardZoneKind> zones = [];
        if (r.Has("zones"))
        {
            zones = r.RequiredEnumArray<CardZoneKind>("zones");
            if (zones.Count == 0 || zones.Distinct().Count() != zones.Count ||
                zones.Any(zone => zone is not (CardZoneKind.Hand or CardZoneKind.Equipment or CardZoneKind.Judgment)))
                throw new InvalidOperationException($"Invalid maximum-hand discard zones at {r.Path}.");
        }

        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0,
            r.Condition(), zones: zones);
        RequireAlways(effect, r.Path);
        return effect;
    }
}
internal sealed class LoseOwnerSkillsAndGrantDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.LoseOwnerSkillsAndGrant;
    public override ISkillProgramEffectHandler Handler { get; } = new LoseOwnerSkillsAndGrantHandler();
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GrantTurnSkills, static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader r)
    {
        r.AllowOnly("op", "target", "skillIds", "sourceBind", "condition");
        var skills = r.RequiredIdentifierArray("skillIds");
        if (skills.Count == 0 || skills.Distinct(StringComparer.Ordinal).Count() != skills.Count)
            throw new InvalidOperationException("Skill replacement requires distinct skills to lose.");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(r), 0, r.Condition(),
            skillIds: skills, sourceBind: r.RequiredIdentifier("sourceBind"));
    }
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}
public abstract class HandControlHandler : ISkillProgramEffectHandler
{
    public abstract SkillProgramEffectOp Op { get; }
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame,
        int targetSeat, ISkillProgramEffectHost host) => host.GetCapability<IHandControlProgramHost>().ExecuteHandControl(effect, frame);
}
public sealed class ChooseHandCountInterventionHandler : HandControlHandler { public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseHandCountIntervention; }
public sealed class RevealHandColorDiscardAndTakeHandler : HandControlHandler { public override SkillProgramEffectOp Op => SkillProgramEffectOp.RevealHandColorDiscardAndTake; }
public sealed class DrawThenPutOwnedCardOnTopParticipantsHandler : HandControlHandler { public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawThenPutOwnedCardOnTopParticipants; }
public sealed class LoseOwnerSkillsAndGrantHandler : HandControlHandler { public override SkillProgramEffectOp Op => SkillProgramEffectOp.LoseOwnerSkillsAndGrant; }
public sealed class DrawTurnOwnerThenDiscardMaximumHandForDodgeHandler : HandControlHandler { public override SkillProgramEffectOp Op => SkillProgramEffectOp.DrawTurnOwnerThenDiscardMaximumHandForDodge; }
