using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;
using static MobileBingYuanQingtaoChecks;

internal static class MobileBingYuanBingdeChecks
{
    private const string Skill = "mobile:bingde";
    private const int Owner = 0;
    private static readonly (string Suit, int Count)[] Empty =
        [("spade", 0), ("heart", 0), ("club", 0), ("diamond", 0)];

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var name = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-bing-yuan." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            return reader.ReadToEnd();
        }
        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(a => a["usesPerPhase"] = null);
        Reject(a => a["effects"]![3]!["maximum"] = 1);
        Reject(a => a["effects"]![3]!["maximum"] = 5);
        Reject(a => a["effects"]![0]!["freezeMovedCardSuit"] = false);
        Reject(a => a["effects"]![0]!["awaitMovementTriggers"] = false);
        Reject(a => a["effects"]![3]!["condition"]!["choiceBind"] = "unbound");
        Reject(a => a["effects"]![2]!["amountExpr"]![1] = "payment");
        Reject(a => a["effects"]!.AsArray().Add(a["effects"]![3]!.DeepClone()));

        void Reject(Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![0]!["activations"]![0]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Invalid suit binding or phase usage setup was accepted.");
        }
    }

    internal static void AiAndCosts()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7), 48).ToArray();
        var (last, cards) = Opening(stock, 1, 0);
        Pay(last, Hand(last, Owner).Single(), CardLocation.Hand(Owner), Empty);
        Choose(last, "spade", draws: 0, canRepeat: false);
        End(last, Owner);
        AtPlay(last, 1);
        Replay(last, cards);

        for (var i = 0; i < stock.Length; i += 2)
            stock[i] = new("standard:duel", Suit.Spade, 1);
        var registry = Build(stock);
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        bool Chosen() => game.Events.Any(e => e.Payload is ProgramOptionChosenEvent { SkillId: Skill, OptionId: "spade" });
        bool Recast() => game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent
            { SkillId: "mobile:qingtao", Activated: true, Completed: true });
        for (var i = 0; i < 300 && game.State.Winner == Winner.None && !(Chosen() && Recast()); ++i)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(Chosen() && Recast() && game.Events.Any(e => e.Payload is CardRecastEvent { CardKind: CardKind.Duel }),
            "AI should recast a bonus-eligible Duel and choose Spades in a deck of Spades.");
        Replay(game, registry);
    }

    internal static void Run()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 48).ToArray();
        var (probe, _) = Opening(stock, 8, 0);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[hand[1] - 1] = new("standard:slash", Suit.Club, 7);
        stock[hand[2] - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[hand[3] - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[hand[5] - 1] = new("standard:dodge", Suit.Diamond, 2);
        var (game, registry) = Opening(stock, 8, 0);

        var initial = Pay(game, hand[3], CardLocation.Hand(Owner), Empty);
        var spentSpade = initial.Choices.Single(c => SuitId(c) == "spade").Id;
        Choose(game, "spade", draws: 0, canRepeat: true);

        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[1], 1);
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: 1 },
            "The Club Slash reaches the other character.");
        Answer(game, c => c.Cards.Count == 1);
        AtPlay(game, Owner);
        Play(game, Owner, hand[2]);
        AtPlay(game, Owner);
        game = Cold(game, registry);

        // Both the weapon and Slash count. Paying that same weapon is not a third use.
        // Neither the opponent's Heart Dodge nor any discarded or drawn cards count.
        var second = Pay(game, hand[0], CardLocation.Equipment(Owner), ("heart", 1), ("club", 2), ("diamond", 0));
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(Owner, second.PromptId, spentSpade, revision)).Accepted &&
            game.Revision == revision && P(game)?.PromptId == second.PromptId,
            "A consumed suit cannot be resubmitted to the new prompt.");
        var mismatch = Cold(game, registry);
        Choose(mismatch, "heart", draws: 1, canRepeat: false);
        Replay(mismatch, registry);

        game = Cold(game, registry);
        Choose(game, "club", draws: 2, canRepeat: true);
        Pay(game, hand[4], CardLocation.Hand(Owner), ("heart", 1), ("diamond", 0));
        var sameColor = Cold(game, registry);
        Choose(sameColor, "diamond", draws: 0, canRepeat: false);
        Replay(sameColor, registry);

        Choose(game, "heart", draws: 1, canRepeat: true);
        Pay(game, hand[5], CardLocation.Hand(Owner), ("diamond", 0));
        Choose(game, "diamond", draws: 0, canRepeat: false);
        End(game, Owner);
        SkipQingtao(game);
        for (var seat = 1; seat < 4; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        SkipQingtao(game);
        AtPlay(game, Owner);
        var fresh = game.CreateSnapshot(Owner).Players[Owner].Hand.First();
        Pay(game, fresh.Id, CardLocation.Hand(Owner), Empty);
        Choose(game, fresh.Suit.ToString().ToLowerInvariant(), draws: 0, canRepeat: true);
        Replay(game, registry);
    }

    private static PendingDecision Pay(GameEngine game, int id, CardLocation from, params (string Suit, int Count)[] expected)
    {
        Require(game.GetLegalActions(Owner).Any(a => a is
            { ProgramSkillId: Skill, ProgramActivationId: "bingde", MaxCardCount: 0, MaxTargetCount: 0 }),
            "Bingde starts without up-front cards or targets.");
        Accept(game, Command(game));
        var payment = Next(game);
        Require(payment is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill, IsPrivate: true } &&
            Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "The owner alone chooses the hand or equipped card to discard.");
        var start = game.CardMovements.Count;
        Answer(game, c => c.Parameters.GetValueOrDefault("program-action") == "select-and-move-owned-card" &&
            c.Cards.SequenceEqual([id]));
        var prompt = Next(game);
        Require(game.CardMovements.Skip(start).Single() is { } cost &&
            cost.CardId == id && cost.From == from && cost.To == CardLocation.DiscardPile &&
            prompt.PlayerSeat == Owner && prompt.Choices.Count == expected.Length &&
            expected.All(pair => prompt.Choices.Count(c => SuitId(c) == pair.Suit &&
                c.Parameters.GetValueOrDefault("count") == pair.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)) == 1),
            "After one real discard, each unused suit appears with its current count of actual uses.");
        return prompt;
    }

    private static string? SuitId(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static UseProgramSkillCommand Command(GameEngine game) =>
        new(Owner, Skill, "bingde", [], [], game.Revision, P(game)!.PromptId);

    private static void Choose(GameEngine game, string suit, int draws, bool canRepeat)
    {
        var start = game.CardMovements.Count;
        var before = Hand(game, Owner).Length;
        Answer(game, c => SuitId(c) == suit);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Length == before + draws &&
            game.CardMovements.Skip(start).Count(m => m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Owner)) == draws &&
            game.GetLegalActions(Owner).Any(a => a.ProgramSkillId == Skill) == canRepeat,
            $"Choosing {suit} draws {draws} and leaves repeat permission {canRepeat}.");
        if (canRepeat) return;
        var revision = game.Revision;
        Require(!game.Submit(Command(game)).Accepted && game.Revision == revision,
            "A mismatched suit or all four spent suits block even direct reactivation.");
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void SkipQingtao(GameEngine game)
    {
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: "mobile:qingtao" },
            "The unspent Qingtao offer is independent of Bingde's phase usage.");
        Skip(game);
    }
    private static void Replay(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
}
