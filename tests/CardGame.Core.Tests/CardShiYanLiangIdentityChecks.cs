using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiYanLiangIdentityChecks
{
    private const string General = "card:shi-yan-liang", Skill = "card:shi-xiayong", DrawSkill = "card:shi-jizhan";
    private const string AllHandTrick = "classic:qice", ChainConversion = "classic:lianhuan";
    private const string Mode = "identity:classic-card-shi-yan-liang-identity", Deck = "fixture:shi-yan-liang-identity-deck";
    private const int Owner = 0, Defender = 1;
    private static readonly string[] Generals = [General, "fixture:xiayong-identity-defender",
        "fixture:xiayong-identity-peer-a", "fixture:xiayong-identity-peer-b"];

    public static void DamagedHandUsesSlashIdentityButKeepsPrintedRecast()
    {
        var stock = Enumerable.Range(0, 40).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var ownerHand = probe.CreateSnapshot(Owner).Players[Owner].Hand;
        var defenderHand = probe.CreateSnapshot(Defender).Players[Defender].Hand;
        var slash = ownerHand[0].Id;
        var duel = ownerHand[1].Id;
        var chain = ownerHand[2].Id;
        var recastMaterial = ownerHand[3].Id;
        var equipment = defenderHand[0].Id;
        var untouchedDuel = defenderHand[1].Id;
        stock[slash - 1] = new("standard:slash", Suit.Diamond, 7);
        stock[duel - 1] = new("standard:duel", Suit.Club, 1);
        stock[chain - 1] = new("standard:iron_chain", Suit.Club, 12);
        stock[recastMaterial - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[untouchedDuel - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(stock);
        Require(InHand(game, Defender, equipment) is { Kind: CardKind.Crossbow, IdentityKind: null },
            "An undamaged defender keeps their original equipment identity in hand.");
        Require(game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == AllHandTrick),
            "The owner's actual all-hand trick conversion is offered while the hand has no forced action identities.");
        Play(game, slash, LegalActionKind.Slash);
        Reach(game, IsOwnerPlay);
        Require(InHand(game, Defender, equipment) is { Kind: CardKind.Crossbow, IdentityKind: CardKind.Slash, IdentitySkillName: "狭勇" } &&
            InHand(game, Defender, defenderHand[2].Id) is { Kind: CardKind.Peach, IdentityKind: null },
            "Real damage applies the ordinary Slash identity only to non-basic hand cards and preserves the printed face.");

        Play(game, duel, LegalActionKind.Duel);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Defender, IncomingCard: CardKind.Duel });
        var original = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == duel);
        var cold = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, cold);
        game = cold;
        var choice = P(game)!.Choices.Single(item => item.Cards.SequenceEqual([equipment]));
        Require(choice.Parameters.GetValueOrDefault("conversion-skill-id") == Skill &&
            choice.Parameters.GetValueOrDefault("conversion-owner-seat") == "0" &&
            choice.Parameters.GetValueOrDefault("response-card-kind") == nameof(CardKind.Slash),
            "The private native Duel option preserves the foreign holder and records the skill grant on its exact conversion source.");
        Answer(game, item => item.Id == choice.Id);
        Reach(game, prompt => IsOwnerPlay(prompt) || prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: DrawSkill });
        if (!IsOwnerPlay(P(game)!))
        {
            Skip(game);
            Reach(game, IsOwnerPlay);
        }
        Require(Facts<CardRespondedEvent>(game).Count(item => item.CardId == equipment && item.ResponderSeat == Defender &&
                item.EffectiveCardKind == CardKind.Slash) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == original.Id) == 1 &&
            game.CardMovements.Count(move => move.CardId == equipment && move.From == CardLocation.Hand(Defender) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) == 1,
            "The original equipment entity pays the native Slash response once and the same Duel finishes once.");

        var ownerActions = game.GetLegalActions(Owner);
        Require(InHand(game, Owner, chain) is { Kind: CardKind.IronChain, IdentityKind: CardKind.Slash } &&
            ownerActions.Any(action => action.CardId == chain && action.Kind == LegalActionKind.Slash && action.ConversionSource?.SkillId == Skill) &&
            ownerActions.Any(action => action.CardId == chain && action.Kind == LegalActionKind.Recast) &&
            !ownerActions.Any(action => action.CardId == chain && action.Kind == LegalActionKind.IronChain) &&
            !ownerActions.Any(action => action.ProgramSkillId == AllHandTrick),
            "The source is affected when damaged on their own turn, and printed recast remains distinct from use.");

        var revision = game.Revision;
        var beforeRecast = game.CardMovements.Count;
        var rawUse = game.Submit(new PlayCardCommand(Owner, chain, [Defender], revision, P(game)!.PromptId, CardKind.IronChain));
        Require(!rawUse.Accepted && game.Revision == revision && game.CardMovements.Count == beforeRecast,
            "A submitted use of the original trick is rejected before its card moves.");
        var rawAllHandUse = game.Submit(new UseProgramSkillCommand(Owner, AllHandTrick, "all-hand-as-ordinary-trick",
            [], [], revision, P(game)!.PromptId));
        Require(!rawAllHandUse.Accepted && game.Revision == revision && game.CardMovements.Count == beforeRecast,
            "An all-hand trick cannot use the forced Slash materials through a conversion command.");
        Accept(game, new RecastCardCommand(Owner, chain, game.Revision, P(game)!.PromptId));
        Reach(game, IsOwnerPlay);
        Require(Facts<CardRecastEvent>(game).Single() is { ActorSeat: Owner, CardKind: CardKind.IronChain, DrawCount: 1 } recast &&
            recast.CardId == chain && game.CardMovements.Skip(beforeRecast).Count(move => move.CardId == chain &&
                move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.RecastDiscard) == 1,
            "Recast uses the unchanged printed identity and pays the original physical card exactly once.");

        var convertedRecast = game.GetLegalActions(Owner).Single(action => action.CardId == recastMaterial &&
            action.Kind == LegalActionKind.Recast && action.ConversionSource?.SkillId == ChainConversion);
        Require(!game.GetLegalActions(Owner).Any(action => action.CardId == recastMaterial &&
            action.Kind == LegalActionKind.IronChain && action.ConversionSource?.SkillId == ChainConversion),
            "The Iron Chain conversion offers recast only for the forced Slash material.");
        Accept(game, new RecastCardCommand(Owner, recastMaterial, game.Revision, P(game)!.PromptId)
            { ConversionSource = convertedRecast.ConversionSource });
        Reach(game, IsOwnerPlay);
        Require(game.CardMovements.Count(move => move.CardId == recastMaterial && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.RecastDiscard) == 1,
            "The expressly permitted converted recast pays the same hand entity once.");

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Defender });
        Require(InHand(game, Defender, untouchedDuel).IdentityKind is null &&
            game.GetLegalActions(Defender).Any(action => action.CardId == untouchedDuel && action.Kind == LegalActionKind.Duel && action.ConversionSource is null),
            "The foreign hand reverts to its native use choices as soon as a different actual turn starts.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static CardSnapshot InHand(GameEngine game, int seat, int card) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Single(item => item.Id == card);
    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void Play(GameEngine game, int card, LegalActionKind kind)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.Kind == kind && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual([Defender]));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void AssertSame(GameEngine game, GameEngine replayed) => Require(game.CardMovements.SequenceEqual(replayed.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
        "Replay preserves the converted entity movements, pending choices and all four seat views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] cards)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, IsOwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] cards) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-shi-yan-liang-identity", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new AdditionalSkillsBuilder(builder), General, "classic:xun-you", "classic:pang-tong");
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "狭勇牌名回归牌堆", 4, 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "狭勇牌名回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalSkillsBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], AllHandTrick, ChainConversion] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
