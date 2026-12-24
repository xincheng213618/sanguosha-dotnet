using System.Text.Json;
using CardGame.Core;
using CardGame.Lan;
using CardGame.Presentation;
using CardGame.Server;

internal static class LanRoomChecks
{
    public static void HttpPlayersAiAndIsolation() => Run(requireCompletion: true).GetAwaiter().GetResult();

    private static async Task Run(bool requireCompletion)
    {
        await using var app = LanServer.Build(["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"],
            new RoomDirectory(() => 337));
        await app.StartAsync();
        try
        {
            using var host = new LanClient(app.Urls.Single());
            using var guest = new LanClient(app.Urls.Single());
            var created = await host.Create(new("回环联机检查", "房主", "identity:lan-5"));
            var joined = await guest.Join(created.Connection.RoomId, new("朋友", Seat: 2));
            var roomId = created.Connection.RoomId;
            var h = created.Connection;
            var g = joined.Connection;
            Require((await host.Rooms("identity:lan-8")).Length == 0, "Mode filtering mixed room lists.");
            Require((await host.Rooms("identity:lan-5")).Single().Humans == 2, "Joining did not add a human seat.");
            try { await host.Read(h with { Token = new string('0', 64) }); throw new Exception("Forged token accepted."); }
            catch (RoomException error) when (error.StatusCode == 401) { }
            try { await guest.Edit(g, new(joined.View.Version, "ai:fill")); throw new Exception("Guest managed host seats."); }
            catch (RoomException error) when (error.StatusCode == 403) { }
            var view = await host.Read(h);
            var ai = await host.Edit(h, new(view.Version, "ai:add", 1));
            Require(ai.Accepted && ai.View.Seats[1].Kind == RoomSeatKind.Ai, "Explicit add AI failed.");
            var removed = await host.Edit(h, new(ai.View.Version, "ai:remove", 1));
            Require(removed.Accepted && removed.View.Seats[1].Kind == RoomSeatKind.Empty, "Remove AI failed.");
            var fill = await host.Edit(h, new(removed.View.Version, "ai:fill"));
            Require(fill.View.Room.Ai == 3, "Fill replaced a human or left a gap.");
            Require(!(await host.Edit(h, new(fill.View.Version, "start"))).Accepted, "Unready guest did not block start.");
            var ready = await guest.Edit(g, new(fill.View.Version, "ready", Ready: true));
            Require(ready.Accepted, "Guest could not ready.");
            Require(!(await host.Edit(h, new(fill.View.Version, "start"))).Accepted, "Stale room revision was accepted.");
            var started = await host.Edit(h, new(ready.View.Version, "start"));
            Require(started.Accepted && started.View.Room.Phase == RoomPhase.Playing, "Room could not start.");
            var selected = new HashSet<int>();
            var acted = new HashSet<int>();
            var testedRetry = false;
            var completed = false;
            var publicKinds = new HashSet<BattleCueKind>();
            var sawFace = false;
            var sawExactPlay = false;
            long lastCue = 0;
            var clients = new[] { (Client: host, Connection: h), (Client: guest, Connection: g) };
            for (var step = 0; step < 600; step++)
            {
                var views = await Task.WhenAll(clients.Select(client => client.Client.Read(client.Connection)));
                var cues = views[0].Cues;
                Require(cues.Count <= 64 && JsonSerializer.Serialize(cues, LanProtocol.Json) ==
                    JsonSerializer.Serialize(views[1].Cues, LanProtocol.Json), "Private or unbounded cues in public feed.");
                foreach (var cue in cues.Where(cue => cue.Sequence > lastCue))
                {
                    Require(cue.Sequence == ++lastCue && cue.Revision <= views[0].Game!.Revision &&
                        cue.Kind != BattleCueKind.ResponseWindow && cue.TargetSeats.All(s => s is >= 0 and < 5),
                        "Presentation feed was reordered, private or ahead of the committed state.");
                    if (cue.PublicCard is { } card)
                    {
                        Require(cue.Kind is BattleCueKind.Card or BattleCueKind.Response or BattleCueKind.Judgment && card.Id > 0 &&
                            card.Rank is >= 1 and <= 13 && card.PublicHandOwnerSeat is null, "Private face in public feed.");
                        sawFace = true;
                    }
                    if (cue.Kind == BattleCueKind.Draw)
                        Require(cue.DrawCount > 0 && cue.CardKind is null && cue.PublicCard is null, "Draw disclosed a hand.");
                    publicKinds.Add(cue.Kind);
                }
                if (views[0].Room.Phase == RoomPhase.Completed) { completed = true; break; }
                Require(views.All(v => v.Room.Phase == RoomPhase.Playing), "Room faulted during match.");
                foreach (var v in views)
                {
                    Require(v.Game is not null && v.Game.HumanSeat == v.ViewerSeat && v.Game.Seed is null, "Primary-view or seed leak.");
                    Require(v.Game!.Players.All(player => player.Seat == v.ViewerSeat || player.Hand.Count == 0), "Foreign hand leaked.");
                    Require(v.Game.PendingDecision is not null || v.Actions.Count == 0, "Another seat's actions leaked.");
                    if (v.Game.PendingDecision is { Kind: DecisionKind.PlayCard } play)
                    {
                        var hand = v.Game.Players.Single(p => p.Seat == v.ViewerSeat).Hand;
                        Require(play.PlayerSeat == v.ViewerSeat && v.HandGuidance is { } hints &&
                            hints.Select(h => h.CardId).Order().SequenceEqual(hand.Select(c => c.Id).Order()),
                            "Guidance was not restricted to all and only the player's own hand.");
                    }
                    else Require(v.HandGuidance is null, "A player received another seat's hand hints.");
                    var json = JsonSerializer.Serialize(v, LanProtocol.Json);
                    Require(!json.Contains(h.Token) && !json.Contains(g.Token) && !json.Contains("acceptedCommands", StringComparison.OrdinalIgnoreCase), "Host data leaked.");
                }
                var index = Array.FindIndex(views, v => v.Game!.PendingDecision is not null);
                Require(index >= 0 && views.Count(v => v.Game!.PendingDecision is not null) == 1, "No unique human input boundary.");
                var current = views[index];
                var prompt = current.Game!.PendingDecision!;
                Require(current.Actions.Select(a => a.Id).Distinct().Count() == current.Actions.Count,
                    "Two actions shared a command handle.");
                if (prompt.Kind == DecisionKind.DiscardCards)
                {
                    var owner = current.Game.Players.Single(player => player.Seat == current.ViewerSeat);
                    var suggested = current.Actions.Single().RecommendedCardIds;
                    Require(suggested?.Count == prompt.RequiredCardCount && suggested.Distinct().Count() == suggested.Count &&
                        suggested.All(id => prompt.ValidCardIds.Contains(id) && owner.Hand.Any(card => card.Id == id)),
                        "Discard suggestions included a hidden or ineligible card.");
                }
                else Require(current.Actions.All(a => a.RecommendedCardIds is null), "Discard advice escaped its prompt.");
                if (prompt.Kind == DecisionKind.SelectGeneral)
                    Require(current.Actions.All(a => a.Kind == "SelectGeneral" && a.General is { BaseHp: > 0 } g &&
                        prompt.ValidContentIds.Contains(g.Id) && a.Id == "general:" + g.Id), "Invalid general metadata.");
                if (prompt.Kind == DecisionKind.PlayCard)
                    sawExactPlay |= current.Actions.Any(a => a.FixedCardIds.Count == 1 && a.FixedTargetSeats.Count > 0 &&
                        a.MinCards == 0 && a.MinTargets == 0 && a.Kind != "Choice");
                if (prompt.Kind is not (DecisionKind.SelectGeneral or DecisionKind.DiscardCards or DecisionKind.PlayCard))
                    Require(current.Actions.All(a => prompt.Choices.Any(c => a.Id == "choice:" + c.Id.Value &&
                        a.FixedCardIds.SequenceEqual(c.Cards) && a.FixedTargetSeats.SequenceEqual(c.Targets))),
                        "Response inputs became detached from the private prompt.");
                if (prompt.Kind == DecisionKind.SelectGeneral) selected.Add(current.ViewerSeat);
                if (prompt.Kind == DecisionKind.PlayCard) acted.Add(current.ViewerSeat);
                var action = Choose(current);
                var input = new RoomInput(Guid.NewGuid(), current.Game.Revision, prompt.PromptId.Value, action.Id,
                    action.CardIds?.Take(action.MinCards).ToArray(), action.TargetSeats?.Take(action.MinTargets).ToArray());
                if (!testedRetry)
                {
                    var other = clients[1 - index];
                    var forged = await other.Client.Submit(other.Connection, input);
                    Require(!forged.Accepted && forged.View.Game!.Revision == current.Game.Revision, "Other connection acted as this seat.");
                }
                var client = clients[index];
                var replies = !testedRetry
                    ? await Task.WhenAll(client.Client.Submit(client.Connection, input), client.Client.Submit(client.Connection, input))
                    : [await client.Client.Submit(client.Connection, input)];
                var reply = replies[0];
                Require(replies.All(result => result.Accepted && result.View.Game!.Revision == reply.View.Game!.Revision), "Concurrent duplicate input was not committed once.");
                Require(reply.Accepted, $"Remote input {prompt.Kind}/{action.Label} rejected: {reply.Error}");
                if (!testedRetry)
                {
                    var retry = await client.Client.Submit(client.Connection, input);
                    Require(retry.Accepted && retry.View.Game!.Revision == reply.View.Game!.Revision, "Retry executed an operation twice.");
                    var changed = await client.Client.Submit(client.Connection, input with { ActionId = "forged" });
                    Require(!changed.Accepted, "Request id reuse accepted different input.");
                    using var reconnected = new LanClient(app.Urls.Single());
                    Require((await reconnected.Read(client.Connection)).Game!.Revision == reply.View.Game!.Revision, "Reconnect lost the seat.");
                    var stale = await client.Client.Submit(client.Connection, input with { RequestId = Guid.NewGuid() });
                    Require(!stale.Accepted, "Old prompt was accepted with a fresh request id.");
                    testedRetry = true;
                }
                if (!requireCompletion && selected.Count == 2 && acted.Count == 2) break;
            }
            Require(selected.Count == 2 && acted.Count == 2 && (completed || !requireCompletion),
                $"Expected both humans to select/play{(requireCompletion ? " and finish a match" : "")}: {selected.Count}/{acted.Count}/{completed}.");
            Require(sawFace && sawExactPlay && publicKinds.IsSupersetOf([BattleCueKind.Card, BattleCueKind.Draw,
                BattleCueKind.Turn, BattleCueKind.Damage, BattleCueKind.Death]),
                $"Missing card or feedback metadata ({sawFace}, {sawExactPlay}, {string.Join(',', publicKinds)}).");

            var eight = await host.Create(new("八人身份", "八人房主", "identity:lan-8"));
            var eighthSeat = await guest.Join(eight.Connection.RoomId, new("末位真人", Seat: 7));
            var eightFill = await host.Edit(eight.Connection, new(eighthSeat.View.Version, "ai:fill"));
            var eightReady = await guest.Edit(eighthSeat.Connection, new(eightFill.View.Version, "ready", Ready: true));
            var eightStart = await host.Edit(eight.Connection, new(eightReady.View.Version, "start"));
            Require(eightStart.Accepted && eightStart.View.Room.Ai == 6 && eightStart.View.Game!.Players.Count == 8,
                "Eight-seat room did not preserve both humans and six AI.");
            Require((await guest.Read(eighthSeat.Connection)).Game!.HumanSeat == 7, "Last seat did not get its own view.");
        }
        finally { await app.StopAsync(); }
    }

