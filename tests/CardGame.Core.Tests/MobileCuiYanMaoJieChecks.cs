using CardGame.Content.Standard;
using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;

internal static partial class MobileCuiYanMaoJieChecks
{
    private const int Owner = 0;
    private const string Hero = "mobile:cui-yan-mao-jie", ZhengbiSkill = "mobile:zhengbi",
        FengyingSkill = "mobile:fengying", Mode = "identity:classic-cui-yan-mao-jie";
    private static readonly string[] Generals = [Hero, "fixture:zhengbi-next", "fixture:zhengbi-peer", "fixture:zhengbi-last"];

    internal static void Zhengbi()
    {
        var (game, registry) = Opening(Stock(), skipZhengbi: false);
        Require(registry.Generals[Hero] is { FactionId: "wei", Gender: GeneralGender.Male, BaseHp: 3 } hero &&
            hero.SkillIds.SequenceEqual([ZhengbiSkill, FengyingSkill]), "The mobile pair has the two identity skills.");
        var original = Hand(game, Owner);
        var other = Hand(game, 1);
        ChooseRecipients(game, 1);
        var count = Next(game);
        Require(count.PlayerSeat == 1 && count.Choices.All(c => ZhengbiAction(c) == "zhengbi-count") &&
            count.Choices.Select(c => c.Parameters["amount"]).Order().SequenceEqual(["1", "2", "3"]),
            "The initial cap is one recipient. Only that recipient chooses how many cards to exchange.");
        var revision = game.Revision;
        Require(!game.Submit(new AnswerPromptCommand(Owner, count.PromptId, count.Choices[0].Id, revision)).Accepted &&
            game.Revision == revision, "The initiator cannot answer the recipient's quantity prompt.");
        game = Cold(game, registry);
        ExchangeHand(game, 1, 3);
        AtPlay(game, Owner);
        Require(Hand(game, Owner).Order().SequenceEqual(other.Order()) &&
            Hand(game, 1).Order().SequenceEqual(original.Order()),
            "An exchange of three swaps the two hands and cannot reopen selection in this preparation.");
        NextPreparation(game);

        var partial = Cold(game, registry);
        ChooseRecipients(partial, 2);
        Require(Next(partial).Choices.Any(c => ZhengbiAction(c) == "zhengbi-finish"),
            "The next preparation allows stopping after just one of two recipients.");
        Answer(partial, c => ZhengbiAction(c) == "zhengbi-finish");
        ExchangeHand(partial, 2, 2);
        AtPlay(partial, Owner);
        ReplayAll(partial, registry);

        ChooseRecipients(game, 1, 2);
        ExchangeHand(game, 1, 3);
        game = Cold(game, registry);
        ExchangeHand(game, 2, 1);
        AtPlay(game, Owner);
        NextPreparation(game);
        ChooseRecipients(game, 1, 2);
        Require(Next(game).PlayerSeat == 1, "The first recipient choosing three again cannot raise the cap to three.");
        ExchangeHand(game, 1, 1);
        ExchangeHand(game, 2, 3);
        AtPlay(game, Owner);
        NextPreparation(game);
        ChooseRecipients(game, 1, 2, 3);
        foreach (var recipient in new[] { 1, 2, 3 }) ExchangeHand(game, recipient, 1);
        AtPlay(game, Owner);
        Require(Enumerable.Range(0, 4).All(s => Hand(game, s).Length == 3),
            "A different recipient's first three unlocks all three seats on the following turn, preserving each hand size.");
        ReplayAll(game, registry);
        MixedRegions();
    }

