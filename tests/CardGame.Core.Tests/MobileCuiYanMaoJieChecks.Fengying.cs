using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileCuiYanMaoJieChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-cui-yan-mao-jie." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["optional"] = false);
        Reject(1, skill => skill["activations"]![0]!["targetKind"] = "otherLiving");
        Reject(1, skill => skill["activations"]![0]!["usesPerGame"] = 2);

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile pair binding accepted for skill {index}.");
        }
    }

    private static UseProgramSkillCommand Summon(GameEngine game, params int[] targets) =>
        new(Owner, FengyingSkill, "summon", [], targets, game.Revision, P(game)!.PromptId);

    private static int ConvertHand(GameEngine game, int actor, int recipient)
    {
        var prompt = Next(game);
        var hand = Hand(game, actor);
        Require(prompt is { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: FengyingSkill } &&
            prompt.PlayerSeat == actor && prompt.TargetSeat == recipient &&
            Enumerable.Range(0, 4).Where(s => s != actor).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            prompt.Choices.All(c => ZhengbiAction(c) == "fengying-use" && c.Targets.Count == 0) &&
            prompt.Choices.Select(c => c.Cards.Single()).Order().SequenceEqual(hand.Order()),
            $"Only seat {actor} may see and pay one of its current hand cards for seat {recipient}.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(recipient, prompt.PromptId, prompt.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "A beneficiary cannot commit someone else's material.");
        Answer(game, c => c.Cards.SequenceEqual([hand[0]]));
        return hand[0];
    }

    internal static void Fengying()
    {
        var (game, registry) = Opening(Stock());
        var top = Pile(game).Take(4).ToArray();
        var hands = Enumerable.Range(0, 4).Select(s => Hand(game, s)).ToArray();
        var revision = game.Revision;
        Require(!game.Submit(Summon(game)).Accepted && !game.Submit(Summon(game, 1, 2)).Accepted &&
            game.Revision == revision, "One beneficiary is required.");
        Accept(game, Summon(game, 1));
        var first = ConvertHand(game, Owner, 1);
        Require(Next(game).PlayerSeat == 2 && Hand(game, 1).Order().SequenceEqual(hands[1].Concat(top.Take(2)).Order()),
            "Seat 1 receives the first two cards before seat 2 is asked.");
        game = Cold(game, registry);
        var second = ConvertHand(game, 2, 1);
        AtPlay(game, Owner);
        Require(Hand(game, 1).Order().SequenceEqual(hands[1].Concat(top).Order()) &&
            Hand(game, 0).SequenceEqual(hands[0].Except([first])) && Hand(game, 2).SequenceEqual(hands[2].Except([second])) &&
            Hand(game, 3).SequenceEqual(hands[3]), "Only the two seats in the beneficiary's attack range pay.");
        var conversions = game.Events.Select(e => e.Payload).OfType<ProgramViewAsConvertedEvent>()
            .Where(e => e.SkillId == FengyingSkill).ToArray();
        Require(conversions.Select(c => c.OwnerSeat).SequenceEqual([Owner, 2]) &&
            conversions.Select(c => c.PhysicalCardIds.Single()).SequenceEqual([first, second]) &&
            conversions.All(c => c.IsUse && c.OutputKind == CardKind.DrawTwo && c.TargetSeats.SequenceEqual([1])),
            "Each use records its own payer, material and beneficiary.");
        Require(game.Events.Count(e => e.Payload is ProgramExtraTurnPendedEvent
                { SkillId: FengyingSkill, Seat: Owner }) == 1 && !game.Submit(Summon(game, Owner)).Accepted,
            "A tie for highest max HP gives one extra turn to the pair, without a second activation.");
        End(game, Owner);
        SkipZhengbi(game);
        Require(!game.Submit(Summon(game, 1)).Accepted, "The extra turn cannot reset the limited skill.");
        End(game, Owner);
        AtPlay(game, 1);
        ReplayAll(game, registry);
        ExpandedRange();
    }

    private static void ExpandedRange()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 1);
        var mount = Hand(probe, Owner).Single();
        var equipment = Hand(probe, 1).Single();
        stock[mount - 1] = new("standard:offensive_horse", Suit.Diamond, 5);
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Opening(stock, hand: 1);
        Play(game, Owner, mount);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, equipment);
        for (var seat = 1; seat < 4; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
        SkipZhengbi(game);
        var top = Pile(game).Take(4).ToArray();
        Accept(game, Summon(game, Owner));
        ConvertHand(game, 2, Owner);
        ConvertHand(game, 3, Owner);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Order().SequenceEqual(top.Order()) && Hand(game, 1).Length == 0 &&
            View(game, 1).Equipment.Single().Id == equipment && View(game, Owner).Equipment.Single().Id == mount,
            "The recipient's mount includes the opposite seat. A user with only equipment pays nothing.");
        ReplayAll(game, registry);
    }

    internal static void FengyingResponses()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock, hand: 1);
        var counter = Hand(probe, 2).Single();
        stock[counter - 1] = new("standard:nullification", Suit.Spade, 11);
        var (game, registry) = Opening(stock, hand: 1, peerHp: [5, 4, 3], lianying: true);
        var start = Hand(game, Owner).Single();
        var top = Pile(game).Take(3).ToArray();
        Accept(game, Summon(game, Owner));
        var material = ConvertHand(game, 1, Owner);
        Require(Next(game) is { PlayerSeat: 1, SkillPrompt.SkillId: "classic:lianying" } && Hand(game, 1).Length == 0,
            "Paying the last card opens Lianying before the counterspell window.");
        game = Cold(game, registry);
        Activate(game);
        Require(Next(game) is { Kind: DecisionKind.Nullification, PlayerSeat: 2 } && Hand(game, 1).SequenceEqual([top[0]]),
            "Last-hand loss settles for the user before the first Draw Two can be countered.");
        game = Cold(game, registry);
        var action = game.ResolutionStack.OfType<CardUseFrame>().Single().Action;
        Require(action is { ActorSeat: 1, ProviderSeat: 1, EffectiveKind: CardKind.DrawTwo, TargetSeats: [Owner],
                ConversionChain: [{ SkillId: FengyingSkill, OwnerSeat: Owner }], PhysicalCards: [var paid] } &&
            paid.CardId == material && paid.From == CardLocation.Hand(1),
            "The committed use retains the actual payer, the recipient and the skill issuer across restore.");
        Answer(game, c => c.Cards.SequenceEqual([counter]));
        Require(Next(game).PlayerSeat == 3 && Hand(game, Owner).SequenceEqual([start]),
            "Countering one conversion does not cancel the remaining user.");
        ConvertHand(game, 3, Owner);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Order().SequenceEqual(new[] { start, top[1], top[2] }.Order()) &&
            Hand(game, 2).Length == 0 && Hand(game, 3).Length == 0 &&
            !game.Events.Any(e => e.Payload is ProgramExtraTurnPendedEvent { SkillId: FengyingSkill }),
            "Only the second trick draws, and a lower maximum HP grants no extra turn.");
        End(game, Owner);
        AtPlay(game, 1);
        ReplayAll(game, registry);
    }
}
