using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiWenChouTargetChecks
{
    private const string General = "card:shi-wen-chou";
    private const string Driver = "fixture:shi-wen-chou-target-driver";
    private const string Mode = "identity:classic-card-shi-wen-chou-targets";
    private const string Deck = "fixture:shi-wen-chou-target-deck";
    private const int Owner = 0, First = 1, Across = 2, Last = 3;
    private static readonly string[] Generals =
        [General, "fixture:juexing-target-first", "fixture:juexing-target-across", "fixture:juexing-target-last"];

    public static void MandatoryTargetsRespectDamageAndNativeLegalityCold()
    {
        var stock = Enumerable.Range(0, 40).Select(index =>
            new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var hand = probe.CreateSnapshot(Owner).Players[Owner].Hand;
        var slash = hand[0].Id;
        var duel = hand[1].Id;
        stock[slash - 1] = new("standard:slash", Suit.Spade, 1);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 2);

        var (slashGame, registry) = Start(stock);
        Play(slashGame, slash, LegalActionKind.Slash);
        Reach(slashGame, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: First });
        var use = slashGame.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == slash);
        Require(use.TargetSeats.SequenceEqual([First, Last]) && use.Action is { } action &&
            action.TargetSeats.SequenceEqual(use.TargetSeats) && action.PhysicalCards is [{ From: var from }] &&
            from == CardLocation.Hand(Owner),
            "The original Slash expands automatically, retaining its paid Hand provenance and respecting range.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(
            GameCheckpointJson.Serialize(slashGame.CreateCheckpoint())), registry);
        Require(restored.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id)
            .TargetSeats.SequenceEqual([First, Last]), "Cold restore retains the accepted target list on the original use.");
        TakeDamage(restored);
        Reach(restored, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Last });
        TakeDamage(restored);
        Reach(restored, OwnerPlay);
        Require(DamageRecipients(restored, use.Id).SequenceEqual([First, Last]),
            "Both accepted Slash targets resolve through their own native damage window.");

        var (duelGame, _) = Start(stock);
        Hit(duelGame, Owner);
        Hit(duelGame, Across);
        Play(duelGame, duel, LegalActionKind.Duel);
        Reach(duelGame, OwnerPlay);
        var duelUse = duelGame.Events.Select(eventRecord => eventRecord.Payload)
            .OfType<CardUseDeclaredEvent>().Single(fact => fact.CardId == duel);
        Require(DamageRecipients(duelGame, duelUse.ResolutionId).SequenceEqual([First, Last]),
            "Duel adds every undamaged legal target, preserving its initial designation and excluding a damaged peer.");
    }

    private static IEnumerable<int> DamageRecipients(GameEngine game, long useId) =>
        game.Events.Select(eventRecord => eventRecord.Payload).OfType<DamageAppliedEvent>()
            .Where(fact => fact.SourceCardUseResolutionId == useId).Select(fact => fact.TargetSeat);

    private static void TakeDamage(GameEngine game) =>
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");

    private static void Hit(GameEngine game, int target)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Driver, "hit", [], [target], game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
    }

    private static void Play(GameEngine game, int card, LegalActionKind kind)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.Kind == kind && item.CardId == card &&
            item.ConversionSource is null && item.TargetSeats.SequenceEqual([First]));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, First, Across, Last], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Reach(game, OwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-shi-wen-chou-targets", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string rules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:shi-wen-chou-target-driver","revision":1,"activations":[
                  {"id":"hit","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"anyLiving","usesPerTurn":2,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]}]}
                """;
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:shi-wen-chou-target-driver":{"name":"绝行测试","description":"对指定角色造成伤害。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
            builder.AddSkill(new(Driver, "绝行测试", "对指定角色造成伤害。") { Program = catalog.Programs[Driver] });
            CharacterFixtureContent.Register(new AdditionalSkillsBuilder(builder), General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "绝行目标回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "绝行目标回归场景", 4, 4, new Dictionary<string, int>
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
