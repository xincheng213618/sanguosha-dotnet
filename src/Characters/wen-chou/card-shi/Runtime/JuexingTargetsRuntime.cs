using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using CardGame.Core.RuntimeSkills;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class JuexingTargetsRuntime(IActualTurnDamageRecipients damage, IProgramTurnQueries turn, IProgramPhaseQueries phase,
    IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills,
    CoreGameEngineDesignatedExtraTargetsEntries targets, CoreGameEngineTableOrderEntries table)
{
    private const string SkillId = "card:shi-juexing";

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedBeforeActivity, 7135)]
    internal bool RequiresTargetWindow(ProgramTargetCardWindowQuery query) =>
        IsDamageCard(query.Kind) && IsJuexingTurn(turn.CurrentSeat);

    [ProgramTargetWindow(ProgramTargetWindowStage.FinalizedUseAdditions, 7135)]
    internal IReadOnlyList<int> FindTargets(CardUseFrame use)
    {
        if (!IsDamageCard(use.CardKind) || use.Action is not { Type: CardActionType.Use } action ||
            action.ActorSeat != use.SourceSeat || action.PhysicalCards.Count == 0 ||
            action.PhysicalCards.Any(card => card.From != CardLocation.Hand(action.ActorSeat)) ||
            !IsJuexingTurn(action.ActorSeat))
            return [];

        return participants.Players
            .Where(player => !use.TargetSeats.Contains(player.Seat) && !damage.HasReceivedDamage(player.Seat) &&
                targets.CanBeAdditionalDamageCardTarget(use, player))
            .OrderBy(player => table.RelativeTableOrder(turn.CurrentSeat, player.Seat))
            .Select(player => player.Seat)
            .ToArray();
    }

    private bool IsJuexingTurn(int actorSeat)
    {
        if (turn.TurnNumber <= 0 || turn.TurnOwnerTurn != turn.TurnNumber ||
            turn.CurrentSeat != actorSeat || turn.TurnOwnerSeat != actorSeat ||
            phase.Phase is TurnPhase.NotStarted or TurnPhase.Finished ||
            (uint)actorSeat >= (uint)participants.Players.Count)
            return false;

        var actor = participants.At(actorSeat);
        return actor.IsAlive && skills.HasRuntimeSkill(actor, SkillId);
    }

    private static bool IsDamageCard(CardKind kind) => CoreNativeCardClassificationsRuntime.IsSlashCard(kind) ||
        RuntimeRules_Core_CommonRules.IsOrdinaryDamageTrick(kind);
}
