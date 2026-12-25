using CardGame.Core;
using CardGame.Lan;
using CardGame.Presentation;

internal static class LanModeChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static RoomInput Input(RoomView view, LanAction action) => new(Guid.NewGuid(), view.Game!.Revision,
        view.Game.PendingDecision!.PromptId.Value, action.Id, action.CardIds?.Take(action.MinCards).ToArray(),
        action.TargetSeats?.Take(action.MinTargets).ToArray());

    private static RoomView Play(GameRoom room, string token, RoomView view, LanAction action)
    {
        var reply = room.Submit(token, Input(view, action));
        Require(reply.Accepted, $"{view.Room.ModeId} rejected {view.Game?.PendingDecision?.Kind} {action.Id}: {reply.Error}");
        return reply.View;
    }

    private static LanAction Next(RoomView view) =>
        view.Actions.FirstOrDefault(a => a.Kind == "SelectGeneral" || a.Id == "choice:setup.opening.confirm" ||
            a.Kind is "EndPlay" or "FinishWushuangShop" || a.IsDecline) ?? view.Actions.First();

    public static void Jijiang(bool duringDuel)
    {
        // Recreate the two-player military table through its published choices only.
        var mode = LanContent.GetMode("identity:lan-military-5");
        var content = LanContent.ForMode(mode);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = duringDuel ? 1751861403 : 23, ModeId = mode.ContentModeId, PlayerCount = 5,
            HumanSeat = 0, HumanSeats = [0, 1], HumanRole = null, UseInteractiveSetup = true,
            UseInteractiveDiscard = true, AiPolicyVersion = AiDecisionPolicy.CurrentVersion
        }, content);
        Require(game.Submit(new StartGameCommand()).Accepted, "Could not start the Jijiang table.");

        void Choose(int seat, Func<LanAction, bool> match, int[]? cards = null, int[]? targets = null)
        {
            var snapshot = game.CreateSnapshot(seat);
            var action = LanActions.Describe(game, seat).Single(match);
            var input = new RoomInput(Guid.NewGuid(), snapshot.Revision, snapshot.PendingDecision!.PromptId.Value,
                action.Id, cards, targets);
            var result = game.Submit(LanActions.CreateCommand(game, seat, input));
            Require(result.Accepted, result.Error?.Message ?? $"Rejected {action.Id}.");
        }
        void Response(int seat, string prefix) =>
            Choose(seat, a => a.Id.StartsWith("choice:" + prefix, StringComparison.Ordinal));
        void Card(int id, int? target, string? skill = null) =>
            Choose(0, a => a.FixedCardIds is [var card] && card == id && a.SkillId == skill && a.TargetCardId is null &&
                (target is null ? a.FixedTargetSeats.Count == 0 : a.FixedTargetSeats is [var t] && t == target));

        if (duringDuel)
        {
            Choose(0, a => a.Id == "general:classic:diao-chan");
            Choose(1, a => a.Id == "general:classic:zhou-yu");
            Response(0, "nullification.card-147.");
            Response(1, "fire-attack.reveal.card-111");
            Response(0, "respond.dodge.card-61");
            Choose(0, a => a.SkillId == "classic:lijian", [60], [1, 2]);
            var supplied = game.Events.Select(e => e.Payload).OfType<FactionSlashResolvedEvent>().Last();
            Require(supplied is { IsActiveUse: false, Succeeded: true, OwnerSeat: 2, ProviderSeat: 4, SlashCardId: 142 }
                && game.ResolutionStack.OfType<ProgramSkillFrame>().Any(f => f.Id == supplied.ResolutionId &&
                    f.SkillId == "classic:lijian") &&
                game.CreateSnapshot(1).PendingDecision is { Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel },
                "The provided Slash failed to resume the Duel owned by Lijian.");
        }
        else
        {
            Choose(0, a => a.Id == "general:classic:gan-ning");
            Choose(1, a => a.Id == "general:classic:zhang-liao");
            Response(0, "respond.dodge.card-119");
            Choose(0, a => a.Id.EndsWith(".guess.spade", StringComparison.Ordinal));
            Card(93, 1);
            Card(136, null);
            Card(138, 1, "classic:qixi");
            Response(0, "target-card.slot-0.");
            Card(136, 1, "classic:qixi");
            Response(0, "target-card.slot-0.");
            Card(159, 0);
            Response(0, "fire-attack.reveal.card-3");
            Response(0, "fire-attack.discard.card-3");
            Choose(0, a => a.Kind == "EndPlay");
            Response(1, "program-trigger.activate.classic:tuxi.");
            Choose(1, a => a.Id.EndsWith(".seats-2", StringComparison.Ordinal));
            Require(game.Events.Select(e => e.Payload).OfType<CardActionAcceptedEvent>().Any(e =>
                e.Action is { ActorSeat: 3, ProviderSeat: 2, EffectiveKind: CardKind.Slash,
                    PhysicalCards: [{ CardId: 75 }], ConversionChain: [{ SkillId: "classic:wusheng", OwnerSeat: 2 }] }),
                "Jijiang lost the provider's Wusheng conversion.");
        }
        var replay = GameReplay.Restore(game.CreateCheckpoint(), content);
        Require(Enumerable.Range(0, 5).All(seat =>
            SnapshotJson.Serialize(replay.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "A supplied Slash changed a seat's view after replay.");
    }

    public static void ForcedSlot()
    {
        ForcedSlot(preselect: false);
        ForcedSlot(preselect: true);
    }

    private static (GameRoom Room, RoomConnection First, RoomConnection Second) StartMilitary(int seed, TestClock? clock)
    {
        var rooms = new RoomDirectory(() => seed, clock);
        var first = rooms.Create(new("选择手牌", "甲", "identity:lan-military-5")).Connection;
        var room = rooms.Get(first.RoomId);
        var second = room.Join("乙", 1).Connection;
        var ready = room.Edit(second.Token, new(room.Read(second.Token).Version, "ready", Ready: true));
        var fill = room.Edit(first.Token, new(ready.View.Version, "ai:fill"));
        Require(room.Edit(first.Token, new(fill.View.Version, "start")).Accepted, "Could not start the military table.");
        return (room, first, second);
    }

    private static (GameRoom Room, RoomConnection First, RoomConnection Second) StartSnatch(TestClock? clock = null)
    {
        var (room, first, second) = StartMilitary(6, clock);
        foreach (var user in new[] { second, first, second, first, first, second, second, second })
        {
            var state = room.Read(user.Token);
            Play(room, user.Token, state, state.Actions.First());
        }
        return (room, first, second);
    }

    private static void ForcedSlot(bool preselect)
    {
        var (room, first, second) = StartSnatch();
        var before = room.Read(second.Token);
        var action = before.Actions.First();
        void CheckSnatch(RoomView view, int count)
        {
            var cursor = before.Cues.LastOrDefault()?.Sequence ?? 0;
            var moves = view.Cues.Where(c => c.Sequence > cursor && c.Kind == BattleCueKind.CardTransfer).ToArray();
            Require(moves.Length == count && moves.All(c => c is { OriginZone: CardZoneKind.Hand,
                SourceSeat: 0, OriginSeat: 1, TargetSeats: [1], PublicCard: null, PublicCardId: null,
                Harvest: null, CardKind: null, Label: "获得一张手牌" }) &&
                room.Read(first.Token).Cues.SequenceEqual(view.Cues),
                "Both seats must see the same completed Snatch transfers without learning a hidden card or slot.");
        }
        if (preselect)
        {
            var target = before.Game!.Players.Single(p => p.Seat == first.Seat);
            Require(action.Kind == "Snatch" && action.TargetCardId is null &&
                action.FixedTargetSeats is [0] && target.HandCount == 2 && target.Hand.Count == 0,
                "A hand action must be reachable from the count without exposing the other player's cards.");
            var input = Input(before, action) with { TargetHandSlot = 1 };
            foreach (var bad in new[] {
                input with { TargetHandSlot = -1 }, input with { TargetHandSlot = target.HandCount },
                Input(before, before.Actions.Single(a => a.Kind == "EndPlay")) with { TargetHandSlot = 0 }
            })
            {
                var denied = room.Submit(second.Token, bad with { RequestId = Guid.NewGuid() });
                Require(!denied.Accepted && denied.View.Game?.Revision == before.Game.Revision,
                    "An out-of-range or misplaced hidden hand slot must not advance the table.");
            }
            var card = room.Read(first.Token).Game!.Players.Single(p => p.Seat == first.Seat).Hand[1].Id;
            var picked = room.Submit(second.Token, input);
            Require(picked.Accepted && picked.View.Game!.Revision == before.Game.Revision + 1 &&
                picked.View.Game.PendingDecision?.Kind == DecisionKind.PlayCard &&
                picked.View.Game.Players.Single(p => p.Seat == second.Seat).Hand.Any(c => c.Id == card) &&
                picked.View.Game.Players.Single(p => p.Seat == first.Seat).HandCount == 1,
                "A preselected hand slot must resolve in the original use command.");
            CheckSnatch(picked.View, 1);
            Require(!room.Submit(second.Token, input with { TargetHandSlot = 0 }).Accepted &&
                room.Submit(second.Token, input).View.Game!.Revision == picked.View.Game!.Revision,
                "A retry must not switch slots or take a second card.");
            return;
        }
        var choice = Play(room, second.Token, before, action);
        Require(choice.Game!.PendingDecision is { Kind: DecisionKind.SelectTargetCard, IncomingCard: CardKind.Snatch }
            && choice.Actions.Count == 2 && room.Read(first.Token).Actions.Count == 0,
            "The chooser must privately choose one of two hand slots.");
        CheckSnatch(choice, 0);
        var remaining = Play(room, second.Token, choice, choice.Actions.First());
        CheckSnatch(remaining, 1);
        var snatch = remaining.Actions.First(a => a.Kind == "Snatch" && a.FixedTargetSeats is [0]);
        var result = Play(room, second.Token, remaining, snatch);
        Require(result.Game!.Revision == remaining.Game!.Revision + 2 &&
            result.Game.PendingDecision?.Kind == DecisionKind.PlayCard &&
            result.Game.Players.Single(p => p.Seat == first.Seat).HandCount == 0,
            "A sole private hand slot should resolve through one additional command.");
        CheckSnatch(result, 2);
    }

    public static void PrivateOpenings()
    {
        Require(LanContent.Modes.Select(m => m.Id).Distinct().Count() == LanContent.Modes.Count, "Duplicate web mode.");
        var directory = new RoomDirectory(() => 337);
        foreach (var mode in LanContent.Modes.Where(m => m.GroupId != "quick"))
        {
            try
            {
                var content = LanContent.ForMode(mode);
                var definition = content.Modes[mode.ContentModeId];
                var cards = LanContent.CardKinds(mode);
                Require(cards.Count != 0 && mode.GroupId switch
                {
                    "dragon-boat" => cards.Contains(CardKind.Zong) && !cards.Contains(CardKind.Peach),
                    "guandu" => cards.Contains(CardKind.Intoxication) && !cards.Contains(CardKind.Alcohol),
                    "wenhe" => cards.Contains(CardKind.WenheChaos) && !cards.Contains(CardKind.Indulgence),
                    "hulao" => cards.Contains(CardKind.AllianceFeast) && cards.Contains(CardKind.WushuangHalberd),
                    "shenwu" => cards.Contains(CardKind.SowBeans) && !cards.Contains(CardKind.DrawTwo),
                    _ => true
                }, "The card catalogue omitted a mode-specific deck transformation.");
                Require(mode.PlayerCount == definition.MinPlayers && mode.PlayerCount == definition.MaxPlayers &&
                    mode.DeckId == definition.DeckId && definition.GeneralPoolIds is { Count: > 0 } &&
                    mode.Multiplayer == (definition.ModeKind is ContentModeKind.Identity or ContentModeKind.NationalWarLite ||
                                         definition.Id is "team:standard-2v2" or WushuangMode.ModeId || definition.GuanduActivity is not null ||
                                         definition.WenheActivity is not null ||
                                         CardGame.Modes.Standard.StandardActivitySeats.For(definition) is not null) &&
                    (definition.TeamCounts is null || definition.TeamCounts.Keys.All(k => mode.TeamNames?.ContainsKey(k) == true)),
                    "Metadata disagrees with installed content.");
                var request = new CreateRoomRequest("模式开局", "一号", mode.Id)
                {
                    DeckId = mode.DeckChoices?.Last().Id,
                    HumanRole = definition.ModeKind == ContentModeKind.Identity ? Role.Lord : null,
                    HumanTeamId = mode.TeamChoices?.Last().Id,
                    HumanGuanduRole = mode.GuanduRoleChoices is null ? null : GuanduSeatRole.Commander,
                    WenheAspirationRank = mode.AspirationRanks?.Last(),
                    ConfirmOpeningHand = true
                };
                var (connection, view) = directory.Create(request, quick: true);
                var room = directory.Get(connection.RoomId);
                var token = connection.Token;
                Require(view.Room.DeckId == (request.DeckId ?? mode.DeckId) && view.Room.Ai == mode.PlayerCount - 1 &&
                    view.Game?.Seed is null && view.Game!.Players.All(p => p.Seat == 0 || p.Hand.Count == 0),
                    "Wrong deck or leaked private information.");
                if (request.HumanRole is { } role) Require(view.Game!.Players[0].Role == role, "Role was ignored.");
                if (request.HumanTeamId is { } team) Require(view.Game!.Players[0].TeamId == team, "Team was ignored.");
                if (mode.GroupId is "dragon-boat" or "guandu")
                    Require(view.Actions.All(a => a.FullRoster is null), "A fixed draft can be bypassed.");
                if (mode.Id == "identity:classic-5")
                {
                    view = Play(room, token, view, view.Actions.Single(a => a.FullRoster == true));
                    Require(view.Actions.Count(a => a.General is not null) > 25, "The full roster remained limited to the quick pool.");
                    view = Play(room, token, view, view.Actions.Single(a => a.FullRoster == false));
                }
                var selections = 0;
                for (var step = 0; step < 20 && view.Game!.PendingDecision?.Kind != DecisionKind.OpeningHand; step++)
                {
                    if (view.Game.PendingDecision?.Kind == DecisionKind.SelectGeneral) selections++;
                    view = Play(room, token, view, Next(view));
                }
                Require(view.Game!.PendingDecision?.Kind == DecisionKind.OpeningHand &&
                    view.Game.Players[0].Hand.Count > 0 && view.Game.Players.Skip(1).All(p => p.Hand.Count == 0),
                    "Missing private opening prompt.");
                if (definition.DualGenerals || mode.Category == "national")
                    Require(selections == 2 && view.Game.Players[0].SecondaryGeneralId is not null, "Missing second general.");
                if (mode.Category == "national")
                    Require(view.Game.Players.Skip(1).All(p => !p.IsGeneralPublic && !p.IsSecondaryGeneralPublic &&
                        p.FactionId is null && p.SecondaryGeneralId is null), "An unrevealed general was visible.");
                if (mode.Id == "identity:classic-5")
                {
                    view = Play(room, token, view, view.Actions.First(a => a.Id.StartsWith("choice:setup.opening.replace.")));
                    view = Play(room, token, view, view.Actions.Single(a => a.Id == "choice:setup.opening.reroll"));
                }
                view = Play(room, token, view, Next(view));
                Require(view.Game!.PendingDecision is not null && view.Actions.Count > 0,
                    "The first normal decision cannot be answered.");
                if (mode.Category == "national")
                {
                    for (var i = 0; i < 20 && !view.Actions.Any(a => a.GeneralSlot.HasValue); i++)
                        view = Play(room, token, view, Next(view));
                    var reveal = view.Actions.First(a => a.GeneralSlot.HasValue);
                    view = Play(room, token, view, reveal);
                    Require(view.Game!.Players[0].IsFactionRevealed, "A legal reveal did not expose the faction.");
                }
                room.Leave(token);
            }
            catch (Exception exception) { throw new InvalidOperationException($"Opening {mode.Id}: {exception.Message}", exception); }
        }
    }

    public static void SetupValidation()
    {
        var rooms = new RoomDirectory(() => 337);
        void Reject(CreateRoomRequest setup, bool quick = true)
        {
            try { rooms.Create(setup, quick); }
            catch (RoomException) { return; }
            throw new InvalidOperationException($"Invalid setup was accepted: {setup}");
        }
        var request = new CreateRoomRequest("联机开局", "房主", "identity:classic-dual-8");
        Reject(request with { ModeId = WushuangMode.ModeId, HumanTeamId = WushuangMode.PlayerTeamId }, false);
        Reject(request with { ConfirmOpeningHand = true }, false);
        Reject(request with { HumanRole = Role.Lord }, false);
        Reject(request with { ModeId = "team:standard-2v2", HumanTeamId = "team:red" }, false);
        Reject(request with { ModeId = "activity:guandu-2023", HumanTeamId = "team:cao" }, false);
        Reject(request with { ModeId = "activity:guandu-2023", HumanGuanduRole = GuanduSeatRole.Commander }, false);
        Reject(request with { ModeId = "activity:wenhe-2019", WenheAspirationRank = 1 }, false);
        Reject(request with { ModeId = "activity:jiange-normal", HumanTeamId = "team:allies" }, false);
        Reject(request with { ModeId = "activity:nian-2016", HumanTeamId = "team:nian" }, false);
        Reject(request with { UseCustomGenerals = true }, false);
        Reject(request with { HumanRole = Role.TeamA });
        Reject(request with { DeckId = "wushuang:duel-deck" });
        Reject(request with { ModeId = "activity:guandu-2026", HumanGuanduRole = GuanduSeatRole.Commander });
        Reject(request with { ModeId = "activity:ghost-2018", HumanTeamId = "team:boss" });
        Reject(request with { ModeId = "activity:wenhe-2019", WenheAspirationRank = 3 });
        Require(rooms.List().Count == 0, "An invalid request published a lobby.");
        var host = rooms.Create(request).Connection;
        var room = rooms.Get(host.RoomId);
        var guest = room.Join("同伴", 7).Connection;
        var ready = room.Edit(guest.Token, new(room.Read(guest.Token).Version, "ready", Ready: true));
        var filled = room.Edit(host.Token, new(ready.View.Version, "ai:fill"));
        var started = room.Edit(host.Token, new(filled.View.Version, "start"));
        Require(started.Accepted, "Could not start public dual-general room.");
        var humans = new[] { host, guest };
        foreach (var _ in Enumerable.Range(0, 4))
        {
            var views = humans.Select(human => room.Read(human.Token)).ToArray();
            var current = views.Single(v => v.Game!.PendingDecision?.Kind == DecisionKind.SelectGeneral);
            var token = humans.Single(c => c.Seat == current.ViewerSeat).Token;
            Require(current.Actions.All(a => a.General is not null) &&
                views.Single(v => v != current).Actions.Count == 0, "A private draft or practice choice leaked.");
            var forged = Input(current, Next(current)) with { ActionId = "roster" };
            Require(!room.Submit(token, forged).Accepted, "A multiplayer seat expanded the roster.");
            Play(room, token, current, Next(current));
        }
        var final = room.Read(host.Token);
        Require(final.Game!.Players.All(p => p.SecondaryGeneralId is not null), "Dual-general draft was incomplete.");
        for (var i = 0; i < 60; i++)
        {
            var view = humans.Select(human => room.Read(human.Token)).Single(v => v.Actions.Count != 0);
            var token = humans.Single(human => human.Seat == view.ViewerSeat).Token;
            if (view.Game!.PendingDecision?.Kind == DecisionKind.PlayCard)
            {
                var advice = room.Advice(token);
                Require(advice.Revision == view.Game.Revision && advice.Action.Length > 0 &&
                    room.Advice(token) == advice && room.Read(token).Version == view.Version,
                    "A suggestion changed the match or consulted an unrelated revision.");
                var other = humans.Single(human => human.Seat != view.ViewerSeat);
                try { room.Advice(other.Token); }
                catch (RoomException error) when (error.StatusCode == 409) { return; }
                throw new InvalidOperationException("Advice was available to another seat.");
            }
            Play(room, token, view, Next(view));
        }
        throw new InvalidOperationException("A human never reached the play phase.");
    }

    private sealed class TestClock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref _now);
        public void Advance(int milliseconds) => Interlocked.Add(ref _now, milliseconds);
        private Action? _onTimer;
        public TimeSpan? ScheduledIn { get; private set; }
        public void FireTimer() => (_onTimer ?? throw new InvalidOperationException("No active deadline."))();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new Deadline(this, () => callback(state));

        private sealed class Deadline(TestClock clock, Action callback) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                clock._onTimer = dueTime == Timeout.InfiniteTimeSpan ? null : callback;
                clock.ScheduledIn = clock._onTimer is null ? null : dueTime;
                return true;
            }
            public void Dispose() { clock._onTimer = null; clock.ScheduledIn = null; }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    public static void PrivateDecisionClock()
    {
        var clock = new TestClock();
        var (room, first, second) = StartSnatch(clock);
        var play = room.Read(second.Token);
        var ask = Play(room, second.Token, play, play.Actions.First());
        var observer = room.Read(first.Token);
        Require(ask.Game!.PendingDecision is { Kind: DecisionKind.SelectTargetCard } &&
            ask.DecisionClock is { Seat: 1, DurationMilliseconds: 20_000, RemainingMilliseconds: 20_000, DelayMilliseconds: 350 } &&
            clock.ScheduledIn == TimeSpan.FromMilliseconds(20_350) &&
            observer.DecisionClock == (ask.DecisionClock with { Seat = null }) &&
            observer.Actions.Count == 0 && observer.Game!.PendingDecision is null && !observer.ClockRunning,
            "The target-card countdown leaked a private responder or did not include the card flight.");
        var late = Input(ask, ask.Actions.Last());
        clock.Advance(150);
        Require(room.Read(second.Token).DecisionClock is { RemainingMilliseconds: 20_000, DelayMilliseconds: 200 },
            "The visible card flight took time from the decision.");
        clock.Advance(20_199);
        clock.FireTimer();
        Require(room.Read(first.Token).DecisionClock is { RemainingMilliseconds: 1, DelayMilliseconds: 0 } &&
            clock.ScheduledIn == TimeSpan.FromMilliseconds(1) && !room.Submit(first.Token, late).Accepted,
            "An early callback or the observer could finish a private choice.");
        clock.Advance(1);
        var denied = room.Submit(second.Token, late);
        var resumed = denied.View;
        Require(!denied.Accepted && resumed.Game?.PendingDecision?.Kind == DecisionKind.PlayCard &&
            resumed.Game.Revision == ask.Game!.Revision + 1 && resumed.Game.Players.Single(p => p.Seat == first.Seat).HandCount == 1 &&
            resumed.DecisionClock is { Seat: 1, RemainingMilliseconds: 20_000 } &&
            resumed.DecisionClock.WindowId != ask.DecisionClock!.WindowId &&
            room.Read(first.Token).DecisionClock == resumed.DecisionClock &&
            room.Submit(second.Token, late).View.Version == resumed.Version,
            "A late private selection displaced the required slot or replayed it.");
        room.Leave(first.Token);
        var solo = room.Read(second.Token);
        Require(solo.DecisionClock is null && clock.ScheduledIn is null && solo.Game!.PendingDecision is not null,
            "A replacement bot consumed the remaining human's time.");
        clock.Advance(120_000);
        Require(room.Read(second.Token).Game!.PendingDecision?.PromptId == solo.Game!.PendingDecision!.PromptId,
            "A sole remaining player still had an action limit.");
        room.Leave(second.Token);
    }

    public static void UnattendedDecisionClock()
    {
        var clock = new TestClock();
        var (room, first, second) = StartMilitary(23, clock);
        foreach (var player in new[] { first, second })
        {
            var draft = room.Read(player.Token);
            Require(draft.DecisionClock is null, "The draft consumed a play window.");
            Play(room, player.Token, draft, draft.Actions.First());
        }
        var dodge = room.Read(first.Token);
        var self = dodge.Game!.Players.Single(p => p.Seat == first.Seat);
        Require(dodge.Game.PendingDecision?.Kind == DecisionKind.RespondDodge &&
            dodge.DecisionClock is { DelayMilliseconds: 3000 } &&
            room.Read(second.Token).DecisionClock is { Seat: null }, "The AI sequence was uncapped or disclosed a responder.");
        var declinedSkill = false;
        var sawAiPlay = false;
        for (var i = 0; i < 80 && room.Read(first.Token).Room.Phase == RoomPhase.Playing; i++)
        {
            var view = new[] { room.Read(first.Token), room.Read(second.Token) }.Single(v => v.Actions.Count > 0);
            var timer = view.DecisionClock!;
            Require(timer is not null && clock.ScheduledIn == TimeSpan.FromMilliseconds(timer.DelayMilliseconds + timer.RemainingMilliseconds),
                "A human decision was left without a deadline.");
            clock.Advance(timer!.DelayMilliseconds + timer.RemainingMilliseconds);
            clock.FireTimer();
            var next = room.Read(view.ViewerSeat == first.Seat ? first.Token : second.Token);
            Require(next.Version > view.Version && next.DecisionClock?.WindowId != timer.WindowId, "An expired prompt stalled the room.");
            if (next.DecisionClock is { } window)
            {
                var previous = view.Cues.LastOrDefault()?.Sequence ?? 0;
                var fresh = next.Cues.Where(c => c.Sequence > previous).ToArray();
                var plays = fresh.Where(c => c.Kind is BattleCueKind.Card or BattleCueKind.Response);
                bool Human(int seat) => seat == first.Seat || seat == second.Seat;
                var reserve = plays.Sum(c => Human(c.SourceSeat) ? 350 : 600)
                    + fresh.Count(c => c.OriginZone is not null) * 500
                    + fresh.Count(c => c.Harvest?.Stage == "Open") * 420
                    + fresh.Where(c => c.Harvest?.Stage == "Pick").Sum(c => Human(c.TargetSeats.Single()) ? 420 : 600)
                    + fresh.Count(c => c.Kind == BattleCueKind.Draw && c.DrawCount > 0) * 300
                    + fresh.Count(c => c.Kind == BattleCueKind.PublicReveal && c.CardKind is not null && c.Harvest is null) * 550
                    + fresh.Count(c => c.Kind == BattleCueKind.LightningTransfer) * 500
                    + fresh.Count(c => c.Kind is BattleCueKind.FireAttackResult or BattleCueKind.FaceState) * 350
                    + fresh.Where(c => c.Kind == BattleCueKind.Judgment)
                        .Sum(c => c.JudgmentStage is null or JudgmentCueStage.Resolved ? 740 : 350);
                if (reserve > 0)
                {
                    Require(window.DelayMilliseconds == Math.Min(3_000, reserve) && window.RemainingMilliseconds == 20_000,
                        $"Expected {Math.Min(3_000, reserve)} ms of public playback and a fresh 20 s decision, " +
                        $"got {window.DelayMilliseconds} ms and {window.RemainingMilliseconds} ms after " +
                        string.Join(", ", fresh.Select(c => c.Kind)) + ".");
                    sawAiPlay |= reserve < 3_000 && plays.Any(c => c.SourceSeat != first.Seat && c.SourceSeat != second.Seat);
                }
            }
            if (i == 0)
            {
                var hit = next.Game!.Players.Single(p => p.Seat == first.Seat);
                Require(next.Cues.Last() is { Kind: BattleCueKind.Damage, HpDelta: < 0 } damage &&
                    hit.Hp == self.Hp + damage.HpDelta && hit.Hand.SequenceEqual(self.Hand) &&
                    next.DecisionClock is { DelayMilliseconds: 350, RemainingMilliseconds: 20_000 },
                    "Timeout spent a dodge or charged standalone damage against the next window.");
            }
            if (view.Actions.Any(a => a.SkillId == "classic:tuxi" && a.IsDecline))
            {
                Require(next.Game!.PendingDecision?.Kind is DecisionKind.PlayCard or DecisionKind.DiscardCards &&
                    next.Game.Players.Single(p => p.Seat == view.ViewerSeat).HandCount ==
                    view.Game!.Players.Single(p => p.Seat == view.ViewerSeat).HandCount + 2,
                    "The timeout activated an optional skill instead of declining.");
                declinedSkill = true;
            }
        }
        Require(sawAiPlay, "No uncapped AI play was followed by a human window.");
        Require(declinedSkill && room.Read(first.Token) is { Room.Phase: RoomPhase.Completed, DecisionClock: null } &&
            clock.ScheduledIn is null, "The unattended military match did not reach a clean terminal state.");
        room.Leave(first.Token);
        room.Leave(second.Token);
    }

    public static void TimedNian()
    {
        const int limit = 30 * 60 * 1000;
        var clock = new TestClock();
        var rooms = new RoomDirectory(() => 337, clock);
        var (connection, view) = rooms.Create(new("年兽", "一号", "activity:nian-2016"), quick: true);
        var room = rooms.Get(connection.RoomId);
        var token = connection.Token;
        Require(!view.ClockRunning, "The Nian clock started before setup.");
        clock.Advance(60_000);
        for (var i = 0; i < 10 && !view.ClockRunning; i++) view = Play(room, token, view, Next(view));
        Require(view is { ClockRunning: true, Nian.RemainingMilliseconds: limit } &&
            view.Nian.SharedRevives == view.Nian.RemainingRevives, "Unexpected initial challenge status.");
        clock.Advance(1200);
        var refreshed = room.Read(token);
        Require(refreshed.Nian?.RemainingMilliseconds == limit - 1200 &&
            refreshed.Game!.Revision == view.Game!.Revision, "Reading the timer consumed a revision.");
        view = Play(room, token, refreshed, Next(refreshed));
        var stale = Input(view, Next(view));
        clock.Advance(limit - 1200);
        clock.FireTimer();
        var reply = room.Submit(token, stale);
        Require(!reply.Accepted && reply.View is
            { ClockRunning: false, Nian.RemainingMilliseconds: 0, Room.Phase: RoomPhase.Completed, Summary: not null, Actions.Count: 0 },
            "A late command overrode the unattended Nian deadline.");
        room.Leave(token);
    }

    public static void ShenwuJudgment()
    {
        static bool Obtained(GameEngine game) => game.CardMovements.Any(move =>
            move.Reason == new CardMoveReason("shenwu.xunyou.obtain") && move.From.Zone == CardZoneKind.Judgment &&
            move.To.Zone == CardZoneKind.Hand && move.From.OwnerSeat != move.To.OwnerSeat);
        var game = RunActivity("activity:shenwu-2020-tier-4", 7, Obtained);
        Require(Obtained(game), "Xunyou did not obtain a physical judgment-zone card.");
    }

    public static void HellChallenge(int seed)
    {
        var game = RunActivity("activity:hell-2020-tier-3", seed);
        var facts = game.Events.Select(item => item.Payload);
        Require(game.State.Status == EngineStatus.Completed && seed switch
        {
            8 => facts.OfType<ProgramSkillHpLostEvent>().Any(e => e is { SkillId: "hell:fudu", RemainingHp: < 0 }),
            11 => facts.OfType<ZhangLingBindingIssuedEvent>().Any(),
            14 => facts.OfType<MoCaoCaoEquipmentIssuedEvent>().Any(e => e.Weapon == CardKind.BaiBiDao),
            18 => facts.OfType<CardUseFinishedEvent>().Any(e => e is { CardId: 0, CardKind: CardKind.QizhengXiangsheng }),
            _ => false
        }, $"The Hell challenge did not exercise the expected interaction for seed {seed}.");
    }

    private static GameEngine RunActivity(string modeId, int seed, Func<GameEngine, bool>? stop = null)
    {
        var mode = LanContent.GetMode(modeId);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = seed, ModeId = mode.ContentModeId, PlayerCount = mode.PlayerCount, HumanSeat = 0,
            HumanRole = null, HumanTeamId = "team:allies", UseInteractiveSetup = true, UseInteractiveDiscard = true,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion
        }, LanContent.ForMode(mode));
        Require(game.Submit(new StartGameCommand()).Accepted, "Could not start the challenge.");
        for (var i = 0; i < 120 && game.State.Status != EngineStatus.Completed; i++)
        {
            var snapshot = game.CreateSnapshot(0);
            if (snapshot.PendingDecision is not { } decision)
            {
                Require(game.Submit(new AdvanceCommand(game.Revision)).Accepted, "No player decision.");
                continue;
            }
            var actions = LanActions.Describe(game, 0, allowRoster: true);
            var action = actions.FirstOrDefault(a => a.Kind == "TransplantWood")
                ?? actions.FirstOrDefault(a => a.Kind is "SelectGeneral" or "EndPlay" || a.IsDecline) ?? actions.First();
            var input = new RoomInput(Guid.NewGuid(), snapshot.Revision, decision.PromptId.Value, action.Id,
                action.CardIds?.Take(action.MinCards).ToArray(), action.TargetSeats?.Take(action.MinTargets).ToArray());
            var result = game.Submit(LanActions.CreateCommand(game, 0, input, allowRoster: true));
            Require(result.Accepted, result.Error?.Message ?? "The current challenge action was rejected.");
            if (stop?.Invoke(game) == true) break;
        }
        return game;
    }

    public static void OwnerProgress()
    {
        var owner = new PlayerSnapshot(0, "甲", true, Role.Lord, true, "owner", "甲", "", 4, 4, true, 0, [])
        {
            Skills = [new("司敌", "预测目标") { ContentId = "boundary:sidi-mobile" }],
            SecondarySkills = [new("春晖", "红色牌") { ContentId = "ol:chunhui" }],
            SkillRuntimeStates = [new("ol:chunhui", false, [], BooleanStates: [new("instance", "qiumu-black", true, "")])]
        };
        var other = new PlayerSnapshot(1, "乙", true, null, false, "other", "乙", "", 4, 4, true, 0, [])
        {
            Skills = [new("兴学", "选择目标") { ContentId = "boundary:xingxue-mobile" }]
        };
        var view = new GameSnapshot(null, 0, EngineStatus.AwaitingHumanPlay, Winner.None, 1, 0,
            TurnPhase.Play, 12, 0, [owner, other], null) { BoundarySidiPredictions = [new(1, 0)] };
        var own = SkillProgressProjector.ForViewer(view, 0)!;
        Require(own.Count == 2 && own.Any(s => s.StateText.Contains("乙 → 甲")) &&
            own.Any(s => s.Description == "黑色牌"), "Private prediction or skill rewrite was lost.");
        Require(SkillProgressProjector.ForViewer(view, 1) is null, "A mismatched viewer received a private skill projection.");
        var second = view with { HumanSeat = 1, BoundarySidiPredictions = null };
        var theirs = SkillProgressProjector.ForViewer(second, 1)!;
        Require(theirs is [{ ContentId: "boundary:xingxue-mobile", ProgressText: "1级" }],
            "Progress came from another human in the same match.");
    }

    private static (GameRoom Room, string Host, string Guest) StartDuel(TestClock clock)
    {
        var rooms = new RoomDirectory(() => 337, clock);
        var host = rooms.Create(new("单骑", "一号", WushuangMode.ModeId)).Connection;
        var room = rooms.Get(host.RoomId);
        var guest = room.Join("二号").Connection;
        var ready = room.Edit(guest.Token, new(room.Read(guest.Token).Version, "ready", Ready: true));
        var started = room.Edit(host.Token, new(ready.View.Version, "start"));
        Require(started.Accepted && started.View.Room.Humans == 2 && !started.View.ClockRunning && started.View.DecisionClock is null,
            "Duel could not be started with two people or started the clock during the draft.");
        clock.Advance(60_000);
        foreach (var (actor, other) in new[] { (host, guest), (guest, host) })
        {
            var view = room.Read(actor.Token);
            Require(view.Game is { Seed: null, PendingDecision.Kind: DecisionKind.SelectGeneral } &&
                view.Game.HumanSeat == actor.Seat && view.Game.Players.All(p => p.IsHuman) &&
                view.Actions.All(a => a.General is not null) && room.Read(other.Token).Actions.Count == 0,
                "Draft leaked another seat's choices.");
            Play(room, actor.Token, view, Next(view));
        }
        return (room, host.Token, guest.Token);
    }

    private static RoomView FirstDuelShop(GameRoom room, string host, string guest)
    {
        for (var i = 0; i < 40; i++)
        {
            var view = room.Read(host);
            if (view.Game!.Wushuang is { CanShop: true, Phase: WushuangShopPhase.Shopping }) return view;
            var actor = view.Actions.Count > 0 ? host : guest;
            if (actor == guest) view = room.Read(guest);
            Play(room, actor, view, Next(view));
        }
        throw new InvalidOperationException("A normal duel shop never opened.");
    }

    public static void DuelDecisionClock()
    {
        var clock = new TestClock();
        var (room, host, guest) = StartDuel(clock);
        var seats = new[] { host, guest };
        var actor = -1;
        for (var step = 0; step < 20; step++)
        {
            var view = seats.Select(room.Read).Single(v => v.Actions.Count > 0);
            if (view.Game!.Wushuang!.CanShop)
                Require(view.DecisionClock is null && room.Read(seats[1 - view.ViewerSeat]).DecisionClock is null,
                    "A private shop window started a second battle decision timer.");
            if (view.Game.PendingDecision!.Kind == DecisionKind.PlayCard) { actor = view.ViewerSeat; break; }
            Play(room, seats[view.ViewerSeat], view, Next(view));
        }
        Require(actor >= 0, "A duel did not reach a play phase.");
        var token = seats[actor];
        var before = room.Read(token);
        var other = seats[1 - actor];
        var window = before.DecisionClock!;
        Require(window is { RemainingMilliseconds: 20_000, DurationMilliseconds: 20_000 } && window.Seat == actor &&
            room.Read(other).DecisionClock == window && room.Read(other).Actions.Count == 0,
            "Opponents did not see the same public play deadline.");
        var late = Input(before, before.Actions.Single(a => a.Kind == "EndPlay"));
        clock.Advance(window!.DelayMilliseconds + 8600);
        var refresh = room.Read(other);
        Require(refresh.DecisionClock == (window with { DelayMilliseconds = 0, RemainingMilliseconds = 11_400 }) &&
            refresh.Version == before.Version && !room.Submit(token, late with { ActionId = "stale", RequestId = Guid.NewGuid() }).Accepted &&
            room.Read(token).DecisionClock == refresh.DecisionClock,
            "A refresh or invalid command renewed the player's clock.");
        var change = room.WaitForChangeAsync(other, before.Version, CancellationToken.None);
        clock.Advance(11_400);
        clock.FireTimer();
        var after = room.Read(token);
        Require(change.IsCompletedSuccessfully && after.Version == before.Version + 1 &&
            after.Game!.PendingDecision?.PromptId != before.Game!.PendingDecision!.PromptId &&
            after.DecisionClock?.WindowId != window.WindowId &&
            after.Seats[actor].Kind == RoomSeatKind.Human && !room.Submit(token, late).Accepted &&
            after.Game.Wushuang!.RemainingMilliseconds == before.Game.Wushuang!.RemainingMilliseconds - window.DelayMilliseconds - 20_000,
            "An unattended deadline failed to end one action, charged time twice or replaced its human.");
        room.Leave(other);
        Require(room.Read(token).DecisionClock is null, "The sole remaining human retained a timed decision.");
        room.Leave(token);
    }

    public static void MultiplayerDuel()
    {
        var clock = new TestClock();
        var (room, host, guest) = StartDuel(clock);
        var first = room.Read(host);
        var second = room.Read(guest);
        Require(first.Game!.Wushuang is { Seat: 0, CanShop: true, WaitingForShop: false, Offers.Count: 3, RemainingMilliseconds: 900_000 } &&
            first.ShopRemainingMilliseconds == 15_000 && first.Actions.Count == 3 &&
            second.Game!.Wushuang is { Seat: 1, CanShop: false, CanPreview: false, WaitingForShop: true } &&
            second.ShopRemainingMilliseconds is null &&
            second.Actions.Count == 0 && second.Game.PendingDecision is null &&
            !first.Game.Wushuang.Offers.SequenceEqual(second.Game.Wushuang.Offers),
            "The guest saw the host's private opening window.");
        var stale = Input(first, Next(first));
        Require(!room.Submit(guest, stale).Accepted && room.Read(host).Version == first.Version,
            "A guest could spend the host's opening choice.");
        clock.Advance(15_000);
        clock.FireTimer();
        second = room.Read(guest);
        Require(second.Game!.Wushuang is { Seat: 1, CanShop: true } &&
            second.Game.Wushuang.WindowId == first.Game.Wushuang!.WindowId && second.ShopRemainingMilliseconds == 15_000 &&
            !room.Submit(host, stale).Accepted && room.Read(host).Game!.Wushuang is { WaitingForShop: true, TacticIds.Count: 1 },
            "The second seat inherited the expired deadline or a stale host command.");
        clock.Advance(14_999);
        clock.FireTimer();
        Require(room.Read(guest).ShopRemainingMilliseconds == 1, "The second opening expired early.");
        clock.Advance(1);
        clock.FireTimer();
        second = room.Read(guest);
        var preview = second.Game!.Wushuang!;
        Require(preview is { CanPreview: true, CanShop: false, WaitingForShop: false, TacticIds.Count: 1 } &&
            second.WushuangTactics is { Count: > 0 } tactics && tactics.All(t => t.Quality == WushuangTactics.ById[t.Id].Quality),
            "The guest never received the opening tactic or the read-only preview.");
        var choices = second.Cues.Where(c => c.Kind == BattleCueKind.DuelNotice && c.Label.StartsWith("选择初始战法")).ToArray();
        Require(preview.RoundNumber == 1 && choices.Length == 2 &&
            choices.Select(c => c.SourceSeat).SequenceEqual([0, 1]) &&
            choices.All(c => c.PublicCard is null && c.CardKind is null && c.SkillId is null &&
                c.Label == $"选择初始战法【{WushuangTactics.ById[second.Game.Players.Single(p => p.Seat == c.SourceSeat).WushuangTacticIds!.First()].Name}】") &&
            choices.SequenceEqual(room.Read(host).Cues.Where(c => c.Kind == BattleCueKind.DuelNotice && c.Label.StartsWith("选择初始战法"))),
            "Duel notices must identify only the two acquired public tactics in commit order, without private offer data.");
        first = FirstDuelShop(room, host, guest);
        var guestPage = room.Read(guest).Game!.Wushuang!;
        Require(first.ShopRemainingMilliseconds == 20_000 && first.Game!.Wushuang!.Phase == WushuangShopPhase.Shopping &&
            guestPage is { WaitingForShop: true, CanPreview: false } && guestPage.Offers.SequenceEqual(preview.Offers),
            "A normal shop did not open for the host.");
        clock.Advance(5_000);
        first = Play(room, host, first, first.Actions.Single(a => a.Id == "shop:lock"));
        Require(first.Game!.Wushuang!.IsLocked && first.ShopRemainingMilliseconds == 15_000,
            "Locking changed the established first deadline.");
        Require(first.Cues.Count(c => c.Kind == BattleCueKind.DuelNotice) == second.Cues.Count(c => c.Kind == BattleCueKind.DuelNotice),
            "A private shop lock must not generate a public notice.");
        Play(room, host, first, first.Actions.Single(a => a.Id == "shop:finish"));
        second = room.Read(guest);
        var shop = second.Game!.Wushuang!;
        Require(shop is { CanShop: true, IsLocked: false } && second.ShopRemainingMilliseconds == 20_000 &&
            shop.WindowId == first.Game.Wushuang.WindowId && shop.Offers.SequenceEqual(guestPage.Offers) &&
            room.Read(host).Actions.Count == 0 && room.Read(host).ShopRemainingMilliseconds is null,
            "The guest's shop inherited the host's lock, time or offers.");
        clock.Advance(4_000);
        second = Play(room, guest, second, second.Actions.Single(a => a.Id == "shop:reroll"));
        Require(second.ShopRemainingMilliseconds == 16_000 &&
            second.Game!.Wushuang!.Tokens == shop.Tokens - shop.RerollCost &&
            !second.Game.Wushuang.Offers.SequenceEqual(shop.Offers) &&
            room.Read(host).Game!.Wushuang!.Offers.SequenceEqual(first.Game.Wushuang.Offers),
            "Rerolling failed to debit only the active buyer's shop.");
        clock.Advance(16_000);
        clock.FireTimer();
        Require(room.Read(guest).Game!.Wushuang!.WindowId != shop.WindowId, "Guest shop never timed out.");
        clock.Advance(WushuangMode.TimeLimitMilliseconds);
        clock.FireTimer();
        first = room.Read(host);
        second = room.Read(guest);
        Require(first.Room.Phase == RoomPhase.Completed && second.Room.Phase == RoomPhase.Completed &&
            first.Summary is { } a && second.Summary is { } b && a.Id != b.Id &&
            (a.Outcome, b.Outcome) is (MatchOutcome.Draw, MatchOutcome.Draw) or
                (MatchOutcome.Win, MatchOutcome.Loss) or (MatchOutcome.Loss, MatchOutcome.Win) &&
            first.Actions.Count == 0 && second.Actions.Count == 0 && !first.ClockRunning && !second.ClockRunning &&
            second.Game!.Wushuang is { RemainingMilliseconds: 0, CanPreview: false, WaitingForShop: false },
            "Timed duel did not settle for both viewers.");
        room.Leave(host);
        room.Leave(guest);
    }

    public static void DuelHandover()
    {
        var clock = new TestClock();
        var (room, host, guest) = StartDuel(clock);
        clock.Advance(8_500);
        room.Leave(host);
        var view = room.Read(guest);
        Require(view is { IsHost: true, ViewerSeat: 1, ShopRemainingMilliseconds: 15_000 } &&
            view.Game!.Players.Single(p => p.Seat == 0) is { IsHuman: false, WushuangTacticIds.Count: 1 },
            "A departing host left the guest without an opening or leaked its deadline.");
        room.Leave(guest);

        // Also hand over during a regular purchase. Leaving during the opening could
        // let a replacement win before the first turn ends and never open this shop.
        (room, host, guest) = StartDuel(clock);
        _ = FirstDuelShop(room, host, guest);
        clock.Advance(6_000);
        room.Leave(host);
        view = room.Read(guest);
        Require(view is { IsHost: true, ViewerSeat: 1, ShopRemainingMilliseconds: 20_000 } &&
            view.Game!.Wushuang is { Seat: 1, CanShop: true, Phase: WushuangShopPhase.Shopping },
            "Bot purchases consumed the guest's shopping time.");
        room.Leave(guest);

        // A delayed timer delivery cannot grant a second opening past the global limit.
        (room, host, guest) = StartDuel(clock);
        clock.Advance(WushuangMode.TimeLimitMilliseconds - 1_000);
        clock.FireTimer();
        Require(room.Read(guest).ShopRemainingMilliseconds == 1_000, "The guest could overrun the duel clock.");
        clock.Advance(1_000);
        clock.FireTimer();
        Require(room.Read(guest) is { Room.Phase: RoomPhase.Completed, ShopRemainingMilliseconds: null } &&
            room.Read(host).Summary is not null, "An expired global clock left an active opening.");
        room.Leave(host);
        room.Leave(guest);
    }

    public static void TimedDuel()
    {
        var clock = new TestClock();
        var rooms = new RoomDirectory(() => 337, clock);
        var request = new CreateRoomRequest("单骑", "一号", WushuangMode.ModeId);
        var (connection, view) = rooms.Create(request, quick: true);
        var room = rooms.Get(connection.RoomId);
        var token = connection.Token;
        Require(!view.ClockRunning, "Selection time counted against the duel.");
        clock.Advance(60_000);
        for (var i = 0; i < 10 && view.Game?.Wushuang?.CanShop != true; i++)
            view = Play(room, token, view, Next(view));
        Require(view.ClockRunning && view.ShopRemainingMilliseconds == 15_000 &&
            view.Actions.All(a => a.Kind == "BuyWushuangOffer" && a.OfferId is not null), "No legal opening offers.");
        var stale = Input(view, Next(view));
        clock.Advance(6500);
        var refreshed = room.Read(token);
        Require(refreshed.Game!.Revision == view.Game!.Revision && refreshed.ShopRemainingMilliseconds == 8500 &&
            refreshed.Game.Wushuang!.RemainingMilliseconds == 893_500, "Reading the clock extended or revised the match.");
        clock.Advance(8500);
        var rejected = room.Submit(token, stale);
        view = rejected.View;
        Require(!rejected.Accepted && view.WushuangTactics is { Count: > 0 } && view.Game!.Wushuang!.TacticIds.Count > 0,
            "A stale command displaced the automatic opening choice.");
        for (var i = 0; i < 35 && view.Game?.Wushuang?.CanShop != true; i++)
        {
            Require(view.DecisionClock is null, "A single-player duel was given a decision timeout.");
            view = Play(room, token, view, Next(view));
        }
        Require(view.ShopRemainingMilliseconds == 20_000, "Regular shop has the wrong duration.");
        clock.Advance(5000);
        var toggle = Input(view, view.Actions.Single(a => a.Id == "shop:lock"));
        var locked = room.Submit(token, toggle);
        Require(locked.Accepted && locked.View.Game!.Wushuang!.IsLocked && locked.View.ShopRemainingMilliseconds == 15_000,
            "Locking the shop changed the deadline.");
        var duplicate = room.Submit(token, toggle);
        Require(duplicate.Accepted && duplicate.View.Game!.Revision == locked.View.Game!.Revision, "Retry executed twice.");
        clock.Advance(15_000);
        view = room.Read(token);
        Require(view.Game!.Wushuang!.WindowId != locked.View.Game!.Wushuang!.WindowId, "The shop did not close.");
        clock.Advance(WushuangMode.TimeLimitMilliseconds);
        view = room.Read(token);
        Require(view is { Room.Phase: RoomPhase.Completed, ClockRunning: false, ShopRemainingMilliseconds: null } &&
            view.Game!.Wushuang!.RemainingMilliseconds == 0 && view.Summary is not null && view.Actions.Count == 0,
            "Expired game was not settled.");
        room.Leave(token);
    }
}
