using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanLiuHongChecks
{
    private static void Discuss(GameEngine game)
    {
        Require(Next(game).SkillPrompt?.SkillId == Chaozheng, "Chaozheng opens on the actual Play phase.");
        Activate(game);
    }

    private static void Vote(GameEngine game, int seat, int id)
    {
        var menu = Next(game);
        Require(menu is { SkillPrompt.SkillId: Chaozheng, IsPrivate: true } && menu.PlayerSeat == seat &&
            menu.ValidCardIds.Order().SequenceEqual(Hand(game, seat).Order()) &&
            Enumerable.Range(0, 4).Where(other => other != seat).All(other => game.CreateSnapshot(other).PendingDecision is null),
            $"Only seat {seat} can see the pending opinion.");
        Answer(game, choice => choice.Cards.SequenceEqual([id]));
    }

    private static ProgramCardsRevealedEvent[] Reveals(GameEngine game) => game.Events.Select(e => e.Payload)
        .OfType<ProgramCardsRevealedEvent>().Where(e => e.SkillId == Chaozheng).ToArray();

    private static int[] Health(GameEngine game) => game.CreateSnapshot(0).Players.Select(p => p.Hp).ToArray();

    internal static void Opinions()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Spade, 2), 76).ToArray();
        var (probe, _) = Opening(stock, hand: 2);
        var hands = Enumerable.Range(0, 4).Select(s => Hand(probe, s)).ToArray();
        foreach (var seat in new[] { 0, 1 }) stock[hands[seat][1] - 1] = new("standard:dodge", Suit.Heart, 2);
        var (game, registry) = Opening(stock, hand: 2);
        Skip(game);
        Discuss(game);
        Vote(game, 0, hands[0][0]);
        Vote(game, 1, hands[1][1]);
        var second = Next(game);
        Require(Reveals(game).Length == 0 && !game.Submit(new AnswerPromptCommand(1, second.PromptId,
            second.Choices[0].Id, game.Revision)).Accepted, "Committed choices are private and a previous voter cannot act.");
        game = Cold(game, registry);
        Vote(game, 2, hands[2][0]);
        Require(Reveals(game).Length == 0, "A partial ballot cannot reveal a card.");
        Vote(game, 3, hands[3][0]);
        AtPlay(game, 0);
        var before = Health(game);
        Require(before.Skip(1).SequenceEqual([5, 5, 5]) && Hand(game, 0).Length == 4 &&
            Reveals(game).Single().Cards.Select(c => c.Id).SequenceEqual([hands[0][0], hands[1][1], hands[2][0], hands[3][0]]) &&
            game.Events.Count(e => e.Payload is ProgramSkillHpLostEvent { SkillId: Chaozheng }) == 3,
            "Black resolves as one HP loss per other seat. Matching participants are capped at two draws.");

        for (var i = 0; i < 4; i++)
        {
            AtPlay(game, i);
            Accept(game, new EndPlayPhaseCommand(i, game.Revision, Next(game).PromptId));
            if (i == 0)
            {
                Require(Next(game).SkillPrompt?.SkillId == Julian, "The lord can leave all hands untouched.");
                Skip(game);
            }
        }
        Require(Next(game).SkillPrompt?.SkillId == Shenchong, "Skipping the grant preserves it.");
        Skip(game);
        Discuss(game);
        for (var i = 0; i < 4; i++) Vote(game, i, hands[i][1]);
        AtPlay(game, 0);
        Require(Health(game).SequenceEqual([before[0], 6, 5, 5]) && Hand(game, 0).Length == 6 &&
            Reveals(game) is [_, { Cards.Count: 4 }] && Hand(game, 1).SequenceEqual(hands[1]),
            "Two red against two black wins on the extra vote. Red voters alone recover. One card per voter is shown.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Tie()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 5), 48).ToArray();
        var (probe, _) = Opening(stock, hand: 1);
        foreach (var voter in new[] { 1, 2 })
            stock[Hand(probe, voter).Single() - 1] = new("standard:dodge", Suit.Diamond, 2);
        var (game, registry) = Opening(stock, hand: 1);
        EnterJulianPlay(game);
        for (var i = 0; i < 3; i++)
        {
            EndJulianPlay(game, i);
            if (i == 0)
            {
                JulianOffer(game, 0);
                Skip(game);
            }
            AtPlay(game, i + 1);
        }
        Play(game, 3, Hand(game, 3).Single(), 0);
        AtPlay(game, 3);
        EndJulianPlay(game, 3);
        Require(Next(game).SkillPrompt?.SkillId == Shenchong && Hand(game, 3).Length == 0,
            "The fourth seat starts the discussion without cards.");
        Skip(game);
        Discuss(game);
        var before = Health(game);
        for (var i = 0; i < 3; i++) Vote(game, i, Hand(game, i).Single());
        AtPlay(game, 0);
        Require(Health(game).SequenceEqual(before) && Reveals(game).Single().Cards.Count == 3 &&
            Hand(game, 0).Length == 2 && Hand(game, 3).Length == 0,
            "Two black votes from one seat tie two red seats. No HP changes and one matching participant yields one draw.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Rescue()
    {
        string[] seats = [Hero, "fixture:shan-1", "classic:zhao-yun", "classic:lu-bu"];
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 76).ToArray();
        var (probe, _) = Opening(stock, seats: seats, hp: 1);
        var peach = Hand(probe, 1)[1];
        stock[peach - 1] = new("standard:peach", Suit.Heart, 4);
        var (game, registry) = Opening(stock, seats: seats, hp: 1);
        Skip(game);
        Discuss(game);
        var initial = Health(game);
        for (var i = 0; i < 4; i++) Vote(game, i, Hand(game, i)[0]);
        Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: 1 } &&
            Health(game).SequenceEqual([initial[0], 0, initial[2], initial[3]]) && Hand(game, 0).Length == 4,
            "The first loss waits for dying before subsequent seats and the reward.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([peach]));
        AtPlay(game, 0);
        Require(Health(game).SequenceEqual([initial[0], 1, initial[2] - 1, initial[3] - 1]) &&
            Hand(game, 0).Length == 6 && Reveals(game).Length == 1,
            "A real rescue returns to the remaining seats once before drawing.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Loader()
    {
        const string bundle = "shan-liu-hong";
        SkillBundleChecks.RejectChanges(bundle, 0,
            s => s["modifiers"]![0]!["value"] = 2,
            s => s["triggers"]![0]!["optional"] = false);
        SkillBundleChecks.RejectChanges(bundle, 1,
            s => s["triggers"]![0]!["usageLimit"] = 2,
            s => s["triggers"]![1]!["optional"] = true);
        SkillBundleChecks.RejectChanges(bundle, 2,
            s => s["triggers"]![0]!["usageLimit"] = 2,
            s => s["triggers"]![1]!["optional"] = false);
        SkillBundleChecks.RejectChanges(bundle, 3,
            s => s["triggers"]![0]!["effects"]![0]!["minimumCards"] = 1,
            s => s["triggers"]![0]!["effects"]![2]!["zones"]![0] = "hand");
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 108).Select(i => new ContentDeckPhysicalCard(
            i % 5 == 0 ? "standard:dodge" : "standard:slash", i % 3 == 0 ? Suit.Heart : Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, Seats(), 4, 2, 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The Shan Liu Hong AI match must finish normally.");
        Require(Reveals(game).Any(e => e.Cards.Count >= 2) &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Chaozheng, Completed: true }),
            "AI voters complete a real discussion.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The AI fixture preserves the winning camp.");
        Same(game, replay);
    }
}
