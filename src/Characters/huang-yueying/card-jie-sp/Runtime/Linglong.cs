using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class JieSpLinglong(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEngineFieldEquipmentEntries equipment,
    IAppliedResponseRules responses, IProgramContentQueries content)
{
    private const string Skill = "card:jie-sp-linglong";
    private const int Order = 926201;

    private bool Active(int seat) => content.HasSkill(Skill) && (uint)seat < (uint)players.Players.Count &&
        players.At(seat).IsAlive && skills.HasRuntimeSkill(players.At(seat), Skill);

    [ProgramPipelineHook(ProgramPipelinePhase.VirtualEquipment, Order)]
    internal CardKind? VirtualArmor(int seat, EquipmentSlot slot) =>
        slot == EquipmentSlot.Armor && Active(seat) && players.At(seat).EquipmentSlotCapacity(slot) > 0 &&
        !equipment.IsEquipmentSlotOccupied(seat, slot) ? CardKind.BaguaFormation : null;

    // Check occupied physical slots. A weapon does not count, nor does the
    // virtual Eight Trigrams supplied by this same skill.
    private bool Unanswered(int seat) => Active(seat) &&
        !equipment.IsEquipmentSlotOccupied(seat, EquipmentSlot.Armor) &&
        !equipment.IsEquipmentSlotOccupied(seat, EquipmentSlot.OffensiveHorse) &&
        !equipment.IsEquipmentSlotOccupied(seat, EquipmentSlot.DefensiveHorse) &&
        !equipment.IsEquipmentSlotOccupied(seat, EquipmentSlot.Treasure);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Declare(CardUseDeclaredEvent declaration)
    {
        if (!CoreNativeCardClassificationsRuntime.IsSlashCard(declaration.CardKind) &&
            !CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(declaration.CardKind)) return;
        if (frames.Find(declaration.ResolutionId) is CardUseFrame use &&
            use.SourceSeat == declaration.SourceSeat && use.CardKind == declaration.CardKind &&
            use.Action is not { Type: not CardActionType.Use })
            Issue(use.Id, use.SourceSeat);
    }

    [ProgramPipelineHook(ProgramPipelinePhase.CaptureVirtualDuelLegacy, Order)]
    internal void Duel(ProgramSkillFrame frame, int sourceSeat, int targetSeat) => Issue(frame.Id, sourceSeat);

    private void Issue(long id, int seat)
    {
        if (Unanswered(seat))
            responses.IssueResponseRule(id, new(forbid: true, actorSeat: seat, audience: ResponseRuleAudience.All,
                excludeActor: true));
    }

    // Each accepted Nullification is its own incoming card. The root trick's
    // prohibition cannot bar the actor's own response.
    [ProgramPipelineHook(ProgramPipelinePhase.ProhibitCounterspellResponse, Order)]
    internal bool Counterspell(NativeResponseQuery query) =>
        query.ActorSeat != query.ResponderSeat && Unanswered(query.ActorSeat);
}
