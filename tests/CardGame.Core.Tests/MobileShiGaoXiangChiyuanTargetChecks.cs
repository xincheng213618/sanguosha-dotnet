using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

using static BoundaryLiDianChecks;

internal static class MobileShiGaoXiangChiyuanTargetChecks
{
    private const int Owner = 0, Receiver = 1, Target = 2, FarPeer = 3;
    private const string Hero = "mobile:shi-gao-xiang", Chiyuan = "mobile:shi-chiyuan", Activation = "chiyuan-gift";
    private const string ZhugeLiang = "classic:zhuge-liang", Peer = "fixture:chiyuan-target-peer";
    private const string Deck = "fixture:chiyuan-target-deck", GiveReason = "skill-program.mobile:shi-chiyuan.give";

    internal static void ChiyuanRequiresAnActualLegalSlashTargetCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var allowed = Start(registry, kongcheng: false);
        Require(HasOffer(allowed) && PhysicalSlashTargetsZhugeLiang(allowed),
            "One real hand card disables Kongcheng, allowing both the ordinary Slash and the Chiyuan activation.");
        var allowedGift = Gift(allowed);
        Accept(allowed, Activate(allowed, allowedGift));
        allowed = ChooseReceiverAndTarget(allowed, registry, allowedGift);
        var issue = Facts<ShiZxChiyuanSlashIssuedEvent>(allowed).Single();
        Require(issue is { OwnerSeat: Owner, ReceiverSeat: Receiver, TargetSeat: Target } &&
            Facts<DamageAppliedEvent>(allowed).Single() is { SourceSeat: Owner, TargetSeat: Target, Amount: 1 } damage &&
            damage.SourceCardUseResolutionId == issue.UseId &&
            Facts<CardUseFinishedEvent>(allowed).Count(fact => fact.ResolutionId == issue.UseId && fact.CardKind == CardKind.Slash) == 1 &&
            Player(allowed, Receiver).Hp == 3,
            "After cold restore the intended legal target takes the original virtual Slash and the lower-HP receiver recovers once.");

        var blocked = Start(registry, kongcheng: true);
        Require(Player(blocked, Target).HandCount == 0 && !PhysicalSlashTargetsZhugeLiang(blocked),
            "An ordinary physical Slash cannot select the same empty-handed Kongcheng target in range.");
        var blockedGift = Gift(blocked);
        var offered = HasOffer(blocked);
        var result = blocked.Submit(Activate(blocked, blockedGift));
        if (result.Accepted)
            blocked = ChooseReceiverAndTarget(blocked, registry, blockedGift);
        var gifts = Facts<ShiZxChiyuanGivenEvent>(blocked).Length;
        var issues = Facts<ShiZxChiyuanSlashIssuedEvent>(blocked).Length;
        var damageCount = Facts<DamageAppliedEvent>(blocked).Length;
        Require(!offered && !result.Accepted && gifts == 0 && issues == 0 && damageCount == 0 &&
            Player(blocked, Owner).Hand.Any(card => card.Id == blockedGift),
            $"Chiyuan has no legal target while Kongcheng is active. Offer {offered}, accepted {result.Accepted}, gifts {gifts}, Slashes {issues}, damage {damageCount}.");
    }

    private static GameEngine Start(ContentRegistry registry, bool kongcheng)
    {
        var receiver = new ShanheCombatantDefinition(Peer, Hp: 2) { StartingHand = [] };
        var target = new ShanheCombatantDefinition(ZhugeLiang)
        {
            StartingHand = kongcheng ? [] : [new(CardKind.Peach, Suit.Heart, 3)]
        };
        var far = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var setup = new ShanheBattleSetup(7, 1, "chiyuan-target", Hero, 3, 0, 0, 0, 0, [],
            [new(CardKind.Dodge, Suit.Diamond, 11), new(CardKind.Slash, Suit.Spade, 7)],
            [new(CardKind.QinggangSword, Suit.Club, 1)], [target, far], [receiver], new string('b', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 4
        }, registry);
        Accept(game, new StartGameCommand());
        Settle(game);
        Require(Player(game, Owner).GeneralId == Hero && Player(game, Target).GeneralId == ZhugeLiang &&
            Player(game, Owner).Hp == 3 && Player(game, Receiver).Hp == 2 &&
            Player(game, Target).Hp >= 3 && Player(game, FarPeer).Hp >= 3 &&
            game.GetCombatDistance(Owner, Target) <= game.GetAttackRange(Owner) &&
            game.GetCombatDistance(Target, Receiver) <= game.GetAttackRange(Target) &&
            game.GetCombatDistance(FarPeer, Receiver) > game.GetAttackRange(FarPeer),
            "The lower-HP first peer has one eligible range relation and the original Gao Xiang can reach that target normally.");
        return game;
    }

    private static GameEngine ChooseReceiverAndTarget(GameEngine game, ContentRegistry registry, int gift)
    {
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Chiyuan && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Receiver])));
        Require(P(game)!.Choices.All(choice => choice.Targets.SequenceEqual([Receiver])),
            "Only the original lower-HP receiver is offered before the real gift.");
        Answer(game, choice => choice.Targets.SequenceEqual([Receiver]));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Chiyuan && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Target])));
        var payment = Facts<ShiZxChiyuanGivenEvent>(game).Single();
        Require(payment is { OwnerSeat: Owner, ReceiverSeat: Receiver } && payment.CardId == gift &&
            game.CardMovements.Count(move => move.CardId == gift && move.Reason.Value == GiveReason &&
                move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Hand(Receiver)) == 1 &&
            P(game)!.Choices.All(choice => choice.Targets.SequenceEqual([Target])),
            "The exact original gift is paid before offering the sole target covering its recipient.");
        var promptId = P(game)!.PromptId;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == promptId && Facts<ShiZxChiyuanGivenEvent>(game).SequenceEqual([payment]) &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Chiyuan).Id == payment.FrameId,
            "Cold restore preserves the exact paid Chiyuan parent, gift and target decision.");
        Answer(game, choice => choice.Targets.SequenceEqual([Target]));
        Settle(game);
        return game;
    }

    private static bool HasOffer(GameEngine game) =>
        game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Chiyuan && action.ProgramActivationId == Activation);
    private static bool PhysicalSlashTargetsZhugeLiang(GameEngine game) =>
        game.GetLegalActions(Owner).Any(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([Target]));
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static int Gift(GameEngine game) => Player(game, Owner).Hand.Single(card => card.Kind == CardKind.Dodge && card.Rank == 11).Id;
    private static UseProgramSkillCommand Activate(GameEngine game, int gift) =>
        new(Owner, Chiyuan, Activation, [gift], [], game.Revision, P(game)!.PromptId);
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent =>
        game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chiyuan-native-target", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, ZhugeLiang);
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定驰援实体", 0, 2, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 4), 32).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "驰援使用合法杀目标", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, ZhugeLiang, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
