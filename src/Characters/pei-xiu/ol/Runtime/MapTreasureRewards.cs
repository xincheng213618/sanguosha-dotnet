using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal enum WenxianStep { MaximumRaised, RecoveryIssued }

public sealed partial record ProgramSkillFrame
{
    internal WenxianStep? Wenxian { get; init; }
}

internal interface IPeiXiuTreasureRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuTreasureRewards(IProgramRuntimeFrames frames, IProgramChildWindows children,
    IMatchParticipantStateAccess players, ICoreMatchOutcomeWinnerAccess outcome,
    IKernelCreateProgramSkillHostOperations host, DeferredRuntime<ProgramHealthStateRuntime> health,
    IProgramEquipmentCreation equipment, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements) : IPeiXiuTreasureRewards
{
    private const int Order = 925730;
    private const string Wenxian = "ol:map-wenxian", Taishan = "ol:map-taishan";
    internal static bool Supports(string id) => id is Wenxian or Taishan;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded } context,
            MapReward: { SkillId: { } selected, GrantId.Length: > 0 }, PendingMovementContinuation: null } &&
        selected == id && frames.Top?.Id == frame.Id && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Supports(skillId) || !Current(frame, skillId) || frame.Wenxian is not null)
            throw new InvalidOperationException("A treasure requires its original acquired map skill.");
        if (skillId == Taishan)
            return Obtain(frame, new(CardKind.ChiwenPendant, Suit.Heart, 5), BuiltInEquipmentContent.ChiwenPendantSource);
        frames.ReplaceTop(frame with { Wenxian = WenxianStep.MaximumRaised });
        health.Value.ApplyMaximumHp(frame.Id, players.At(frame.OwnerSeat), 1, skillId);
        return Continue(frame.Id);
    }

    private SkillProgramStepOutcome Continue(long id)
    {
        while (frames.Top is ProgramSkillFrame { Wenxian: { } step } frame && frame.Id == id)
        {
            if (!Current(frame, Wenxian))
                throw new InvalidOperationException("Wenxian lost the acquisition that issued the recovery.");
            if (children.Begin(id, PostEventContinuation.Program)) return SkillProgramStepOutcome.AwaitChild;
            frame = frames.ActiveProgram(id);
            if (!players.At(frame.OwnerSeat).IsAlive || outcome._winner != Winner.None)
            {
                frames.ReplaceTop(frame with { Wenxian = null });
                return SkillProgramStepOutcome.Continue;
            }
            if (step == WenxianStep.MaximumRaised)
            {
                frames.ReplaceTop(frame with { Wenxian = WenxianStep.RecoveryIssued });
                host.CreateProgramSkillHost().Recover(id, frame.OwnerSeat, frame.OwnerSeat, 1, null, null);
                continue;
            }
            frames.ReplaceTop(frame = frame with { Wenxian = null });
            return Obtain(frame, new(CardKind.DelusionCrown, Suit.Club, 4), BuiltInEquipmentContent.DelusionCrownSource);
        }
        return SkillProgramStepOutcome.AwaitChild;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Wenxian: not null } frame || frame.Id != id) return false;
        if (Continue(id) == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Wenxian is not null;

    private SkillProgramStepOutcome Obtain(ProgramSkillFrame frame, EquipmentCardTemplate template, string source)
    {
        var card = equipment.Create(frame, template, source);
        moves.MoveCards([card], CardLocation.OutsideGame, CardLocation.Hand(frame.OwnerSeat),
            new($"skill-program.{frame.MapReward!.SkillId}.obtain"), disclosure: CardMovementDisclosure.FaceUp);
        return movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }
}
