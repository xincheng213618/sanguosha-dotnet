using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

// This changes only use/response identity. Printed cards, other zones and
// non-action payments (including recast) keep their ordinary rules.
[ProgramRuntimeModule]
internal sealed class ChongleiHand(IProgramPhaseQueries phase, IActualDiscardRecoveryPhaseQueries phases,
    IMatchParticipantStateAccess participants, CoreGameEngineNationalSkillsEntries skills,
    IMobileJiAlliance alliance, ICardZoneQueries cards)
{
    private const string Skill = Chonglei.Skill, Binding = "play-other-hand-as-dodge";
    private const int Order = 924670;
    private readonly SkillProgramCardIdentity _dodge = new(Binding, [CardZoneKind.Hand], [], [],
        CardKind.Dodge, new(SkillProgramConditionKind.Always, 0, []));

    private CharacterState? Issuer()
    {
        if (phase.Phase != TurnPhase.Play ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } play) return null;
        var actor = participants.At(play.ActorSeat);
        return actor.IsAlive && skills.HasRuntimeSkill(actor, Skill) ? actor : null;
    }

    private bool Affected(CharacterState issuer, CharacterState holder, Card card) =>
        holder.Seat != issuer.Seat && holder.IsAlive &&
        (CardUseCategoryCatalog.Get(card.Kind) != CardUseCategories.Basic ||
         alliance.Active(issuer.Seat, MobileJiGeneral.YueJin));

    [ProgramCardLegality(ProgramCardLegalityStage.MandatoryHandActionIdentity, Order)]
    internal GameEngine.ProgramCardIdentityMatch? Identity(ProgramHandActionIdentityQuery q)
    {
        if (Issuer() is not { } issuer || !Affected(issuer, q.Holder, q.Card)) return null;
        return new(null, _dodge, new(Skill, Binding, issuer.Seat, skills.GetRuntimeSkillInstanceId(issuer, Skill)));
    }

    // Composite uses and exceptional rescue providers may submit materials
    // without asking for the single-card identity. Check the actual holder.
    private bool Forbidden(CardKind kind, IEnumerable<int> materials)
    {
        if (kind == CardKind.Dodge || Issuer() is not { } issuer) return false;
        foreach (var id in materials)
        {
            if (!cards.TryGetLocation(id, out var location) ||
                location is not { Zone: CardZoneKind.Hand, OwnerSeat: int seat } || seat == issuer.Seat) continue;
            if (Affected(issuer, participants.At(seat), cards.CardsAt(location).Single(card => card.Id == id)))
                return true;
        }
        return false;
    }

    [ProgramCardLegality(ProgramCardLegalityStage.NativeResponseBan, Order)]
    internal bool ResponseBan(ProgramNativeResponseQuery q) => Forbidden(q.Kind, q.CardIds);

    // Iron Chain conversion enumeration also supplies recast. Only an actual
    // use reaches the effective-kind check and the submission boundary.
    [ProgramCardLegality(ProgramCardLegalityStage.MaterialUseBan, Order)]
    internal bool MaterialBan(ProgramCardMaterialQuery q) => q.Kind != CardKind.IronChain && Forbidden(q.Kind, q.CardIds);

    [ProgramCardLegality(ProgramCardLegalityStage.ViewAsBan, Order)]
    internal bool ConversionBan(ProgramViewAsLegalityQuery q) => q.Kind != CardKind.IronChain && Forbidden(q.Kind, q.CardIds);

    [ProgramCardLegality(ProgramCardLegalityStage.AfterLegalActionKind, Order)]
    internal bool ActionBan(ProgramLegalActionQuery q) => q.EffectiveKind is { } kind &&
        q.Action.CardId is int id && id > 0 && Forbidden(kind, [id]);

    [ProgramCardLegality(ProgramCardLegalityStage.SubmittedUseValidation, Order)]
    internal void Validate(ProgramSubmittedUseQuery q)
    {
        if (Forbidden(q.Kind, q.CardIds))
            throw new InvalidOperationException("Chonglei restricts this hand material to Dodge.");
    }
}
