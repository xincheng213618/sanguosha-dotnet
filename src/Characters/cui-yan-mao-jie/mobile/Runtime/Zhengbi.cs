using System.Text.Json.Serialization;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal IReadOnlyList<int> ZhengbiExpandedSeats { get; set; } = [];
    internal int ZhengbiTargetLimit => 1 + ZhengbiExpandedSeats.Count;
}

public enum ZhengbiStage { Targets, Count, Take, TakeChildren, Give, GiveChildren }

public sealed record ZhengbiMaterial(int CardId, CardLocation Source, long Entry);

public sealed record ZhengbiResolution(int Limit, IReadOnlyList<int> Targets, IReadOnlyList<ZhengbiMaterial> Selected,
    ZhengbiStage Stage = ZhengbiStage.Targets, int Cursor = 0, int Amount = 0,
    HappyWeiYanGainRequestSettlement? Settlement = null);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ZhengbiResolution? Zhengbi { get; init; }
}

internal sealed class ResolveZhengbiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveZhengbi;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnStartBeforeNormalFlow)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IZhengbi>().Begin(frame, targetSeat);

    [ProgramCatalogValidation(924330)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "mobile:zhengbi" &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveZhengbi)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveZhengbi))) return;
        if (program.Id != "mobile:zhengbi" || program.Activations.Count != 0 ||
            program.Triggers is not [{ Id: "prepare",
            Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow, Subject: SkillProgramTriggerSubject.Owner,
            Optional: true, UsageScope: null, UsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
            Effects: [{ Op: SkillProgramEffectOp.ResolveZhengbi, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Zhengbi requires the owner's optional preparation trigger.");
    }
}

internal interface IZhengbi : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class ZhengbiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    ICardZoneEntryQueries entries, IProgramBoundCardFacts cards, IProgramBoundCardMovementOperations movements,
    CoreGameEngineProgramCardPaymentsEntries payments, CoreGameEngineTableOrderEntries table,
    CoreGameEngineProgramAtomicCardMovesEntries moves, CoreHappyWeiYanGainDestinationsEntries gains,
    IProgramChildWindows children, ICoreMatchOutcomeWinnerAccess outcome) : IZhengbi
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveZhengbi;
    private const int Order = 924330;
    private const string Skill = "mobile:zhengbi";
    private static IReadOnlyList<CardZoneKind> TakeZones => [CardZoneKind.Hand, CardZoneKind.Equipment, CardZoneKind.Judgment];
    private static IReadOnlyList<CardZoneKind> GiveZones => [CardZoneKind.Hand, CardZoneKind.Equipment];

    private bool Eligible(int owner, CharacterState other) => other.IsAlive && other.Seat != owner &&
        TakeZones.Any(zone => zones.CardsAt(new(zone, other.Seat)).Any(card => !card.IsGeneralWeapon &&
            !cards.ForeignDiscardPrevented(owner, card, new(zone, other.Seat), OwnedCardMoveIntent.Transfer)));

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Operation)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) => gate.SkillId == Skill &&
        participants.Players.Any(other => Eligible(gate.OwnerSeat, other));

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, TriggerId: "prepare", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.TurnStartBeforeNormalFlow } context } &&
        frame.OwnerSeat == context.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int owner)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != owner || !Current(frame) || frame.Zhengbi is not null)
            throw new InvalidOperationException("Zhengbi requires its original preparation window.");
        // An expansion earned by a later payment never reopens this target selection.
        frames.ReplaceTop(frame with { Zhengbi = new(participants.At(owner).ZhengbiTargetLimit, [], []) });
        Resume(frame.Id);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private void Check(ProgramSkillFrame frame, ZhengbiResolution state)
    {
        var owner = participants.At(frame.OwnerSeat);
        var moving = state.Stage is ZhengbiStage.TakeChildren or ZhengbiStage.GiveChildren;
        var validStage = state.Stage switch
        {
            ZhengbiStage.Targets => state.Amount == 0 && state.Targets.Count < state.Limit &&
                state.Limit == owner.ZhengbiTargetLimit && state.Cursor == 0,
            ZhengbiStage.Count => state.Amount == 0,
            ZhengbiStage.Take or ZhengbiStage.Give => state.Selected.Count < state.Amount,
            _ => moving && state.Amount > 0 && state.Selected.Count == state.Amount
        };
        if (!Current(frame) || state.Limit < 1 || state.Limit > owner.ZhengbiTargetLimit ||
            state.Targets.Count > state.Limit || state.Targets.Distinct().Count() != state.Targets.Count ||
            state.Targets.Any(seat => seat == frame.OwnerSeat || !cards.IsValidSeat(seat)) ||
            !validStage || moving != (state.Settlement is not null) || moving != (frame.PendingMovementContinuation is not null) ||
            state.Stage != ZhengbiStage.Targets && (uint)state.Cursor >= state.Targets.Count ||
            state.Amount is < 0 or > 3 || state.Selected.Count > state.Amount ||
            state.Selected.Select(card => card.CardId).Distinct().Count() != state.Selected.Count)
            throw new InvalidOperationException("Zhengbi lost its target limit, ordered recipients or payment.");
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Zhengbi: { } state } frame || frame.Id != id) return false;
        Check(frame, state);
        if (prompts.Current is not null) return true;
        if (state.Stage is ZhengbiStage.TakeChildren or ZhengbiStage.GiveChildren)
        {
            var target = state.Targets[state.Cursor];
            var taking = state.Stage == ZhengbiStage.TakeChildren;
            if (frame.PendingMovementContinuation?.SubjectSeat != (taking ? target : frame.OwnerSeat) ||
                state.Settlement is not { } paid || paid.ProducerFrameId != id || state.Selected.Count != state.Amount)
                throw new InvalidOperationException("Zhengbi must resume its settled request before the next choice.");
            if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
            frame = frames.ActiveProgram(id) with { PendingMovementContinuation = null };
            // Replaced gains can stay in the former holder's hand or leave play entirely.
            var received = taking ? paid.Movements.Count(move => move.To == CardLocation.Hand(frame.OwnerSeat)) : 0;
            state = received > 0
                ? state with { Stage = ZhengbiStage.Give, Amount = received, Selected = [], Settlement = null }
                : Next(state);
            frames.ReplaceTop(frame with { Zhengbi = state });
        }

        while (outcome._winner == Winner.None && participants.At(frame.OwnerSeat).IsAlive &&
            (state.Stage == ZhengbiStage.Targets || state.Cursor < state.Targets.Count))
        {
            if (state.Stage == ZhengbiStage.Targets || participants.At(state.Targets[state.Cursor]).IsAlive)
            {
                var choices = Choices(frame, state);
                if (choices.Length > 0)
                {
                    // A movement observer may have removed some of the owner's available cards.
                    if (state.Stage == ZhengbiStage.Give && state.Selected.Count == 0)
                        state = state with { Amount = Math.Min(state.Amount, choices.Length) };
                    frames.ReplaceTop(frame with { Zhengbi = state });
                    Publish(frame, state, choices);
                    return true;
                }
            }
            if (state.Stage == ZhengbiStage.Targets) break;
            state = Next(state);
        }
        frames.ReplaceTop(frame with { Zhengbi = null });
        frames.AdvanceProgram(id);
        return true;
    }

    private static ZhengbiResolution Next(ZhengbiResolution state) =>
        new(state.Limit, state.Targets, [], ZhengbiStage.Count, state.Cursor + 1);

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool MovementReturned(ProgramSkillFrame frame) =>
        frame.Zhengbi?.Stage is ZhengbiStage.TakeChildren or ZhengbiStage.GiveChildren && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool KeepIssued(ProgramSkillFrame frame) => frame.Zhengbi is not null && Current(frame);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool DrainAfterDeath(ProgramSkillFrame frame) =>
        frame.Zhengbi?.Stage is ZhengbiStage.TakeChildren or ZhengbiStage.GiveChildren && Current(frame);
}
