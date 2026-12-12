using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class FeiYaoZhenfengChecks
{
    private const string Hero = "card:fei-yao", Skill = "card:zhenfeng", Mode = "identity:classic-zhenfeng";
    private const int Actor = 0, Fei = 1, Defender = 3;
    private static readonly string[] Generals = ["fixture:zhenfeng-actor", Hero, "fixture:zhenfeng-peer", "fixture:zhenfeng-defender"];

    internal static void AiRoles()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 48).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        ProgramBindingResolvedEvent? Completed() => game.Events.Select(e => e.Payload).OfType<ProgramBindingResolvedEvent>()
            .FirstOrDefault(e => e is { SkillId: Skill, Activated: true, Completed: true });
        for (var i = 0; i < 300 && game.State.Winner == Winner.None && Completed() is null; ++i)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var binding = Completed() ?? throw new InvalidOperationException("The AI never activated and completed Zhenfeng.");
        ProgramOptionChosenEvent GuessFor(GameEngine match) => match.Events.Select(e => e.Payload).OfType<ProgramOptionChosenEvent>()
            .Single(e => e.FrameId == binding.FrameId && e.SkillId == Skill && e.ResultBind == "streak");
        var guess = GuessFor(game);
        Require(guess.OwnerSeat == binding.OwnerSeat && guess.ChooserSeat == binding.OwnerSeat &&
            guess.OptionId is "0" or "1" or "2" or "3",
            "The AI issuer chooses a legal count after the active player pays a Slash from at most four cards.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Same(game, replay);
        Require(GuessFor(replay) == guess, "Command replay preserves the AI's exact guess on the original skill frame.");
    }

    internal static void Branches()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 7);
        var hand = Hand(probe, Actor);
        stock[hand[0] - 1] = stock[hand[4] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[hand[2] - 1] = new("standard:supply_shortage", Suit.Spade, 10);
        stock[hand[3] - 1] = new("standard:duel", Suit.Club, 1);
        stock[hand[5] - 1] = new("standard:slash", Suit.Spade, 7);

        var (game, registry) = BeforeDrawTwo(stock, hand);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 4, Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Skill]), "Fei Yao has Zhenfeng as his only skill.");
        var skipped = Cold(game, registry);
        Skip(skipped);
        CheckDrawTwo(skipped, hand[1], 7);
        UseNextSlash(skipped, hand);
        Offer(skipped);
        AskNumber(skipped, Actor);
        // The two newly drawn Dodges and the remaining opening Dodge are basic. The paid Slash is not in hand.
        Guess(skipped, 3);
        Respond(skipped, Fei, Actor, dodge: true);
        Respond(skipped, Actor, Defender, dodge: true);
        AtPlay(skipped, Actor);
        Replay(skipped, registry);

        var prompt = AskNumber(game, Actor);
        var alternative = stock.ToArray();
        alternative[hand[2] - 1] = new("standard:dodge", Suit.Spade, 10);
        var (hidden, _) = BeforeDrawTwo(alternative, hand);
        Require(prompt == AskNumber(hidden, Actor),
            "Changing a hidden delayed trick to a basic card cannot change the question or reveal the correct number.");

        // Draw Two has left the hand. Both the delayed trick and the ordinary trick count toward the answer.
        foreach (var guess in new[] { 2, 1, 4 })
        {
            var branch = Cold(game, registry);
            var moves = branch.CardMovements.Count;
            Guess(branch, guess);
            if (guess != 1)
            {
                var source = guess == 2 ? Fei : Actor;
                var target = guess == 2 ? Actor : Fei;
                var dodge = Next(branch);
                Require(dodge.Kind == DecisionKind.RespondDodge && dodge.SourceSeat == source && dodge.PlayerSeat == target &&
                    Draws(branch, moves, Fei) == (guess == 2 ? 1 : 0) && Draws(branch, moves, Actor) == 0 &&
                    !Finished(branch, hand[1]), "The correct side starts a Slash after the reward and before Draw Two resolves.");
                branch = Cold(branch, registry);
                Respond(branch, source, target, dodge: guess == 2);
            }
            CheckDrawTwo(branch, hand[1], guess == 2 ? 6 : 7);
            Require(Draws(branch, moves, Actor) == 2 && Draws(branch, moves, Fei) == (guess == 2 ? 1 : 0),
                "The original trick resolves once and an off-by-one guess gives neither a draw nor a Slash.");
            if (guess == 4)
                Require(branch.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
                    { SourceSeat: Actor, TargetSeat: Fei, Amount: 1 }, "A miss by two makes the original card user attack Fei Yao.");
            UseNextSlash(branch, hand);
            Respond(branch, Actor, Defender, dodge: true);
            AtPlay(branch, Actor);
            Replay(branch, registry);
        }
        EmptyHand();
    }

    internal static void ResponseUse()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 7);
        var hand = Hand(probe, Actor);
        var counter = Hand(probe, Defender)[0];
        stock[hand[0] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[hand[1] - 1] = stock[counter - 1] = new("standard:nullification", Suit.Spade, 11);
        stock[hand[2] - 1] = new("standard:duel", Suit.Club, 1);

        var (game, registry) = Opening(stock, 7);
        var moves = game.CardMovements.Count;
        Play(game, Actor, hand[0]);
        // Six cards exceed the actor's five HP. Only the subsequent counterspell qualifies.
        if (Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: Defender })
            Answer(game, c => c.Parameters.GetValueOrDefault("response") == "pass");
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: Actor } &&
            Hand(game, Actor).Length == 6, "The actor can counter their own Draw Two before any guess.");
        var original = game.ResolutionStack.OfType<NullificationWindowFrame>().Single();
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        Offer(game);
        var response = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Last();
        Require(response.ParentFrameId == original.Id &&
            response.CompletedResponseReturn is { Kind: ProgramCompletedResponseKind.Nullification, IsCommitted: true } &&
            response.Action is { ActorSeat: Actor, Type: CardActionType.Response, EffectiveKind: CardKind.Nullification } &&
            Hand(game, Actor).Length == 5, "The offer belongs to the paid, targetless response on the original counterspell chain.");
        AskNumber(game, Actor);
        game = Cold(game, registry);
        Guess(game, 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Actor, SourceSeat: Fei } &&
            Draws(game, moves, Fei) == 1 && Draws(game, moves, Actor) == 0 && !Finished(game, hand[0]),
            "The remaining Duel counts as one trick. The reward and inserted Slash precede Draw Two.");
        game = Cold(game, registry);
        Respond(game, Fei, Actor, dodge: true);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: Defender } &&
            game.ResolutionStack.OfType<NullificationWindowFrame>().Single() is
                { ChainDepth: 1, EffectNullified: true } resumed && resumed.Id == original.Id,
            "After Dodge the same counterspell chain resumes at depth one.");

        foreach (var restoreEffect in new[] { false, true })
        {
            var branch = Cold(game, registry);
            Answer(branch, c => restoreEffect ? c.Cards.SequenceEqual([counter]) : c.Parameters.GetValueOrDefault("response") == "pass");
            CheckDrawTwo(branch, hand[0], restoreEffect ? 6 : 4);
            Require(branch.Events.Select(e => e.Payload).OfType<NullificationResolvedEvent>()
                    .Single(e => e.WindowFrameId == original.Id) is { } result &&
                result.EffectNullified == !restoreEffect && result.ChainDepth == (restoreEffect ? 2 : 1) &&
                Draws(branch, moves, Actor) == (restoreEffect ? 2 : 0) && Draws(branch, moves, Fei) == 1,
                "Only a second Nullification restores Draw Two, without repeating Zhenfeng.");
            Replay(branch, registry);
        }
    }

    private static void EmptyHand()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, 1), 20).ToArray();
        var (game, registry) = Opening(stock, 1);
        var equipment = Hand(game, Actor).Single();
        Play(game, Actor, equipment);
        Offer(game);
        AskNumber(game, Actor);
        Guess(game, 0);
        AtPlay(game, Actor);
        Require(Hand(game, Fei).Length == 2 && game.CreateSnapshot(Actor).Players[Actor].Equipment.Single().Id == equipment &&
            game.Events.Select(e => e.Payload).OfType<DamageAppliedEvent>().Single() is
                { SourceSeat: Fei, TargetSeat: Actor, Amount: 1 },
            "The last hand card leaves only zero to guess and the undefended Slash returns to that equipment.");
        End(game, Actor);
        AtPlay(game, Fei);
        Play(game, Fei, Hand(game, Fei)[0]);
        AtPlay(game, Fei);
        Require(Hand(game, Fei).Length == 1, "Fei Yao cannot guess his own use even below HP.");
        Replay(game, registry);
    }

    internal static void Streak()
    {
        int[] actors = [Actor, 2, 3];
        var stock = Stock();
        var (probe, _) = Opening(stock, 6);
        foreach (var seat in actors.Append(Fei))
            foreach (var card in Hand(probe, seat).Take(seat == Fei ? 1 : 3))
                stock[card - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock, 6);
        int[] rewards = [1, 2, 3, 4, 5, 5, 0, 1];
        for (var i = 0; i < rewards.Length; ++i)
        {
            var actor = actors[i % actors.Length];
            AtPlay(game, actor);
            var equipment = game.CreateSnapshot(actor).Players[actor].Hand.Where(c => c.Kind == CardKind.Crossbow).ToArray();
            var id = equipment[0].Id;
            Play(game, actor, id);
            Offer(game);
            AskNumber(game, actor);
            if (i is 5 or 7) game = Cold(game, registry);
            var moves = game.CardMovements.Count;
            var expected = rewards[i];
            Guess(game, equipment.Length - 1 + (expected == 0 ? 1 : 0));
            if (expected > 0) Respond(game, Fei, actor, dodge: true);
            AtPlay(game, actor);
            Require(Draws(game, moves, Fei) == expected &&
                game.CreateSnapshot(actor).Players[actor].Equipment.Single().Id == id,
                $"Guess {i + 1} awards {expected} cards and the pending equipment still resolves.");
            if (i == rewards.Length - 1) break;
            End(game, actor);
            if (actor != Actor) continue;
            AtPlay(game, Fei);
            if (i == 0)
            {
                Play(game, Fei, game.CreateSnapshot(Fei).Players[Fei].Hand.Single(c => c.Kind == CardKind.Crossbow).Id);
                AtPlay(game, Fei);
            }
            End(game, Fei);
        }
        Replay(game, registry);
    }

    private static (GameEngine, ContentRegistry) BeforeDrawTwo(ContentDeckPhysicalCard[] stock, int[] hand)
    {
        var (game, registry) = Opening(stock, 7);
        Play(game, Actor, hand[0]);
        AtPlay(game, Actor);
        Require(Hand(game, Actor).Length == 6 && game.CreateSnapshot(Actor).Players[Actor].Hp == 5,
            "The first equipment leaves six hand cards above five HP and gives no offer.");
        Play(game, Actor, hand[1]);
        Offer(game);
        Require(Hand(game, Actor).Length == 5 && !Finished(game, hand[1]),
            "The paid trick brings the hand down to HP before the original draw.");
        return (game, registry);
    }

    private static void UseNextSlash(GameEngine game, int[] hand)
    {
        Play(game, Actor, hand[4]);
        AtPlay(game, Actor);
        Play(game, Actor, hand[5], Defender);
    }

    private static void Offer(GameEngine game) =>
        Require(Next(game) is { PlayerSeat: Fei, SkillPrompt.SkillId: Skill } offer &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "activate") &&
            offer.Choices.Any(c => c.Parameters.GetValueOrDefault("program-action") == "skip"),
            "Only Fei Yao may choose whether to guess.");

    private static string AskNumber(GameEngine game, int actor)
    {
        Activate(game);
        var prompt = Next(game);
        var visible = game.CreateSnapshot(Fei).Players[actor];
        Require(prompt.PlayerSeat == Fei && prompt.ValidCardIds.Count == 0 && visible.Hand.Count == 0 &&
            prompt.Choices.All(c => c.Cards.Count == 0) &&
            prompt.Choices.Select(Number).SequenceEqual(Enumerable.Range(0, visible.HandCount + 1)),
            "Every possible count is offered without exposing any card from the actor's hand.");
        return JsonSerializer.Serialize(new { prompt.Prompt, prompt.SkillPrompt, prompt.Choices });
    }

    private static int Number(PromptChoice choice) => int.Parse(choice.Parameters["option-id"], System.Globalization.CultureInfo.InvariantCulture);
    private static void Guess(GameEngine game, int guess) => Answer(game, c => Number(c) == guess);

    private static void Respond(GameEngine game, int source, int target, bool dodge)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt &&
            prompt.SourceSeat == source && prompt.PlayerSeat == target, $"Expected Slash from seat {source} to {target}.");
        Answer(game, c => c.Cards.Count == (dodge ? 1 : 0));
    }

    private static bool Finished(GameEngine game, int card) =>
        game.Events.Any(e => e.Payload is CardUseFinishedEvent done && done.CardId == card);

    private static void CheckDrawTwo(GameEngine game, int id, int count)
    {
        AtPlay(game, Actor);
        Require(Hand(game, Actor).Length == count && game.CardMovements.Count(m => m.CardId == id &&
            m.To == CardLocation.DiscardPile) == 1, "Draw Two completes once after the nested effect.");
    }

    private static int Draws(GameEngine game, int start, int seat) => game.CardMovements.Skip(start)
        .Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(seat));
    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 72).ToArray();

    private static (GameEngine, ContentRegistry) Opening(ContentDeckPhysicalCard[] stock, int count)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, count));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        AtPlay(game, Actor);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int initialHand) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-zhenfeng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Where(id => id != Hero))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "wei", peer == Generals[Actor] ? 4 : 8));
            const string deck = "fixture:zhenfeng-deck";
            builder.AddDeck(new(deck, "镇锋实牌", initialHand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "镇锋", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
