using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiWenChouIdentityChecks
{
    private const string General = "card:shi-wen-chou", Skill = "card:shi-juexing";
    private const string Driver = "fixture:shi-wen-chou-identity-driver";
    private const string Mode = "identity:classic-card-shi-wen-chou-identity", Deck = "fixture:shi-wen-chou-identity-deck";
    private const int Owner = 0, Defender = 1, Bystander = 2;
    private static readonly string[] Generals = [General, "fixture:juexing-identity-defender",
        "fixture:juexing-identity-bystander", "fixture:juexing-identity-peer"];

    public static void PositiveDamageLiftsOnlyTheRecipientHandIdentityCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 4, FactionId: "qun" } general && general.SkillIds.Contains(Skill) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The classic identity draft includes the distinct Card Wen Chou with the encyclopedia's faction and health.");
        var draft = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 8, HumanSeat = Owner,
            HumanRole = Role.Lord, ModeId = "identity:classic-8", UseInteractiveSetup = true,
            AdvanceAfterHumanCommands = false }, standard);
        Accept(draft, new StartGameCommand());
        Reach(draft, prompt => prompt is { Kind: DecisionKind.SelectGeneral, PlayerSeat: Owner });
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(General), "The public roster offers Card Wen Chou.");
        Accept(draft, new SelectGeneralCommand(Owner, General, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: General }),
            "The native selection command records the distinct Wen Chou edition.");

        var stock = Enumerable.Range(0, 40).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var ownerHand = probe.CreateSnapshot(Owner).Players[Owner].Hand;
        var ownerTrick = ownerHand[0].Id;
        var ownerBasic = ownerHand[1].Id;
        var defenderTrick = probe.CreateSnapshot(Defender).Players[Defender].Hand[0].Id;
        var bystanderEquipment = probe.CreateSnapshot(Bystander).Players[Bystander].Hand[0].Id;
        stock[ownerTrick - 1] = new("standard:draw_two", Suit.Heart, 7);
        stock[defenderTrick - 1] = new("standard:duel", Suit.Spade, 1);
        stock[bystanderEquipment - 1] = new("standard:crossbow", Suit.Club, 1);

        var (game, registry) = Start(stock);
        Require(InHand(game, Owner, ownerTrick) is { Kind: CardKind.DrawTwo, IdentityKind: CardKind.Slash, IdentitySkillName: "绝行" } &&
            InHand(game, Owner, ownerBasic) is { Kind: CardKind.Peach, IdentityKind: null } &&
            InHand(game, Defender, defenderTrick) is { Kind: CardKind.Duel, IdentityKind: CardKind.Slash } &&
            InHand(game, Bystander, bystanderEquipment) is { Kind: CardKind.Crossbow, IdentityKind: CardKind.Slash },
            "The undamaged owner and other seats retain their printed faces and force only non-basic hand cards to ordinary Slash.");
        AssertOriginalUseUnavailable(game, ownerTrick);

        UseDriver(game, "self-hp-loss", []);
        Require(!Facts<DamageAppliedEvent>(game).Any() && InHand(game, Owner, ownerTrick).IdentityKind == CardKind.Slash,
            "Losing HP without dealing damage leaves the owner's hand identity in force.");
        AssertOriginalUseUnavailable(game, ownerTrick);

        UseDriver(game, "self-hit", []);
        Require(Facts<DamageAppliedEvent>(game).Single() is { TargetSeat: Owner, Amount: 1 } &&
            InHand(game, Owner, ownerTrick).IdentityKind is null && InHand(game, Defender, defenderTrick).IdentityKind == CardKind.Slash,
            "The original trick is restored as soon as its holder receives real damage and other holders remain restricted.");
        var cold = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, cold);
        game = cold;
        var originalUse = game.GetLegalActions(Owner).Single(action => action.CardId == ownerTrick &&
            action.Kind == LegalActionKind.DrawTwo && action.ConversionSource is null);
        Accept(game, new PlayCardCommand(Owner, ownerTrick, originalUse.TargetSeats, game.Revision, P(game)!.PromptId,
            originalUse.PlayedCardKind));
        Reach(game, IsOwnerPlay);
        Require(Facts<CardUseFinishedEvent>(game).Count(item => item.CardId == ownerTrick && item.CardKind == CardKind.DrawTwo) == 1,
            "On the same turn the original printed trick can be submitted and settles through its native use exactly once.");

        UseDriver(game, "peer-hit", [Defender]);
        Require(Facts<DamageAppliedEvent>(game).Any(item => item.TargetSeat == Defender && item.Amount == 1) &&
            InHand(game, Defender, defenderTrick).IdentityKind is null && InHand(game, Bystander, bystanderEquipment).IdentityKind == CardKind.Slash,
            "Foreign damage clears only the identity of the actual recipient.");

        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Defender });
        Require(InHand(game, Bystander, bystanderEquipment).IdentityKind is null &&
            game.GetLegalActions(Defender).Any(action => action.CardId == defenderTrick && action.Kind == LegalActionKind.Duel &&
                action.ConversionSource is null),
            "A different actual turn restores printed use for everyone without carrying over an undamaged holder's restriction.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void AssertOriginalUseUnavailable(GameEngine game, int card)
    {
        var actions = game.GetLegalActions(Owner).Where(action => action.CardId == card).ToArray();
        Require(actions.Any(action => action.Kind == LegalActionKind.Slash && action.ConversionSource?.SkillId == Skill) &&
            !actions.Any(action => action.Kind == LegalActionKind.DrawTwo),
            "An undamaged holder can declare the entity only as an ordinary Slash.");
    }

    private static void UseDriver(GameEngine game, string activation, IReadOnlyList<int> targets)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Driver, activation, [], targets, game.Revision, P(game)!.PromptId));
        Reach(game, IsOwnerPlay);
    }

    private static CardSnapshot InHand(GameEngine game, int seat, int card) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Single(item => item.Id == card);
    private static bool IsOwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertSame(GameEngine game, GameEngine replayed) => Require(game.CardMovements.SequenceEqual(replayed.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
        "Replay preserves per-recipient identity decisions, exact card movements and all four seat views.");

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
        public PackageManifest Manifest { get; } = new("fixture-card-shi-wen-chou-identity", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string driverRules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:shi-wen-chou-identity-driver","revision":1,"activations":[
                  {"id":"self-hp-loss","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"loseHp","target":"owner","amount":1}]},
                  {"id":"self-hit","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"damage","target":"owner","amount":1}]},
                  {"id":"peer-hit","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]}]}
                """;
            const string driverPresentation = """
                {"schemaVersion":3,"skills":{"fixture:shi-wen-chou-identity-driver":{"name":"绝行测试","description":"核对失去体力与原生伤害。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(driverRules), driverPresentation);
            builder.AddSkill(new(Driver, "绝行测试", "核对失去体力与原生伤害。") { Program = catalog.Programs[Driver] });
            CharacterFixtureContent.Register(new AdditionalSkillsBuilder(builder), General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "绝行牌名回归牌堆", 4, 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "绝行牌名回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalSkillsBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
