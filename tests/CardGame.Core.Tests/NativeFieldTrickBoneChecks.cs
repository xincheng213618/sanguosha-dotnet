using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class NativeFieldTrickBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string BoneSource = "fixture:field-trick-gujing", Holder = "fixture:field-trick-holder";
    private const string Actor = "fixture:field-trick-actor", Peer = "fixture:field-trick-peer";
    private const string Mode = "identity:classic-field-trick-bone", Deck = "fixture:field-trick-bone-deck";
    private const int SourceSeat = 0, HolderSeat = 1, ActorSeat = 2;
    private static readonly string[] Generals = [BoneSource, Holder, Actor, Peer];

    public static void NativeFieldTricksMaskBoneTargetNamesCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var sourceHand = opening.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand;
        var bone = sourceHand[0].Id;
        var sourceTrick = sourceHand[1].Id;
        var weapon = opening.CreateSnapshot(HolderSeat).Players[HolderSeat].Hand[0].Id;
        var actorHand = opening.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand;
        var dismantlement = actorHand[0].Id;
        var snatch = actorHand[1].Id;
        stock[bone - 1] = new("standard:peach", Suit.Heart, 7);
        stock[sourceTrick - 1] = new("standard:dismantlement", Suit.Spade, 5);
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[dismantlement - 1] = new("standard:dismantlement", Suit.Spade, 3);
        stock[snatch - 1] = new("standard:snatch", Suit.Spade, 4);
        var (game, registry) = Start(stock);

        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [HolderSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", "slot:Armor", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: HolderSeat, Slot: EquipmentSlot.Armor } &&
            game.CreateSnapshot(SourceSeat).Players[HolderSeat].Equipment.Single() is { Id: var physical, Kind: CardKind.Peach, IsBone: true } && physical == bone,
            "The actual Gujing action puts the real physical Peach into the other player's Armor slot face down.");
        Require(game.GetLegalActions(SourceSeat).Single(action => action.Kind == LegalActionKind.Dismantlement &&
                action.CardId == sourceTrick && action.TargetCardId == bone).Description.Contains("【桃】", StringComparison.Ordinal),
            "The Gujing source's private trick menu retains the same known face as the source seat's equipment view.");
        EndPlay(game, SourceSeat);
        ReachPlay(game, HolderSeat);
        var equip = game.GetLegalActions(HolderSeat).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == weapon);
        Accept(game, new PlayCardCommand(HolderSeat, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
        ReachPlay(game, HolderSeat);
        EndPlay(game, HolderSeat);
        ReachPlay(game, ActorSeat);
        Require(game.GetCombatDistance(ActorSeat, HolderSeat) == 1, "The third-party user is adjacent to the field holder for native Snatch.");
        var actorView = game.CreateSnapshot(ActorSeat).Players[HolderSeat];
        Require(actorView.Equipment.Single(card => card.Id == bone) is
                { Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: EquipmentSlot.Armor } &&
            actorView.Equipment.Single(card => card.Id == weapon) is { Kind: CardKind.Crossbow, IsBone: false },
            "The trick user sees the same hidden Armor entity and the separate visible physical Crossbow in the same field.");

        VerifyTrick(dismantlement, LegalActionKind.Dismantlement, CardKind.Dismantlement, CardLocation.DiscardPile,
            CardMoveReasons.Dismantlement, CardMoveReasons.DismantlementFinished);
        VerifyTrick(snatch, LegalActionKind.Snatch, CardKind.Snatch, CardLocation.Hand(ActorSeat),
            CardMoveReasons.Snatch, CardMoveReasons.SnatchFinished);

        void VerifyTrick(int trick, LegalActionKind actionKind, CardKind kind, CardLocation destination, CardMoveReason departureReason, CardMoveReason arrivalReason)
        {
            var original = MaskedAction(game, trick, actionKind);
            var state = Cold(game, registry);
            var restored = MaskedAction(state, trick, actionKind);
            Require(restored.Description == original.Description && restored.TargetCardId == original.TargetCardId,
                "Cold replay preserves the original masked field label and exact public target entity.");
            var before = state.CardMovements[^1].Sequence;
            var logsBefore = state.Log.Count;
            Accept(state, new PlayCardCommand(ActorSeat, trick, restored.TargetSeats, state.Revision, P(state)!.PromptId,
                restored.PlayedCardKind, restored.TargetCardId));
            Reach(state, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard or DecisionKind.SelectTargetCard });
            var use = Events<CardUseDeclaredEvent>(state).Single(fact => fact.SourceSeat == ActorSeat && fact.CardId == trick && fact.CardKind == kind);
            Require(P(state) is { Kind: DecisionKind.PlayCard } && !Events<TargetCardSelectionRequestedEvent>(state).Any(fact => fact.ResolutionId == use.ResolutionId),
                "The preselected Equipment entity takes the native public-target path without a hidden-hand selection.");
            var paid = state.CardMovements.Where(move => move.Sequence > before && move.CardId == bone).ToArray();
            Require(paid is [var departure, var arrival] && departure.From == CardLocation.Equipment(HolderSeat) &&
                departure.To == CardLocation.Processing && departure.Reason == departureReason && arrival.From == departure.To &&
                arrival.To == destination && arrival.Reason == arrivalReason &&
                state.CreateSnapshot(ActorSeat).Players[HolderSeat].Equipment is [{ Id: var retained }] && retained == weapon &&
                Events<CardUseFinishedEvent>(state).Count(fact => fact.ResolutionId == use.ResolutionId) == 1,
                "The real trick settles only the selected original bone and leaves the other genuine equipment untouched.");
            state = Cold(state, registry);
            if (kind == CardKind.Dismantlement)
            {
                Require(Events<TargetCardDiscardedEvent>(state).Single(fact => fact.ResolutionId == use.ResolutionId) ==
                    new TargetCardDiscardedEvent(use.ResolutionId, ActorSeat, HolderSeat, CardZoneKind.Equipment, bone, CardKind.Peach),
                    "Dismantlement's actual open discard retains its public physical identity and printed Peach kind.");
                return;
            }

            var taken = Events<TargetCardTakenEvent>(state).Single(fact => fact.ResolutionId == use.ResolutionId);
            var log = state.Log.Skip(logsBefore).Single(entry => entry.Type == "CardEffect" && entry.ActorSeat == ActorSeat && entry.TargetSeat == HolderSeat);
            Require(taken == new TargetCardTakenEvent(use.ResolutionId, ActorSeat, HolderSeat, CardZoneKind.Equipment, bone, null) &&
                log.Message.Contains("【骨】", StringComparison.Ordinal) && !log.Message.Contains("桃", StringComparison.Ordinal) &&
                state.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Any(card => card.Id == bone && card.Kind == CardKind.Peach && !card.IsBone) &&
                Enumerable.Range(0, state.PlayerCount).Where(seat => seat != ActorSeat).All(seat =>
                    state.CreateSnapshot(seat).Players[ActorSeat].Hand.All(card => card.Id != bone)),
                "Snatch keeps the original known bone ID but conceals its printed Peach in the public event and log, revealing it only in the new holder's hand.");
        }

        LegalAction MaskedAction(GameEngine state, int trick, LegalActionKind kind)
        {
            var actions = state.GetLegalActions(ActorSeat).Where(action => action.Kind == kind && action.CardId == trick &&
                action.ConversionSource is null && action.TargetSeats.SequenceEqual([HolderSeat])).ToArray();
            var hidden = actions.Single(action => action.TargetCardId == bone);
            var visible = actions.Single(action => action.TargetCardId == weapon);
            var projectedWeapon = state.CreateSnapshot(ActorSeat).Players[HolderSeat].Equipment.Single(card => card.Id == weapon);
            Require(hidden.Description.Contains("【骨】", StringComparison.Ordinal) && !hidden.Description.Contains("桃", StringComparison.Ordinal) &&
                visible.Description.Contains($"【{projectedWeapon.DisplayName}】", StringComparison.Ordinal),
                "The native field choice names the concealed entity as Bone and keeps the ordinary visible Crossbow name.");
            return hidden;
        }
    }

    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static void ReachPlay(GameEngine game, int seat) => Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay restores the exact movement journal and every public or private seat view.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-field-trick-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Holder, "装备持有者", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Actor, "锦囊使用者", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "锦囊骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "锦囊骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
