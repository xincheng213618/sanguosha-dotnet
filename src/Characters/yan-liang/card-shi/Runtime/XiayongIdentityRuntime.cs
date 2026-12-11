using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class XiayongIdentityRuntime(IProgramTurnQueries turn, IActualTurnDamageRecipients damage,
    IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills)
{
    private const string SkillId = "card:shi-xiayong";
    private const string BindingId = "turn-damaged-nonbasic-slash";
    private readonly SkillProgramCardIdentity _identity =
        new(BindingId, [CardZoneKind.Hand], [], [], CardKind.Slash, new(SkillProgramConditionKind.Always, 0, []));

    [ProgramCardLegality(ProgramCardLegalityStage.MandatoryHandActionIdentity, 7133)]
    internal GameEngine.ProgramCardIdentityMatch? XiayongIdentity(ProgramHandActionIdentityQuery query)
    {
        var seat = turn.TurnOwnerSeat;
        if (turn.TurnNumber <= 0 || turn.TurnOwnerTurn != turn.TurnNumber || turn.CurrentSeat != seat ||
            seat < 0 || seat >= participants.Players.Count || !query.Holder.IsAlive)
            return null;

        var issuer = participants.At(seat);
        if (!issuer.IsAlive || !skills.HasRuntimeSkill(issuer, SkillId) || !damage.HasReceivedDamage(query.Holder.Seat) ||
            CardUseCategoryCatalog.Get(query.Card.Kind) == CardUseCategories.Basic)
            return null;
        return new(null, _identity, new CardConversionSource(SkillId, BindingId, seat,
            skills.GetRuntimeSkillInstanceId(issuer, SkillId)));
    }
}
