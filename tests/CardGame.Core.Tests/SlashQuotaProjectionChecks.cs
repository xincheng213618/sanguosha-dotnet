using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Presentation;
using static BoundaryLiDianChecks;

internal static class SlashQuotaProjectionChecks
{
    internal static void PlayCountVisibilityAndGrants()
    {
        var game = StartBattle();
        Settle(game);
        var observer = game.CreateSnapshot(1);
        Require(observer.Players[0] is { SlashCount: 0, SlashLimit: 1, Hand.Count: 0 },
            "An ordinary public Play phase starts with one Slash and no visible private hand.");
        foreach (var player in observer.Players.Skip(1)) AssertAbsent(player);
        var start = game.Events.Select(e => e.Payload).OfType<TurnStartedEvent>().Last();
        Require(start.Counters is { SlashCount: null, SlashLimit: null } &&
                start.Counters.HandLimit == observer.Players[0].HandLimit,
            "At turn start only the hand counters are public.");
        Require(!JsonSerializer.SerializeToElement(start).TryGetProperty(nameof(start.Counters), out _),
            "Presentation totals must not change persisted journals.");

        var slash = game.CreateSnapshot(0).Players[0].Hand.First(c => c.Kind == CardKind.Slash);
        var attack = game.GetHumanLegalActions().First(a =>
            a.Kind == LegalActionKind.Slash && a.CardId == slash.Id && a.TargetSeats.Contains(1));
        Accept(game, new PlayCardCommand(0, attack.CardId!.Value, attack.TargetSeats, game.Revision, P(game)!.PromptId,
            attack.PlayedCardKind, attack.TargetCardId));
        Settle(game);
        Require(game.CreateSnapshot(0).Players[0] is { SlashCount: 1, SlashLimit: 1 } &&
                game.CreateSnapshot(1).Players[0] is { SlashCount: 1, SlashLimit: 1 },
            "Owner and observer see the same committed debit.");
        var after = game.CreateSnapshot(1);
        BattleCue AttackCue(IEnumerable<EventEnvelope> events) => BattleCueProjector.ProjectCardPlays(events, after)
            .Single(c => c is { Kind: BattleCueKind.Card, SourceSeat: 0, CardKind: CardKind.Slash });
        var play = AttackCue(game.Events);
        Require(play.Counters is { SlashCount: 1, SlashLimit: 1 } &&
                play.Counters.HandCount == observer.Players[0].HandCount - 1 &&
                play.Counters.HandLimit == observer.Players[0].HandLimit,
            "The public play records the hand after payment and the actual Slash debit.");
        Require(AttackCue(game.Events.Where(e => e.Payload is not CardUseDebitRecordedEvent))
                .Counters is { SlashCount: 0, SlashLimit: 1 },
            "A play without its own debit must not increment the counter from the final snapshot.");
        EndPlay(game);
        AssertAbsent(game.CreateSnapshot(0).Players[0]);

        var crossbow = StartBattle(weapon:true);
        Settle(crossbow);
        Require(crossbow.CreateSnapshot(1).Players[0] is { SlashCount: 0, SlashLimit: int.MaxValue },
            "The normal equipment query supplies an unlimited quota.");

        var shown = StartBattle(reveal:true);
        Reach(shown, p => p.SkillPrompt?.SkillId == StandardShanheSourceYouyanWarriorPackage.ZhaoranSkillId);
        Require(shown.CreateSnapshot(1).Players[0].Hand.Count == 0, "The optional prompt discloses no cards.");
        Activate(shown);
        Settle(shown);
        var publicPlayer = shown.CreateSnapshot(1).Players[0];
        Require(!publicPlayer.ViewerCanUseHand && publicPlayer.HandCount > 0 &&
                publicPlayer.Hand.Count == publicPlayer.HandCount && publicPlayer.Hand.All(c => c.PublicHandOwnerSeat == 0),
            "The visible hand is marked as public without granting play permission.");
        EndPlay(shown);
        Require(shown.CreateSnapshot(1).Players[0].Hand.Count == 0, "The public grant expires at the end of Play.");

        var hidden = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = 0, HumanRole = null, ModeId = "national:lite-4",
            UseInteractiveSetup = false, AdvanceAfterHumanCommands = false, UseInteractiveDiscard = false
        }, StandardContentRegistry.CreateWithNationalWarLite());
        Accept(hidden, new StartGameCommand());
        Settle(hidden);
        Require(hidden.Events.Select(e => e.Payload).OfType<TurnStartedEvent>().Last().Counters is null,
            "Do not put either hidden general's limit in a public turn event.");
        Require(hidden.CreateSnapshot(0).Players[0] is { SlashCount: 0, SlashLimit: not null },
            "The active player can see their own unrevealed quota.");
        AssertAbsent(hidden.CreateSnapshot(1).Players[0]);
        Accept(hidden, new RevealGeneralCommand(0, GeneralSelectionSlot.Primary, hidden.Revision, P(hidden)!.PromptId));
        Settle(hidden);
        AssertAbsent(hidden.CreateSnapshot(1).Players[0]);
        Accept(hidden, new RevealGeneralCommand(0, GeneralSelectionSlot.Secondary, hidden.Revision, P(hidden)!.PromptId));
        Settle(hidden);
        Require(hidden.CreateSnapshot(1).Players[0] is { SlashCount: 0, SlashLimit: not null },
            "The quota becomes public once both generals are public.");
    }

    private static void EndPlay(GameEngine game)
    {
        Accept(game, new EndPlayPhaseCommand(0, game.Revision, P(game)!.PromptId));
        for (var step = 0; step < 12 && game.CreateSnapshot(0).Phase == TurnPhase.Play; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(game.CreateSnapshot(0).Phase != TurnPhase.Play, "The test must leave the actual Play phase.");
    }

    private static GameEngine StartBattle(bool weapon = false, bool reveal = false)
    {
        var hero = reveal ? StandardShanheSourceYouyanWarriorPackage.HardId : "classic:huang-gai";
        var setup = new ShanheBattleSetup(43, 1, "slash-quota-view", hero, 3, 0, 0, 0, 0,
            [], [new(CardKind.Slash, Suit.Spade, 9), new(CardKind.Slash, Suit.Club, 6)],
            weapon ? [new(CardKind.Crossbow, Suit.Club, 1)] : [],
            [new("classic:liu-bei") { StartingHand = [] }, new("classic:sun-quan"), new("classic:cao-cao")], [],
            new string('a', 64));
        var game = StandardShanheCampaignCatalog.CreateBattle(setup);
        Accept(game, new StartGameCommand());
        return game;
    }

    private static void AssertAbsent(PlayerSnapshot player)
    {
        var fields = JsonSerializer.SerializeToElement(player);
        Require(!fields.TryGetProperty(nameof(PlayerSnapshot.SlashCount), out _) &&
                !fields.TryGetProperty(nameof(PlayerSnapshot.SlashLimit), out _),
            "Hidden or inactive seats must not expose Slash quota fields.");
    }
}
