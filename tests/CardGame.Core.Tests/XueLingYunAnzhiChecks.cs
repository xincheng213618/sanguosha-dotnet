using System.Text.Json;
using CardGame.Core;
using static BoundaryLiDianChecks;
using static XueLingYunXialeiChecks;

internal static class XueLingYunAnzhiChecks
{
    private const string Anzhi = "card:anzhi", Xialei = "card:xialei";

    internal static void Run()
    {
        CheckTriggerEffectsReuse();
        RedResetsXialei();
        BlackGivesCurrentTurnDiscards();
    }

    private static void CheckTriggerEffectsReuse()
    {
        const string local = "fixture:anzhi", foreign = "fixture:other";
        var reference = new { id = "hit", window = "afterDamageApplied", subject = "owner", damageOccurrence = "perDamage",
            optional = true, effectsFromActivation = (object)"anzhi" };
        var inline = new { id = "hit", window = "afterDamageApplied", subject = "owner", damageOccurrence = "perDamage",
            optional = true, effects = Draw(2) };
        var program = Load(reference);
        Require(program.GameplayHash == Load(inline).GameplayHash && program.Triggers.Single().Effects is [{ Amount: 2 }] &&
            !ReferenceEquals(program.Triggers.Single().Effects.Single(), program.Activations[1].Effects.Single()),
            "A trigger reparses the named activation's effects and fingerprints exactly like the inline declaration.");
        foreach (var invalid in new object[] { "missing", "foreign", "", 1 })
            Reject(reference with { effectsFromActivation = invalid });
        Reject(new { inline.id, inline.window, inline.subject, inline.damageOccurrence, inline.optional, inline.effects,
            effectsFromActivation = "anzhi" });
        // The activation has a mandatory command target. The trigger has no such selection.
        Reject(reference, targeted: true);

        static object Draw(int amount, bool targeted = false) =>
            new[] { new { op = "draw", target = targeted ? "selectedTarget" : "owner", amount } };
        static object Activation(string id, int amount, bool targeted = false) => new
        {
            id, usesPerTurn = 1, minCards = 0, maxCards = 0, minTargets = targeted ? 1 : 0, maxTargets = targeted ? 1 : 0,
            targetKind = "anyLiving", effects = Draw(amount, targeted)
        };
        static SkillProgram Load(object trigger, bool targeted = false)
        {
            object[] skills =
            [
                new { id = foreign, revision = 1, activations = new[] { Activation("foreign", 3) } },
                new { id = local, revision = 1, activations = new[] { Activation("unused", 1), Activation("anzhi", 2, targeted) },
                    triggers = new[] { trigger } }
            ];
            var labels = new[] { local, foreign }.ToDictionary(id => id, id => new { name = id, description = id });
            return SkillProgramCatalog.LoadCurrent(JsonSerializer.Serialize(new { skills }),
                JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels })).Programs[local];
        }
        static void Reject(object trigger, bool targeted = false)
        {
            var path = targeted ? ".triggers[0].effects[0]" : ".triggers[0].effectsFromActivation";
            try { Load(trigger, targeted); }
            catch (InvalidOperationException error) when (error.Message.Contains(path, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException($"Expected invalid trigger at {path} for {JsonSerializer.Serialize(trigger)}.");
        }
    }

    private static void RedResetsXialei()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 36).ToArray();
        var (probe, _) = Start(stock, 3);
        var tricks = Hand(probe, 0);
        foreach (var id in tricks)
            stock[id - 1] = new("standard:draw_two", Suit.Heart, 7);
        var (game, registry) = Start(stock, 3);
        TakeFirst(game, tricks[0], 3);
        var nextTop = TakeFirst(game, tricks[1], 2);
        Require(Judge(game, Suit.Heart) == nextTop && P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 } &&
            Available(game), "The actual red judgment goes to discard, without triggering Xialei or disabling Anzhi.");
        game = Cold(game, registry);
        TakeFirst(game, tricks[2], 3);
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static int TakeFirst(GameEngine game, int trick, int count)
    {
        DrawTwo(game, 0, trick);
        Require(Next(game).SkillPrompt?.SkillId == Xialei, "The owner's red Draw Two offers Xialei.");
        Activate(game);
        var top = Next(game).ValidCardIds.ToArray();
        Require(top.Length == count, $"After the corresponding Anzhi history, Xialei must view {count} cards.");
        Answer(game, c => c.Cards.SequenceEqual([top[0]]));
        Next(game);
        Answer(game, c => c.Parameters.GetValueOrDefault("pile-end") == "top");
        AtPlay(game, 0);
        return top[1];
    }

    internal static void DiscardCountBoundaries()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 36).ToArray();
        var (game, registry) = Start(stock, 3);
        var first = Judge(game, Suit.Club);
        AtPlay(game, 0);
        Require(Available(game), "A lone judgment offers no partial grant and does not suppress Anzhi.");
        var passed = new List<int>();
        for (var i = 0; i < 7; ++i)
        {
            passed.Add(Judge(game, Suit.Club));
            Targets(game, 0);
            Answer(game, c => c.Targets.Count == 0);
            AtPlay(game, 0);
        }
        var ninth = Judge(game, Suit.Club);
        Targets(game, 0);
        game = GiveTwo(game, registry, 3, ninth, first, passed.ToArray());
        AtPlay(game, 0);
        Require(!Available(game), "The ninth and first entries can both be obtained without truncation.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void BlackGivesCurrentTurnDiscards()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 36).ToArray();
        var (probe, _) = Start(stock, 3);
        var trick = Hand(probe, 0)[0];
        var other = Hand(probe, 1);
        stock[trick - 1] = stock[other[0] - 1] = new("standard:draw_two", Suit.Club, 8);
        stock[other[1] - 1] = new("standard:slash", Suit.Spade, 7);
        stock[other[2] - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Start(stock, 3);
        DrawTwo(game, 0, trick);
        AtPlay(game, 0);
        var activation = ActionId(game);
        var declined = Judge(game, Suit.Club);
        Targets(game, 0);
        Answer(game, c => c.Targets.Count == 0);
        AtPlay(game, 0);
        Require(Available(game), "Declining the black judgment with two eligible discards preserves Anzhi.");
        var judged = Judge(game, Suit.Club);
        Targets(game, 0);
        game = GiveTwo(game, registry, 2, judged, trick, [declined]);
        AtPlay(game, 0);
        Require(!Available(game) &&
            !game.Submit(new UseProgramSkillCommand(0, Anzhi, activation, [], [], game.Revision, P(game)!.PromptId)).Accepted,
            "Issuing the two physical cards disables Anzhi at both the action and command boundaries.");

        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        AtPlay(game, 1);
        DrawTwo(game, 1, other[0]);
        AtPlay(game, 1);
        var hp = game.CreateSnapshot(0).Players[0].Hp;
        Accept(game, new PlayCardCommand(1, other[1], [0], game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 0 }, "Xue Lingyun may take the Slash damage.");
        Answer(game, c => c.Cards.Count == 0);
        Require(Next(game).SkillPrompt?.SkillId == Anzhi && game.CreateSnapshot(0).Players[0].Hp == hp - 1,
            "A real hit on the next player's turn offers Anzhi again.");
        game = Cold(game, registry);
        var afterHit = Judge(game, Suit.Club, afterDamage: true);
        Targets(game, 1);
        game = GiveTwo(game, registry, 0, afterHit, other[0], []);
        AtPlay(game, 1);
        Require(!Hand(game, 0).Contains(declined), "Last turn's unclaimed judgment stays out of the new selection.");

        Accept(game, new PlayCardCommand(1, other[2], [0], game.Revision, P(game)!.PromptId));
        if (Next(game) is { Kind: DecisionKind.RespondSlash, PlayerSeat: 0 })
            Answer(game, c => c.Cards.Count == 0);
        AtPlay(game, 1);
        Require(game.CreateSnapshot(0).Players[0].Hp == hp - 2, "A second hit resolves without offering the disabled skill.");
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static int Judge(GameEngine game, Suit suit, bool afterDamage = false)
    {
        var start = game.Events.Count;
        var moves = game.CardMovements.Count;
        if (afterDamage) Activate(game);
        else Accept(game, new UseProgramSkillCommand(0, Anzhi, ActionId(game), [], [], game.Revision, P(game)!.PromptId));
        Next(game);
        var judgment = game.Events.Skip(start).Select(item => item.Payload).OfType<JudgmentResolvedEvent>().Single();
        Require(judgment.TargetSeat == 0 && judgment.Suit == suit && judgment.CardId is not null &&
            game.CardMovements.Skip(moves).Count(m => m.CardId == judgment.CardId && m.From == CardLocation.Processing &&
                m.To == CardLocation.DiscardPile) == 1, "The real judgment card enters discard once before the resulting choice.");
        return judgment.CardId!.Value;
    }

    private static void Targets(GameEngine game, int active)
    {
        var target = P(game)!;
        Require(target.PlayerSeat == 0 && target.SkillPrompt?.SkillId == Anzhi && target.Choices.Any(c => c.Targets.Count == 0) &&
            target.Choices.SelectMany(c => c.Targets).Order().SequenceEqual(Enumerable.Range(0, 4).Where(s => s != active)),
            "The owner can decline or choose any living seat except the actual turn owner.");
    }

    private static GameEngine GiveTwo(GameEngine game, ContentRegistry registry, int recipient, int first, int second, int[] others)
    {
        var before = Hand(game, recipient);
        var start = game.CardMovements.Count;
        Answer(game, c => c.Targets.SequenceEqual([recipient]));
        CheckPick(game, "1", [first, second, .. others]);
        Answer(game, c => c.Cards.SequenceEqual([first]));
        CheckPick(game, "2", [second, .. others]);
        Require(Hand(game, recipient).SequenceEqual(before), "The first pick alone does not grant a card.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([second]));
        Next(game);
        var gains = game.CardMovements.Skip(start).Where(m => m.From == CardLocation.DiscardPile &&
            m.To == CardLocation.Hand(recipient)).ToArray();
        Require(gains.Select(m => m.CardId).Order().SequenceEqual(new[] { first, second }.Order()) &&
            Hand(game, recipient).Order().SequenceEqual(before.Append(first).Append(second).Order()),
            "The target receives exactly the two chosen cards from the discard pile.");
        return game;
    }

    private static void CheckPick(GameEngine game, string pick, int[] expected)
    {
        var prompt = Next(game);
        Require(prompt is { Kind: DecisionKind.ProgramTrigger, PlayerSeat: 0 } &&
            prompt.Choices.All(c => c.Cards.Count == 1 && c.Parameters.GetValueOrDefault("pick") == pick) &&
            prompt.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(expected.Order()),
            $"Pick {pick} contains just the distinct, still eligible physical cards from this turn.");
    }

    private static void DrawTwo(GameEngine game, int seat, int id)
    {
        var play = game.GetLegalActions(seat).Single(a => a.CardId == id && a.Kind == LegalActionKind.DrawTwo);
        Accept(game, new PlayCardCommand(seat, id, play.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static string ActionId(GameEngine game) => game.GetLegalActions(0).Single(a => a.ProgramSkillId == Anzhi).ProgramActivationId!;
    private static bool Available(GameEngine game) => game.GetLegalActions(0).Any(a => a.ProgramSkillId == Anzhi);
    private static void AtPlay(GameEngine game, int seat) =>
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == seat, $"Expected seat {seat}'s Play prompt.");
}
