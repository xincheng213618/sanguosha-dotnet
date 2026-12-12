using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static class OlCaoJinYuChecks
{
    private const int Owner = 0, Giver = 2;
    private const string Hero = "ol:cao-jin-yu", Spring = "ol:chunhui", Summer = "ol:xiasheng",
        Autumn = "ol:qiumu", Mode = "identity:classic-cao-jin-yu";
    private static readonly string[] Generals = [Hero, "fixture:chunhui-next", "fixture:chunhui-peer", "fixture:chunhui-last"];
    private static readonly ContentDeckPhysicalCard RedSlash = new("standard:slash", Suit.Heart, 10);
    private static readonly ContentDeckPhysicalCard BlackSlash = new("standard:slash", Suit.Spade, 7);
    private static readonly ContentDeckPhysicalCard BlackDodge = new("standard:dodge", Suit.Club, 8);
    private static readonly ContentDeckPhysicalCard Peach = new("standard:peach", Suit.Heart, 6);

    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("ol-cao-jin-yu." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        foreach (var index in new[] { 0, 1, 2 })
        {
            Reject(index, skill => skill["states"]![0]!["resetScope"] = "turn");
            Reject(index, skill => skill["states"]![0]!["visibility"] = "private");
            Reject(index, skill => skill["triggers"]![0]!["optional"] = true);
        }
        Reject(0, skill => skill["triggers"]![1]!["damageOccurrence"] = "perDamagePoint");
        Reject(0, skill => skill["triggers"]![2]!["priority"] = 1);
        Reject(1, skill => skill["triggers"]![0]!["includeResponseUses"] = false);
        Reject(2, skill => skill["triggers"]![0]!["subject"] = "owner");

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Cao Jin Yu trigger or state accepted for skill {index}.");
        }
    }

    internal static void AddedTarget()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 4);
        var hand = Hand(probe, Owner);
        var giver = Hand(probe, 3);
        stock[hand[0] - 1] = new("standard:duel", Suit.Heart, 1);
        stock[hand[1] - 1] = Peach;
        stock[hand[2] - 1] = stock[hand[3] - 1] = stock[giver[0] - 1] = stock[giver[2] - 1] = BlackDodge;
        var (game, registry) = Opening(stock, 4, lastHp: 1);
        Give(game, registry, 3, giver[0]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[0], 1);
        ExtraOffer(game, 3);
        Answer(game, c => c.Targets.SequenceEqual([3]));
        Discard(game, Owner, giver[0]);
        game = Cold(game, registry);
        Discard(game, 3, giver[1]);
        RewriteOffer(game, 3, Spring, Summer, Autumn);
        Answer(game, c => c.Parameters["skill"] == Spring);
        Require(Next(game).Kind == DecisionKind.RescueDying && Hand(game, Owner).Contains(giver[2]) &&
            Hand(game, 3).SequenceEqual([giver[3]]), "The extra target counts for both the pair and the dying qualification.");
        Rescue(game, hand[1]);
        AtPlay(game, Owner);
        ChangedSkills(game, Spring);
        ReplayAll(game, registry);
    }

    internal static void Chunhui()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 4);
        var hand = Hand(probe, Owner);
        var donor = Hand(probe, Giver);
        var attack = Hand(probe, 1)[0];
        var delayed = Hand(probe, 1)[1];
        var nextDonor = Hand(probe, 3);
        stock[hand[0] - 1] = stock[attack - 1] = RedSlash;
        stock[hand[1] - 1] = stock[hand[2] - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[delayed - 1] = new("standard:indulgence", Suit.Heart, 6);
        stock[donor[0] - 1] = stock[nextDonor[0] - 1] = BlackDodge;
        var (opening, registry) = Opening(stock, 4);
        Require(registry.Generals[Hero] is { FactionId: "wei", BaseHp: 3, Gender: GeneralGender.Female } hero &&
            hero.SkillIds.SequenceEqual([Spring, Summer, Autumn]), "Cao Jin Yu has three OL skills.");
        Give(opening, registry, Giver, donor[0]);
        AtPlay(opening, Owner);
        var game = Cold(opening, registry);
        Play(game, Owner, hand[0], 1);
        PassDodge(game, 1);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Contains(donor[0]) && Hand(game, Giver).Length == 3,
            "A red card aimed at a third player leaves the pair intact.");
        Play(game, Owner, hand[1], Giver);
        Discard(game, Owner, donor[0]);
        Require(Next(game).PlayerSeat == Giver, "After Cao Jin Yu pays, only the original giver owes a discard.");
        game = Cold(game, registry);
        Discard(game, Giver, donor[1]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[2], Giver);
        AtPlay(game, Owner);
        Require(View(game, Giver).Hp == 6 && Hand(game, Owner).SequenceEqual([hand[3]]) &&
            Hand(game, Giver).Order().SequenceEqual(donor.Skip(2).Order()) &&
            donor.Take(2).All(id => game.CardMovements.Count(m => m.CardId == id && m.To == CardLocation.DiscardPile) == 1),
            "Both Duels resolve, with exactly one discard per participant across the pair of red uses.");
        ReplayAll(game, registry);

        // Leave the preparation pair unspent. The next turn's red Slash should go straight to Dodge.
        var hp = View(opening, Owner).Hp;
        Accept(opening, new EndPlayPhaseCommand(Owner, opening.Revision, P(opening)!.PromptId));
        AtPlay(opening, 1);
        Play(opening, 1, attack, Owner);
        PassDodge(opening, Owner);
        Give(opening, registry, 3, nextDonor[0]);
        AtPlay(opening, 1);
        Require(View(opening, Owner).Hp == hp - 1 && Hand(opening, Giver).Length == 3,
            "Damage starts a new transfer after the preparation pair has expired.");
        Play(opening, 1, delayed, Owner);
        Discard(opening, Owner, nextDonor[0]);
        Discard(opening, 3, nextDonor[1]);
        AtPlay(opening, 1);
        Require(View(opening, Owner).Judgment.Single().Id == delayed && Hand(opening, 3).Length == 2 &&
            nextDonor.Take(2).All(id => opening.CardMovements.Count(m => m.CardId == id && m.To == CardLocation.DiscardPile) == 1),
            "A red delayed trick aimed at Cao Jin Yu consumes the new pair and still enters her judgment zone.");
        ReplayAll(opening, registry);
    }

    internal static void Xiasheng()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 3);
        var hand = Hand(probe, Owner);
        var gift = Hand(probe, Giver)[0];
        stock[hand[0] - 1] = BlackSlash;
        stock[hand[1] - 1] = BlackDodge;
        var (draw, drawRegistry) = Opening(stock, 3);
        Give(draw, drawRegistry, Giver, gift);
        AtPlay(draw, Owner);
        var start = draw.CardMovements.Count;
        Play(draw, Owner, hand[0], 1);
        Require(Next(draw).Kind == DecisionKind.RespondDodge && Hand(draw, Owner).Length == 4 &&
            Draws(draw, start) == 1, "Breaking a two-two tie by playing black draws one before the Dodge prompt.");
        draw = Cold(draw, drawRegistry);
        PassDodge(draw, 1);
        AtPlay(draw, Owner);
        Require(View(draw, 1).Hp == 7 && Draws(draw, start) == 1, "The same attack completes without repeating the draw.");
        ReplayAll(draw, drawRegistry);

        stock[hand[0] - 1] = RedSlash;
        stock[hand[2] - 1] = BlackDodge;
        var (opening, registry) = Opening(stock, 3);
        Give(opening, registry, Giver, gift);
        AtPlay(opening, Owner);
        Play(opening, Owner, hand[0], 1);
        ExtraOffer(opening, 3);
        foreach (var add in new[] { false, true })
        {
            var game = Cold(opening, registry);
            Answer(game, c => add ? c.Targets.SequenceEqual([3]) : c.Targets.Count == 0);
            PassDodge(game, 1);
            if (add) PassDodge(game, 3);
            AtPlay(game, Owner);
            Require(View(game, 1).Hp == 7 && View(game, 3).Hp == (add ? 7 : 8) && Hand(game, Owner).Length == 3 &&
                game.CardMovements.Count(m => m.CardId == hand[0] && m.To == CardLocation.DiscardPile) == 1,
                "With two black cards left and one red, the extra target is optional and shares the same Slash.");
            ReplayAll(game, registry);
        }
    }

    internal static void Qiumu()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 4);
        var hand = Hand(probe, Owner);
        var victim = Hand(probe, 1);
        var gift = Hand(probe, Giver)[0];
        var nextBlack = Hand(probe, 3)[0];
        stock[hand[0] - 1] = RedSlash;
        stock[hand[1] - 1] = stock[hand[2] - 1] = Peach;
        stock[victim[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[victim[1] - 1] = stock[victim[2] - 1] = stock[nextBlack - 1] = BlackDodge;
        foreach (var changeSummer in new[] { false, true })
        {
            if (changeSummer) stock[hand[2] - 1] = stock[hand[3] - 1] = BlackDodge;
            var (game, registry) = Opening(stock, 4, nextHp: 1, lastHp: changeSummer ? 8 : 1);
            Give(game, registry, Giver, gift);
            AtPlay(game, Owner);
            Play(game, Owner, hand[0], 1);
            PassDodge(game, 1);
            RewriteOffer(game, 1, Spring, Summer, Autumn);
            game = Cold(game, registry);
            Answer(game, c => c.Parameters["skill"] == (changeSummer ? Summer : Autumn));
            Require(Next(game) is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner } &&
                View(game, 1).Hp == 0 && Hand(game, 1).SequenceEqual([victim[3]]) &&
                victim.Take(3).All(id => Hand(game, Owner).Contains(id) &&
                    game.CardMovements.Count(m => m.CardId == id && m.From == CardLocation.Hand(1) &&
                        m.To == CardLocation.Hand(Owner)) == 1),
                "Before rescue, the skill changes and all three black cards transfer once. The red card stays.");
            game = Cold(game, registry);
            ChangedSkills(game, changeSummer ? Summer : Autumn);
            Rescue(game, hand[1]);
            Require(View(game, 1).Hp == 1, "The first target survives the original Slash after the rewrite.");
            var start = game.CardMovements.Count;
            Play(game, Owner, victim[0], 3);
            if (changeSummer)
            {
                ExtraOffer(game, Giver);
                Require(Draws(game, start) == 1, "Rewritten Xiasheng draws for black majority before adding a target.");
                game = Cold(game, registry);
                Answer(game, c => c.Targets.SequenceEqual([Giver]));
                AtPlay(game, Owner);
                Require(View(game, 3).Hp == 7 && View(game, Giver).Hp == 7 && Draws(game, start) == 1,
                    "Both targets resolve the same black Duel after one rewritten draw.");
            }
            else
            {
                RewriteOffer(game, 3, Spring, Summer);
                Answer(game, c => c.Parameters["skill"] == Spring);
                Require(Next(game).Kind == DecisionKind.RescueDying && Hand(game, Owner).Contains(nextBlack),
                    "Rewritten Qiumu now recognizes a player targeted only by a black card.");
                Rescue(game, hand[2]);
                Require(View(game, 3).Hp == 1, "The second rescue returns to the original Duel.");
                Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
                AtPlay(game, 1);
                ChangedSkills(game, Autumn, Spring);
            }
            ReplayAll(game, registry);
        }
    }

    internal static void TurnAndColor()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 4);
        var hand = Hand(probe, Owner);
        var giver = Hand(probe, Giver);
        var other = Hand(probe, 1);
        var last = Hand(probe, 3);
        stock[hand[0] - 1] = RedSlash;
        stock[hand[1] - 1] = Peach;
        stock[hand[2] - 1] = stock[other[0] - 1] = new("standard:duel", Suit.Club, 1);
        stock[other[1] - 1] = RedSlash;
        stock[other[2] - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[giver[1] - 1] = BlackDodge;
        var (game, registry) = Opening(stock, 4, lastHp: 1);
        Give(game, registry, Giver, giver[0]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[0], 3);
        Answer(game, c => c.Cards.SequenceEqual([last[0]]));
        AtPlay(game, Owner);
        var next = Cold(game, registry);

        // The red Slash was dodged. An unrelated black card later in this turn still qualifies.
        Play(game, Owner, hand[2], 3);
        RewriteOffer(game, 3, Spring, Summer, Autumn);
        Answer(game, c => c.Parameters["skill"] == Spring);
        Require(Next(game).Kind == DecisionKind.RescueDying && Hand(game, 3).Length == 3,
            "A rewrite does not require the dying player to have a black card.");
        Rescue(game, hand[1]);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        AtPlay(game, 1);
        Play(game, 1, other[1], Owner);
        PassDodge(game, Owner);
        Give(game, registry, Giver, giver[1]);
        AtPlay(game, 1);
        Play(game, 1, other[2], Giver);
        AtPlay(game, 1);
        Require(Hand(game, Giver).Length == 2 && Hand(game, Owner).Contains(giver[1]),
            "A new black gift after rewriting Chunhui ignores a red use on the pair.");
        Play(game, 1, other[0], Giver);
        Discard(game, Owner, giver[1]);
        Discard(game, Giver, giver[2]);
        AtPlay(game, 1);
        ChangedSkills(game, Spring);
        ReplayAll(game, registry);

        // The same saved target now enters dying on the following turn instead.
        Accept(next, new EndPlayPhaseCommand(Owner, next.Revision, P(next)!.PromptId));
        AtPlay(next, 1);
        Play(next, 1, other[0], 3);
        Require(Next(next).Kind == DecisionKind.RescueDying, "Last turn's red target cannot trigger Qiumu.");
        ChangedSkills(next);
        ReplayAll(next, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Range(0, 80).Select(i => i % 2 == 0 ? RedSlash : BlackSlash).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 3, 3, 2));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        var owner = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: Spring, Activated: true, Completed: true }) &&
            game.CardMovements.Any(m => m.From.Zone == CardZoneKind.Hand &&
                m.From != CardLocation.Hand(owner) && m.To == CardLocation.Hand(owner)),
            "The four AIs complete a match with a real Chunhui transfer.");
        game = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The winner survives full AI replay.");
        Same(game, replay);
    }

    private static void Give(GameEngine game, ContentRegistry registry, int giver, int card)
    {
        var offer = Next(game);
        Require(offer.PlayerSeat == Owner && offer.Choices.All(c => Action(c) == "chunhui-target" && c.Targets.Count == 1),
            "Chunhui requires a holder without offering a skip.");
        Answer(game, c => c.Targets.SequenceEqual([giver]));
        var choices = Next(game);
        Require(choices.PlayerSeat == giver && choices.IsPrivate &&
            choices.Choices.All(c => Action(c) == "chunhui-give" && c.Cards.Count == 1) &&
            choices.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(Hand(game, giver).Order()) &&
            Enumerable.Range(0, 4).Where(s => s != giver).All(s => game.CreateSnapshot(s).PendingDecision is null),
            "Only the chosen player sees the possible hand cards.");
        ReplayFourViews(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([card]));
        Require(game.CardMovements.Any(m => m.CardId == card && m.From == CardLocation.Hand(giver) &&
            m.To == CardLocation.Hand(Owner)), "The selected card moves from the giver's hand into Cao Jin Yu's hand.");
    }

    private static void Discard(GameEngine game, int seat, int card)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == seat && prompt.Choices.All(c => Action(c) == "chunhui-discard" && c.Cards.Count == 1),
            "Each participant must discard one hand card.");
        Answer(game, c => c.Cards.SequenceEqual([card]));
    }

    private static void PassDodge(GameEngine game, int seat)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } prompt && prompt.PlayerSeat == seat,
            $"The Slash reaches seat {seat}.");
        Answer(game, c => c.Cards.Count == 0);
    }

    private static void ExtraOffer(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Summer &&
            prompt.Choices.All(c => Action(c) == "shanhe-xiasheng") && prompt.Choices.Any(c => c.Targets.Count == 0) &&
            prompt.Choices.Any(c => c.Targets.SequenceEqual([seat])), "The shared target prompt permits one extra target or none.");
    }

    private static void RewriteOffer(GameEngine game, int victim, params string[] skills)
    {
        var prompt = Next(game);
        Require(View(game, victim).Hp == 0 && prompt.PlayerSeat == Owner &&
            prompt.Choices.All(c => Action(c) == "qiumu-rewrite" && c.Cards.Count == 0 && c.Targets.Count == 0) &&
            prompt.Choices.Select(c => c.Parameters["skill"]).Order().SequenceEqual(skills.Order()),
            "At dying entry only descriptions that have not changed remain available.");
    }

    private static void ChangedSkills(GameEngine game, params string[] changed)
    {
        foreach (var viewer in Enumerable.Range(0, 4))
        {
            var states = game.CreateSnapshot(viewer).Players[Owner].SkillRuntimeStates!;
            Require(states.Where(s => s.BooleanStates?.Any(b => b.StateId == "qiumu-black" && b.Value) == true)
                .Select(s => s.SkillId).Order().SequenceEqual(changed.Order()),
                "All seats see exactly the chosen changes, even after recovery and across turns.");
        }
    }

    private static void Rescue(GameEngine game, int card)
    {
        Answer(game, c => c.Parameters.GetValueOrDefault("response") == "peach" && c.Cards.SequenceEqual([card]));
        AtPlay(game, Owner);
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static int Draws(GameEngine game, int start) => game.CardMovements.Skip(start).Count(m =>
        m.From == CardLocation.DrawPile && m.To == CardLocation.Hand(Owner));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand,
        int nextHp = 8, int lastHp = 8)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, nextHp, lastHp));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int nextHp, int lastHp, int draw = 0) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-cao-jin-yu", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Generals[1], "前锋", "", "standard:none", "qun", nextHp));
            builder.AddGeneral(new(Generals[2], "中军", "", "standard:none", "qun", 8));
            builder.AddGeneral(new(Generals[3], "后卫", "", "standard:none", "qun", lastHp));
            const string deck = "fixture:ol-cao-jin-yu-deck";
            builder.AddDeck(new(deck, "曹金玉实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "曹金玉", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
