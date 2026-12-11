using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class JuexingIdentityRuntime(IProgramTurnQueries turn, IProgramPhaseQueries phase,
    IActualTurnDamageRecipients damage, IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills)
{
    private const string SkillId = "card:shi-juexing";
    private const string BindingId = "turn-undamaged-nonbasic-slash";
    private readonly SkillProgramCardIdentity _identity =
        new(BindingId, [CardZoneKind.Hand], [], [], CardKind.Slash, new(SkillProgramConditionKind.Always, 0, []));

    [ProgramCardLegality(ProgramCardLegalityStage.MandatoryHandActionIdentity, 7134)]
    internal GameEngine.ProgramCardIdentityMatch? FindIdentity(ProgramHandActionIdentityQuery query)
    {
        var issuerSeat = turn.TurnOwnerSeat;
        if (turn.TurnNumber <= 0 || turn.TurnOwnerTurn != turn.TurnNumber || turn.CurrentSeat != issuerSeat ||
            phase.Phase is TurnPhase.NotStarted or TurnPhase.Finished ||
            (uint)issuerSeat >= (uint)participants.Players.Count || !query.Holder.IsAlive)
            return null;

        var issuer = participants.At(issuerSeat);
        if (!issuer.IsAlive || !skills.HasRuntimeSkill(issuer, SkillId) || damage.HasReceivedDamage(query.Holder.Seat) ||
            CardUseCategoryCatalog.Get(query.Card.Kind) == CardUseCategories.Basic)
            return null;

        return new(null, _identity, new CardConversionSource(SkillId, BindingId, issuerSeat,
            skills.GetRuntimeSkillInstanceId(issuer, SkillId)));
    }
}
