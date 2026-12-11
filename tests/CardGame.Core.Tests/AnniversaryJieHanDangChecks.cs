using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieHanDangChecks
{
    private const string AnniversaryHero = "card:anniversary-jie-han-dang";
    private const string OlHero = "boundary:han-dang";
    private const string AnniversaryGongqi = "card:anniversary-jie-gongqi";
    private const string OlGongqi = "boundary:gongqi-current";
    private const string Dangxian = "classic:dangxian";
    private const string Jiefan = "boundary:jiefan-current";
    private const string Activation = "discard-for-turn-benefits";
    private const string Peer = "fixture:anniversary-han-dang-peer";
    private const string Deck = "fixture:anniversary-han-dang-deck";
    private const int Owner = 0;
    private const int Across = 2;
    private const int Neighbor = 3;

    internal static void GongqiAllowanceUsesTheActualPlayLifetimeCold()
    {
        CheckLifetime(anniversary: true);
        CheckLifetime(anniversary: false);
    }

    private static void CheckLifetime(bool anniversary)
    {
        var hero = anniversary ? AnniversaryHero : OlHero;
        var gongqi = anniversary ? AnniversaryGongqi : OlGongqi;
        var (game, content) = Start(hero);
        var turn = game.State.TurnNumber;
        var owner = game.CreateSnapshot(Owner).Players[Owner];
        var cost = owner.Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        var clubs = owner.Hand.Where(card => card.Kind == CardKind.Slash && card.Suit == Suit.Club).OrderBy(card => card.Rank).ToArray();
        var hearts = owner.Hand.Where(card => card.Kind == CardKind.Slash && card.Suit == Suit.Heart).OrderBy(card => card.Rank).ToArray();
        Require(owner.Skills!.Any(skill => skill.ContentId == Jiefan) && game.GetCombatDistance(Owner, Across) == 2 &&
            game.GetAttackRange(Owner) == 1 && CanSlash(game, clubs[0].Id, Neighbor) && !CanSlash(game, clubs[0].Id, Across) &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(StartedDangxian) == 1,
            "The general has shared Jiefan and enters its first actual extra Play with ordinary range and Slash quota.");

        PayGongqi(game, gongqi, cost);
        Require(game.CardMovements.Count(move => move.CardId == cost && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile) == 1 &&
            game.GetAttackRange(Owner) >= 2 && CanSlash(game, clubs[0].Id, Across) && CanSlash(game, hearts[0].Id, Across) &&
            !GongqiAvailable(game, gongqi),
            "Paying the real Heart card opens the distant target for any Slash and spends the current Play activation.");
        var paidView = game.CreateSnapshot(Owner).Players[Owner];
        var allowance = paidView.TurnSlashSuitAllowances!.Single(item => item.Source.SkillId == gongqi);
        var effects = paidView.ActiveEffects!.Where(item => item.SkillId == gongqi).ToArray();
        Require(allowance.Suit == Suit.Heart && (allowance.PlayPhase is not null) == anniversary &&
            effects.Length == 2 && effects.All(item => item.Expiry ==
                (anniversary ? ActivePlayerEffectExpiry.PlayPhaseEnd : ActivePlayerEffectExpiry.CurrentTurnEnd)),
            "The player view reports the frozen suit and shows both benefits with their actual lifetime.");
        game = Cold(game, content);
        Slash(game, clubs[0].Id, Across);
        Require(!CanSlash(game, clubs[1].Id, Neighbor) && CanSlash(game, hearts[0].Id, Across),
            "Only the Slash matching the discarded Heart can follow after an ordinary Club Slash used up the normal quota.");
        Slash(game, hearts[0].Id, Across);
        Require(CanSlash(game, hearts[1].Id, Across),
            "The matching-suit bonus still allows further actual Slash uses during the first Play.");

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Settle(game);
        Require(game.State.TurnNumber == turn &&
            Facts<PhaseChangedEvent>(game).Count(change => change.ActorSeat == Owner && change.Phase == TurnPhase.Play) == 2 &&
            GongqiAvailable(game, gongqi),
            "The same actual turn enters its second distinct Play and offers a fresh Gongqi activation.");
        game = Cold(game, content);
        var nextPlay = game.CreateSnapshot(Owner).Players[Owner];
        Require((nextPlay.TurnSlashSuitAllowances ?? []).Any(item => item.Source.SkillId == gongqi) == !anniversary &&
            (nextPlay.ActiveEffects ?? []).Any(item => item.SkillId == gongqi) == !anniversary,
            "The projected suit allowance and active effects agree with the next Play phase's legal actions.");
        Require(CanSlash(game, clubs[1].Id, Neighbor) &&
            CanSlash(game, clubs[1].Id, Across) == !anniversary &&
            CanSlash(game, hearts[1].Id, Across) == !anniversary,
            "Only the current OL edition carries the old range permission across the actual Play boundary.");
        Slash(game, clubs[1].Id, Neighbor);
        Require(CanSlash(game, hearts[1].Id, Neighbor) == !anniversary &&
            CanSlash(game, hearts[1].Id, Across) == !anniversary,
            "The same-turn next Play has an ordinary quota again; only OL retains the matching-suit bypass.");
        _ = Cold(game, content);
    }

    private static bool StartedDangxian(ProgramPhaseScheduledEvent fact) => fact is { SkillId: Dangxian, Started: true };
    private static bool CanSlash(GameEngine game, int cardId, int target) => game.GetLegalActions(Owner).Any(action =>
        action.Kind == LegalActionKind.Slash && action.CardId == cardId && action.TargetSeats.SequenceEqual([target]));
    private static bool GongqiAvailable(GameEngine game, string skill) => game.GetLegalActions(Owner).Any(action =>
        action.ProgramSkillId == skill && action.ProgramActivationId == Activation);

    private static bool IsChoice(PromptChoice choice, string action) =>
        choice.Parameters.GetValueOrDefault("program-action") == action;

    private static void PayGongqi(GameEngine game, string skill, int cardId)
    {
        Accept(game, new UseProgramSkillCommand(Owner, skill, Activation, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == skill &&
            prompt.Choices.Any(choice => IsChoice(choice, "select-owned-cards") && choice.Cards.SequenceEqual([cardId])));
        Answer(game, choice => IsChoice(choice, "select-owned-cards") && choice.Cards.SequenceEqual([cardId]));
        if (P(game)?.Choices.Any(choice => IsChoice(choice, "finish-owned-cards")) == true)
            Answer(game, choice => IsChoice(choice, "finish-owned-cards"));
        Settle(game);
    }

    private static void Slash(GameEngine game, int cardId, int target)
    {
        var action = game.GetLegalActions(Owner).First(item => item.Kind == LegalActionKind.Slash &&
            item.CardId == cardId && item.TargetSeats.SequenceEqual([target]));
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Settle(game);
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent =>
        game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(replay.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(replay.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Command replay preserves the real payment, permissions and both same-turn Play phases.");
        return replay;
    }

    private static (GameEngine Game, ContentRegistry Content) Start(string hero)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hero));
        var setup = new ShanheBattleSetup(316, 1, "han-dang-actual-play-duration", hero, 4, 0, 0, 0, 0, [Dangxian],
            [new(CardKind.Dodge, Suit.Heart, 4), new(CardKind.Slash, Suit.Club, 5), new(CardKind.Slash, Suit.Club, 6),
             new(CardKind.Slash, Suit.Heart, 7), new(CardKind.Slash, Suit.Heart, 8)], [],
            [new(Peer, Hp: 8) { StartingHand = [] }, new(Peer, Hp: 8) { StartingHand = [] }],
            [new(Peer, Hp: 8) { StartingHand = [] }], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return (game, content);
    }

    private sealed class Fixture(string hero) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-han-dang-play-duration", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (hero == AnniversaryHero)
                CharacterFixtureContent.Register(builder, AnniversaryHero, OlHero, "classic:liao-hua");
            else
                CharacterFixtureContent.Register(builder, OlHero, "classic:liao-hua");
            builder.AddGeneral(new(Peer, "固定同桌", "supporter", "standard:none", "wei", 8));
            builder.AddDeck(new(Deck, "真实闪牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 16).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "界韩当实际出牌阶段", 4, 4,
                new Dictionary<string, int>(), Deck, GeneralPoolIds: [hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
