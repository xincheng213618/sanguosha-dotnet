using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class OlYanJunGuanchaoRankChecks
{
    private const string Hero = "ol:yan-jun", Guanchao = "ol:guanchao";
    private const string XiaoQiao = "mou:xiao-qiao-ol", Jueyan = "mou-ol:jueyan";
    private const string Peer = "fixture:guanchao-rank-peer", Deck = "fixture:guanchao-rank-deck";
    private const string DrawReason = "skill-program.ol:guanchao.guanchao-draw";
    private const int Owner = 0, Target = 3;

    internal static void RanklessUseBreaksOriginalPlayPatternCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var setup = new ShanheBattleSetup(47, 1, "guanchao-rankless-use", Hero, 3, 0, 0, 0, 0, [Jueyan],
            [new(CardKind.Slash, Suit.Heart, 5), new(CardKind.DrawTwo, Suit.Club, 11)], [],
            [peer, peer], [peer], new string('c', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Guanchao });
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => choice.Parameters.ContainsKey("ascending")));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("ascending") == "true");
        Settle(game);
        var setupPattern = Facts<ProgramGuanchaoPatternChosenEvent>(game).Single();
        var turn = game.State.TurnNumber;
        var slash = Player(game).Hand.Single(card => card is { Kind: CardKind.Slash, Suit: Suit.Heart, Rank: 5 }).Id;
        var drawTwo = Player(game).Hand.Single(card => card is { Kind: CardKind.DrawTwo, Rank: 11 }).Id;
        Require(setupPattern is { OwnerSeat: Owner, SkillId: Guanchao, Ascending: true } && setupPattern.PhaseEventIndex >= 0 &&
            Player(game).GeneralId == Hero && Facts<ProgramGuanchaoRankDrawEvent>(game).Length == 0,
            "Yan Jun commits the actual ascending Play pattern before either card is used.");
        var ranked = Cold(game, registry);

        Accept(game, new UseProgramSkillCommand(Owner, Jueyan, "retained-hand-use", [slash], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice =>
            choice.Parameters.GetValueOrDefault("branch") == "use" && choice.Targets.SequenceEqual([Target])));
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "use" && choice.Targets.SequenceEqual([Target]));
        Settle(game);
        var issued = Facts<MouXiaoQiaoJueyanNativeIssuedEvent>(game).Single();
        var rankless = Appearance(game, issued.ActionId);
        Require(issued is { ActorSeat: Owner, Kind: CardKind.Slash } &&
            rankless is { Type: CardActionType.Use, ActorSeat: Owner, EffectiveKind: CardKind.Slash, EffectiveRank: 0, PhysicalCards.Count: 0 } &&
            rankless.ConversionChain.Any(source => source.SkillId == Jueyan) &&
            Player(game).Hand.Any(card => card.Id == slash) && game.CardMovements.All(move => move.CardId != slash || move.From != CardLocation.Hand(Owner)) &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == issued.UseId) == 1,
            "The genuine Jueyan Slash uses zero physical entities and has no effective rank, retaining the original Heart Slash in hand.");
        Require(Facts<ProgramGuanchaoRankDrawEvent>(game).Single(fact => fact.CardActionId == rankless.ActionId) is { Rank: 0, Drew: false } &&
            GuanchaoDraws(game).Length == 0,
            "A cardless use has no rank and cannot satisfy the original ascending Guanchao pattern as rank zero.");

        game = Cold(game, registry);
        UsePhysical(game, drawTwo, LegalActionKind.DrawTwo);
        var later = PhysicalAppearance(game, drawTwo);
        Require(later is { EffectiveRank: 11 } && Facts<ProgramGuanchaoRankDrawEvent>(game).Select(fact => (fact.CardActionId, fact.Rank, fact.Drew))
                .SequenceEqual([(rankless.ActionId, 0, false), (later.ActionId, 11, false)]) &&
            GuanchaoDraws(game).Length == 0 && game.State.TurnNumber == turn && Facts<ProgramGuanchaoPatternChosenEvent>(game).SequenceEqual([setupPattern]),
            "After cold recovery the later real rank-eleven use cannot restore the pattern broken by the original rankless use.");

        UsePhysical(ranked, slash, LegalActionKind.Slash, Target);
        UsePhysical(ranked, drawTwo, LegalActionKind.DrawTwo);
        var first = PhysicalAppearance(ranked, slash);
        var second = PhysicalAppearance(ranked, drawTwo);
        var draws = GuanchaoDraws(ranked);
        Require(first is { EffectiveRank: 5 } && second is { EffectiveRank: 11 } &&
            Facts<ProgramGuanchaoRankDrawEvent>(ranked).Select(fact => (fact.CardActionId, fact.Rank, fact.Drew))
                .SequenceEqual([(first.ActionId, 5, true), (second.ActionId, 11, true)]) &&
            draws.Length == 2 && draws.Select(move => move.CardId).Distinct().Count() == 2 &&
            draws.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner)) &&
            Facts<ProgramGuanchaoPatternChosenEvent>(ranked).SequenceEqual([setupPattern]),
            "The same original pattern pays two real Guanchao draws for genuine ascending ranks five and eleven.");
    }

    private static void UsePhysical(GameEngine game, int id, LegalActionKind kind, int? target = null)
    {
        var action = game.GetLegalActions(Owner).Single(action => action.CardId == id && action.Kind == kind &&
            action.PlayedCardKind is null && action.ConversionSource is null && action.TargetSeat == target);
        Accept(game, new PlayCardCommand(Owner, id, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Settle(game);
    }

    private static CardActionContext Appearance(GameEngine game, long id) =>
        Facts<CardUseAppearanceCapturedEvent>(game).Single(fact => fact.Action.ActionId == id).Action;
    private static CardActionContext PhysicalAppearance(GameEngine game, int id) =>
        Facts<CardUseAppearanceCapturedEvent>(game).Single(fact => fact.Action.PhysicalCards is [var physical] && physical.CardId == id).Action;
    private static PlayerSnapshot Player(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner];
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static CardMovementRecord[] GuanchaoDraws(GameEngine game) => game.CardMovements.Where(move => move.Reason.Value == DrawReason).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            Facts<ProgramGuanchaoPatternChosenEvent>(restored).SequenceEqual(Facts<ProgramGuanchaoPatternChosenEvent>(game)) &&
            Facts<ProgramGuanchaoRankDrawEvent>(restored).SequenceEqual(Facts<ProgramGuanchaoRankDrawEvent>(game)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold recovery preserves the original Play pattern, accepted uses, exact draws and player snapshots.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-guanchao-ranks", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, XiaoQiao);
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "wei", 3));
            builder.AddDeck(new(Deck, "观潮点数场", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 6), 28).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "观潮原生点数", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
