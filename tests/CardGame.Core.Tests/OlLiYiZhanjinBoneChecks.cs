using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiYiZhanjinBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", LiYi = "ol:li-yi";
    private const string BoneOwner = "fixture:zhanjin-gujing", Peer = "fixture:zhanjin-bone-peer", Opposite = "fixture:zhanjin-bone-opposite";
    private const string Mode = "identity:classic-zhanjin-bone", Deck = "fixture:zhanjin-bone-deck";
    private const int SourceSeat = 0, ActorSeat = 1, OppositeSeat = 3;
    private static readonly string[] Generals = [BoneOwner, LiYi, Peer, Opposite];

    public static void ZhanjinKeepsStoneAxeWithArmorBoneCold()
    {
        var (game, registry, slash, bone) = StartWithBone(EquipmentSlot.Armor);
        var action = AssertOppositeSlash(game, slash);
        game = Cold(game, registry);
        Require(AssertOppositeSlash(game, slash).TargetSeats.SequenceEqual(action.TargetSeats),
            "The original printed Slash still offers the opposite participant after cold replay.");
        Accept(game, new PlayCardCommand(ActorSeat, slash, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Reach(game, prompt => prompt is { PlayerSeat: OppositeSeat, Kind: DecisionKind.RespondDodge });
        var response = P(game)!.PromptId;
        var declaration = Events<CardUseDeclaredEvent>(game).Single(fact => fact.SourceSeat == ActorSeat && fact.CardId == slash);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == declaration.ResolutionId);
        Require(declaration.CardKind == CardKind.Slash && use.TargetSeats.SequenceEqual([OppositeSeat]) &&
            game.CardMovements.Count(move => move.CardId == slash && move.From == CardLocation.Hand(ActorSeat) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
            "The virtual Stone Axe range admits one actual native Slash at distance two with its original paid entity.");
        game = Cold(game, registry);
        Require(P(game) is { PlayerSeat: OppositeSeat, Kind: DecisionKind.RespondDodge } prompt && prompt.PromptId == response &&
            game.ResolutionStack.OfType<CardUseFrame>().Any(frame => frame.Id == use.Id && frame.CardId == slash && frame.TargetSeats.SequenceEqual([OppositeSeat])),
            "Cold replay retains the same exact native Slash and opposite player's Dodge response.");
        var target = game.CreateSnapshot(OppositeSeat).Players[OppositeSeat];
        var dodge = target.Hand.First(card => card.Kind == CardKind.Dodge).Id;
        Answer(game, choice => choice.Cards.SequenceEqual([dodge]));
        Reach(game, pending => pending is { PlayerSeat: ActorSeat, Kind: DecisionKind.StoneAxe });
        var materials = game.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand.Select(card => card.Id).ToArray();
        Require(materials.Length == 2, "The actual attacker still holds exactly two other hand cards for the native Stone Axe cost.");
        var cost = MaskedStoneAxeChoice(game);
        game = Cold(game, registry);
        Require(MaskedStoneAxeChoice(game) == cost, "Cold replay preserves the masked bone cost labels and the same two-hand-card option.");
        Answer(game, choice => choice.Id == cost);
        Reach(game, pending => pending is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        var paid = Events<StoneAxeResolvedEvent>(game).Single();
        Require(paid is { SourceSeat: ActorSeat, TargetSeat: OppositeSeat, Used: true } && paid.ResolutionId == use.Id &&
            paid.DiscardedCardIds.ToHashSet().SetEquals(materials) && game.CardMovements.Count(move => move.Reason == CardMoveReasons.StoneAxeDiscard &&
                move.To == CardLocation.DiscardPile && materials.Contains(move.CardId)) == 2 &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment.Single().Id == bone &&
            Events<DamageAppliedEvent>(game).Count(fact => fact.SourceSeat == ActorSeat && fact.TargetSeat == OppositeSeat && fact.Amount == 1) == 1 &&
            game.CreateSnapshot(OppositeSeat).Players[OppositeSeat].Hp == target.Hp - 1 &&
            Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1,
            "The original virtual axe pays only the selected two hand cards and completes the dodged Slash with one damage.");
        _ = Cold(game, registry);

        ChoiceId MaskedStoneAxeChoice(GameEngine state)
        {
            var pending = P(state)!;
            var boneCosts = pending.Choices.Where(choice => choice.Cards.Contains(bone)).ToArray();
            Require(pending is { Kind: DecisionKind.StoneAxe, PlayerSeat: ActorSeat, IsPrivate: true } && boneCosts.Length == 2 &&
                boneCosts.All(choice => choice.Label.Contains("【骨】（装备区）", StringComparison.Ordinal) &&
                    !choice.Label.Contains("【闪】（装备区）", StringComparison.Ordinal)) &&
                Enumerable.Range(0, state.PlayerCount).Where(seat => seat != ActorSeat).All(seat => state.CreateSnapshot(seat).PendingDecision is null),
                "The native cost options label the hidden Armor entity as a bone in Equipment, without its printed Dodge face.");
            return pending.Choices.Single(choice => choice.Parameters.GetValueOrDefault("action") == "stone-axe-use" &&
                choice.Cards.ToHashSet().SetEquals(materials)).Id;
        }
    }

    public static void ZhanjinIsSuppressedByOccupiedWeaponBoneCold()
    {
        var (game, registry, slash, _) = StartWithBone(EquipmentSlot.Weapon);
        AssertWeaponOccupied(game);
        game = Cold(game, registry);
        AssertWeaponOccupied(game);
        var before = SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat));
        var revision = game.Revision;
        var commands = game.AcceptedCommands.Count;
        var movements = game.CardMovements.ToArray();
        var rejected = game.Submit(new PlayCardCommand(ActorSeat, slash, [OppositeSeat], revision, P(game)!.PromptId, CardKind.Slash));
        Require(!rejected.Accepted && game.Revision == revision && game.AcceptedCommands.Count == commands &&
            game.CardMovements.SequenceEqual(movements) && SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat)) == before,
            "The public command rejects the distant Slash without spending its original card or changing Play.");

        void AssertWeaponOccupied(GameEngine state)
        {
            var actions = state.GetLegalActions(ActorSeat).Where(action => action.Kind == LegalActionKind.Slash && action.CardId == slash).ToArray();
            Require(state.GetCombatDistance(ActorSeat, OppositeSeat) == 2 && state.GetAttackRange(ActorSeat) == 1 &&
                actions.Any(action => action.TargetSeats.SequenceEqual([SourceSeat])) && actions.All(action => !action.TargetSeats.Contains(OppositeSeat)),
                "The occupied Weapon bone suppresses the virtual axe, so adjacent Slash remains legal but opposite Slash does not.");
        }
    }

    private static LegalAction AssertOppositeSlash(GameEngine game, int slash)
    {
        Require(game.GetCombatDistance(ActorSeat, OppositeSeat) == 2 && game.GetAttackRange(ActorSeat) == 3,
            "The genuine Armor bone does not occupy the weapon slot, so stock Zhanjin keeps native Stone Axe range three.");
        return game.GetLegalActions(ActorSeat).Single(action => action.Kind == LegalActionKind.Slash && action.CardId == slash &&
            action.ConversionSource is null && action.TargetSeats.SequenceEqual([OppositeSeat]));
    }

    private static (GameEngine Game, ContentRegistry Registry, int Slash, int Bone) StartWithBone(EquipmentSlot slot)
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var slash = opening.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        var (game, registry) = Start(stock);
        var bone = game.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [ActorSeat], game.Revision, P(game)!.PromptId));
        foreach (var option in new[] { $"card:{bone}", $"slot:{slot}", "finish" })
        {
            Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
            Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
        }
        Settle(game);
        Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: ActorSeat, Slot: var occupied } && occupied == slot &&
            game.CreateSnapshot(SourceSeat).Players[ActorSeat].Equipment is [{ Id: var visible, Kind: CardKind.Dodge, IsBone: true }] && visible == bone &&
            game.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment is
                [{ Id: var hidden, Kind: CardSnapshot.UndisclosedKind, IsBone: true, OccupiedEquipmentSlot: var represented }] && hidden == bone && represented == slot,
            "Stock Gujing puts an actual non-equipment Dodge in the exact chosen slot and preserves its hidden face.");
        Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard });
        return (game, registry, slash, bone);
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(restored.CreateSnapshot(seat))), "Every original seat view survives cold command replay.");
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
        public PackageManifest Manifest { get; } = new("fixture-zhanjin-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, LiYi);
            builder.AddGeneral(new(BoneOwner, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Opposite, "蘸金对位", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "蘸金骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "蘸金骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