    public static void ReplacementAi()
    {
        CheckReplacement(5, 2);
        CheckReplacement(8, 8);
    }

    private static void CheckReplacement(int capacity, int humans)
    {
        var directory = new RoomDirectory(() => 337);
        var host = directory.Create(new("接管对局", "房主", "identity:lan-military-" + capacity));
        var room = directory.Get(host.Connection.RoomId);
        var h = host.Connection.Token;
        var members = new List<RoomConnection> { host.Connection };
        for (var i = 1; i < humans; i++)
        {
            var guest = room.Join("朋友 " + i, humans == 2 ? 2 : i);
            members.Add(guest.Connection);
            room.Edit(guest.Connection.Token, new(guest.View.Version, "ready", Ready: true));
        }
        var filled = room.Edit(h, new(room.Read(h).Version, "ai:fill"));
        var started = room.Edit(h, new(filled.View.Version, "start"));
        Require(started.Accepted, "Could not create the replacement fixture.");
        var exiting = members.Single(member => room.Read(member.Token).Actions.Count > 0).Token;
        var remaining = members.First(member => member.Token != exiting).Token;
        var replacements = members.Where(member => member.Token != remaining).ToArray();
        foreach (var member in replacements) room.Leave(member.Token);
        try { room.Read(exiting); throw new Exception("A surrendered token still worked."); }
        catch (RoomException error) when (error.StatusCode == 401) { }
        var view = room.Read(remaining);
        Require(view.Room.Humans == 1 && view.Room.Ai == capacity - 1 && view.IsHost &&
            view.Game!.PendingDecision?.Kind == DecisionKind.SelectGeneral, "The departed seat blocked the draft.");
        var played = false;
        for (var step = 0; step < 600 && view.Room.Phase == RoomPhase.Playing; step++)
        {
            var prompt = view.Game!.PendingDecision!;
            var action = Choose(view);
            var reply = room.Submit(remaining, new(Guid.NewGuid(), view.Game.Revision, prompt.PromptId.Value, action.Id,
                action.CardIds?.Take(action.MinCards).ToArray(), action.TargetSeats?.Take(action.MinTargets).ToArray()));
            Require(reply.Accepted, reply.Error ?? "The remaining player could not act.");
            view = reply.View;
            played |= view.Cues.Any(c => replacements.Any(member => member.Seat == c.SourceSeat) &&
                c.Kind is BattleCueKind.Card or BattleCueKind.Response);
        }
        Require(view.Room.Phase == RoomPhase.Completed && played, "Replacement AI failed to participate through completion.");
        room.Leave(remaining);
        Require(directory.List().Count == 0, "Final player leaving did not close the completed game.");
    }

    private static LanAction Choose(RoomView view)
    {
        var p = view.Game!.PendingDecision!;
        if (p.Kind != DecisionKind.PlayCard) return view.Actions[0];
        // Exercise real cards while avoiding speculative multi-material skill combinations in this transport fixture.
        return view.Actions.FirstOrDefault(action => action.MaxCards == 0 && action.MaxTargets == 0 &&
            !action.Label.Contains("结束") && !action.Label.Contains("苦肉"))
            ?? view.Actions.First(action => action.Label.Contains("结束"));
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
