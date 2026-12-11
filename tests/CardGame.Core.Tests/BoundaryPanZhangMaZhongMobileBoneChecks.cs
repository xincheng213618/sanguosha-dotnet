using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class BoundaryPanZhangMaZhongMobileBoneChecks
{
    private const string WeiYan = "happy:shen-wei-yan", Gujing = "happy:gujing";
    private const string PanZhang = "boundary:pan-zhang-ma-zhong-mobile", Duodao = "boundary:duodao-mobile";
    private const string BoneSource = "fixture:duodao-gujing", Attacker = "fixture:duodao-attacker", Peer = "fixture:duodao-peer";
    private const string Mode = "identity:classic-duodao-bone", Deck = "fixture:duodao-bone-deck";
    private const string GainReason = "skill-program.boundary:duodao-mobile.MoveBoundCards";
    private const int SourceSeat = 0, AttackerSeat = 1, OwnerSeat = 2;
    private static readonly string[] Generals = [BoneSource, Attacker, PanZhang, Peer];

    public static void DuodaoUsesActualWeaponSlotAndMasksBoneCold()
    {
        var stock = Enumerable.Range(0, 32).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game;
        var bone = opening.CreateSnapshot(SourceSeat).Players[SourceSeat].Hand[0].Id;
        var slash = opening.CreateSnapshot(AttackerSeat).Players[AttackerSeat].Hand[0].Id;
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);
        Exercise(stock, EquipmentSlot.Weapon, CardKind.Dodge);
        var armorStock = stock.ToArray();
        armorStock[bone - 1] = new("standard:crossbow", Suit.Club, 1);
        Exercise(armorStock, EquipmentSlot.Armor, CardKind.Crossbow);

        void Exercise(ContentDeckPhysicalCard[] deck, EquipmentSlot slot, CardKind printedKind)
        {
            var (game, registry) = Start(deck);
            Accept(game, new UseProgramSkillCommand(SourceSeat, Gujing, "bone-path", [], [AttackerSeat], game.Revision, P(game)!.PromptId));
            foreach (var option in new[] { $"card:{bone}", $"slot:{slot}", "finish" })
            {
                Reach(game, prompt => prompt.SkillPrompt?.SkillId == Gujing &&
                    prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("option") == option));
                Answer(game, choice => choice.Parameters.GetValueOrDefault("option") == option);
            }
            Settle(game);
            AssertOriginalBone(game);
            Accept(game, new EndPlayPhaseCommand(SourceSeat, game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt is { PlayerSeat: AttackerSeat, Kind: DecisionKind.PlayCard });
            var hp = game.CreateSnapshot(OwnerSeat).Players[OwnerSeat].Hp;
            var action = game.GetLegalActions(AttackerSeat).Single(item => item.Kind == LegalActionKind.Slash && item.CardId == slash &&
                item.ConversionSource is null && item.TargetSeats.SequenceEqual([OwnerSeat]));
            Accept(game, new PlayCardCommand(AttackerSeat, slash, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
            Reach(game, prompt => prompt is { PlayerSeat: OwnerSeat, Kind: DecisionKind.RespondDodge });
            var declaration = Events<CardUseDeclaredEvent>(game).Single(fact => fact.SourceSeat == AttackerSeat && fact.CardId == slash);
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            Reach(game, prompt => prompt is { PlayerSeat: AttackerSeat, Kind: DecisionKind.PlayCard } or { PlayerSeat: OwnerSeat, SkillPrompt.SkillId: Duodao });
            Require(Events<DamageAppliedEvent>(game).Single() is { SourceSeat: AttackerSeat, TargetSeat: OwnerSeat, Amount: 1 } &&
                game.CreateSnapshot(OwnerSeat).Players[OwnerSeat].Hp == hp - 1,
                "A real ordinary Slash deals exactly one damage to the stock Mobile Boundary character.");

            if (slot == EquipmentSlot.Armor)
            {
                Require(P(game) is { PlayerSeat: AttackerSeat, Kind: DecisionKind.PlayCard } &&
                    !Events<ProgramBindingStartedEvent>(game).Any(fact => fact.SkillId == Duodao) &&
                    !game.CardMovements.Any(move => move.Reason.Value == GainReason),
                    "A Crossbow-printed Armor bone does not occupy Weapon and produces no Duodao offer or gain.");
                AssertOriginalBone(Cold(game, registry));
                return;
            }

            Require(P(game) is { PlayerSeat: OwnerSeat, SkillPrompt.SkillId: Duodao } offer &&
                offer.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
                "The stock optional Duodao must offer after damage when the actual Weapon slot holds a Dodge-printed bone.");
            Activate(game);
            Reach(game, prompt => prompt is { PlayerSeat: OwnerSeat, SkillPrompt.SkillId: Duodao } &&
                prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "select-source-card"));
            var producer = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Duodao);
            Require(producer.WindowContext is { SourceSeat: AttackerSeat, TargetSeat: OwnerSeat, Window: SkillProgramTriggerWindow.AfterDamageApplied } window &&
                game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Any(frame => frame.Id == window.ParentFrameId),
                "The native source-card choice belongs to the exact original Slash damage window.");
            var selected = AssertMaskedChoice(game);
            game = Cold(game, registry);
            Require(AssertMaskedChoice(game) == selected &&
                game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Duodao).Id == producer.Id,
                "Cold replay retains the same masked original weapon entity, chooser and damage binding.");
            Answer(game, choice => choice.Id == selected);
            Reach(game, prompt => prompt is { PlayerSeat: AttackerSeat, Kind: DecisionKind.PlayCard });
            var transfer = game.CardMovements.Single(move => move.CardId == bone && move.From == CardLocation.Equipment(AttackerSeat));
            Require(transfer.To == CardLocation.Hand(OwnerSeat) && transfer.Reason.Value == GainReason &&
                Events<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Duodao &&
                    fact.BindingId == "take-source-weapon" && fact.Activated && fact.Completed) == 1 &&
                Events<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == declaration.ResolutionId) == 1,
                "The one native Duodao gain moves the original physical bone into the new hand and returns the exact Slash once.");
            game = Cold(game, registry);
            Require(game.CreateSnapshot(OwnerSeat).Players[OwnerSeat].Hand.Any(card => card.Id == bone && card.Kind == CardKind.Dodge && !card.IsBone) &&
                Enumerable.Range(0, game.PlayerCount).Where(seat => seat != OwnerSeat).All(seat =>
                    game.CreateSnapshot(seat).Players[OwnerSeat].Hand.All(card => card.Id != bone)),
                "Only the new hand owner can see the original printed Dodge after the actual cold gain.");

            ChoiceId AssertMaskedChoice(GameEngine state)
            {
                var prompt = state.CreateSnapshot(OwnerSeat).PendingDecision!;
                var choice = prompt.Choices.Single();
                Require(prompt is { IsPrivate: true, PlayerSeat: OwnerSeat } && choice.Cards.SequenceEqual([bone]) &&
                    choice.Targets.SequenceEqual([AttackerSeat]) && choice.Label.Contains("【骨】", StringComparison.Ordinal) &&
                    !choice.Label.Contains("闪", StringComparison.Ordinal),
                    "The private selector names the original weapon-slot bone without revealing its printed Dodge face.");
                return choice.Id;
            }

            void AssertOriginalBone(GameEngine state)
            {
                var known = state.CreateSnapshot(SourceSeat).Players[AttackerSeat].Equipment.Single();
                var hidden = state.CreateSnapshot(OwnerSeat).Players[AttackerSeat].Equipment.Single();
                Require(known.Id == bone && known.Kind == printedKind && known.IsBone && hidden.Id == bone &&
                    hidden is { Kind: CardSnapshot.UndisclosedKind, IsBone: true } && hidden.OccupiedEquipmentSlot == slot,
                    "The damage source has only the original Gujing entity in the declared effective slot, with its face hidden from the future chooser.");
            }
        }
    }

    private static IEnumerable<T> Events<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold replay restores the same movement journal and every seat view.");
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
        public PackageManifest Manifest { get; } = new("fixture-mobile-duodao-bone", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, WeiYan, PanZhang);
            builder.AddGeneral(new(BoneSource, "骨径场景", "", Gujing, "shu", 4));
            builder.AddGeneral(new(Attacker, "伤害来源", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "夺刀骨钉测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "夺刀骨钉场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
