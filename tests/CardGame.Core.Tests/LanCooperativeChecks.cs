using CardGame.Core;
using CardGame.Lan;
using CardGame.Modes.Standard;

internal static class LanCooperativeChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (RoomException) { return; }
        throw new InvalidOperationException("The server allowed changing a reserved activity position.");
    }

    public static void AlliedDrafts()
    {
        var modes = LanContent.Modes.Where(m => m.HumanSeatSlots is not null).ToArray();
        Require(modes.Length == 18, "The cooperative activity list differs from its installed editions.");
        foreach (var mode in modes)
        {
            try { AlliedDraft(mode); }
            catch (Exception error) { throw new InvalidOperationException($"Cooperative draft {mode.Id} failed.", error); }
        }
    }

    private static void AlliedDraft(LanMode mode)
    {
        var slots = mode.HumanSeatSlots!;
        var expected = mode.GroupId switch
        {
            "jiange" => new[] { 0, 5 },
            "dragon-boat" => [0, 4],
            _ => [0, 1, 2]
        };
        var definition = LanContent.ForMode(mode).Modes[mode.ContentModeId];
        Require(mode.Multiplayer && slots.SequenceEqual(expected) &&
            StandardActivitySeats.For(definition)!.SequenceEqual(slots), "The lobby and the engine disagree on human seats.");

        var rooms = new RoomDirectory(() => 337);
        var team = mode.TeamChoices!.Last().Id;
        var (host, initial) = rooms.Create(new("协作", "甲", mode.Id) { HumanTeamId = team });
        var room = rooms.Get(host.RoomId);
        var npc = initial.Seats.First(seat => !slots.Contains(seat.Seat)).Seat;
        Require(initial.Room.HumanTeamId == team && initial.Room.Ai == mode.PlayerCount - slots.Count &&
            initial.Seats.All(s => slots.Contains(s.Seat) ? !s.FixedAi : s.FixedAi && s.Ready && s.Kind == RoomSeatKind.Ai),
            "The public roster did not reserve the scripted positions.");
        Reject(() => room.Join("入侵固定座", npc));
        Reject(() => room.Edit(host.Token, new(initial.Version, "ai:remove", npc)));
        var add = room.Edit(host.Token, new(initial.Version, "ai:add", slots[1]));
        Require(add.Accepted && room.Edit(host.Token, new(add.View.Version, "ai:remove", slots[1])).Accepted,
            "The host could not temporarily fill an allied position.");

        var players = new List<RoomConnection> { host };
        foreach (var seat in slots.Skip(1))
        {
            var (guest, lobby) = room.Join($"同伴{seat}");
            Require(guest.Seat == seat, "Automatic join selected a reserved seat.");
            Reject(() => room.Edit(guest.Token, new(lobby.Version, "ai:fill")));
            Require(room.Edit(guest.Token, new(lobby.Version, "ready", Ready: true)).Accepted, "Ready failed.");
            players.Add(guest);
        }
        Reject(() => room.Join("额外玩家"));
        Require(room.Edit(host.Token, new(room.Read(host.Token).Version, "start")).Accepted,
            "A completed cooperative roster should start without a separate AI-fill command.");

        var chosen = new HashSet<int>();
        foreach (var _ in players)
        {
            var views = players.Select(p => room.Read(p.Token)).ToArray();
            var own = views.Single(v => v.Game?.PendingDecision?.Kind == DecisionKind.SelectGeneral);
            var actor = players.Single(p => p.Seat == own.ViewerSeat);
            Require(chosen.Add(own.ViewerSeat) && own.Actions.All(a => a.General is not null && a.FullRoster is null) &&
                views.Where(v => v != own).All(v => v.Actions.Count == 0 && v.HandGuidance is null),
                "A draft was duplicated or visible to another player.");
            foreach (var view in views)
            {
                Require(view.Game!.HumanSeat == view.ViewerSeat && view.Game.Seed is null &&
                    view.Game.Players.All(p => p.IsHuman == slots.Contains(p.Seat) &&
                        (!p.IsHuman || p.TeamId == team) && (p.Seat == view.ViewerSeat || p.Hand.Count == 0)),
                    "Incorrect human seat, alliance or hand visibility.");
                if (mode.GroupId == "dragon-boat")
                    Require(view.Game.DragonBoatDraft?.TeammateSeat == slots.Single(s => s != view.ViewerSeat),
                        "Dragon boat draft did not follow the viewer's boat.");
            }
            var input = new RoomInput(Guid.NewGuid(), own.Game!.Revision,
                own.Game.PendingDecision!.PromptId.Value, own.Actions.First().Id);
            Require(room.Submit(actor.Token, input).Accepted, "A published allied choice was not accepted.");
        }
        var played = room.Read(host.Token);
        Require(played.Game!.Players.Where(p => p.IsHuman).All(p => !string.IsNullOrEmpty(p.GeneralId)),
            "A player never received a general.");
    }

    public static void DragonBoatSlashRange()
    {
        const string mode = "activity:dragon-boat-2018";
        var content = LanContent.ForMode(LanContent.GetMode(mode));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 654743030, PlayerCount = 8, HumanSeat = 0, HumanSeats = [0, 4], HumanRole = null,
            ModeId = mode, DeckId = "classic:standard-deck", HumanTeamId = "team:wu",
            UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = true,
            AiPolicyVersion = 14
        }, content);
        Require(game.Submit(new StartGameCommand()).Accepted, "Failed to start the Dragon Boat draft.");
        foreach (var (seat, id) in new[] { (0, "ol:teng-fang-lan"), (4, "le:zhou-fei") })
        {
            var prompt = game.CreateSnapshot(seat).PendingDecision!;
            Require(prompt.Kind == DecisionKind.SelectGeneral &&
                game.Submit(new SelectGeneralCommand(seat, id, game.Revision, prompt.PromptId)).Accepted,
                "The active teammate could not confirm their private general.");
            var cold = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
            Require(game.CardMovements.SequenceEqual(cold.CardMovements) && Enumerable.Range(0, 8).All(i =>
                SnapshotJson.Serialize(game.CreateSnapshot(i)) == SnapshotJson.Serialize(cold.CreateSnapshot(i))),
                "The draft or the opening actions changed on cold replay.");
            game = cold;
        }

        // Tier five permits a second Slash. A variable number of costs does not grant extra range.
        var events = game.Events.Select(e => e.Payload).ToArray();
        var use = events.OfType<TousuiUseIssuedEvent>().First(e => e.ActorSeat == 6);
        Require(events.OfType<TargetsConfirmedEvent>().Any(e => e.ResolutionId == use.UseId &&
            e.TargetSeats is [5 or 7]), "An unarmed Tousui must attack an adjacent seat.");
        Require(events.OfType<TousuiBottomPaidEvent>().Single(e => e.UseId == use.UseId &&
            e.ActionId == use.ActionId).Count == use.MaterialCount, "The legal Slash must pay each material once.");
    }

    public static void TransferredHost()
    {
        foreach (var id in new[] { "activity:jiange-normal", "activity:hell-2020-tier-3", "activity:nian-2016",
                     "activity:shenwu-2017", "activity:dragon-boat-2018" })
        {
            var mode = LanContent.GetMode(id);
            var content = LanContent.ForMode(mode);
            var slots = mode.HumanSeatSlots!;
            var reserved = Enumerable.Range(0, mode.PlayerCount).First(i => !slots.Contains(i));
            var team = mode.TeamChoices!.Last().Id;
            var options = new GameOptions
            {
                Seed = 337, ModeId = id, PlayerCount = mode.PlayerCount, HumanRole = null,
                HumanTeamId = team, UseInteractiveSetup = true, HumanSeat = 0, HumanSeats = [0, reserved]
            };
            var rejected = false;
            try { GameEngine.CreateStandard(options, content); }
            catch (ArgumentException error) when (error.ParamName == nameof(GameOptions.HumanSeats)) { rejected = true; }
            Require(rejected, $"The engine accepted an NPC controller in {id}.");

            var rooms = new RoomDirectory(() => options.Seed);
            var host = rooms.Create(new("交接", "甲", id) { HumanTeamId = team }).Connection;
            var room = rooms.Get(host.RoomId);
            var guest = room.Join("乙", slots.Last()).Connection;
            room.Leave(host.Token);
            var lobby = room.Read(guest.Token);
            Require(lobby.IsHost && lobby.Seats[0].Kind == RoomSeatKind.Empty && lobby.Room.HumanTeamId == team,
                "Owner transfer lost the configured alliance.");
            var fill = room.Edit(guest.Token, new(lobby.Version, "ai:fill"));
            var start = room.Edit(guest.Token, new(fill.View.Version, "start"));
            Require(start.Accepted && start.View.Game is { } game && game.HumanSeat == guest.Seat &&
                game.Players.Single(p => p.IsHuman).Seat == guest.Seat &&
                slots.All(s => game.Players.Single(p => p.Seat == s).TeamId == team) &&
                game.Players.Single(p => p.Seat == reserved).TeamId != team &&
                start.View.Actions.Count > 0, $"Host transfer rotated the {id} layout.");

            var active = GameEngine.CreateStandard(options with { HumanSeat = guest.Seat, HumanSeats = [guest.Seat] }, content);
            Require(active.Submit(new StartGameCommand()).Accepted, "Nonzero controller could not start.");
            var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(active.CreateCheckpoint()));
            var restored = GameReplay.Restore(checkpoint, content);
            Require(SnapshotJson.Serialize(active.CreateSnapshot(guest.Seat)) ==
                SnapshotJson.Serialize(restored.CreateSnapshot(guest.Seat)), "The transferred activity changed on restore.");
        }
    }
}
