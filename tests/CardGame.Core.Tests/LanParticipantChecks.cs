using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Lan;

internal static class LanParticipantChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static RoomInput Input(GameSnapshot view, LanAction action) => new(Guid.NewGuid(), view.Revision,
        view.PendingDecision!.PromptId.Value, action.Id, action.CardIds?.Take(action.MinCards).ToArray(),
        action.TargetSeats?.Take(action.MinTargets).ToArray());

    public static void HellInvitation()
    {
        var rooms = new RoomDirectory(() => 866820595);
        var host = rooms.Create(new("十殿", "主座", "activity:hell-2020-tier-5")).Connection;
        var room = rooms.Get(host.RoomId);
        var guest = room.Join("客座").Connection;
        var ready = room.Edit(guest.Token, new(room.Read(guest.Token).Version, "ready", Ready: true));
        var filled = room.Edit(host.Token, new(ready.View.Version, "ai:fill"));
        Require(room.Edit(host.Token, new(filled.View.Version, "start")).Accepted, "Could not start the two-person challenge.");

        void Choose(RoomConnection actor, Func<LanAction, bool> select)
        {
            var view = room.Read(actor.Token);
            var input = Input(view.Game!, view.Actions.Single(select));
            var reply = room.Submit(actor.Token, input);
            Require(reply.Accepted, reply.Error ?? "Could not continue the challenge.");
        }
        Choose(host, a => a.Id == "general:mou:chen-lin");
        Choose(guest, a => a.Id == "general:classic:da-qiao");
        Choose(host, a => a.Id == "choice:respond.slash.card-118");
        Choose(guest, a => a.Id == "choice:respond.slash.card-101");
        Choose(host, a => a.Id == "choice:respond.slash.card-89");
        foreach (var id in new[] { 67, 41 })
            Choose(host, a => a.FixedCardIds is [var card] && card == id && a.FixedTargetSeats is [4]);
        Choose(host, a => a.SkillId == "mou:yaozuo");
        var invitation = room.Read(guest.Token);
        Require(invitation.Game!.PendingDecision is { IsPrivate: true, ParticipantFrameId: not null, PlayerSeat: 1 } &&
            room.Read(host.Token) is { Game.PendingDecision: null, Actions.Count: 0 }, "A private gift prompt leaked.");
        var give = Input(invitation.Game, invitation.Actions.Single(a => a.FixedCardIds is [78]));
        Require(!room.Submit(host.Token, give).Accepted, "The invitation owner answered another seat's prompt.");
        var result = room.Submit(guest.Token, give);
        Require(result.Accepted && result.View.Game!.PendingDecision is
            { ParticipantFrameId: null, PlayerSeat: 1, SkillPrompt.SkillId: "mou:yaozuo" } &&
            result.View.Actions.Count == 3 && result.View.Actions.All(a => a.FixedTargetSeats is [2 or 3 or 4]),
            "All three NPCs must answer before the human first giver receives the author-target choice.");
        Require(room.Submit(guest.Token, give).View.Version == result.View.Version,
            "A retried gift triggered another NPC batch.");
        room.Leave(host.Token);
        room.Leave(guest.Token);
    }

    public static void ShanheInvitation()
    {
        var setup = new ShanheBattleSetup(1, 1, "invitation", "mou:chen-lin", 3, 0, 0, 0, 0,
            [], [], [], [new("classic:cao-cao"), new("classic:zhang-fei")], [new("classic:guan-yu")], new string('a', 64));
        var game = StandardShanheCampaignCatalog.CreateBattle(setup);
        CommandResult Submit(GameCommand command)
        {
            var result = game.Submit(command);
            Require(result.Accepted, result.Error?.Message ?? "The campaign rejected an invitation command.");
            return result;
        }
        Submit(new StartGameCommand());
        for (var i = 0; i < 8 && game.State.Status == EngineStatus.Running; i++)
            Submit(new AdvanceCommand(game.Revision));
        var invite = LanActions.Describe(game, 0).Single(a => a.SkillId == "mou:yaozuo");
        Submit(LanActions.CreateCommand(game, 0, Input(game.CreateSnapshot(0), invite)));
        for (var i = 0; i < 15 && game.State is { Status: EngineStatus.Running, PendingDecision: null }; i++)
            if (!ParticipantPromptHost.TryResolvePendingNpcs(game, Submit))
                Submit(new AdvanceCommand(game.Revision));

        var facts = game.Events.Select(e => e.Payload).ToArray();
        Require(facts.OfType<MouChenLinInvitationAnswerEvent>().Count() == 3 &&
            facts.OfType<MouChenLinInvitationClosedEvent>().Count() == 1 &&
            game.CreateSnapshot(0).PendingDecision is not null, "An NPC invitation left the campaign stalled.");
        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var restored = GameReplay.Restore(checkpoint, game.ContentRegistry);
        for (var seat = 0; seat < setup.EnemyRoster.Count + setup.AllyRoster.Count + 1; seat++)
            Require(SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat)),
                $"Seat {seat} changed after replaying the accepted invitation commands.");
    }
}
