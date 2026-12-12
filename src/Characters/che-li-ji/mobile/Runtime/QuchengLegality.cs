using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class QuchengLegality(IMatchParticipantStateAccess participants, CoreTableSeatQueriesEntries seats,
    CoreGameEngineNationalSkillsEntries skills, IProgramRuntimeFrames frames)
{
    private const string Skill = "mobile:qucheng";

    [ProgramTargetRule(ProgramTargetRulePoint.DirectedProhibition, 924295)]
    [ProgramTargetRule(ProgramTargetRulePoint.ProvidedSlashProhibition, 924295)]
    internal bool ProhibitsTarget(ProgramDirectedTargetQuery query)
    {
        if (!CoreNativeCardClassificationsRuntime.IsSlashCard(query.Kind) ||
            !seats.IsValidPlayerSeat(query.ActorSeat) || !seats.IsValidPlayerSeat(query.TargetSeat))
            return false;
        var actor = participants.At(query.ActorSeat);
        if (!actor.IsAlive || !skills.HasRuntimeSkill(actor, Skill) || IsFollowUp(actor, query))
            return false;

        // Table order skips dead and resting seats. Mounts and other distance modifiers never change it.
        return actor.Seat == query.TargetSeat || !participants.At(query.TargetSeat).IsAlive ||
            seats.FindNextAliveSeat(actor.Seat) != query.TargetSeat && seats.FindNextAliveSeat(query.TargetSeat) != actor.Seat;
    }

    private bool IsFollowUp(CharacterState actor, ProgramDirectedTargetQuery query)
    {
        // An added target belongs to the original use, even while a different skill is resolving.
        if (query.ExistingUseFrameId is { } id)
            return frames.Find(id) is CardUseFrame { Action: { Type: CardActionType.Use } action } &&
                action.ActorSeat == actor.Seat && CoreNativeCardClassificationsRuntime.IsSlashCard(action.EffectiveKind) &&
                action.ConversionChain.Any(source => IsFollowUpSource(source, actor.Seat));
        return query.Source is { } issued && IsFollowUpSource(issued, actor.Seat) &&
            skills.HasRuntimeSkillInstance(actor, Skill, issued.SkillInstanceId);
    }

    private static bool IsFollowUpSource(CardConversionSource source, int seat) =>
        source is { SkillId: Skill, BindingId: "follow-slash" } && source.OwnerSeat == seat;

    // The ordinary Slash paths use the static distance modifier. Specific range checks and a
    // borrowed Slash paid with the weapon itself have separate distance checks.
    [ProgramDistanceRule(ProgramDistanceStage.SpecificSlashExemption, 924295)]
    [ProgramDistanceRule(ProgramDistanceStage.BorrowedPaidWeaponSlash, 924295)]
    internal bool IgnoresSlashDistance(ProgramSlashDistanceQuery query) =>
        CoreNativeCardClassificationsRuntime.IsSlashCard(query.Kind) && skills.HasRuntimeSkill(query.Actor, Skill);
}
