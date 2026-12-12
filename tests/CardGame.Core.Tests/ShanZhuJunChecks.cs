using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class ShanZhuJunChecks
{
    private const string Double = "fixture:double";
    private const string Hero = "shan:zhu-jun", Fendi = "shan:fendi";
    private static (GameEngine Game, ContentRegistry Registry, int[] Targets) Attack(
        int count = 4, string attack = "standard:slash", string[]? seats = null, int hp = 8, string? targetCard = null)
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 84).ToArray();
        var (probe, _) = Opening(stock, count, seats: seats, hp: hp);
        var id = Hand(probe, 0)[0];
        stock[id - 1] = new(attack, Suit.Spade, 7);
        if (targetCard is not null)
            foreach (var card in Hand(probe, 1)) stock[card - 1] = new(targetCard, Suit.Heart, 3);
        var (game, registry) = Opening(stock, count, seats: seats, hp: hp);
        var target = Hand(game, 1);
        Play(game, 0, id, 1);
        Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Fendi },
            "Fendi is optional after assigning the sole target of Slash.");
        return (game, registry, target);
    }

    private static void Select(GameEngine game, int index)
    {
        var menu = Next(game);
        Require(menu is { IsPrivate: true, PlayerSeat: 0, SkillPrompt.SkillId: Fendi, ValidCardIds.Count: 0 } &&
            menu.Choices.All(choice => choice.Cards.Count == 0) && game.CreateSnapshot(2).PendingDecision is null,
            "The attacker chooses opaque positions. Other seats cannot see the selection.");
        Answer(game, c => c.Parameters["program-action"] == "fendi-slot" &&
            c.Id.Value.EndsWith("." + index, StringComparison.Ordinal));
    }

    private static void Show(GameEngine game) => Answer(game, c => c.Parameters["program-action"] == "fendi-show");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(e => e.Payload).OfType<T>();

    internal static void FendiDodge()
    {
        var (game, registry, hand) = Attack();
        Activate(game);
        Select(game, 2);
        var menu = Next(game);
        Require(!Facts<CardsRevealedEvent>(game).Any() && menu.Choices.Count == hand.Length,
            "Selecting one slot offers the other positions and an early stop, without revealing yet.");
        game = Cold(game, registry);
        Show(game);
        var prompt = Next(game);
        Require(prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 } &&
            prompt.ValidCardIds.SequenceEqual([hand[2]]) && prompt.Choices.SelectMany(c => c.Cards).Distinct().SequenceEqual([hand[2]]) &&
            Facts<CardsRevealedEvent>(game).Single().Cards.Select(c => c.Id).SequenceEqual([hand[2]]),
            "Only the revealed Dodge can respond.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 0);
        Require(Hand(game, 1).Length == hand.Length - 1 && !Hand(game, 0).Contains(hand[2]) &&
            game.CreateSnapshot(1).Players[1].Hp == 8, "A successful Dodge gives no cards to the attacker.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void FendiGain()
    {
        var (game, registry, hand) = Attack(6);
        var max = game.CreateSnapshot(0).Players[0].MaxHp;
        Activate(game);
        for (var i = 0; i < max; i++) Select(game, i);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt &&
            prompt.ValidCardIds.Order().SequenceEqual(hand.Take(max).Order()) &&
            Facts<CardsRevealedEvent>(game).Single().Cards.Count == max,
            "The actual HP limit ends the selection and reveals the entire set together.");
        Answer(game, c => c.Cards.Count == 0);
        JujiangOffer(game, 0);
        Require(Hand(game, 0).Intersect(hand).Order().SequenceEqual(hand.Take(max).Order()) &&
            Hand(game, 1).SequenceEqual(hand.Skip(max)), "Fendi takes exactly the shown cards after damage.");
        game = Cold(game, registry);
        Activate(game);
        AtPlay(game, 0);
        Require(!Hand(game, 0).Intersect(hand).Any() && game.CreateSnapshot(1).Players[1].Hp == 7,
            "Jujiang can discard the entire Fendi gain once.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private const string Fangtian = "fixture:shan-fangtian";

    internal static void MultiTarget()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Opening(stock, 2);
        var hand = Hand(probe, 0);
        stock[hand[0] - 1] = new(Fangtian, Suit.Spade, 12);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock, 2);
        Play(game, 0, hand[0]);
        AtPlay(game, 0);
        var attack = game.GetLegalActions(0).Single(a => a.CardId == hand[1] && a.TargetSeats.SequenceEqual([1, 2]));
        Accept(game, new PlayCardCommand(0, hand[1], attack.TargetSeats, game.Revision, Next(game).PromptId));
        foreach (var target in attack.TargetSeats)
        {
            Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == target &&
                prompt.ValidCardIds.Count == 2, "Both targets respond normally without a Fendi offer.");
            Answer(game, c => c.Cards.Count == 1);
        }
        AtPlay(game, 0);
        Require(!Facts<CardsRevealedEvent>(game).Any(), "Separate target effects still belong to one multi-target Slash.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Expiry()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
        var (probe, _) = Opening(stock);
        var slashes = Hand(probe, 0).Take(2).ToArray();
        foreach (var id in slashes) stock[id - 1] = new("standard:slash", Suit.Spade, 7);
        var (game, registry) = Opening(stock);
        var hand = Hand(game, 1);
        Play(game, 0, slashes[0], 1);
        Next(game);
        Activate(game);
        Select(game, 0);
        var pending = Next(game);
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(0, pending.PromptId,
            new ChoiceId($"fendi-slot.{game.ResolutionStack.OfType<ProgramSkillFrame>().Last().Id}.1.0"), revision)).Accepted &&
            game.Revision == revision && !Facts<CardsRevealedEvent>(game).Any(),
            "A repeated slot cannot alter the pending selection.");
        Show(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "The target can refuse to dodge.");
        Answer(game, c => c.Cards.Count == 0);
        JujiangOffer(game, 0);
        Activate(game);
        AtPlay(game, 0);
        Play(game, 0, slashes[1], 1);
        Require(Next(game).SkillPrompt?.SkillId == Fendi, "The new Slash has a separate opportunity.");
        Skip(game);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt &&
            prompt.ValidCardIds.Order().SequenceEqual(hand.Skip(1).Order()),
            "Jujiang supplies a second Slash, independent of the first reveal.");
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void DoubleDodge()
    {
        var (game, registry, hand) = Attack(seats: [Double, "fixture:shan-1", "fixture:shan-2", "fixture:shan-3"]);
        Activate(game);
        Select(game, 0);
        Select(game, 2);
        Show(game);
        Require(Next(game).Kind == DecisionKind.RespondDodge, "Wushuang requests a first Dodge.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } second &&
            second.ValidCardIds.SequenceEqual([hand[2]]), "Wushuang rechecks the original restriction for the second Dodge.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        JujiangOffer(game, 0);
        var gain = game.CardMovements.Where(m => m.To == CardLocation.Hand(0) && hand.Contains(m.CardId)).ToArray();
        Require(gain.Length == 2 && gain.Any(m => m.CardId == hand[0] && m.From == CardLocation.DiscardPile) &&
            gain.Any(m => m.CardId == hand[2] && m.From == CardLocation.Hand(1)),
            "Damage takes one spent Dodge and the remaining shown hand card in a single gain.");
        Skip(game);
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Rescue()
    {
        var (game, registry, hand) = Attack(hp: 1, targetCard: "standard:peach");
        Activate(game);
        Select(game, 1);
        Show(game);
        var rescue = Next(game);
        Require(rescue.Kind == DecisionKind.RescueDying && rescue.PlayerSeat == 1 &&
            rescue.Choices.SelectMany(c => c.Cards).Distinct().SequenceEqual([hand[1]]),
            "A lethal Slash allows self-rescue with the shown Peach only.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        JujiangOffer(game, 0);
        Require(game.CreateSnapshot(1).Players[1].Hp == 1 && Hand(game, 0).Contains(hand[1]),
            "The spent Peach is already in discard at the damage return.");
        Skip(game);
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Conversion()
    {
        var (game, registry, hand) = Attack(attack: "standard:fire_slash",
            seats: [Hero, "classic:zhao-yun", "fixture:shan-2", "fixture:shan-3"], targetCard: "standard:slash");
        Activate(game);
        Select(game, 3);
        Show(game);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt &&
            prompt.Choices.SelectMany(c => c.Cards).Distinct().SequenceEqual([hand[3]]),
            "Longdan may convert the revealed Slash only against a Fire Slash.");
        Answer(game, c => c.Cards.SequenceEqual([hand[3]]));
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Armor()
    {
        string[] seats = [Hero, "classic:wolong-zhuge-liang", "fixture:shan-2", "fixture:shan-3"];
        var (control, _, _) = Attack(seats: seats, targetCard: "standard:peach");
        Skip(control);
        Require(Next(control).Kind == DecisionKind.RespondDodge, "Bazhen offers a judgment if Fendi is skipped.");
        var (game, registry, hand) = Attack(seats: seats, targetCard: "standard:peach");
        Activate(game);
        Select(game, 0);
        Show(game);
        JujiangOffer(game, 0);
        Require(Hand(game, 0).Contains(hand[0]), "A cardless Bagua judgment cannot bypass the revealed set.");
        Skip(game);
        AtPlay(game, 0);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 96).Select(i => new ContentDeckPhysicalCard(
            i % 4 == 0 ? "standard:dodge" : "standard:slash", Suit.Spade, i % 13 + 1)).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock,
            [Hero, "fixture:shan-1", "fixture:shan-2", "fixture:shan-3"], 4, 2, 3));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None,
            result.Error?.Message ?? "The AI fixture has a winner.");
        var shows = Facts<CardsRevealedEvent>(game).Where(e => e.Cards.Count == 1).Select(e => e.ResolutionId).ToHashSet();
        Require(Facts<ProgramBindingResolvedEvent>(game).Any(e => e is
            { SkillId: Fendi, BindingId: "reveal", Activated: true, Completed: true } && shows.Contains(e.FrameId)) &&
            game.CardMovements.Any(m => m.Reason == new CardMoveReason("skill-program.shan:fendi.gain")),
            "The AI resolves an opaque reveal and gains a shown card after a hit.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The same command produces the same winner.");
        Same(game, replay);
    }

    internal static void Loader()
    {
        SkillBundleChecks.RejectChanges("shan-zhu-jun", 0,
            s => s["triggers"]![0]!["ownerRelation"] = "target",
            s => s["triggers"]![0]!["condition"]!["right"]!["value"] = 2,
            s => s["triggers"]![1]!["optional"] = true);
        SkillBundleChecks.RejectChanges("shan-zhu-jun", 1,
            s => s["triggers"]![0]!["effects"]![3]!["sourceBind"] = "gained");
    }
}
