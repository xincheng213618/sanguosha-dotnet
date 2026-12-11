using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryXiahouEnChijianBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing", XiahouEn = "anniversary:xiahou-en", Shiwu = "anniversary:shiwu";
    private const string BoneSource = "fixture:chijian-gujing", Target = "fixture:chijian-armored-target", Peer = "fixture:chijian-peer";
    private const string Mode = "identity:classic-chijian-bone", Deck = "fixture:chijian-bone-deck";
    private const int SourceSeat = 0, TargetSeat = 1, ActorSeat = 2, OppositeSeat = SourceSeat;
    private static readonly string[] Generals = [BoneSource, Target, XiahouEn, Peer];

    public static void ChijianUsesActualWeaponSlotAndArmorCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var bone = opening.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        var shield = opening.CreateSnapshot(TargetSeat).Players[TargetSeat].Hand[0].Id;
        var slash = opening.CreateSnapshot(ActorSeat).Players[ActorSeat].Hand[0].Id;
        stock[shield - 1] = new("standard:renwang_shield", Suit.Club, 2);
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        Exercise(stock, EquipmentSlot.Weapon, CardKind.Dodge, expectedRange: 1);
        var armorStock = stock.ToArray();
        armorStock[bone - 1] = new("standard:qinggang_sword", Suit.Spade, 6);
        Exercise(armorStock, EquipmentSlot.Armor, CardKind.QinggangSword, expectedRange: 2);

        void Exercise(ContentDeckPhysicalCard[] deck, EquipmentSlot slot, CardKind printedKind, int expectedRange)
        {
            var (game, registry) = Start(deck);
            Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [ActorSeat], game.Revision, P(game)!.PromptId));
            foreach (var option in new[] { $"card:{bone}", $"slot:{slot}", "finish" })
            {
                Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
            }
            ReachPlay(game, SourceSeat);
            Require(Events<HappyWeiYanBonePlacedEvent>(game).Single() is { Holder: ActorSeat, Slot: var occupied } && slot == occupied,
                "The original stock Gujing physically occupies the chosen slot on Xiahou En.");
            EndPlay(game, SourceSeat);
            ReachPlay(game, TargetSeat);
            var equip = game.GetLegalActions(TargetSeat).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == shield);
            Accept(game, new PlayCardCommand(TargetSeat, shield, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
            ReachPlay(game, TargetSeat);
            EndPlay(game, TargetSeat);
            ReachPlay(game, ActorSeat);

            var adjacentSlash = AssertSlashMenu(game);
            game = Cold(game, registry);
            Require(AssertSlashMenu(game).TargetSeats.SequenceEqual(adjacentSlash.TargetSeats), "Cold replay preserves the same native Slash target menu.");
            if (slot == EquipmentSlot.Weapon)
            {
                var before = SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat));
                var revision = game.Revision;
                var commands = game.AcceptedCommands.Count;
                var movements = game.CardMovements.ToArray();
                var rejected = game.Submit(new PlayCardCommand(ActorSeat, slash, [OppositeSeat], revision, P(game)!.PromptId, CardKind.Slash));
                Require(!rejected.Accepted && game.Revision == revision && game.AcceptedCommands.Count == commands &&
                    game.CardMovements.SequenceEqual(movements) && SnapshotJson.Serialize(game.CreateSnapshot(ActorSeat)) == before,
                    "The actual occupied Weapon rejects a forged distant Slash without spending the physical card.");
            }

            var hp = game.CreateSnapshot(TargetSeat).Players[TargetSeat].Hp;
            Accept(game, new PlayCardCommand(ActorSeat, slash, adjacentSlash.TargetSeats, game.Revision, P(game)!.PromptId, adjacentSlash.PlayedCardKind));
            Reach(game, prompt => prompt is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard } or
                { PlayerSeat: TargetSeat, Kind: DecisionKind.RespondDodge });
            var use = Events<CardUseDeclaredEvent>(game).Single(fact => fact.SourceSeat == ActorSeat && fact.CardId == slash && fact.CardKind == CardKind.Slash);
            if (slot == EquipmentSlot.Armor)
            {
                Require(P(game) is { PlayerSeat: TargetSeat, Kind: DecisionKind.RespondDodge } &&
                    game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.ResolutionId).TargetSeats.SequenceEqual([TargetSeat]),
                    "The effective Weapon slot is empty, so the virtual Qinggang gets the original black Slash past the genuine Renwang Shield.");
                game = Cold(game, registry);
                Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
                ReachPlay(game, ActorSeat);
            }

            Require(P(game) is { PlayerSeat: ActorSeat, Kind: DecisionKind.PlayCard } &&
                Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1 &&
                game.CreateSnapshot(TargetSeat).Players[TargetSeat].Equipment.Single().Id == shield,
                "The same printed black Slash finishes once and its target keeps the original shield.");
            var blocked = Events<ArmorEffectAppliedEvent>(game).Count(fact => fact ==
                new ArmorEffectAppliedEvent(use.ResolutionId, CardKind.RenwangShield, ActorSeat, TargetSeat, CardKind.Slash));
            var damage = Events<DamageAppliedEvent>(game).Count(fact => fact.SourceSeat == ActorSeat && fact.TargetSeat == TargetSeat && fact.Amount == 1);
            Require(slot == EquipmentSlot.Weapon
                    ? blocked == 1 && damage == 0 && game.CreateSnapshot(TargetSeat).Players[TargetSeat].Hp == hp
                    : blocked == 0 && damage == 1 && game.CreateSnapshot(TargetSeat).Players[TargetSeat].Hp == hp - 1,
                "Only the effective empty Weapon slot activates Qinggang's actual armor bypass.");
            _ = Cold(game, registry);

            LegalAction AssertSlashMenu(GameEngine state)
            {
                var known = state.CreateSnapshot(SourceSeat).Players[ActorSeat].Equipment.Single();
                var hidden = state.CreateSnapshot(ActorSeat).Players[ActorSeat].Equipment.Single();
                Require(known.Id == bone && known.Kind == printedKind && known.IsBone && hidden.Id == bone &&
                    hidden is { Kind: CardSnapshot.UndisclosedKind, IsBone: true } && hidden.OccupiedEquipmentSlot == slot &&
                    state.CreateSnapshot(TargetSeat).Players[TargetSeat].Equipment is [{ Id: var installed, Kind: CardKind.RenwangShield, IsBone: false }] && installed == shield,
                    "The actual slot bone and the other participant's original, genuine Renwang Shield both survive into Play.");
                Require(state.GetCombatDistance(ActorSeat, OppositeSeat) == 2 && state.GetAttackRange(ActorSeat) == expectedRange,
                    $"Chijian must use the actual {slot} occupancy and leave Xiahou En at attack range {expectedRange}.");
                var attacks = state.GetLegalActions(ActorSeat).Where(action => action.Kind == LegalActionKind.Slash && action.CardId == slash).ToArray();
                Require(attacks.Any(action => action.TargetSeats.SequenceEqual([OppositeSeat])) == (slot == EquipmentSlot.Armor),
                    "The public target list follows actual Weapon occupation at distance two.");
                return attacks.Single(action => action.TargetSeats.SequenceEqual([TargetSeat]) && action.ConversionSource is null);
            }
        }
    }

    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void ReachPlay(GameEngine game, int seat)
    {
        Reach(game, AtPlayOrShiwu);
        while (P(game)?.SkillPrompt?.SkillId == Shiwu)
        {
            Skip(game);
            Reach(game, AtPlayOrShiwu);
        }

        bool AtPlayOrShiwu(PendingDecision prompt) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat ||
            prompt is { PlayerSeat: ActorSeat, SkillPrompt.SkillId: Shiwu };
    }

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
        ReachPlay(game, SourceSeat);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-chijian-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, XiahouEn);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Target, "真实仁王盾持有人", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "持剑骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "持剑骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
