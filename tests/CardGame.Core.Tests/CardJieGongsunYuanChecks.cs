using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardJieGongsunYuanChecks
{
    private const string General = "card:jie-gongsun-yuan";
    private const string Skill = "card:jie-huaiyi";
    private const string Activation = "reveal-color-take";
    private const string RevealDraw = "fixture:huaiyi-reveal-draw";
    private const string Mode = "identity:fixture-jie-gongsun-yuan";
    private const string Deck = "fixture:jie-gongsun-yuan-deck";
    private const int Owner = 0;
    private static readonly string[] Generals =
        [General, "fixture:huaiyi-first", "fixture:huaiyi-second", "fixture:huaiyi-third"];

    public static void OneColorDrawsAndAllowsOneMoreUseInTheSamePlayPhase()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 4, FactionId: "qun" } general &&
            general.SkillIds.SequenceEqual([Skill]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The independent four-HP Qun general is selectable in the normal eight-player pool.");

        var (game, registry) = Start(MakeDeck());
        var initialTurn = game.State.TurnNumber;
        var initialMovement = game.CardMovements.Count;
        var initialHand = Hand(game, Owner);
        AssertPhaseLimit(game, limit: 1, used: 0);
        Use(game);
        ReachPlay(game, Owner);
        var firstDraw = Draws(game, initialMovement).Single();
        Require(Hand(game, Owner).ToHashSet().SetEquals(initialHand.Append(firstDraw.CardId)) &&
            Reveals(game).Single().Cards.Select(card => card.Id).SequenceEqual(initialHand),
            "The first single-color use reveals the complete original hand and draws exactly one physical card.");
        AssertPhaseLimit(game, limit: 2, used: 1);

        game = Cold(game, registry);
        Use(game);
        ReachPlay(game, Owner);
        var draws = Draws(game, initialMovement).ToArray();
        Require(game.State.TurnNumber == initialTurn && draws.Length == 2 &&
            Hand(game, Owner).ToHashSet().SetEquals(initialHand.Concat(draws.Select(move => move.CardId))) &&
            Reveals(game).Count() == 2,
            "The second single-color use takes place in the same Play phase and draws just one more card.");
        AssertPhaseLimit(game, limit: 2, used: 2);
        RefuseExtraUse(game);

        foreach (var nextSeat in new[] { 1, 2, 3, Owner })
        {
            var prompt = P(game)!;
            Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
            ReachPlay(game, nextSeat);
        }
        AssertPhaseLimit(game, limit: 1, used: 0);
        var laterMovement = game.CardMovements.Count;
        Use(game);
        ReachPlay(game, Owner);
        Require(game.State.TurnNumber > initialTurn && Draws(game, laterMovement).Count() == 1,
            "A new Play phase admits its own first Huaiyi and draws one.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void TwoColorsTakeAtMostThePaidCountAndLoseHpOnlyAfterTwoGains()
    {
        var stock = MakeDeck();
        var (probe, _) = Start(stock);
        var black = Hand(probe, Owner).Take(2).ToArray();
        foreach (var id in black)
            stock[id - 1] = new("standard:dodge", Suit.Spade, 4);

        CheckGains(stock, black, takeTwo: false);
        CheckGains(stock, black, takeTwo: true);
    }

    public static void RevealChildCannotAddFreshCardsToTheColorPayment()
    {
        var stock = MakeDeck();
        var (probe, _) = Start(stock, drawAfterReveal: true);
        var shownBlack = Hand(probe, Owner)[0];
        var beforeProbe = probe.CardMovements.Count;
        Use(probe);
        ReachPlay(probe, Owner);
        var freshBlack = Draws(probe, beforeProbe).First().CardId;
        foreach (var id in new[] { shownBlack, freshBlack })
            stock[id - 1] = new("standard:dodge", Suit.Spade, 4);

        var (game, registry) = Start(stock, drawAfterReveal: true);
        var initialHand = Hand(game, Owner);
        var initialHp = game.CreateSnapshot(Owner).Players[Owner].Hp;
        var before = game.CardMovements.Count;
        Use(game);
        ReachChoice(game, "black");
        var childDraw = Draws(game, before).Single();
        Require(childDraw.CardId == freshBlack && Hand(game, Owner).Contains(freshBlack) &&
            Reveals(game).Single().Cards.Select(card => card.Id).ToHashSet().SetEquals(initialHand),
            "The genuine hand-reveal child draws another black card before Huaiyi's choice, after the original hand was shown.");

        game = Cold(game, registry);
        Answer(game, choice => IsAction(choice, "black"));
        TakeHiddenHandCard(game, 1);
        ReachPlay(game, Owner);
        var paid = game.CardMovements.Skip(before).Single(move =>
            move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile);
        Require(paid.CardId == shownBlack && paid.Sequence > childDraw.Sequence &&
            Hand(game, Owner).Contains(freshBlack) && game.CreateSnapshot(Owner).Players[Owner].Hp == initialHp,
            "Only the original revealed black card pays, leaving the fresh card in hand and allowing one gain.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void CheckGains(ContentDeckPhysicalCard[] stock, IReadOnlyList<int> black, bool takeTwo)
    {
        var (game, registry) = Start(stock);
        var before = game.CardMovements.Count;
        var initialHp = game.CreateSnapshot(Owner).Players[Owner].Hp;
        Use(game);
        ReachChoice(game, "black");
        Answer(game, choice => IsAction(choice, "black"));
        ReachChoice(game, "take-target");
        var discards = game.CardMovements.Skip(before).Where(move =>
            move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile).ToArray();
        Require(discards.Select(move => move.CardId).ToHashSet().SetEquals(black),
            "Huaiyi pays every revealed black card as one real two-card cost.");

        var firstHand = Hand(game, 1);
        TakeHiddenHandCard(game, 1);
        ReachChoice(game, "finish");
        Require(game.CreateSnapshot(Owner).Players[Owner].Hp == initialHp &&
            !P(game)!.Choices.Any(choice => IsAction(choice, "take-target") && choice.Targets.SequenceEqual([1])),
            "One gain costs no HP and the same participant cannot be chosen twice.");
        var secondHand = Hand(game, 2);
        if (takeTwo)
        {
            game = Cold(game, registry);
            TakeHiddenHandCard(game, 2);
        }
        else
            Answer(game, choice => IsAction(choice, "finish"));
        ReachPlay(game, Owner);

        var gains = game.CardMovements.Skip(before).Where(move => move.From.Zone == CardZoneKind.Hand &&
            move.From.OwnerSeat is > Owner && move.To == CardLocation.Hand(Owner)).ToArray();
        Require(gains.Length == (takeTwo ? 2 : 1) && gains[0].From == CardLocation.Hand(1) &&
            firstHand.Contains(gains[0].CardId) && discards.Max(move => move.Sequence) < gains[0].Sequence &&
            (!takeTwo || gains[1].From == CardLocation.Hand(2) && secondHand.Contains(gains[1].CardId)) &&
            game.CreateSnapshot(Owner).Players[Owner].Hp == initialHp - (takeTwo ? 1 : 0),
            "Exact separate gains consume the paid allowance, and only multiple gains cause one HP loss.");
        Require(!Draws(game, before).Any(), "The two-color branch produces no single-color draw.");
        RefuseExtraUse(game);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static void TakeHiddenHandCard(GameEngine game, int target)
    {
        ReachChoice(game, "take-target");
        Answer(game, choice => IsAction(choice, "take-target") && choice.Targets.SequenceEqual([target]));
        ReachChoice(game, "card");
        Require(P(game)!.Choices.Where(choice => IsAction(choice, "card")).All(choice => choice.Cards.Count == 0),
            "A foreign hand-card choice exposes positions without exposing faces.");
        Answer(game, choice => IsAction(choice, "card") && choice.Parameters.GetValueOrDefault("slot") == "0");
    }

    private static void Use(GameEngine game) => Accept(game,
        new UseProgramSkillCommand(Owner, Skill, Activation, [], [], game.Revision, P(game)!.PromptId));

    private static void RefuseExtraUse(GameEngine game)
    {
        var revision = game.Revision;
        var promptId = P(game)!.PromptId;
        var result = game.Submit(new UseProgramSkillCommand(Owner, Skill, Activation, [], [], revision, promptId));
        Require(!result.Accepted && game.Revision == revision && P(game)!.PromptId == promptId,
            "An exhausted Huaiyi cannot advance the revision or consume the Play prompt.");
    }

    private static int[] Hand(GameEngine game, int seat) =>
        game.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();

    private static void AssertPhaseLimit(GameEngine game, int limit, int used)
    {
        var states = game.CreateSnapshot(Owner).Players[Owner].SkillRuntimeStates!
            .Single(state => state.SkillId == Skill).PublicRuleStates!;
        var phase = states.Single(state => state.StateId == Activation &&
            state.Kind == ProgramPublicRuleStateKind.ActivationLimit && state.Scope == SkillUsageScope.Phase);
        Require(phase.Value == limit && phase.Used == used,
            "The public Huaiyi limit and usage reflect the current Play phase.");
    }

    private static IEnumerable<CardMovementRecord> Draws(GameEngine game, int start) => game.CardMovements.Skip(start)
        .Where(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));

    private static IEnumerable<ProgramCardsRevealedEvent> Reveals(GameEngine game) => game.Events
        .Select(entry => entry.Payload).OfType<ProgramCardsRevealedEvent>().Where(fact => fact.SkillId == Skill);

    private static bool IsAction(PromptChoice choice, string action) =>
        choice.Parameters.GetValueOrDefault("program-action") == "hand-control" &&
        choice.Parameters.GetValueOrDefault("hand-control-action") == action;

    private static void ReachChoice(GameEngine game, string action) =>
        ReachExpected(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Skill &&
            prompt.Choices.Any(choice => IsAction(choice, action)));

    private static void ReachPlay(GameEngine game, int seat) =>
        ReachExpected(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static void ReachExpected(GameEngine game, Func<PendingDecision, bool> expected)
    {
        for (var step = 0; step < 80 && P(game) is null; step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        Require(P(game) is { } prompt && expected(prompt), $"Unexpected Huaiyi fixture prompt {P(game)?.Prompt}.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) =>
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Replay preserves physical movements and every seat projection.");

    private static ContentDeckPhysicalCard[] MakeDeck() => Enumerable.Range(0, 48)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] cards, bool drawAfterReveal = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(cards, drawAfterReveal));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        ReachPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] cards, bool drawAfterReveal) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-gongsun-yuan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            if (drawAfterReveal)
            {
                var catalog = SkillProgramCatalog.LoadCurrent($$$"""
                    {"skills":[{"id":"{{{RevealDraw}}}","revision":1,"triggers":[{
                        "id":"draw-after-reveal","window":"publicHandRevealed","subject":"owner","optional":false,
                        "usageScope":"round","usageLimit":1,"invocation":{"source":"publicHandReveal"},
                        "effects":[{"op":"draw","target":"owner","amount":1,"awaitMovementTriggers":true}]}]}]}
                    """, $$$"""
                    {"schemaVersion":{{{SkillProgramCatalog.PresentationSchemaVersion}}},"skills":{
                        "{{{RevealDraw}}}":{"name":"展示后摸牌","description":"真实展示手牌后摸一张牌。"}
                    }}
                    """);
                var presentation = catalog.Presentations[RevealDraw];
                builder.AddSkill(new(RevealDraw, presentation.Name, presentation.Description)
                    { Program = catalog.Programs[RevealDraw], ProgramPresentation = presentation });
            }
            CharacterFixtureContent.Register(drawAfterReveal ? new RevealDrawBuilder(builder) : builder, General);
            foreach (var id in Generals.Skip(1))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 5));
            builder.AddDeck(new(Deck, "怀异回归牌堆", 3, 0, []) { PhysicalCards = cards });
            builder.AddMode(new(Mode, "界公孙渊回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class RevealDrawBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], RevealDraw] } : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
