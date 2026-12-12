using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieLiuChenQinwangChecks
{
    private const string Hero = "card:anniversary-jie-liu-chen", Qinwang = "card:anniversary-jie-qinwang";
    private const string Zhanjue = "card:anniversary-jie-zhanjue", Collect = "collect-shu-slashes", Duel = "all-hand-duel";
    private const string Mode = "identity:classic-anniversary-jie-liu-chen", Deck = "fixture:qinwang-deck", Fire = "fixture:qinwang-fire-slash";
    private const int Lord = 0, First = 1, Wei = 2, Last = 3;
    private static readonly string[] Peers = ["fixture:qinwang-first", "fixture:qinwang-wei", "fixture:qinwang-last"];

    internal static void LordCollectsRewardsAndExcludesOnlyGiftsFromDuelCold()
    {
        var (game, registry) = Start();
        Require(registry.Generals[Hero] is { BaseHp: 4, FactionId: "shu", Gender: GeneralGender.Male } hero &&
            hero.SkillIds.SequenceEqual([Zhanjue, Qinwang]), "Jie Liu Chen owns his edition's Zhanjue and lord skill Qinwang.");
        var original = Hand(game, Lord);
        var first = View(game, First).Hand.Single(c => c.Kind == CardKind.FireSlash).Id;
        var last = View(game, Last).Hand.Single(c => c.Kind == CardKind.Slash).Id;
        var gifts = new[] { first, last }.Order().ToArray();
        Require(game.GetLegalActions(Lord).Any(IsRequest) && View(game, Lord).Hand.Any(c => c.Kind == CardKind.Slash) &&
            DuelCost(game).SequenceEqual(original),
            "Before Qinwang, even the lord's original Slash belongs to the all-hand Duel.");

        Accept(game, Request(game, Lord));
        Offer(game, First);
        Answer(game, c => c.Cards.SequenceEqual([first]));
        Offer(game, Last);
        Require(Hand(game, Lord).Contains(first) && !Hand(game, First).Contains(first) && Hand(game, First).Length == 2 &&
            Hand(game, Last).Contains(last), "The first gift is delivered before the last Shu player chooses. Wei is skipped.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.SequenceEqual([last]));
        Reward(game);
        Require(Hand(game, Lord).SequenceEqual(original.Concat(gifts).Order()) && Hand(game, First).Length == 2 &&
            Hand(game, Last).Length == 2 && game.CardMovements.Where(m => m.To == CardLocation.Hand(Lord) &&
                m.From.Zone == CardZoneKind.Hand).Select(m => m.CardId).SequenceEqual([first, last]),
            "Both actual Slashes reach the lord in seat order before either donor draws.");
        game = Cold(game, registry);
        Answer(game, c => Option(c) == "draw");
        Settle(game);
        Require(Hand(game, First).Length == 3 && Hand(game, Last).Length == 3 && Hand(game, Wei).Length == 3 &&
            Hand(game, Lord).Length == 5, "One decision rewards both donors exactly once and no other character.");
        RejectRequest(game, Lord);

        game = Cold(game, registry);
        Require(DuelCost(game).SequenceEqual(original) && gifts.All(id => game.GetLegalActions(Lord).Any(a =>
                a.Kind == LegalActionKind.Slash && a.CardId == id && a.ConversionSource is null)),
            "Only Zhanjue excludes the two gifts. The lord can still use either as an ordinary Slash.");
        var duel = new UseProgramSkillCommand(Lord, Zhanjue, Duel, original, [], game.Revision, P(game)!.PromptId);
        Reject(game, duel with { CardIds = Hand(game, Lord) });
        Reject(game, duel with { CardIds = original.Skip(1).Append(first).Order().ToArray() });
        Accept(game, duel);
        Require(Next(game) is { PlayerSeat: Lord, SkillPrompt.SkillId: Zhanjue } prompt &&
            prompt.ValidCardIds.Order().SequenceEqual(original) && Hand(game, Lord).Length == 5,
            "The Duel target prompt freezes the eligible hand without paying early.");
        game = Cold(game, registry);
        Answer(game, c => c.Targets.SequenceEqual([Wei]));
        Require(Next(game) is { PlayerSeat: Wei, Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel } &&
            game.Events.Select(e => e.Payload).OfType<ProgramViewAsConvertedEvent>().Single() is
                { SkillId: Zhanjue, BindingId: Duel, OutputKind: CardKind.Duel, IsUse: true } conversion &&
            conversion.PhysicalCardIds.Order().SequenceEqual(original) && Hand(game, Lord).SequenceEqual(gifts) &&
            game.CardMovements.Where(m => m.From == CardLocation.Hand(Lord) &&
                m.To == CardLocation.Processing && m.Reason == CardMoveReasons.Use).Select(m => m.CardId).Order().SequenceEqual(original),
            "The real Duel moves precisely the original hand into processing and leaves both gifts with Liu Chen.");
        game = Cold(game, registry);
        Answer(game, c => c.Cards.Count == 0);
        Settle(game);
        Require(View(game, Wei).Hp == 3 && Hand(game, Lord).Length == 3 && DuelCost(game).SequenceEqual(Hand(game, Lord).Except(gifts)),
            "The completed Duel grants the lord one new eligible card. Both gifts remain protected.");
        for (var seat = 0; seat < 4; seat++) End(game, seat);
        var nextHand = Hand(game, Lord);
        Require(gifts.All(id => nextHand.Contains(id)) && DuelCost(game).SequenceEqual(nextHand) &&
            game.GetLegalActions(Lord).Any(IsRequest), "Both kept Slashes rejoin next turn's Duel cost and Qinwang is available again.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    internal static void RefusalOptionalRewardAndLordRestriction()
    {
        var (game, registry) = Start();
        Accept(game, Request(game, Lord));
        Offer(game, First);
        Answer(game, c => c.Cards.Count == 0);
        Offer(game, Last);
        var gift = View(game, Last).Hand.Single(c => c.Kind == CardKind.Slash).Id;
        var none = Cold(game, registry);
        Answer(none, c => c.Cards.Count == 0);
        Settle(none);
        Require(Hand(none, Lord).Length == 3, "Two refusals return directly to Play without a reward prompt.");
        RejectRequest(none, Lord);

        Answer(game, c => c.Cards.SequenceEqual([gift]));
        Reward(game);
        var reward = Cold(game, registry);
        Answer(reward, c => Option(c) == "draw");
        Settle(reward);
        Require(Hand(reward, First).Length == 3 && Hand(reward, Last).Length == 3,
            "Declining to donate excludes that Shu character from the lord's reward.");
        Answer(game, c => Option(c) == "decline");
        Settle(game);
        Require(Hand(game, First).Length == 3 && Hand(game, Last).Length == 2 && Hand(game, Lord).Contains(gift) &&
            !DuelCost(game).Contains(gift), "Declining the reward leaves the actual transfer and its exclusion in force.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (nonLord, _) = Start(asLord: false);
        End(nonLord, Lord);
        Require(nonLord.GetLegalActions(First).Any(a => a.ProgramSkillId == Zhanjue), "The non-lord still has Zhanjue.");
        RejectRequest(nonLord, First);
    }

    internal static void GiftsAloneCannotPayForDuel()
    {
        var (game, registry) = Start(openingHand: 1);
        var slash = Hand(game, Lord).Single();
        Accept(game, new PlayCardCommand(Lord, slash, [First], game.Revision, P(game)!.PromptId));
        if (Next(game).Kind == DecisionKind.RespondDodge) Answer(game, choice => choice.Cards.Count == 0);
        Settle(game);
        Require(Hand(game, Lord).Length == 0, "The lord used his last card before collecting gifts.");
        Accept(game, Request(game, Lord));
        Offer(game, First);
        Answer(game, choice => choice.Cards.Count == 1);
        Offer(game, Last);
        Answer(game, choice => choice.Cards.Count == 0);
        Reward(game);
        Answer(game, choice => Option(choice) == "decline");
        Settle(game);
        game = Cold(game, registry);
        Require(Hand(game, Lord).Length == 1 && !game.GetLegalActions(Lord).Any(action => action.ProgramSkillId == Zhanjue),
            "A hand made entirely of protected gifts cannot issue an empty Duel.");
        var forged = new UseProgramSkillCommand(Lord, Zhanjue, Duel, [], [], game.Revision, P(game)!.PromptId);
        Reject(game, forged);
        Reject(game, forged with { CardIds = Hand(game, Lord) });
    }

    private static void Offer(GameEngine game, int seat)
    {
        var prompt = Next(game);
        var slashes = View(game, seat).Hand.Where(c => c.Kind is CardKind.Slash or CardKind.FireSlash).Select(c => c.Id).Order();
        Require(prompt.IsPrivate && prompt.PlayerSeat == seat && prompt.Choices.Count(c => c.Cards.Count == 0) == 1 &&
            prompt.Choices.All(c => c.Cards.Count <= 1) && prompt.Choices.SelectMany(c => c.Cards).Order().SequenceEqual(slashes) &&
            Enumerable.Range(0, 4).Where(other => other != seat).All(other => game.CreateSnapshot(other).PendingDecision is null),
            "Only the current Shu character sees a choice of exactly one physical Slash or a refusal.");
    }

    private static void Reward(GameEngine game) => Require(Next(game) is { PlayerSeat: Lord } reward &&
        reward.Choices.Select(Option).Order().SequenceEqual(["decline", "draw"]),
        "Once collection finishes, the lord alone may choose a single reward for all donors.");
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option");
    private static bool IsRequest(LegalAction action) => action is { ProgramSkillId: Qinwang, ProgramActivationId: Collect };
    private static UseProgramSkillCommand Request(GameEngine game, int seat) => new(seat, Qinwang, Collect, [], [], game.Revision, P(game)!.PromptId);
    private static void RejectRequest(GameEngine game, int seat)
    {
        Require(!game.GetLegalActions(seat).Any(IsRequest), "Qinwang is unavailable outside the lord's once-per-Play allowance.");
        Reject(game, Request(game, seat));
    }
    private static void Reject(GameEngine game, UseProgramSkillCommand command)
    {
        var view = SnapshotJson.Serialize(game.CreateSnapshot(command.ActorSeat));
        Require(!game.Submit(command).Accepted && SnapshotJson.Serialize(game.CreateSnapshot(command.ActorSeat)) == view,
            "An unavailable request or forged Duel material must leave the play prompt unchanged.");
    }
    private static int[] DuelCost(GameEngine game) => game.GetLegalActions(Lord)
        .Single(a => a is { ProgramSkillId: Zhanjue, ProgramActivationId: Duel }).SelectableCardIds.Order().ToArray();
    private static void End(GameEngine game, int seat)
    {
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
        Require(Next(game) is { Kind: DecisionKind.PlayCard } play && play.PlayerSeat == (seat + 1) % 4,
            "The next seat reaches its ordinary Play phase.");
    }
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int[] Hand(GameEngine game, int seat) => View(game, seat).Hand.Select(c => c.Id).Order().ToArray();
    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }
    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, 4).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve gifts, rewards, Duel payments and all four private views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(bool asLord = true, int openingHand = 3)
    {
        string[] generals = [Hero, .. Peers];
        if (!asLord) (generals[Lord], generals[First]) = (generals[First], generals[Lord]);
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 32).ToArray();
        var (probe, _) = Deal();
        for (var seat = 0; seat < 4; seat++) stock[Hand(probe, seat)[0] - 1] = new("standard:slash", Suit.Club, 8);
        stock[Hand(probe, First)[Math.Min(1, openingHand - 1)] - 1] = new(Fire, Suit.Heart, 4);
        return Deal();

        (GameEngine, ContentRegistry) Deal()
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(generals, stock, openingHand));
            var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Lord,
                HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
                UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
            Accept(game, new StartGameCommand());
            while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
                Accept(game, new SelectGeneralCommand(selection.PlayerSeat, generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Settle(game);
            return (game, registry);
        }
    }

    private sealed class Fixture(string[] generals, ContentDeckPhysicalCard[] stock, int openingHand) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-liu-chen", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddCard(new(Fire, "火杀", "基本牌", "勤王属性杀", LegacyKind: CardKind.FireSlash));
            foreach (var peer in Peers)
                builder.AddGeneral(new(peer, peer, "", "standard:none", peer == generals[Wei] ? "wei" : "shu", 4));
            builder.AddDeck(new(Deck, "勤王实体牌堆", openingHand, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "勤王主公场景", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
