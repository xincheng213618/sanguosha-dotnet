using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveHandHpRelationDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveHandHpRelation;
    public override ISkillProgramEffectHandler Handler => this;
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DiscardPhaseStarting)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<ResolveHandHpRelationDescriptor>>().Begin(frame);
}

internal sealed record ZhenzeResolution(bool Heal, IReadOnlyList<int> Seats, int Next = 0);

public sealed partial record ProgramSkillFrame
{
    internal ZhenzeResolution? Zhenze { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Zhenze(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    IProgramContentQueries content, IProgramBoundCardFacts cards, ICoreMatchOutcomeWinnerAccess outcome,
    CoreGameEngineTableOrderEntries table, IKernelCreateProgramSkillHostOperations hosts, IProgramChildWindows children)
    : IProgramFrameOperation<ResolveHandHpRelationDescriptor>
{
    private const string Skill = "card:zhenze";
    private const int Order = 927600;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveHandHpRelation;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "compare", Window: SkillProgramTriggerWindow.DiscardPhaseStarting, Subject: SkillProgramTriggerSubject.Owner,
               Optional: true, UsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               Effects: [{ Op: SkillProgramEffectOp.ChooseOption, Target: SkillProgramEffectTarget.Owner, ResultBind: "relation",
                    Options: [{ Id: "different" }, { Id: "same" }] }, { Op: Op }] }])
            throw new InvalidOperationException($"{path}: Zhenze requires the owner's choice at the start of Discard.");
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool CanCompare(ProgramTriggerLegalityContext gate) => gate.Owner.HasHpValue;

    private bool Recover(ProgramSkillFrame frame)
    {
        if (frame is not { SkillId: Skill, TriggerId: "compare", InstructionIndex: 2,
                WindowContext: { Window: SkillProgramTriggerWindow.DiscardPhaseStarting } context } ||
            frames.ParentOf(frame.Id)?.Id != context.ParentFrameId || context.OwnerSeat != frame.OwnerSeat ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frame.ChoiceBindings.SingleOrDefault(b => b.Name == "relation" && b.ChooserSeat == frame.OwnerSeat)
                is not { OptionId: "different" or "same" } choice)
            throw new InvalidOperationException("Zhenze lost the original discard-phase decision.");
        return choice.OptionId == "same";
    }

    private int Compare(CharacterState player) => cards.Hand(player.Seat).Count.CompareTo(player.Hp);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        bool heal = Recover(frame);
        var owner = players.At(frame.OwnerSeat);
        if (!owner.IsAlive || !owner.HasHpValue || frame.Zhenze is not null)
            throw new InvalidOperationException("Zhenze requires one comparison with a living owner.");

        // Earlier recoveries and rescue cards can change the ordering. Freeze the group before the first child.
        int relation = Compare(owner);
        var targets = players.Players.Where(p => p.IsAlive && p.HasHpValue && (Compare(p) == relation) == heal)
            .Select(p => p.Seat).OrderBy(seat => table.RelativeTableOrder(frame.OwnerSeat, seat)).ToArray();
        frames.ReplaceTop(frame with { Zhenze = new(heal, Array.AsReadOnly(targets)) });
        return Run(frame.Id) ? SkillProgramStepOutcome.AwaitChild : SkillProgramStepOutcome.Continue;
    }

    private bool Run(long id)
    {
        var host = hosts.CreateProgramSkillHost();
        while (frames.Top is ProgramSkillFrame { Zhenze: { } pending } frame && frame.Id == id)
        {
            if (pending.Heal != Recover(frame) || (uint)pending.Next > pending.Seats.Count)
                throw new InvalidOperationException("Zhenze lost its original recipient cursor.");
            if (pending.Next > 0 && children.Begin(id, PostEventContinuation.Program)) return true;
            if (outcome._winner != Winner.None || pending.Next == pending.Seats.Count)
            {
                frames.ReplaceTop(frames.ActiveProgram(id) with { Zhenze = null });
                return false;
            }

            int seat = pending.Seats[pending.Next];
            frames.ReplaceTop(frames.ActiveProgram(id) with { Zhenze = pending with { Next = pending.Next + 1 } });
            if (players.At(seat) is not { IsAlive: true, HasHpValue: true }) continue;
            if (pending.Heal)
                host.Recover(id, frame.OwnerSeat, seat, 1, null, null);
            else if (host.LoseHp(id, Skill, seat, 1) == SkillProgramStepOutcome.AwaitChild)
                return true;
        }
        return true;
    }

    // Once the group has been fixed, a child's skill loss cannot withdraw later recipients.
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool AlreadyIssued(ProgramSkillFrame frame) => frame is
        { SkillId: Skill, TriggerId: "compare", InstructionIndex: 2, Zhenze: { } issued } &&
        issued.Heal == Recover(frame) && (uint)issued.Next <= issued.Seats.Count;

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Zhenze: not null } frame || frame.Id != id) return false;
        if (!Run(id)) frames.AdvanceProgram(id);
        return true;
    }
}
