using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobilePeiXiuChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-pei-xiu." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["optional"] = true);
        Reject(0, skill => skill["triggers"]![0]!["includeResponseUses"] = false);
        Reject(0, skill => skill["triggers"]![0]!["condition"]!["kind"] = "cardActionMatchesPreviousActualUse");
        Reject(1, skill => skill["activations"]![0]!["minCards"] = 1);
        Reject(1, skill => skill["activations"]![0]!["maxCards"] = 2);
        Reject(1, skill => skill["activations"]![0]!["effects"]!.AsArray().RemoveAt(0));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile Pei Xiu binding accepted for skill {index}.");
        }
    }

    private static int Draws(GameEngine game) => game.Events.Count(e => e.Payload is ProgramDrawCompletedEvent
        { RecipientSeat: Owner, RequestedCount: 1, ActualDrawCount: 1 });
    private static int Debits(GameEngine game) => game.Events.Count(e => e.Payload is CardUseDebitRecordedEvent);
    private static bool Offered(GameEngine game, int id, int target) =>
        game.GetLegalActions(Owner).Any(a => a.CardId == id && a.TargetSeats.SequenceEqual([target]));

    private static void Strike(GameEngine game, int card)
    {
        Play(game, Owner, card, 1);
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge }, "Slash reaches its original target.");
        Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, Owner);
    }

    internal static void Xingtu()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 8);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:defensive_horse", Suit.Heart, 3);
        stock[hand[1] - 1] = new("standard:slash", Suit.Spade, 6);
        stock[hand[2] - 1] = new("standard:slash", Suit.Club, 5);
        stock[hand[3] - 1] = new("standard:slash", Suit.Heart, 6);
        stock[hand[4] - 1] = new("standard:fire_slash", Suit.Diamond, 10);
        stock[hand[5] - 1] = new("standard:slash", Suit.Spade, 10);
        stock[hand[6] - 1] = new("standard:offensive_horse", Suit.Spade, 5);
        stock[hand[7] - 1] = new("standard:crossbow", Suit.Heart, 1);
        var (game, registry) = Opening(stock, 8);
        var top = Pile(game).Take(3).ToArray();
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        Strike(game, hand[1]);
        Require(Debits(game) == 0 && Draws(game) == 0 && Offered(game, hand[2], 1),
            "The initial equipment draws nothing and the multiple of three preserves the normal quota.");
        Strike(game, hand[2]);
        Require(Debits(game) == 1 && !Offered(game, hand[3], 1) && Offered(game, hand[4], 1) &&
            !Offered(game, hand[4], 2), "After a counted five only its multiples bypass quota, without extending range.");
        var revision = game.Revision;
        Require(!game.Submit(new PlayCardCommand(Owner, hand[3], [1], revision, P(game)!.PromptId)).Accepted &&
            game.Revision == revision, "A submitted nonmultiple cannot borrow another material's allowance.");
        game = Cold(game, registry);
        Strike(game, hand[4]);
        Strike(game, hand[5]);
        Require(Debits(game) == 1 && Draws(game) == 1 && Hand(game, Owner).Contains(top[0]),
            "Equal ranks both waive the debit and draw exactly one.");
        foreach (var id in hand.Skip(6))
        {
            Play(game, Owner, id);
            AtPlay(game, Owner);
        }
        Require(Draws(game) == 3 && top.All(Hand(game, Owner).Contains),
            "Successive divisors ten, five and one have no two-draw cap.");
        ReplayAll(game, registry);
    }

    private const string Spear = "classic:zhangba-serpent-spear";

    internal static void CombinedRank()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, 6);
        var h = Hand(probe, Owner);
        stock[h[0] - 1] = new(Spear, Suit.Spade, 7);
        stock[h[1] - 1] = new("standard:slash", Suit.Spade, 3);
        stock[h[2] - 1] = new("standard:dodge", Suit.Heart, 2);
        stock[h[3] - 1] = new("standard:dodge", Suit.Club, 4);
        stock[h[4] - 1] = new("standard:dodge", Suit.Diamond, 5);
        stock[h[5] - 1] = new("standard:defensive_horse", Suit.Heart, 3);
        var (game, registry) = Opening(stock, 6);
        Play(game, Owner, h[0]);
        AtPlay(game, Owner);
        Strike(game, h[1]);
        var groups = game.GetLegalActions(Owner).Single(a => a.EquipmentKind == CardKind.ZhangbaSerpentSpear)
            .SelectableCardGroupTargets!.Where(g => g.TargetSeat == 1).ToArray();
        int[] paid = [h[2], h[3]], invalid = [h[2], h[4]];
        Require(groups.Any(g => g.CardIds.ToHashSet().SetEquals(paid)) &&
            groups.All(g => !g.CardIds.ToHashSet().SetEquals(invalid)),
            "The formal spear compares the combined rank of each actual pair with three.");
        var revision = game.Revision;
        Require(!game.Submit(new UseEquipmentEffectCommand(Owner, CardKind.ZhangbaSerpentSpear, invalid, [1],
            revision, P(game)!.PromptId)).Accepted && game.Revision == revision, "Two plus five cannot pay for six.");
        Accept(game, new UseEquipmentEffectCommand(Owner, CardKind.ZhangbaSerpentSpear, paid, [1],
            game.Revision, P(game)!.PromptId));
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondDodge } && Debits(game) == 1 &&
            game.ResolutionStack.OfType<CardUseFrame>().Single().Action?.EffectiveRank == 6,
            "The paid two-card use freezes rank six and leaves the one earlier debit intact.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, Owner);
        Play(game, Owner, h[5]);
        AtPlay(game, Owner);
        Require(Draws(game) == 1, "Three divides the combined six and neither individual payment.");
        ReplayAll(game, registry);
    }

    internal static void Responses()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var other = Hand(probe, 1);
        stock[hand[0] - 1] = new("standard:offensive_horse", Suit.Spade, 12);
        stock[hand[1] - 1] = new("standard:slash", Suit.Club, 5);
        stock[hand[2] - 1] = new("standard:dodge", Suit.Heart, 6);
        stock[hand[3] - 1] = new("standard:defensive_horse", Suit.Diamond, 4);
        var gained = Pile(probe)[0];
        stock[gained - 1] = new("standard:crossbow", Suit.Club, 2);
        stock[other[0] - 1] = new("standard:duel", Suit.Club, 7);
        stock[other[1] - 1] = new("standard:slash", Suit.Spade, 8);
        stock[other[2] - 1] = new("standard:slash", Suit.Diamond, 11);
        var (game, registry) = Opening(stock);
        var startingHp = View(game, Owner).Hp;
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, other[0], Owner);
        Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.RespondSlash }, "Duel asks for a played Slash.");
        Answer(game, choice => choice.Cards.SequenceEqual([hand[1]]));
        Require(Next(game) is { PlayerSeat: 1, Kind: DecisionKind.RespondSlash }, "The original challenger may pass.");
        Answer(game, choice => choice.Cards.Count == 0);
        AtPlay(game, 1);
        Require(Draws(game) == 0, "Playing a card for Duel does not trigger Xingtu.");
        Play(game, 1, other[1], Owner);
        Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.RespondDodge }, "A Slash defense is a genuine use.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([hand[2]]));
        AtPlay(game, 1);
        Require(Draws(game) == 1 && View(game, Owner).Hp == startingHp,
            "The six compares with the previous turn's twelve, skipping the played-out five.");
        for (var seat = 1; seat < 4; ++seat)
        {
            End(game, seat);
            AtPlay(game, (seat + 1) % 4);
        }
        Play(game, Owner, hand[3]);
        AtPlay(game, Owner);
        Require(Draws(game) == 1 && Hand(game, Owner).Contains(gained),
            "Four divides twelve but not the more recent six played in defense.");
        Play(game, Owner, gained);
        AtPlay(game, Owner);
        Require(Draws(game) == 2, "The newly acquired two divides four.");
        ReplayAll(game, registry);
        Counterspell();
    }

    private static void Counterspell()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        var trick = Hand(probe, 1)[0];
        stock[hand[0] - 1] = new("standard:crossbow", Suit.Spade, 10);
        stock[hand[1] - 1] = new("standard:nullification", Suit.Club, 5);
        stock[trick - 1] = new("standard:draw_two", Suit.Heart, 6);
        var (game, registry) = Opening(stock);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        var next = Pile(game)[0];
        Play(game, 1, trick);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: Owner },
            "The counterspell is offered to its real user.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([hand[1]]));
        AtPlay(game, 1);
        Require(Draws(game) == 1 && Hand(game, Owner).Contains(next) && Hand(game, 1).Length == 3,
            "The targetless counterspell draws once for five dividing ten, then cancels the trick.");
        ReplayAll(game, registry);
    }

    internal static void Wine()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var hand = Hand(probe, Owner);
        stock[hand[0] - 1] = new("standard:alcohol", Suit.Spade, 2);
        stock[hand[1] - 1] = new("standard:slash", Suit.Club, 3);
        stock[hand[2] - 1] = new("standard:alcohol", Suit.Heart, 6);
        stock[hand[3] - 1] = new("standard:alcohol", Suit.Diamond, 5);
        var (game, registry) = Opening(stock);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        Require(!game.GetLegalActions(Owner).Any(a => a.CardId == hand[2]), "An unused Wine effect still blocks stacking.");
        Strike(game, hand[1]);
        Require(game.GetLegalActions(Owner).Where(a => a.Kind == LegalActionKind.Alcohol).Select(a => a.CardId)
            .SequenceEqual([hand[2]]), "Only the six can bypass the spent Wine quota after a three.");
        Play(game, Owner, hand[2]);
        AtPlay(game, Owner);
        Require(Draws(game) == 0, "A multiple that is not a divisor does not draw.");
        ReplayAll(game, registry);

        stock[hand[0] - 1] = new("standard:defensive_horse", Suit.Heart, 2);
        (game, registry) = Opening(stock);
        Play(game, Owner, hand[0]);
        AtPlay(game, Owner);
        Play(game, Owner, hand[2]);
        AtPlay(game, Owner);
        Strike(game, hand[1]);
        Require(game.GetLegalActions(Owner).Any(a => a.CardId == hand[3] && a.Kind == LegalActionKind.Alcohol),
            "An exempt six before the counted three preserves the ordinary Wine allowance for five.");
        Play(game, Owner, hand[3]);
        AtPlay(game, Owner);
        ReplayAll(game, registry);
    }
}