    private static void MixedRegions()
    {
        var stock = Stock();
        var (probe, _) = Opening(stock);
        var own = Hand(probe, Owner);
        var target = Hand(probe, 1);
        var delayed = Hand(probe, 2)[0];
        stock[own[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[target[0] - 1] = new("standard:offensive_horse", Suit.Diamond, 5);
        stock[delayed - 1] = new("standard:indulgence", Suit.Heart, 6);
        var (game, registry) = Opening(stock);
        Play(game, Owner, own[0]);
        AtPlay(game, Owner);
        End(game, Owner);
        AtPlay(game, 1);
        Play(game, 1, target[0]);
        AtPlay(game, 1);
        End(game, 1);
        AtPlay(game, 2);
        Play(game, 2, delayed, 1);
        AtPlay(game, 2);
        End(game, 2);
        AtPlay(game, 3);
        End(game, 3);
        ChooseRecipients(game, 1);
        ChooseAmount(game, 1, 3);
        var first = Next(game);
        Require(first.PlayerSeat == Owner && first.Choices.SelectMany(c => c.Cards).Order()
                .SequenceEqual(new[] { target[0], delayed }.Order()) &&
            first.Choices.Count(HiddenSlot) == 2 && !first.ValidCardIds.Intersect(target.Skip(1)).Any(),
            "Only equipment and judgment identities appear alongside the two anonymous hand slots.");
        Answer(game, c => c.Cards.SequenceEqual([target[0]]));
        var remaining = Next(game);
        Require(remaining.Choices.All(c => !c.Cards.Contains(target[0])) && View(game, 1).Equipment.Single().Id == target[0],
            "A drafted card stays in place and cannot be selected twice.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([delayed]));
        Next(game);
        Answer(game, HiddenSlot);
        var give = Next(game);
        Require(View(game, 1).Equipment.Count == 0 && View(game, 1).Judgment.Count == 0 &&
            Hand(game, Owner).Contains(delayed) && Hand(game, Owner).Contains(target[0]) &&
            Hand(game, Owner).Intersect(target.Skip(1)).Count() == 1 && Hand(game, 1).Length == 1 &&
            give.Choices.Any(c => c.Cards.SequenceEqual([own[0]])),
            "The pair receives cards from all three areas before choosing the return, including its own equipment.");
        GiveBack(game, own[0]);
        GiveBack(game, own[1]);
        Next(game);
        Require(View(game, Owner).Equipment.Single().Id == own[0] && Hand(game, Owner).Contains(own[1]),
            "The entire return is issued together after its final choice.");
        game = Cold(game, registry);
        GiveBack(game, own[2]);
        AtPlay(game, Owner);
        Require(View(game, Owner).Equipment.Count == 0 && Hand(game, 1).Intersect(own).Count() == 3 &&
            game.CardMovements.Any(m => m.CardId == own[0] && m.From == CardLocation.Equipment(Owner) && m.To == CardLocation.Hand(1)) &&
            game.CardMovements.Any(m => m.CardId == delayed && m.From == CardLocation.Judgment(1) && m.To == CardLocation.Hand(Owner)),
            "The equipment returns to the other hand and the delayed trick leaves its judgment zone.");
        ReplayAll(game, registry);
    }

    internal static void Ai()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 80).ToArray();
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, 4, 2, [3, 3, 3]));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = -1, HumanRole = null, ModeId = Mode,
            AiPolicyVersion = AiDecisionPolicy.CurrentVersion, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, registry);
        var result = game.Submit(new StartGameCommand(game.Revision));
        var owner = game.State.Players.Single(p => p.GeneralId == Hero).Seat;
        Require(result.Accepted && result.Status == EngineStatus.Completed && game.State.Winner != Winner.None &&
            game.Events.Any(e => e.Payload is ProgramBindingResolvedEvent { SkillId: ZhengbiSkill, Activated: true, Completed: true }) &&
            game.CardMovements.Any(m => m.From.Zone == CardZoneKind.Hand && m.From != CardLocation.Hand(owner) &&
                m.To == CardLocation.Hand(owner)) &&
            game.Events.Count(e => e.Payload is ProgramSkillResolvedEvent
                { SkillId: FengyingSkill, ActivationId: "summon", Completed: true }) == 1 &&
            game.Events.Any(e => e.Payload is ProgramViewAsConvertedEvent { SkillId: FengyingSkill,
                BindingId: "summon", OutputKind: CardKind.DrawTwo, IsUse: true, PhysicalCardIds.Count: 1 }),
            "Four AIs exchange cards and resolve the limited skill with real converted hand cards.");
        game = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(replay.State.Winner == game.State.Winner, "The full AI replay preserves the winning side.");
        Same(game, replay);
    }

    private static void NextPreparation(GameEngine game)
    {
        for (var seat = 0; seat < 4; ++seat)
        {
            AtPlay(game, seat);
            End(game, seat);
        }
    }

    private static void ChooseRecipients(GameEngine game, params int[] seats)
    {
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: ZhengbiSkill },
            "Zhengbi is optional during the pair's preparation.");
        Activate(game);
        for (var i = 0; i < seats.Length; ++i)
        {
            var choices = Next(game).Choices;
            Require(choices.Where(c => ZhengbiAction(c) == "zhengbi-target").Select(c => c.Targets.Single()).Order()
                .SequenceEqual(Enumerable.Range(1, 3).Except(seats.Take(i))),
                "The pair can select each eligible other seat only once during a preparation.");
            Answer(game, c => ZhengbiAction(c) == "zhengbi-target" && c.Targets.SequenceEqual([seats[i]]));
        }
    }

    private static void ChooseAmount(GameEngine game, int seat, int count)
    {
        Require(Next(game).PlayerSeat == seat, $"Seat {seat} chooses the exchange size.");
        Answer(game, c => ZhengbiAction(c) == "zhengbi-count" && c.Parameters["amount"] == count.ToString());
    }

    private static void ExchangeHand(GameEngine game, int seat, int count)
    {
        var own = Hand(game, Owner);
        var other = Hand(game, seat);
        ChooseAmount(game, seat, count);
        for (var i = 0; i < count; ++i)
        {
            var prompt = Next(game);
            Require(prompt.PlayerSeat == Owner && prompt.Choices.Count == other.Length - i &&
                prompt.Choices.All(HiddenSlot) && !prompt.ValidCardIds.Intersect(other).Any() &&
                Hand(game, seat).Length == other.Length, "Hand selection hides identities and drafts without moving cards.");
            Answer(game, HiddenSlot);
        }
        var give = Next(game);
        Require(give is { PlayerSeat: Owner, IsPrivate: true } &&
            Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null) &&
            Hand(game, Owner).Intersect(other).Count() == count && Hand(game, seat).Length == other.Length - count,
            "Only the pair sees the return options after the entire incoming batch.");
        foreach (var card in own.Take(count)) GiveBack(game, card);
        Next(game);
        Require(Hand(game, seat).Intersect(own).Count() == count && Hand(game, Owner).Length == own.Length &&
            Hand(game, seat).Length == other.Length, "The return batch matches the actual exchange size.");
    }

    private static void GiveBack(GameEngine game, int id)
    {
        Next(game);
        Answer(game, c => ZhengbiAction(c) == "zhengbi-give" && c.Cards.SequenceEqual([id]));
    }

    private static bool HiddenSlot(PromptChoice choice) => ZhengbiAction(choice) == "zhengbi-take" &&
        choice.Cards.Count == 0 && choice.Parameters.GetValueOrDefault("source-zone") == "Hand" &&
        int.TryParse(choice.Parameters.GetValueOrDefault("slot-index"), out _);
    private static string? ZhengbiAction(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static void SkipZhengbi(GameEngine game)
    {
        if (Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: ZhengbiSkill }) Skip(game);
        AtPlay(game, Owner);
    }

    private static void End(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        Same(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    private static ContentDeckPhysicalCard[] Stock() =>
        Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 64).ToArray();
    private static (GameEngine Game, ContentRegistry Registry) Opening(ContentDeckPhysicalCard[] stock, int hand = 3,
        int draw = 0, int[]? peerHp = null, bool skipZhengbi = true, bool lianying = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, hand, draw, peerHp ?? [4, 4, 4], lianying));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        if (skipZhengbi) SkipZhengbi(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int hand, int draw, int[] peerHp, bool lianying = false) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-cui-yan-mao-jie", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, lianying ? [Hero, "classic:lu-xun"] : [Hero]);
            for (var seat = 1; seat <= 3; ++seat)
                builder.AddGeneral(new(Generals[seat], Generals[seat], "",
                    lianying && seat == 1 ? "classic:lianying" : "standard:none", "qun", peerHp[seat - 1]));
            const string deck = "fixture:mobile-cui-yan-mao-jie-deck";
            builder.AddDeck(new(deck, "崔琰毛玠实牌", hand, draw, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "崔琰毛玠", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
