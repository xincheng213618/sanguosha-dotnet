using CardGame.Core;
using CardGame.Lan;

internal static class LanActivityChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void EightSeatDrafts()
    {
        foreach (var id in new[] { "activity:guandu-2023", "activity:guandu-2026", "activity:wenhe-2019" })
        {
            var mode = LanContent.GetMode(id);
            var content = LanContent.ForMode(mode);
            var battle = content.Modes[id].GuanduActivity;
            Require(mode is { Multiplayer: true, HumanSeatSlots: null, PlayerCount: 8 }, "The lobby reserved a competitive slot.");
            var options = new GameOptions
            {
                Seed = 337, ModeId = id, PlayerCount = 8, HumanRole = null, HumanSeat = 1, HumanSeats = [1, 5],
                UseInteractiveSetup = true
            };
            void Reject(GameOptions invalid)
            {
                try { GameEngine.CreateStandard(invalid, content); }
                catch (ArgumentException) { return; }
                throw new InvalidOperationException("A multiplayer option gave one human a privileged setup.");
            }
            if (battle is not null)
            {
                Reject(options with { HumanTeamId = "team:yuan" });
                Reject(options with { HumanGuanduRole = GuanduSeatRole.General });
            }
            else Reject(options with { WenheAspirationRank = 1 });

            var rooms = new RoomDirectory(() => options.Seed);
            var host = rooms.Create(new("竞技", "甲", id)).Connection;
            var room = rooms.Get(host.RoomId);
            var players = new List<RoomConnection> { host };
            for (var i = 1; i < 8; i++)
            {
                var (guest, lobby) = room.Join($"玩家{i}", i);
                Require(room.Edit(guest.Token, new(lobby.Version, "ready", Ready: true)).Accepted, "Ready failed.");
                players.Add(guest);
            }
            Require(room.Edit(host.Token, new(room.Read(host.Token).Version, "start")).Accepted, "Start failed.");

            var drafted = new HashSet<int>();
            foreach (var _ in players)
            {
                var views = players.Select(p => room.Read(p.Token)).ToArray();
                var own = views.Single(v => v.Game?.PendingDecision?.Kind == DecisionKind.SelectGeneral);
                var game = own.Game!;
                Require(own.Room.HumanTeamId is null && drafted.Add(own.ViewerSeat) && game.PendingDecision!.IsPrivate &&
                    own.Actions.All(a => a.General is not null && a.FullRoster is null) &&
                    views.Where(v => v != own).All(v => v.Actions.Count == 0 && v.HandGuidance is null) &&
                    views.All(v => v.Game!.HumanSeat == v.ViewerSeat && v.Game.Seed is null &&
                        v.Game.Players.All(p => p.IsHuman && (p.Seat == v.ViewerSeat || p.Hand.Count == 0))),
                    $"A private {id} draft leaked to another player.");
                if (battle is not null)
                {
                    var commanders = views.Where(v => v.Game!.GuanduActivity!.HumanRole == GuanduSeatRole.Commander)
                        .Select(v => v.ViewerSeat).ToHashSet();
                    Require(commanders.Count == 2 && views.All(v =>
                    {
                        var state = v.Game!;
                        var army = state.GuanduActivity!;
                        var team = state.Players[v.ViewerSeat].TeamId;
                        return army.PlayerTeamId == team && state.Players.Count(p => p.TeamId == team) == 4 &&
                            commanders.Contains(army.PlayerCommanderSeat) && commanders.Contains(army.OpponentCommanderSeat) &&
                            state.Players[army.PlayerCommanderSeat].TeamId == team && state.Players[army.OpponentCommanderSeat].TeamId != team;
                    }), "The commander or team was projected from the host's perspective.");
                    var army = game.GuanduActivity!;
                    Require(army.HumanRole == GuanduSeatRole.Commander ?
                        own.Actions.Single().General!.Id == battle.Commanders[army.PlayerTeamId] :
                        own.Actions.Count == battle.CandidateCount && own.Actions.All(a =>
                            battle.GeneralPools[army.PlayerTeamId].Contains(a.General!.Id) && !battle.Commanders.Values.Contains(a.General.Id)),
                        "Guandu offered a commander or a general from another army.");
                }
                var input = new RoomInput(Guid.NewGuid(), game.Revision, game.PendingDecision!.PromptId.Value, own.Actions.First().Id);
                Require(room.Submit(players[own.ViewerSeat].Token, input).Accepted, "Draft rejected an offered general.");
            }
            foreach (var player in players)
            {
                var view = room.Read(player.Token).Game!;
                Require(view.Players.All(p => p.Seat == player.Seat || p.Hand.Count == 0), "Another hand leaked after setup.");
                if (battle is null)
                    Require(view.WenheAspiration is { GoalRank: 1, CanUseChampionMark: true, ChampionMarkUsed: false } &&
                        view.Players.All(p => (p.Skills?.Any(s => s.ContentId == "wenhe:champion-mark") == true) == (p.Seat == player.Seat)),
                        "Every Wenhe seat must see only its own unused champion mark.");
            }
        }
    }
}
