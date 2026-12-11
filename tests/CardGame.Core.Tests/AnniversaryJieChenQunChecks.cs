using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieChenQunChecks
{
    private const string General = "card:anniversary-jie-chen-qun";
    private const string Pindi = "card:anniversary-jie-pindi";
    private const string Binding = "rank-category-target";
    private const string Faen = "classic:faen";
    private const string Insert = "fixture:anniversary-jie-chen-qun-insert";
    private const string Mode = "identity:classic-anniversary-jie-chen-qun";
    private const string Deck = "fixture:anniversary-jie-chen-qun-deck";
    private const int Owner = 0, Wounded = 1, Other = 2;
    private static readonly string[] Generals = [General, "fixture:pindi-wounded", "fixture:pindi-other", "fixture:pindi-last"];

    internal static void PindiSeparatesTurnCategoriesFromPhaseTargetsCold()
    {
        var stock = Enumerable.Range(0, 40)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var opening = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var (basic, spareBasic, equipment, trick) = (opening[0], opening[1], opening[2], opening[3]);
        stock[equipment - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[trick - 1] = new("standard:duel", Suit.Spade, 1);

        var (game, registry) = Start(stock);
        var originalTurn = game.State.TurnNumber;
        Require(registry.Generals[General] is { BaseHp: 3, FactionId: "wei" } definition &&
            definition.SkillIds.SequenceEqual([Pindi, Faen, Insert]) && View(game, Owner).Skills!.Any(skill => skill.ContentId == Faen) &&
            View(game, Wounded).Hp < View(game, Wounded).MaxHp && !View(game, Owner).IsChained,
            "The selected edition has its precise Pindi and shared Faen, and enters an actual Play with a wounded opponent.");

        var woundedBefore = View(game, Wounded).Hand.Count;
        var ownerBefore = View(game, Owner).Hand.Count;
        Use(game, basic, Wounded);
        game = Restore(game, registry);
        ChooseEffect(game, "draw");
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Faen && HasAction(prompt, "activate"));
        Require(View(game, Wounded).Hand.Count == woundedBefore + 1 && View(game, Owner).IsChained &&
            WasDiscarded(game, basic, CardLocation.Hand(Owner)),
            "The first accepted category pays its exact hand card and draws once for the wounded recipient before entering chain.");
        game = Restore(game, registry);
        Activate(game);
        if (P(game) is { SkillPrompt.SkillId: Faen } faen && HasAction(faen, "select-target"))
            Answer(game, choice => choice.Targets.SequenceEqual([Owner]));
        Reach(game, OwnerPlay);
        Require(View(game, Owner).Hand.Count == ownerBefore &&
            Facts<CardsDrawnEvent>(game).Any(draw => draw is { PlayerSeat: Owner, Count: 1 }),
            "The same chain entry opens the shared Faen and draws one card for Chen Qun.");

        RejectUse(game, spareBasic, Other);
        RejectUse(game, equipment, Wounded);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        Require(game.State.TurnNumber == originalTurn, "The next native Play remains in the original actual turn.");
        game = Restore(game, registry);
        RejectUse(game, spareBasic, Other);

        var equip = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == equipment);
        Accept(game, new PlayCardCommand(Owner, equipment, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        Require(View(game, Owner).Equipment.Any(card => card.Id == equipment), "The second payment starts in the actual equipment zone.");
        Use(game, equipment, Wounded);
        ChooseEffect(game, "discard");
        Reach(game, prompt => prompt.PlayerSeat == Wounded && prompt.SkillPrompt?.SkillId == Pindi &&
            HasAction(prompt, "select-owned-cards"));
        var discarded = P(game)!.ValidCardIds.Take(2).ToArray();
        game = Restore(game, registry);
        foreach (var id in discarded)
        {
            Reach(game, prompt => prompt.PlayerSeat == Wounded && HasAction(prompt, "select-owned-cards"));
            Answer(game, choice => choice.Cards.SequenceEqual([id]));
        }
        if (P(game) is { PlayerSeat: Wounded, SkillPrompt.SkillId: Pindi } discard && HasAction(discard, "finish-owned-cards"))
            Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "finish-owned-cards");
        Reach(game, OwnerPlay);
        Require(discarded.Length == 2 && discarded.All(id => WasDiscarded(game, id, CardLocation.Hand(Wounded))) &&
            WasDiscarded(game, equipment, CardLocation.Equipment(Owner)) && !View(game, Owner).IsChained,
            "The repeated recipient is legal in the new actual Play, discards exactly two physical cards and resets Chen Qun.");
        RejectUse(game, trick, Wounded);

        var beforeSelf = View(game, Owner).Hand.Count;
        Use(game, trick, Owner);
        ChooseEffect(game, "draw");
        Reach(game, OwnerPlay);
        Require(View(game, Owner).Hand.Count == beforeSelf + 2 &&
            Facts<CardsDrawnEvent>(game).Any(draw => draw is { PlayerSeat: Owner, Count: 3 }) &&
            Facts<SkillUsageConsumedEvent>(game).Where(usage => usage.SkillId == Pindi && usage.UsageId == Binding)
                .Select(usage => usage.Count).SequenceEqual([1, 2, 3]) &&
            Facts<ProgramChainedStateSetEvent>(game).Where(change => change.SkillId == Pindi)
                .Select(change => change.IsChained).SequenceEqual([true, false]),
            "Chen Qun may select himself, the actual turn count reaches three, and the unwounded self-target makes no chain change.");
        _ = Restore(game, registry);
    }

    private static void Use(GameEngine game, int card, int target)
    {
        Accept(game, Command(game, card, target));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Pindi && HasAction(prompt, "choose-option"));
    }

    private static void RejectUse(GameEngine game, int card, int target)
    {
        var revision = game.Revision;
        var movements = game.CardMovements.Count;
        Require(!game.Submit(Command(game, card, target)).Accepted && game.Revision == revision &&
            game.CardMovements.Count == movements, "A spent category or current-phase target is rejected before payment.");
    }

    private static UseProgramSkillCommand Command(GameEngine game, int card, int target) =>
        new(Owner, Pindi, Binding, [card], [target], game.Revision, P(game)!.PromptId);

    private static void ChooseEffect(GameEngine game, string effect) =>
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == effect);

    private static bool HasAction(PendingDecision prompt, string action) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action);

    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();
    private static bool WasDiscarded(GameEngine game, int id, CardLocation original) =>
        game.CardMovements.Count(move => move.CardId == id && move.From == original && move.To == CardLocation.DiscardPile) == 1;

    private static GameEngine Restore(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restoration reconstructs Pindi commitment, movement and all four views.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < Generals.Length; seat++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat == seat);
            Accept(game, new SelectGeneralCommand(seat, Generals[seat], game.Revision, P(game)!.PromptId));
        }
        Reach(game, OwnerPlay);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-chen-qun", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string rules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:anniversary-jie-chen-qun-insert","revision":1,
                  "triggers":[{"id":"extra-play","window":"turnStartBeforeNormalFlow","subject":"owner","optional":false,
                    "usageScope":"game","usageLimit":1,"effects":[{"op":"insertPhase","target":"owner",
                    "phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """;
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:anniversary-jie-chen-qun-insert":{"name":"插入出牌","description":"插入同一实际回合内的出牌阶段。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
            builder.AddSkill(new(Insert, "插入出牌", "插入同一实际回合内的出牌阶段。") { Program = catalog.Programs[Insert] });
            CharacterFixtureContent.Register(new AdditionalPhaseBuilder(builder), General, "classic:chen-qun");
            for (var seat = 1; seat < Generals.Length; seat++)
                builder.AddGeneral(new(Generals[seat], Generals[seat], "", "standard:none", "qun", 4)
                    { InitialHp = seat == Wounded ? 3 : null });
            builder.AddDeck(new(Deck, "界陈群测试牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界陈群回归", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalPhaseBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Insert] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
