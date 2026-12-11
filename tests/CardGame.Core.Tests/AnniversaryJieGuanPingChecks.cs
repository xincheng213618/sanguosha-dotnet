using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieGuanPingChecks
{
    private const string General = "card:anniversary-jie-guan-ping", Classic = "classic:guan-ping";
    private const string Longyin = "card:anniversary-jie-longyin", ClassicLongyin = "classic:longyin";
    private const string Jiezhong = "card:anniversary-jie-jiezhong";
    private const string Mode = "identity:anniversary-jie-guan-ping", Deck = "fixture:anniversary-jie-guan-ping-deck";
    private const int Owner = 0, Actor = 1, Target = 2;
    private static readonly string[] Peers = ["fixture:longyin-actor", "fixture:longyin-target", "fixture:longyin-last"];

    internal static void LongyinRestoresOnlySpentJiezhongFromMatchingNativePaymentCold()
    {
        var stock = Enumerable.Range(0, 36).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, General);
        var (sameRank, otherRank) = (View(probe, Owner).Hand[0].Id, View(probe, Owner).Hand[1].Id);
        var (blackSlash, redSlash) = (View(probe, Actor).Hand[0].Id, View(probe, Actor).Hand[1].Id);
        stock[sameRank - 1] = new("standard:dodge", Suit.Club, 6);
        stock[otherRank - 1] = new("standard:dodge", Suit.Club, 9);
        stock[blackSlash - 1] = new("standard:slash", Suit.Spade, 6);
        stock[redSlash - 1] = new("standard:slash", Suit.Heart, 6);

        var (game, registry) = Start(stock, General);
        Require(registry.Generals[General] is { BaseHp: 4, FactionId: "shu" } definition &&
            definition.SkillIds.SequenceEqual([Longyin, Jiezhong]), "The fixture selects the exact four-HP Jie Guan Ping edition.");
        var unused = Cold(game, registry);
        ClaimJiezhong(game, uses: 1);
        EndOwnerAndReachActor(game);

        var before = View(game, Owner).HandCount;
        game = PayLongyin(game, registry, Longyin, blackSlash, otherRank, expectedRefunds: 1);
        Require(View(game, Owner).HandCount == before - 1 && View(game, Owner).HandCount < View(game, Owner).MaxHp &&
            game.GetLegalActions(Actor).Any(action => action.Kind == LegalActionKind.Slash && action.CardId == redSlash) &&
            !Facts<LimitedSkillTriggerUsageRestoredEvent>(game).Any(),
            "The different-rank, black Slash discards once and refunds the actual Slash debit without drawing.");

        var differentRankOnly = Cold(game, registry);
        ReachNextOwnerPlay(differentRankOnly);
        Require(IsPlay(P(differentRankOnly)!, Owner) && Uses(differentRankOnly) == 1,
            "A different-rank payment cannot restore a spent Jiezhong even when the next actual Play begins below max HP in hand.");

        game = PayLongyin(game, registry, Longyin, redSlash, sameRank, expectedRefunds: 2);
        Require(View(game, Owner).HandCount == before - 1 && Uses(game) == 1 &&
            Facts<LimitedSkillTriggerUsageRestoredEvent>(game).Single() is
                { OwnerSeat: Owner, SkillId: Jiezhong, DiscardedCardId: var paidCard, CardActionId: var restoredAction } &&
            paidCard == sameRank && restoredAction == Facts<CardUseDebitRefundedEvent>(game).Last().Debit.CardActionId,
            "The matching red Slash independently draws one and restores readiness without immediately consuming Jiezhong again.");
        ReachNextOwnerPlay(game);
        game = Cold(game, registry);
        ClaimJiezhong(game, uses: 2);
        _ = Cold(game, registry);

        Skip(unused);
        Reach(unused, prompt => IsPlay(prompt, Owner));
        EndOwnerAndReachActor(unused);
        unused = PayLongyin(unused, registry, Longyin, blackSlash, sameRank, expectedRefunds: 1);
        Require(!Facts<LimitedSkillTriggerUsageRestoredEvent>(unused).Any(), "A matching payment cannot restore an unused charge.");
        ReachNextOwnerPlay(unused);
        ClaimJiezhong(unused, uses: 1);

        var (ordinary, classicRegistry) = Start(stock, Classic);
        Require(IsPlay(P(ordinary)!, Owner) && classicRegistry.Generals[Classic].SkillIds.SequenceEqual([ClassicLongyin]),
            "Ordinary Guan Ping keeps the original skill and cannot invoke Jiezhong at his own Play start.");
        EndOwnerAndReachActor(ordinary);
        ordinary = PayLongyin(ordinary, classicRegistry, ClassicLongyin, blackSlash, sameRank, expectedRefunds: 1);
        var ordinaryHand = View(ordinary, Owner).HandCount;
        ordinary = PayLongyin(ordinary, classicRegistry, ClassicLongyin, redSlash, otherRank, expectedRefunds: 2);
        Require(View(ordinary, Owner).HandCount == ordinaryHand, "Ordinary Longyin still draws one after its actual red Slash payment.");
        ReachNextOwnerPlay(ordinary);
        Require(IsPlay(P(ordinary)!, Owner) && Uses(ordinary) == 0 && !Facts<LimitedSkillTriggerUsageRestoredEvent>(ordinary).Any(),
            "Ordinary Longyin still refunds Slash without offering the edition's limited skill.");
    }

    private static void ClaimJiezhong(GameEngine game, int uses)
    {
        var before = View(game, Owner);
        Require(P(game) is { PlayerSeat: Owner } pending && IsJiezhong(pending) &&
            game.ResolutionStack.OfType<PlayPhaseStartingBoundaryFrame>().Single().OwnerSeat == Owner &&
            before.HandCount < before.MaxHp && Uses(game) == uses - 1,
            "Only the owner's actual Play start offers the ready limited skill while hand size is below max HP.");
        Activate(game);
        Reach(game, prompt => IsPlay(prompt, Owner));
        Require(View(game, Owner).HandCount == before.MaxHp && Uses(game) == uses &&
            Facts<CardsDrawnEvent>(game).Last() is { PlayerSeat: Owner } draw && draw.Count == before.MaxHp - before.HandCount,
            "Invoking Jiezhong consumes one game use and draws exactly to max HP.");
    }

    private static GameEngine PayLongyin(GameEngine game, ContentRegistry registry, string skill, int slash, int material, int expectedRefunds)
    {
        var action = game.GetLegalActions(Actor).Single(candidate => candidate is { Kind: LegalActionKind.Slash } &&
            candidate.CardId == slash && candidate.TargetSeats.SequenceEqual([Target]));
        Accept(game, new PlayCardCommand(Actor, slash, action.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner } && prompt.SkillPrompt?.SkillId == skill && HasAction(prompt, "activate"));
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner } && prompt.SkillPrompt?.SkillId == skill &&
            HasAction(prompt, "select-and-move-owned-card"));
        var original = game.ResolutionStack.OfType<ProgramCardTriggerWindowFrame>().Select(window => window.Action)
            .Single(accepted => accepted.ActorSeat == Actor && accepted.PhysicalCards.Any(card => card.CardId == slash));
        var chosen = P(game)!.Choices.Single(choice => choice.Cards.SequenceEqual([material]));
        game = Cold(game, registry);
        Answer(game, choice => choice.Id == chosen.Id && choice.Cards.SequenceEqual([material]));
        Reach(game, prompt => IsPlay(prompt, Actor) || prompt is { PlayerSeat: Target, Kind: DecisionKind.RespondDodge });
        if (P(game) is { Kind: DecisionKind.RespondDodge })
        {
            Answer(game, choice => choice.Cards.Count == 0);
            Reach(game, prompt => IsPlay(prompt, Actor));
        }
        var refunds = Facts<CardUseDebitRefundedEvent>(game).ToArray();
        Require(game.CardMovements.Count(move => move.CardId == material && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == $"skill-program.{skill}.SelectAndMoveOwnedCard") == 1 &&
            refunds.Length == expectedRefunds && refunds.Last().Debit is { ActorSeat: Actor, Query: SkillRuleQuery.SlashLimit } debit &&
            debit.CardActionId == original.ActionId,
            "The restored prompt consumes only the selected physical hand material and refunds the original Slash use once.");
        return game;
    }

    private static void EndOwnerAndReachActor(GameEngine game)
    {
        EndPlay(game, Owner);
        Reach(game, prompt => IsJiezhong(prompt) || IsPlay(prompt, Actor));
        Require(IsPlay(P(game)!, Actor), "Jiezhong is never offered at the next actor's actual Play start.");
    }

    private static void ReachNextOwnerPlay(GameEngine game)
    {
        for (var seat = Actor; seat < game.PlayerCount; seat++)
        {
            var current = seat;
            Reach(game, prompt => IsPlay(prompt, current));
            EndPlay(game, current);
        }
        Reach(game, prompt => IsJiezhong(prompt) || IsPlay(prompt, Owner));
    }

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsJiezhong(PendingDecision prompt) => prompt.SkillPrompt?.SkillId == Jiezhong && HasAction(prompt, "activate");
    private static bool HasAction(PendingDecision prompt, string action) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static int Uses(GameEngine game) => Facts<SkillUsageConsumedEvent>(game).Count(usage =>
        usage.SkillId == Jiezhong && usage.Scope == SkillUsageScope.Game && usage.SkillOwnerSeat == Owner);

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "The exact accepted commands restore the same material movements and all four views.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, string general)
    {
        string[] generals = [general, .. Peers];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, generals));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < generals.Length; seat++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat == seat);
            Accept(game, new SelectGeneralCommand(seat, generals[seat], game.Revision, P(game)!.PromptId));
        }
        Reach(game, prompt => IsJiezhong(prompt) || IsPlay(prompt, Owner));
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, string[] generals) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-guan-ping", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, generals[0]);
            foreach (var general in Peers)
                builder.AddGeneral(new(general, general, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "固定牌堆", 2, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界关平回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }
}
