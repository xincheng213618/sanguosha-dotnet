using System.Numerics;
using System.Text.Json.Serialization;

namespace CardGame.Core;

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ShezangSuitMask { get; init; }
}

internal sealed class ObtainFirstOfEachSuitFromBottomDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ObtainFirstOfEachSuitFromBottom;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DyingEntering)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ObtainFirstOfEachSuitFromBottomDescriptor>>().Begin(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Shezang(IProgramRuntimeFrames frames, IProgramContentQueries content, IProgramTurnQueries turn,
    IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<ObtainFirstOfEachSuitFromBottomDescriptor>
{
    private const string Skill = "card:shezang";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ObtainFirstOfEachSuitFromBottom;

    [ProgramCatalogValidation(928001)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "collect", Window: SkillProgramTriggerWindow.DyingEntering, Subject: SkillProgramTriggerSubject.Any,
               Optional: true, IsSkillInvocation: true, UsageScope: SkillUsageScope.Round, UsageLimit: 1,
               NamedUsageGroup: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: Op }, { Op: Op }, { Op: Op }, { Op: Op }] }])
            throw new InvalidOperationException($"{path}: Shezang requires one round use and four sequential suit searches.");
    }

    private bool CanCollect(int owner, ProgramSkillWindowContext? context) =>
        context is { Window: SkillProgramTriggerWindow.DyingEntering, TargetSeat: { } victim } &&
        (victim == owner || turn.TurnOwnerSeat == owner) &&
        frames.Find(context.ParentFrameId) is ProgramLifecycleTriggerWindowFrame
            { Continuation: ProgramLifecycleContinuation.ResumeDyingEntry, ResumeDyingFrameId: { } dyingId } window &&
        window.OwnerSeat == victim && frames.ParentOf(window.Id) is DyingFrame dying &&
        dying.Id == dyingId && dying.VictimSeat == victim;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 928001, Op)]
    internal bool Offer(ProgramTriggerLegalityContext gate) => CanCollect(gate.OwnerSeat, gate.WindowContext);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: "collect", InstructionIndex: >= 1 and <= 4, WindowContext: { } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || !CanCollect(frame.OwnerSeat, context) ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || frame.ShezangSuitMask is < 0 or > 15 ||
            BitOperations.PopCount((uint)frame.ShezangSuitMask) > frame.InstructionIndex - 1)
            throw new InvalidOperationException("Shezang lost its dying entry or previous suit searches.");

        // One instruction per gain, so each movement's observers can change the stock before the next search.
        var next = cards.CardsAt(CardLocation.DrawPile).FirstOrDefault(card =>
            card.Suit != Suit.None && (frame.ShezangSuitMask & (1 << (int)card.Suit)) == 0);
        if (next is null) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { ShezangSuitMask = frame.ShezangSuitMask | (1 << (int)next.Suit) });
        moves.Move(next, CardLocation.DrawPile, CardLocation.Hand(frame.OwnerSeat),
            new("skill-program.card:shezang.obtain"), disclosure: CardMovementDisclosure.FaceDown);
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
