using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlHuangChengYanYinshiCardColorChecks
{
    private const string Hero = "ol:huang-cheng-yan", Yinshi = "ol:yinshi", Spear = "classic:zhangba-serpent-spear";
    private const string Mode = "identity:classic-yinshi-card-color", Deck = "fixture:yinshi-card-color-deck";
    private const int User = 0, Defender = 1;
    private static readonly string[] Generals = ["fixture:yinshi-user", Hero, "fixture:yinshi-peer-2", "fixture:yinshi-peer-3"];

    internal static void ProtectsAgainstColorlessPaidZhangbaSlashCold()
    {
        var stock = Enumerable.Range(0, 28).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var hand = Hand(probe, User);
        var (weapon, first, second) = (hand[0].Id, hand[1].Id, hand[2].Id);
        var dodge = Hand(probe, Defender)[0].Id;
        stock[weapon - 1] = new(Spear, Suit.Spade, 12);
        stock[second - 1] = new("standard:peach", Suit.Heart, 7);
        stock[dodge - 1] = new("standard:dodge", Suit.Diamond, 2);

        Compare(Suit.Diamond, colorless: false);
        Compare(Suit.Spade, colorless: true);

        void Compare(Suit firstSuit, bool colorless)
        {
            stock[first - 1] = new("standard:peach", firstSuit, 3);
            var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
            var game = Start(content);
            var before = game.CreateSnapshot(Defender).Players[Defender].Hp;
            Require(content.ProgramDependencies.RequiresFact(ProgramTrackedFact.NativeActionAppearance) &&
                Hand(game, User).Single(card => card.Id == first).Suit == firstSuit &&
                Hand(game, User).Single(card => card.Id == second).Suit == Suit.Heart,
                "The original native materials have the fixed printed suits and an existing production observer requests their accepted appearance.");
            var equip = game.GetLegalActions(User).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == weapon);
            Accept(game, new PlayCardCommand(User, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId, equip.PlayedCardKind));
            Reach(game, prompt => prompt is { PlayerSeat: User, Kind: DecisionKind.PlayCard });
            var pair = new[] { first, second };
            Require(game.GetLegalActions(User).Any(action => action.Kind == LegalActionKind.UseEquipmentEffect && action.EquipmentKind == CardKind.ZhangbaSerpentSpear &&
                action.SelectableCardGroupTargets!.Any(group => group.CardIds.ToHashSet().SetEquals(pair) && group.TargetSeat == Defender)),
                "The real equipped spear publishes both chosen materials with Huang Cheng Yan as their legal Slash target.");
            Accept(game, new UseEquipmentEffectCommand(User, CardKind.ZhangbaSerpentSpear, pair, [Defender], game.Revision, P(game)!.PromptId));
            Reach(game, prompt => prompt is { PlayerSeat: Defender, Kind: DecisionKind.RespondDodge });
            var prompt = P(game)!;
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Slash);
            Require(prompt.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])) &&
                use.Action is { ActorSeat: User, ProviderSeat: User, Type: CardActionType.Use, EffectiveKind: CardKind.Slash, EffectiveSuit: null or Suit.None } action &&
                action.EffectiveIsRed == (colorless ? null : true) &&
                action.PhysicalCards.Select(cost => cost.CardId).ToHashSet().SetEquals(pair) &&
                action.PhysicalCards.All(cost => cost.From == CardLocation.Hand(User)) &&
                action.PhysicalCards.Single(cost => cost.CardId == first).EffectiveIsRed == !colorless &&
                action.PhysicalCards.Single(cost => cost.CardId == second).EffectiveIsRed == true &&
                Facts<CardUseAppearanceCapturedEvent>(game).Count(fact => fact.Action.ActionId == action.ActionId) == 1 &&
                pair.All(id => game.CardMovements.Count(move => move.CardId == id && move.From == CardLocation.Hand(User) && move.To == CardLocation.Processing) == 1),
                "The original paid Slash has no single suit in either deal. Its accepted action distinguishes two red materials from the genuinely colorless black-red pair.");

            game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
            Require(P(game)?.PromptId == prompt.PromptId && game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).Action?.ActionId == use.Action!.ActionId,
                "Cold retains the same paid native Slash and its real physical Dodge response choice.");
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
            Reach(game, pending => pending is { PlayerSeat: User, Kind: DecisionKind.PlayCard });
            var damage = Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == use.Id).ToArray();
            var prevented = Facts<ProgramYinshiDamagePreventedEvent>(game);
            var after = game.CreateSnapshot(Defender).Players[Defender].Hp;
            Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id) == 1 &&
                pair.All(id => game.CardMovements.Count(move => move.CardId == id && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile) == 1),
                "Each paid entity is cleaned up once on the same completed Slash, even when Yinshi prevents its damage.");
            Require(colorless
                    ? damage.Length == 0 && prevented is [{ SkillId: Yinshi, OwnerSeat: Defender, Amount: 1 }] && after == before
                    : damage is [{ SourceSeat: User, TargetSeat: Defender, Amount: 1, SourceLess: false }] && prevented.Length == 0 && after == before - 1,
                $"Yinshi must prevent the colorless paid Slash and allow the red control. Colorless: {colorless}, applied {damage.Length}, prevented {prevented.Length}, HP {before} to {after}.");
        }
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = User, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Require(P(game) is { PlayerSeat: User, Kind: DecisionKind.PlayCard }, "The actual source reaches the first Play before Huang Cheng Yan's own turn.");
        return game;
    }

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand;
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-yinshi-card-color", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            // Wu Jing has an existing native action-appearance demand. He is outside the selectable roster.
            CharacterFixtureContent.Register(builder, Hero, "ol:wu-jing");
            foreach (var seat in new[] { 0, 2, 3 })
                builder.AddGeneral(new(Generals[seat], "固定同桌", "supporter", "standard:none", "wei", 5));
            var definition = EquipmentCatalog.Get(CardKind.ZhangbaSerpentSpear);
            builder.AddCard(new(Spear, definition.DisplayName, "装备牌", definition.Description, CardKind.ZhangbaSerpentSpear));
            builder.AddDeck(new(Deck, "隐世的真实丈八蛇矛", InitialHandSize: 3, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "隐世无色伤害对照", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
