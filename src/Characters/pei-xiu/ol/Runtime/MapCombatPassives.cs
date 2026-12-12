using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[ProgramRuntimeModule]
internal sealed class PeiXiuMapCombatPassives(IProgramRuntimeFrames frames, IMatchParticipantStateAccess players,
    CoreGameEngineNationalSkillsEntries skills, IAppliedResponseRules responses, IProgramContentQueries content)
{
    private const string Peixian = "ol:map-peixian", Daifang = "ol:map-daifang", Yumen = "ol:map-yumen";
    private const int Order = 925620;

    // The grant is captured on the incoming use. Chained status belongs to the
    // responder and must be checked again for every response, including bystanders.
    private static ProgramExpression ChainedResponder() => new("chained", ProgramExpressionType.Bool,
        [new("eventTarget", ProgramExpressionType.Participant, [], name: "eventTarget")]);

    private bool Active(CharacterState actor, string skill) => actor.IsAlive && skills.HasRuntimeSkill(actor, skill);

    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void Declare(CardUseDeclaredEvent declaration)
    {
        if (!content.HasSkill(Yumen) && !content.HasSkill(Peixian) && !content.HasSkill(Daifang) ||
            frames.Find(declaration.ResolutionId) is not CardUseFrame use ||
            use.SourceSeat != declaration.SourceSeat || use.CardKind != declaration.CardKind ||
            use.Action is { Type: not CardActionType.Use }) return;
        Issue(use.Id, players.At(use.SourceSeat), use.CardKind);
    }

    // A direct program Duel owns its response rules on the current instruction.
    [ProgramPipelineHook(ProgramPipelinePhase.CaptureVirtualDuelLegacy, Order)]
    internal void Duel(ProgramSkillFrame frame, int sourceSeat, int targetSeat) =>
        Issue(frame.Id, players.At(sourceSeat), CardKind.Duel);

    private void Issue(long id, CharacterState actor, CardKind kind)
    {
        if (Active(actor, Peixian) && CoreNativeCardClassificationsRuntime.IsOrdinaryTrick(kind))
        {
            responses.IssueResponseRule(id, new(forbid: true, actorSeat: actor.Seat, audience: ResponseRuleAudience.All));
            return;
        }
        // A normal Slash can become elemental after declaration.
        if (CoreNativeCardClassificationsRuntime.IsSlashCard(kind) && Active(actor, Daifang))
            responses.IssueResponseRule(id, new(forbid: true, actorSeat: actor.Seat, audience: ResponseRuleAudience.All,
                incomingKinds: [CardKind.FireSlash, CardKind.ThunderSlash, CardKind.ColdSlash]));
        if (Active(actor, Yumen))
            responses.IssueResponseRule(id, new(forbid: true, actorSeat: actor.Seat, audience: ResponseRuleAudience.All,
                @while: ChainedResponder()));
    }

    // Counterspells are independent incoming actions, not uses of the root trick.
    [ProgramPipelineHook(ProgramPipelinePhase.ProhibitCounterspellResponse, Order)]
    internal bool Counterspell(NativeResponseQuery query) =>
        players.At(query.ResponderSeat).IsChained && Active(players.At(query.ActorSeat), Yumen);
}
