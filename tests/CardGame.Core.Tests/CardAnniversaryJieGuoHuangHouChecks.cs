using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieGuoHuangHouChecks
{
    private const string General = "card:anniversary-jie-guo-huang-hou";
    private const string Jiaozhao = "card:anniversary-jie-jiaozhao";
    private const string Danxin = "card:anniversary-jie-danxin";
    private const string Declaration = "reveal-and-declare";
    private const string Driver = "fixture:anniversary-jie-guo-huang-hou-driver";
    private const string Mode = "identity:classic-anniversary-jie-guo-huang-hou";
    private const string Deck = "fixture:anniversary-jie-guo-huang-hou-deck";
    private const int Owner = 0, Rival = 1, Across = 2, Neighbor = 3;
    private static readonly string[] Generals = [General, "fixture:anniversary-jiaozhao-rival",
        "fixture:anniversary-jiaozhao-across", "fixture:anniversary-jiaozhao-neighbor"];

    public static void InitialDeclarationUsesTheOriginalShownCardAndNearestOther()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 3, FactionId: "wei" } general &&
            general.SkillIds.SequenceEqual([Jiaozhao, Danxin]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General) &&
            standard.Generals.ContainsKey("card:mobile-jie-guo-huang-hou") &&
            standard.Generals.ContainsKey("boundary:guo-huang-hou"),
            "The 3 HP Wei general has its own skills and shares the roster with the mobile and OL editions.");

        var (game, registry) = Start();
        var physical = ShownCard(game);
        OpenDeclaration(game, physical.Id);
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Jiaozhao } nearest &&
            nearest.Choices.SelectMany(choice => choice.Targets).Order().SequenceEqual([Rival, Neighbor]),
            "The first stage offers both equally near neighbors and excludes the opposite seat and the owner.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([Neighbor]));
        var names = ReachNames(game, Neighbor);
        Require(Names(names).Contains(nameof(CardKind.Slash)) && Names(names).Contains(nameof(CardKind.Duel)) &&
            !Names(names).Contains(nameof(CardKind.Lightning)) && !Names(names).Contains(nameof(CardKind.Crossbow)),
            "The chosen nearest neighbor declares a Basic or ordinary trick and cannot name equipment or a delayed trick.");
        game = Cold(game, registry);
        ChooseName(game, CardKind.Duel);
        Require(!OfferedDeclaration(game) && Converted(game, physical.Id).Any(),
            "One declaration consumes the initial Play quota and authorizes the revealed entity.");

        PlayConverted(game, physical.Id, LegalActionKind.Duel, [Across]);
        ReachPlay(game, Owner);
        var use = Facts<ProgramViewAsConvertedEvent>(game).Single(fact => fact.SkillId == Jiaozhao);
        Require(physical.Kind == CardKind.Dodge && use is { OwnerSeat: Owner, OutputKind: CardKind.Duel, IsUse: true } &&
            use.PhysicalCardIds.SequenceEqual([physical.Id]) && use.TargetSeats.SequenceEqual([Across]) &&
            game.CardMovements.Any(move => move.CardId == physical.Id && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Use) &&
            Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceSeat == Owner && fact.TargetSeat == Across),
            "The declared native Duel pays the exact original physical Dodge from the owner's hand and settles.");
        AssertReplay(game, registry);
    }

    public static void NativeCounterspellIsUseWhileDuelSlashIsPlayed()
    {
        var stock = Stock();
        var (probe, _) = Start(stock);
        var printedDuel = ShownCard(probe).Id;
        var rivalSlash = View(probe, Rival).Hand[0].Id;
        stock[printedDuel - 1] = new ContentDeckPhysicalCard("standard:duel", Suit.Club, 12);
        stock[rivalSlash - 1] = new ContentDeckPhysicalCard("standard:slash", Suit.Spade, 7);

        var (counter, counterRegistry) = Start(stock);
        var declaredCounter = ShownCard(counter, except: [printedDuel]).Id;
        DeclareWithRival(counter, declaredCounter, CardKind.Nullification);
        var rivalHp = View(counter, Rival).Hp;
        PlayPrintedDuel(counter, printedDuel);
        Reach(counter, prompt => prompt is { Kind: DecisionKind.Nullification, PlayerSeat: Owner });
        counter = Cold(counter, counterRegistry);
        Answer(counter, choice => choice.Cards.SequenceEqual([declaredCounter]) &&
            choice.Parameters.GetValueOrDefault("conversion-skill-id") == Jiaozhao);
        ReachPlay(counter, Owner);
        Require(Facts<CardRespondedEvent>(counter).Any(fact => fact.CardId == declaredCounter &&
                fact.ResponderSeat == Owner && fact.EffectiveCardKind == CardKind.Nullification) &&
            counter.CardMovements.Any(move => move.CardId == declaredCounter && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification) &&
            View(counter, Rival).Hp == rivalHp && !Facts<DamageAppliedEvent>(counter).Any(),
            "The original shown entity counters the real Duel during the owner's turn as a native use.");
        AssertReplay(counter, counterRegistry);

        var (duel, duelRegistry) = Start(stock);
        var declaredSlash = ShownCard(duel, except: [printedDuel]).Id;
        DeclareWithRival(duel, declaredSlash, CardKind.Slash);
        Require(Converted(duel, declaredSlash).Any(action => action.Kind == LegalActionKind.Slash),
            "The same declaration is available as an ordinary Slash use before opening Duel.");
        var hp = View(duel, Owner).Hp;
        PlayPrintedDuel(duel, printedDuel);
        Reach(duel, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Rival });
        Answer(duel, choice => choice.Cards.SequenceEqual([rivalSlash]));
        Reach(duel, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Owner } ||
            prompt.SkillPrompt?.SkillId == Danxin);
        if (P(duel)!.Kind == DecisionKind.RespondSlash)
        {
            Require(P(duel)!.Choices.All(choice => !choice.Cards.Contains(declaredSlash)),
                "The response prompt cannot offer Jiaozhao for played Slash.");
            Answer(duel, choice => choice.Cards.Count == 0);
            Reach(duel, prompt => prompt.SkillPrompt?.SkillId == Danxin);
        }
        Skip(duel);
        ReachPlay(duel, Owner);
        Require(Facts<CardRespondedEvent>(duel).Any(fact => fact.CardId == rivalSlash &&
                fact.ResponderSeat == Rival && fact.EffectiveCardKind == CardKind.Slash) &&
            !Facts<CardRespondedEvent>(duel).Any(fact => fact.ResponderSeat == Owner && fact.CardId == declaredSlash) &&
            View(duel, Owner).Hand.Any(card => card.Id == declaredSlash) && View(duel, Owner).Hp == hp - 1,
            "A paid native Duel Slash leaves the shown entity unspent and the current owner takes damage.");
        AssertReplay(duel, duelRegistry);
    }

    private static void DeclareWithRival(GameEngine game, int cardId, CardKind kind)
    {
        OpenDeclaration(game, cardId);
        Answer(game, choice => choice.Targets.SequenceEqual([Rival]));
        ReachNames(game, Rival);
        ChooseName(game, kind);
    }

    private static void PlayPrintedDuel(GameEngine game, int cardId)
    {
        var action = game.GetLegalActions(Owner).Single(legal => legal.CardId == cardId &&
            legal.Kind == LegalActionKind.Duel && legal.TargetSeats.SequenceEqual([Rival]) && legal.ConversionSource is null);
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    public static void ReenteringHandDoesNotReviveTheDeclaredConversion()
    {
        var (game, registry) = Start();
        var cardId = ShownCard(game).Id;
        OpenDeclaration(game, cardId);
        Answer(game, choice => choice.Targets.SequenceEqual([Rival]));
        ReachNames(game, Rival);
        ChooseName(game, CardKind.Duel);
        Require(Converted(game, cardId).Any(), "The original hand entry is initially usable as the declared Duel.");

        var before = game.CardMovements.Count;
        UseDriver(game, "leave-and-return", [cardId]);
        ReachPlay(game, Owner);
        var moves = game.CardMovements.Skip(before).Where(move => move.CardId == cardId).ToArray();
        Require(moves.Length == 2 && moves[0].From == CardLocation.Hand(Owner) &&
            moves[0].To == CardLocation.DrawPile && moves[1].From == CardLocation.DrawPile &&
            moves[1].To == CardLocation.Hand(Owner) && View(game, Owner).Hand.Any(card => card.Id == cardId),
            "The same entity genuinely leaves the hand and is later drawn into it.");
        Require(!Converted(game, cardId).Any() && !OfferedDeclaration(game),
            "A fresh hand entry cannot resurrect the original declaration or return its spent quota.");
        AssertReplay(game, registry);
    }

    public static void DanxinUpgradesDeclarationsAndEachCategoryRenewsInAnInsertedPlay()
    {
        var (game, registry) = Start();
        NextPlay(game, Rival);
        AcceptDanxinAfterDamage(game, "damage-two", Rival, 2);
        FinishRivalsAndReturnToOwner(game);

        var stageOne = ShownCard(game).Id;
        OpenDeclaration(game, stageOne);
        var ownerNames = ReachNames(game, Owner);
        Require(Names(ownerNames).Contains(nameof(CardKind.Peach)),
            "One damage event upgrades the declarer to the owner while still allowing Basic names.");
        ChooseName(game, CardKind.Peach);
        Require(View(game, Owner).Hp < View(game, Owner).MaxHp &&
            !Converted(game, stageOne).Any(action => action.Kind == LegalActionKind.Peach) &&
            !OfferedDeclaration(game), "The first upgrade still forbids self-targeting and has one declaration per Play.");

        AcceptDanxinAfterDamage(game, "damage-self", Owner, 1);
        var trick = ShownCard(game, except: [stageOne]).Id;
        OpenDeclaration(game, trick);
        var remainingNames = Names(ReachNames(game, Owner));
        Require(remainingNames.Contains(nameof(CardKind.DrawTwo)) &&
            !remainingNames.Contains(nameof(CardKind.Peach)) && !remainingNames.Contains(nameof(CardKind.Slash)),
            "An upgrade during the same Play remembers the Basic declared before it and opens the ordinary trick category.");
        ChooseName(game, CardKind.DrawTwo);
        Require(!OfferedDeclaration(game) && Converted(game, trick).Any(action => action.Kind == LegalActionKind.DrawTwo),
            "After one Basic and one ordinary trick, the current Play has no declaration budget.");

        var turn = game.State.TurnNumber;
        EndPlay(game);
        Reach(game, IsDriverOffer);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Driver &&
            prompt.Choices.Any(choice => Action(choice) == "select-target") || IsPlay(prompt, Owner));
        if (P(game)!.SkillPrompt?.SkillId == Driver)
            Answer(game, choice => choice.Targets.SequenceEqual([Owner]));
        ReachPlay(game, Owner);
        Require(game.State.TurnNumber == turn && OfferedDeclaration(game) &&
            Converted(game, trick).Any(action => action.Kind == LegalActionKind.DrawTwo),
            "The inserted Play refreshes its own declaration quotas without expiring the earlier same-turn entry.");

        var basic = ShownCard(game, except: [stageOne, trick]).Id;
        OpenDeclaration(game, basic);
        var refreshed = Names(ReachNames(game, Owner));
        Require(refreshed.Contains(nameof(CardKind.Peach)) && refreshed.Contains(nameof(CardKind.DrawTwo)),
            "The new actual Play refreshes both declaration categories.");
        ChooseName(game, CardKind.Peach);
        var hp = View(game, Owner).Hp;
        PlayConverted(game, basic, LegalActionKind.Peach, [Owner]);
        ReachPlay(game, Owner);
        Require(View(game, Owner).Hp == hp + 1, "The second upgrade permits a real declared Peach on the owner.");

        var laterTrick = ShownCard(game, except: [stageOne, trick]).Id;
        OpenDeclaration(game, laterTrick);
        var trickOnly = Names(ReachNames(game, Owner));
        Require(trickOnly.Contains(nameof(CardKind.Duel)) && !trickOnly.Contains(nameof(CardKind.Peach)),
            "The inserted Play also keeps independent quotas for the two categories.");
        ChooseName(game, CardKind.Duel);
        Require(!OfferedDeclaration(game), "Both declaration budgets of the inserted Play are now spent.");
        NextPlay(game, Rival);
        AcceptDanxinAfterDamage(game, "damage-one", Rival, 1);
        FinishRivalsAndReturnToOwner(game);
        Require(game.State.TurnNumber > turn && View(game, Owner).Hand.Any(card => card.Id == trick) &&
            !Converted(game, trick).Any(), "The previous turn's declaration does not survive into a later turn with the card still in hand.");
        AssertReplay(game, registry);
    }

    private static void AcceptDanxinAfterDamage(GameEngine game, string action, int actor, int amount)
    {
        var hp = View(game, Owner).Hp;
        var beforeDraws = Draws(game);
        var beforeDamage = Facts<DamageAppliedEvent>(game).Count();
        UseDriver(game, action, [], actor == Owner ? [] : [Owner]);
        Reach(game, prompt => prompt is { Kind: DecisionKind.ProgramTrigger, PlayerSeat: Owner, SkillPrompt.SkillId: Danxin });
        Require(View(game, Owner).Hp == hp - amount &&
            Facts<DamageAppliedEvent>(game).Skip(beforeDamage).Single() is { TargetSeat: Owner } damage &&
            damage.SourceSeat == actor && damage.Amount == amount, "Danxin follows the actual submitted damage event and its full amount.");
        Activate(game);
        ReachPlay(game, actor);
        Require(Draws(game) == beforeDraws + 1,
            "Each accepted damage event draws exactly one card, including a two-point event and after both upgrades.");
    }

    private static void OpenDeclaration(GameEngine game, int cardId)
    {
        var before = game.CardMovements.Count;
        var oldReveals = Facts<CardsRevealedEvent>(game).Count();
        Accept(game, new UseProgramSkillCommand(Owner, Jiaozhao, Declaration, [cardId], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Jiaozhao);
        var reveal = Facts<CardsRevealedEvent>(game).Skip(oldReveals).Single();
        Require(reveal.Cards.Select(card => card.Id).SequenceEqual([cardId]) &&
            game.CardMovements.Count == before && View(game, Owner).Hand.Any(card => card.Id == cardId),
            "The selected hand entity is publicly shown before any declaration choice without moving it.");
    }

    private static PendingDecision ReachNames(GameEngine game, int declarer)
    {
        Reach(game, prompt => prompt.PlayerSeat == declarer && prompt.SkillPrompt?.SkillId == Jiaozhao && Names(prompt).Length != 0);
        return P(game)!;
    }

    private static void ChooseName(GameEngine game, CardKind kind)
    {
        Answer(game, choice => choice.Parameters.GetValueOrDefault("kind") == kind.ToString());
        ReachPlay(game, Owner);
    }

    private static void PlayConverted(GameEngine game, int cardId, LegalActionKind kind, int[] targets)
    {
        var action = Converted(game, cardId).Single(legal => legal.Kind == kind && legal.TargetSeats.SequenceEqual(targets));
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId,
            action.PlayedCardKind, action.TargetCardId) { ConversionSource = action.ConversionSource });
    }

    private static void UseDriver(GameEngine game, string action, int[] cards, int[]? targets = null)
    {
        var prompt = P(game)!;
        Accept(game, new UseProgramSkillCommand(prompt.PlayerSeat, Driver, action, cards, targets ?? [],
            game.Revision, prompt.PromptId));
    }

    private static void FinishRivalsAndReturnToOwner(GameEngine game)
    {
        NextPlay(game, Across);
        NextPlay(game, Neighbor);
        NextPlay(game, Owner);
    }

    private static void NextPlay(GameEngine game, int seat)
    {
        EndPlay(game);
        Reach(game, prompt => IsPlay(prompt, seat) || IsDriverOffer(prompt));
        if (IsDriverOffer(P(game)!)) Skip(game);
        ReachPlay(game, seat);
    }

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static void ReachPlay(GameEngine game, int seat) => Reach(game, prompt => IsPlay(prompt, seat));
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsDriverOffer(PendingDecision prompt) =>
        prompt.SkillPrompt?.SkillId == Driver && prompt.Choices.Any(choice => Action(choice) == "activate");
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string[] Names(PendingDecision prompt) => prompt.Choices.Select(choice =>
        choice.Parameters.GetValueOrDefault("kind")).OfType<string>().ToArray();
    private static bool OfferedDeclaration(GameEngine game) => game.GetLegalActions(Owner).Any(action =>
        action.ProgramSkillId == Jiaozhao && action.ProgramActivationId == Declaration);
    private static IEnumerable<LegalAction> Converted(GameEngine game, int cardId) => game.GetLegalActions(Owner)
        .Where(action => action.CardId == cardId && action.ConversionSource?.SkillId == Jiaozhao);
    private static CardSnapshot ShownCard(GameEngine game, int[]? except = null) =>
        View(game, Owner).Hand.First(card => except is null || !except.Contains(card.Id));
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static int Draws(GameEngine game) => Facts<CardsDrawnEvent>(game).Where(fact => fact.PlayerSeat == Owner).Sum(fact => fact.Count);

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertReplay(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine restored) => Require(
        game.CardMovements.SequenceEqual(restored.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "The accepted command prefix reconstructs exact physical movement and all four private views.");

    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 72).Select(index =>
        new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[]? stock = null)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock ?? Stock()));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [Owner, Rival, Across, Neighbor], HumanRole = Role.Lord, ModeId = Mode,
            UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jiaozhao", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new OwnerBuilder(builder), General);
            var helper = SkillProgramCatalog.LoadCurrent(
                """
                {"skills":[{"id":"fixture:anniversary-jie-guo-huang-hou-driver","revision":1,
                  "modifiers":[{"id":"retain-hand","query":"handLimit","operation":"add","value":20,"priority":0}],
                  "activations":[
                    {"id":"damage-one","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                     "usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":1}]},
                    {"id":"damage-two","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving",
                     "usesPerTurn":null,"effects":[{"op":"damage","target":"selectedTarget","amount":2}]},
                    {"id":"damage-self","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving",
                     "usesPerTurn":null,"effects":[{"op":"damage","target":"owner","amount":1}]},
                    {"id":"leave-and-return","minCards":1,"maxCards":1,"sourceZones":["hand"],"minTargets":0,"maxTargets":0,
                     "targetKind":"anyLiving","usesPerTurn":null,"effects":[
                      {"op":"captureSelectedCards","target":"owner","resultBind":"fixture-card"},
                      {"op":"moveBoundCards","target":"owner","sourceBind":"fixture-card","destination":"drawPileTop","awaitMovementTriggers":true},
                      {"op":"draw","target":"owner","amount":1,"awaitMovementTriggers":true}]}],
                  "triggers":[{"id":"extra-play","window":"playEnding","subject":"owner","turnOwnerScope":"own",
                   "optional":true,"usageScope":"game","usageLimit":1,"effects":[
                    {"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                    {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                """,
                """
                {"schemaVersion":3,"skills":{"fixture:anniversary-jie-guo-huang-hou-driver":{
                  "name":"测试用规则","description":"提交伤害、额外出牌阶段和手牌重入。"}}}
                """);
            builder.AddSkill(new(Driver, "测试用规则", "提交实际结算。")
                { Program = helper.Programs[Driver], ProgramPresentation = helper.Presentations[Driver] });
            builder.AddGeneral(new(Generals[Rival], Generals[Rival], "", Driver, "qun", 4));
            foreach (var id in Generals.Skip(2))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "界郭皇后回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "界郭皇后回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class OwnerBuilder(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] } : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
