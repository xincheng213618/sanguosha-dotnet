using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class FollowMissedSlashDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.FollowMissedSlash;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.ChooseOption,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCompleted)];

    [ProgramCatalogValidation(924289)]
    private static void Validate(string path, SkillProgram program)
    {
        foreach (var trigger in program.Triggers.Where(t => t.Effects.Any(e => e.Op == SkillProgramEffectOp.FollowMissedSlash)))
        {
            if (trigger.Window != SkillProgramTriggerWindow.CardUseCompleted || trigger.Optional ||
                trigger.OwnerRelation != SkillProgramCardActionOwnerRelation.Actor || trigger.IncludeResponseUses ||
                trigger.CardKinds.Count == 0 || !trigger.CardKinds.All(CoreNativeCardClassificationsRuntime.IsSlashCard) ||
                trigger.Condition is not { Kind: SkillProgramTriggerConditionKind.Not,
                    Children: [{ Kind: SkillProgramTriggerConditionKind.CardUseCausedDamage }] } ||
                trigger.Effects is not [{ Op: SkillProgramEffectOp.FollowMissedSlash }])
                throw new InvalidOperationException($"{path}: A Slash pursuit requires its user's undamaging completed use.");
        }
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IQucheng>().Begin(frame);
}

internal interface IQucheng : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class QuchengRuntime(IProgramRuntimeFrames frames, IMatchParticipantStateAccess participants,
    CoreTableSeatQueriesEntries seats, CoreGameEngineTableOrderEntries order, ICommittedUseVirtualSlashes slashes) : IQucheng
{
    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924289, SkillProgramEffectOp.FollowMissedSlash)]
    internal bool CanFollow(ProgramTriggerLegalityContext gate) =>
        Next(gate.OwnerSeat, gate.Context) is not null;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame) =>
        Next(frame.OwnerSeat, frame.WindowContext) is { } next
            ? slashes.Follow(frame, next.Direction, next.Target)
            : SkillProgramStepOutcome.Continue;

    private (int Direction, int Target)? Next(int owner, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse: { } card } ||
            card.ActorSeat != owner || !participants.At(owner).IsAlive ||
            frames.OfType<CardUseFrame>().SingleOrDefault(f => f.Action?.ActionId == card.CardActionId) is not
                { Step: ResolutionFrameStep.Completed, Action: { Type: CardActionType.Use } action,
                  TargetSeats: [var target] } use ||
            !CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind))
            return null;

        // Once issued, a pursuit may reach a seat that is no longer adjacent to the user.
        int direction;
        if (frames.ParentOf(use.Id) is ProgramSkillFrame { CommittedUseSlash: { Direction: 1 or -1 } issued } &&
            issued.UseId == use.Id && issued.ActionId == action.ActionId)
            direction = issued.Direction;
        else if (seats.FindNextAliveSeat(owner) == target)
            direction = 1;
        else if (seats.FindNextAliveSeat(target) == owner)
            direction = -1;
        else
            return null;

        for (var step = 1; step < participants.Players.Count; step++)
        {
            var seat = order.TableStepSeat(target, direction * step);
            if (participants.At(seat).IsAlive)
                return seat == owner ? null : (direction, seat);
        }
        return null;
    }
}
