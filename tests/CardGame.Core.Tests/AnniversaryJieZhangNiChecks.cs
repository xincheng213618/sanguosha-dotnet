using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieZhangNiChecks
{
    private const string Hero = "card:anniversary-jie-zhang-ni";
    private const string Wurong = "card:anniversary-jie-wurong";
    private const string Shizhi = "card:anniversary-jie-shizhi";
    private const string Reveal = "paired-hand-reveal";
    private const string Rival = "fixture:anniversary-jie-zhang-ni-rival";
    private const string Deck = "fixture:anniversary-jie-zhang-ni-deck";
    private const string JudgmentDriver = "fixture:anniversary-jie-zhang-ni-judgment";
    private const string InjuryDriver = "fixture:anniversary-jie-zhang-ni-injury";
    private const string Mode = "identity:classic-anniversary-jie-zhang-ni";
    private static readonly string[] Generals = [Hero, Rival, "fixture:zhang-ni-peer-one", "fixture:zhang-ni-peer-two"];
    private const int Owner = 0, Target = 1;

    internal static void WurongShowsTheTwoSelectedEntitiesAndKeepsTheOwnersCardCold()
    {
        var (opening, content) = StartIdentity();
        var slash = Player(opening, Owner).Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var peach = Player(opening, Owner).Hand.Single(card => card.Kind == CardKind.Peach).Id;
        var otherPeach = Player(opening, Target).Hand.Single(card => card.Kind == CardKind.Peach).Id;
        var otherDodge = Player(opening, Target).Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        var moveCount = opening.CardMovements.Count;

        var damage = ShowPair(opening, content, slash, otherPeach);
        Settle(damage);
        Require(Facts<DamageAppliedEvent>(damage).Single() is { SourceSeat: Owner, TargetSeat: Target, Amount: 1 } &&
            Player(damage, Target).Hp == Player(opening, Target).Hp - 1 && damage.CardMovements.Count == moveCount,
            "Slash against a revealed non-Dodge deals one damage while both physical cards remain in their hands.");

        var obtain = ShowPair(opening, content, peach, otherDodge);
        Reach(obtain, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Wurong &&
            prompt.Choices.Any(choice => Action(choice, "select-and-move-owned-card")));
        Require(Player(obtain, Owner).Hand.Any(card => card.Id == peach) && obtain.CardMovements.Count == moveCount,
            "The revealed non-Slash stays in its owner's hand while Wurong offers an opponent's owned card.");
        obtain = Cold(obtain, content);
        Answer(obtain, choice => Action(choice, "select-and-move-owned-card"));
        Settle(obtain);
        var moved = obtain.CardMovements.Skip(moveCount).Single();
        Require(moved.From == CardLocation.Hand(Target) && moved.To == CardLocation.Hand(Owner) &&
            (moved.CardId == otherDodge || moved.CardId == otherPeach) &&
            Player(obtain, Owner).Hand.Any(card => card.Id == moved.CardId) && !Facts<DamageAppliedEvent>(obtain).Any(),
            "Non-Slash against Dodge takes exactly one real target card without discarding the shown payment or dealing damage.");

        var neutral = ShowPair(opening, content, slash, otherDodge);
        Settle(neutral);
        Require(!Facts<DamageAppliedEvent>(neutral).Any() && neutral.CardMovements.Count == moveCount,
            "Slash against Dodge reveals both hands without changing them or applying damage.");
    }

    internal static void ShizhiRecoversFromTheActualConvertedHitCold()
    {
        var (opening, content) = StartIdentity();
        EndPlay(opening, Owner);
        Reach(opening, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        Accept(opening, new UseProgramSkillCommand(Target, InjuryDriver, "wound", [], [Owner], opening.Revision, P(opening)!.PromptId));
        Reach(opening, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Target });
        for (var seat = Target; seat < opening.PlayerCount; seat++)
        {
            Reach(opening, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);
            EndPlay(opening, seat);
        }
        Settle(opening);
        var slash = Player(opening, Owner).Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var dodges = Player(opening, Owner).Hand.Where(card => card.Kind == CardKind.Dodge).ToArray();
        var opposingDodge = Player(opening, Target).Hand.Single(card => card.Kind == CardKind.Dodge).Id;
        Require(dodges.Length == 2 && dodges.All(card => card.IdentityKind == CardKind.Slash) &&
            Player(opening, Owner).Hp == 1,
            "Both original physical Dodges in the one-HP owner's hand have the locked Slash identity.");

        var ordinary = Cold(opening, content);
        var ordinaryUse = PlaySlash(ordinary, slash);
        Answer(ordinary, choice => choice.Cards.Count == 0);
        Settle(ordinary);
        Require(Facts<DamageAppliedEvent>(ordinary).Single().SourceCardUseResolutionId == ordinaryUse.Id &&
            Player(ordinary, Owner).Hp == 1 && !Facts<RecoveryAppliedEvent>(ordinary).Any(),
            "A physical Slash can hit at one HP without earning Shizhi recovery.");

        var hit = Cold(opening, content);
        var use = PlaySlash(hit, dodges[0].Id);
        Require(use.Action is { ActorSeat: Owner, Type: CardActionType.Use, EffectiveKind: CardKind.Slash } action &&
            action.PhysicalCards is [{ CardKind: CardKind.Dodge, CardId: var material, From: var origin }] &&
            material == dodges[0].Id && origin == CardLocation.Hand(Owner) &&
            action.ConversionChain.Any(source => source.SkillId == Shizhi && source.BindingId == "one-hp-dodge-as-slash"),
            "The native Slash freezes the actual hand Dodge and its Shizhi provenance before the response.");
        var miss = Cold(hit, content);
        Answer(miss, choice => choice.Cards.SequenceEqual([opposingDodge]));
        Settle(miss);
        Require(Player(miss, Owner).Hp == 1 && !Facts<DamageAppliedEvent>(miss).Any() && !Facts<RecoveryAppliedEvent>(miss).Any(),
            "The converted Slash that is dodged gives no recovery.");

        hit = Cold(hit, content);
        Answer(hit, choice => choice.Cards.Count == 0);
        Settle(hit);
        Require(Facts<DamageAppliedEvent>(hit).Single() is { SourceSeat: Owner, TargetSeat: Target, Amount: 1 } damage &&
            damage.SourceCardUseResolutionId == use.Id && Facts<RecoveryAppliedEvent>(hit).Single() is
                { SourceSeat: Owner, TargetSeat: Owner, Amount: 1, RemainingHp: 2 } &&
            Player(hit, Owner).Hand.Single(card => card.Id == dodges[1].Id) is { Kind: CardKind.Dodge, IdentityKind: null } &&
            hit.CardMovements.Count(move => move.CardId == dodges[0].Id && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) == 1,
            "The exact paid Shizhi Slash recovers one HP on damage and the remaining hand Dodge regains its ordinary identity.");
        _ = Cold(hit, content);
    }

    internal static void ShizhiChangesTheJudgmentIdentityAtOneHpCold()
    {
        foreach (var hp in new[] { 1, 2 })
        {
            var (game, content) = StartJudgment(hp);
            Accept(game, new UseProgramSkillCommand(Owner, JudgmentDriver, "judge", [], [], game.Revision, P(game)!.PromptId));
            Settle(game);
            game = Cold(game, content);
            var judged = Facts<JudgmentResolvedEvent>(game).Single(fact => fact.Reason == JudgmentDriver);
            Require(judged is { TargetSeat: Owner, CardKind: CardKind.Dodge, Suit: Suit.Club, Rank: 2 } &&
                (judged.EffectiveCardKind ?? judged.CardKind) == (hp == 1 ? CardKind.Slash : CardKind.Dodge) &&
                game.CreateCardZoneDiagnostics().Single(card => card.CardId == judged.CardId) is
                    { CardKind: CardKind.Dodge, Location.Zone: CardZoneKind.DiscardPile },
                "The actual judged Dodge keeps its physical identity and uses Shizhi's effective Slash only at exactly one HP.");
        }
    }

    private static GameEngine ShowPair(GameEngine opening, ContentRegistry content, int ownerCard, int targetCard)
    {
        var game = Cold(opening, content);
        Accept(game, new UseProgramSkillCommand(Owner, Wurong, Reveal, [ownerCard], [Target], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Target, IsPrivate: true, SkillPrompt.SkillId: Wurong });
        Require(!Facts<ProgramCardsRevealedEvent>(game).Any(fact => fact.SkillId == Wurong) &&
            Player(game, Owner).Hand.Any(card => card.Id == ownerCard) && Player(game, Target).Hand.Any(card => card.Id == targetCard) &&
            game.CreateSnapshot(Target).Players[Owner].Hand.All(card => card.Id != ownerCard),
            "The other player makes the simultaneous choice privately before either actual card is shown.");
        game = Cold(game, content);
        Answer(game, choice => Action(choice, Reveal) && choice.Cards.SequenceEqual([targetCard]));
        var reveal = Facts<ProgramCardsRevealedEvent>(game).Single(fact => fact.SkillId == Wurong);
        Require(reveal.Cards.Select(card => card.Id).SequenceEqual([ownerCard, targetCard]),
            "One public Wurong reveal contains both exact selected entities.");
        return game;
    }

    private static CardUseFrame PlaySlash(GameEngine game, int card)
    {
        var action = game.GetLegalActions(Owner).Single(candidate => candidate.Kind == LegalActionKind.Slash &&
            candidate.CardId == card && candidate.TargetSeats.SequenceEqual([Target]));
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind)
        {
            ConversionSource = action.ConversionSource,
            AdditionalConversionSources = action.AdditionalConversionSources
        });
        Reach(game, prompt => prompt is { PlayerSeat: Target, Kind: DecisionKind.RespondDodge });
        return game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardKind == CardKind.Slash);
    }

    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static void EndPlay(GameEngine game, int seat) => Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
    private static bool Action(PromptChoice choice, string id) => choice.Parameters.GetValueOrDefault("program-action") == id;
    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static PendingDecision? P(GameEngine game) => game.PendingDecision ?? Enumerable.Range(0, game.PlayerCount)
        .Select(seat => game.CreateSnapshot(seat).PendingDecision).FirstOrDefault(prompt => prompt is not null);

    private static void Settle(GameEngine game) => Reach(game,
        prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });

    private static void Reach(GameEngine game, Func<PendingDecision, bool> goal)
    {
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is { } prompt && goal(prompt))
                return;
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Zhang Ni did not reach the expected prompt.");
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var replay = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(replay.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(replay.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves Zhang Ni's original card movements and both private viewer projections.");
        return replay;
    }

    private static (GameEngine Game, ContentRegistry Content) StartIdentity()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:peach", Suit.Heart, 4), 28).ToArray();
        var (probe, _) = StartWithStock(stock);
        var owner = Player(probe, Owner).Hand;
        stock[owner[0].Id - 1] = new("standard:slash", Suit.Spade, 7);
        stock[owner[1].Id - 1] = new("standard:dodge", Suit.Heart, 8);
        stock[owner[2].Id - 1] = new("standard:dodge", Suit.Heart, 9);
        var rival = Player(probe, Target).Hand;
        stock[rival[0].Id - 1] = new("standard:dodge", Suit.Diamond, 2);
        stock[rival[1].Id - 1] = new("standard:slash", Suit.Spade, 3);
        stock[rival[2].Id - 1] = new("standard:slash", Suit.Spade, 5);
        return StartWithStock(stock);
    }

    private static (GameEngine Game, ContentRegistry Content) StartWithStock(IReadOnlyList<ContentDeckPhysicalCard> stock)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        for (var step = 0; step < 100; step++)
        {
            if (P(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner })
                return (game, content);
            if (P(game) is { Kind: DecisionKind.SelectGeneral } select)
                Accept(game, new SelectGeneralCommand(select.PlayerSeat, Generals[select.PlayerSeat], game.Revision, select.PromptId));
            else
                Accept(game, new AdvanceOneStepCommand(game.Revision));
        }
        throw new InvalidOperationException("Zhang Ni did not reach the first actual Play phase.");
    }

    private static (GameEngine Game, ContentRegistry Content) StartJudgment(int hp)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(316, 1, "anniversary-jie-zhang-ni", Hero, hp, 0, 0, 0, 0, [JudgmentDriver],
            [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Peach, Suit.Heart, 6),
                new(CardKind.Dodge, Suit.Heart, 8), new(CardKind.Dodge, Suit.Heart, 9)], [],
            [new(Rival, Hp: 4) { StartingHand = [new(CardKind.Dodge, Suit.Diamond, 2), new(CardKind.Peach, Suit.Heart, 4)] }],
            [], new string('e', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 2, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false, MaxTurns = 5
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return (game, content);
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard>? stock = null) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-zhang-ni", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var rules = $$"""
                {"skills":[{"id":"{{InjuryDriver}}","revision":1,"activations":[{"id":"wound","minCards":0,"maxCards":0,
                  "minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,"effects":[
                    {"op":"loseHp","target":"selectedTarget","amount":5}]}]},
                  {"id":"{{JudgmentDriver}}","revision":1,"activations":[{"id":"judge","minCards":0,"maxCards":0,
                  "minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,"effects":[
                    {"op":"startJudgment","target":"owner","judgmentReason":"{{JudgmentDriver}}","resultBind":"judged","visibility":"public"},
                    {"op":"moveBoundCards","target":"owner","sourceBind":"judged","destination":"discardPile","awaitMovementTriggers":true}]}]}]}
                """;
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { [JudgmentDriver] = new { name = "判定准备", description = "执行一次实际判定。" },
                    [InjuryDriver] = new { name = "矢志准备", description = "令一名角色失去5点体力。" } } });
            var catalog = SkillProgramCatalog.LoadCurrent(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Rival, "对手", "supporter", InjuryDriver, "wei", 4));
            if (stock is not null)
            {
                foreach (var id in Generals.Skip(2))
                    builder.AddGeneral(new(id, "同桌", "supporter", "standard:none", "wei", 4));
                builder.AddDeck(new(Deck, "固定实体牌堆", 4, 0, []) { PhysicalCards = stock });
                builder.AddMode(new(Mode, "界张嶷实战回归", 4, 4,
                    new Dictionary<string, int> { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                    Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
                return;
            }
            builder.AddDeck(new(Deck, "固定实战牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 12).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "界张嶷实战回归", 2, 2, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Rival], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 1 }));
        }
    }
}
