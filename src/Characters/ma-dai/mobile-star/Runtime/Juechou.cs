using System.Text.Json.Serialization;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed record JuechouResolution(IReadOnlyList<int> Seats, int Cursor);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JuechouResolution? Juechou { get; init; }
}

internal sealed class ResolveJuechouDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveJuechou;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChangeMaximumHp,
        static (_, _) => { });
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];

    [ProgramCatalogValidation(924380)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != JuechouRuntime.Skill &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveJuechou)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveJuechou))) return;
        if (program.Id != JuechouRuntime.Skill || program.Triggers.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Activations is not [
                { Id: "equalize", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
                    TargetKind: SkillProgramTargetKind.AnyLiving, UsesPerTurn: null, UsesPerPhase: null, UsesPerGame: 1,
                    CardCountExpression: null, MarkerCost: null, Condition.Kind: SkillProgramConditionKind.Always,
                    Effects: [{ Op: SkillProgramEffectOp.ResolveJuechou, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Juechou requires a once-per-game activation without selected cards or targets.");
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IJuechou>().Advance(frame, targetSeat);
}

internal interface IJuechou : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Advance(ProgramSkillFrame frame, int owner);
}

internal interface IJuechouValue : IProgramSelectionQuery
{
    double Estimate(int owner);
}

[ProgramSelectionModule(ProgramSelectionStage.AiHint, 924380, SkillProgramEffectOp.ResolveJuechou)]
internal sealed class JuechouSelectionAi : IProgramSelectionAiDecorator
{
    public SkillProgramAiHint Decorate(ProgramSelectionContext context, SkillProgramAiHint hint,
        IProgramSelectionQueries queries) => hint with
    {
        ValueAdjustment = hint.ValueAdjustment + queries.Get<IJuechouValue>().Estimate(context.OwnerSeat)
    };
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JuechouRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    IProgramTargetFacts facts, CoreGameEngineTableOrderEntries table, CoreGameEngineProgramLifecycleEntries lifecycle)
    : IJuechou, IJuechouValue
{
    internal const string Skill = "mobile:star-juechou";

    private IEnumerable<CharacterState> InRange(int owner) => participants.Players.Where(player =>
        player.IsAlive && (player.Seat == owner || facts.GetCombatDistance(owner, player.Seat) <= 1));

    public double Estimate(int owner)
    {
        // Preserve the limited use when it would only lower friendly maximum HP.
        var value = 0d;
        foreach (var player in InRange(owner))
        {
            if (facts.UnambiguousHp(player) is not { } hp || hp >= player.MaxHp) continue;
            var friendly = player.Seat == owner || facts.SamePublicTeam(participants.At(owner), player);
            value += (friendly ? -1d : 1d) * (player.MaxHp - hp);
        }
        return value <= 0 ? -40d : value * 8d;
    }

    public SkillProgramStepOutcome Advance(ProgramSkillFrame frame, int owner)
    {
        if (frame.OwnerSeat != owner || frame is not { SkillId: Skill, ActivationId: "equalize", TriggerId: null,
                InstructionIndex: 1, SelectedCardIds.Count: 0, SelectedTargetSeats.Count: 0 })
            throw new InvalidOperationException("Juechou requires its original limited activation.");

        // Range and table order are fixed at activation. Read each recipient's
        // current health only after the previous health window has returned.
        var state = frame.Juechou ?? new JuechouResolution(Array.AsReadOnly(InRange(owner).Select(p => p.Seat)
            .OrderBy(seat => table.RelativeTableOrder(owner, seat)).ToArray()), 0);
        if (state.Seats is not [var first, ..] || first != owner ||
            (uint)state.Cursor >= state.Seats.Count || frame.Juechou is { Cursor: 0 } ||
            state.Seats.Any(seat => (uint)seat >= participants.Players.Count) ||
            state.Seats.Distinct().Count() != state.Seats.Count)
            throw new InvalidOperationException("Juechou has an invalid participant cursor.");

        for (var i = state.Cursor; i < state.Seats.Count; i++)
        {
            var recipient = participants.At(state.Seats[i]);
            if (!recipient.IsAlive || facts.UnambiguousHp(recipient) is not { } hp || hp == recipient.MaxHp) continue;
            var more = i + 1 < state.Seats.Count;
            frames.ReplaceTop(frame = frame with
            {
                Juechou = more ? state with { Cursor = i + 1 } : null,
                ReexecuteParticipantInstruction = more
            });
            lifecycle.ChangeProgramParticipantMaximumHp(frame, recipient.Seat, hp - recipient.MaxHp);
            return SkillProgramStepOutcome.Continue;
        }
        if (frame.Juechou is not null) frames.ReplaceTop(frame with { Juechou = null });
        return SkillProgramStepOutcome.Continue;
    }
}
