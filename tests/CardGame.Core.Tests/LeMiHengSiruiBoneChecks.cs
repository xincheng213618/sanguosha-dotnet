using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class LeMiHengSiruiBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", MiHeng = "le:mi-heng", Sirui = "le:sirui";
    private const string BoneSource = "fixture:sirui-gujing", Peer = "fixture:sirui-bone-peer", Opposite = "fixture:sirui-bone-opposite";
    private const string Mode = "identity:classic-sirui-bone", Deck = "fixture:sirui-bone-deck";
    private const int SourceSeat = 0, ActorSeat = 1, OppositeSeat = 3;
    private static readonly string[] Generals = [BoneSource, MiHeng, Peer, Opposite];

    public static void SiruiConvertsConcealedEquipmentBoneCold()
    {
        var (game, registry) = Start();
        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        var handDodge = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand[0].Id;
        var responseDodge = game.CreateSnapshot(OppositeSeat).Players[OppositeSeat].Hand[0].Id;
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [ActorSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: ActorSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[ActorSeat].Equipment is [{ Id: var physical, Kind: CardKind.Dodge, IsBone: true }] && physical == bone,
            "Stock Gujing puts its genuine physical Dodge in the specified Armor slot.");
        Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        var turn = game.State.TurnNumber;
        Require(game.GetCombatDistance(ActorSeat, OppositeSeat) == 2 && game.GetAttackRange(ActorSeat) == 1,
            "The real distance-two opposite target needs Sirui's own range permission.");
        var (boneAction, handAction) = AssertMenu(game);
        game = Cold(game, registry);
        var (restoredBone, restoredHand) = AssertMenu(game);
        Require(restoredBone.ConversionSource == boneAction.ConversionSource && restoredBone.Description == boneAction.Description &&
            restoredHand.Description == handAction.Description, "Cold replay preserves the exact conversion source and the correct material names.");
        Accept(game, Command(game, bone, restoredBone));
        Reach(game, prompt => prompt is { PlayerSeat: OppositeSeat, Kind: DecisionKind.RespondDodge });

        var paid = Events<SiruiMaterialPaidEvent>(game).Single();
        var issued = Events<SiruiPhaseUseIssuedEvent>(game).Single();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.OwnerFrameId);
        var payment = game.CardMovements.Single(move => move.CardId == bone && move.From == CardLocation.Equipment(ActorSeat));
        Require(issued.CardId == bone && issued.From == payment.From && issued.PrintedKind == CardKind.Dodge && issued.Source == boneAction.ConversionSource &&
            issued.Phase is { Kind: ActualDiscardRecoveryPhaseKind.Play, ActorSeat: ActorSeat } && issued.Phase.TurnNumber == turn &&
            use is { CardId: var used, CardKind: CardKind.Slash } && used == bone && use.TargetSeats.SequenceEqual([OppositeSeat]) &&
            payment.To == CardLocation.Processing && payment.Reason == CardMoveReasons.Use &&
            paid == new SiruiMaterialPaidEvent(use.Id, bone, payment.From, payment.To, payment.Reason, payment.Sequence),
            "The genuine distant Slash owns one phase use and one exact Equipment-to-Processing payment for the original physical bone.");
        var promptId = P(game)!.PromptId;
        game = Cold(game, registry);
        Require(P(game) is { PlayerSeat: OppositeSeat, Kind: DecisionKind.RespondDodge } pending && pending.PromptId == promptId &&
            game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).Sirui == use.Sirui &&
            Events<SiruiMaterialPaidEvent>(game).Single() == paid,
            "Cold replay retains the exact paid conversion while the real target's Dodge remains pending.");
        Answer(game, choice => choice.Cards.SequenceEqual([responseDodge]));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        Require(game.State.TurnNumber == turn && Events<SiruiPhaseUseIssuedEvent>(game).SequenceEqual([issued]) &&
            Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1 &&
            game.CardMovements.Count(move => move.CardId == bone && move.From == CardLocation.Processing &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.UseFinished) == 1 &&
            !game.GetLegalActions(ActorSeat).Any(action => action.ConversionSource?.SkillId == Sirui) &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Any(card => card.Id == handDodge),
            "The original Slash finishes once, leaves the control hand card untouched, and consumes the single Sirui use for this Play.");
        _ = Cold(game, registry);

        (LegalAction Bone, LegalAction Hand) AssertMenu(GameEngine state)
        {
            var actions = state.GetLegalActions(ActorSeat).Where(action => action.Kind == LegalActionKind.Slash && action.PlayedCardKind == CardKind.Slash &&
                action.ConversionSource is { SkillId: Sirui, BindingId: "equal-name-slash" } && action.TargetSeats.SequenceEqual([OppositeSeat])).ToArray();
            var hidden = actions.Single(action => action.CardId == bone);
            var hand = actions.Single(action => action.CardId == handDodge);
            Require(state.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment is
                    [{ Id: var id, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor }] && id == bone &&
                hidden.Description.Contains("将【骨】", StringComparison.Ordinal) && !hidden.Description.Contains("闪", StringComparison.Ordinal) &&
                hand.Description.Contains("将【闪】", StringComparison.Ordinal),
                "The native Sirui conversion names the hidden Armor material only as Bone and retains the visible Dodge name for the hand-card control.");
            return (hidden, hand);
        }
    }

    private static PlayCardCommand Command(GameEngine game, int id, LegalAction action) => new(ActorSeat, id, action.TargetSeats,
        game.Revision, P(game)!.PromptId, action.PlayedCardKind, action.TargetCardId)
        { ConversionSource = action.ConversionSource, AdditionalConversionSources = action.AdditionalConversionSources };
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay preserves the original movements and all private seat views.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = SourceSeat,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 8 }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-sirui-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, MiHeng);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Opposite, "思锐对位", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "思锐骨钉测试牌堆", 2, 0, []) { PhysicalCards = Enumerable.Range(0, 30)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "思锐骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
