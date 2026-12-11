using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieZhongHuiChecks
{
    private const string General = "card:anniversary-jie-zhong-hui";
    private const string Quanji = "card:anniversary-jie-quanji";
    private const string Zili = "card:anniversary-jie-zili";
    private const string Paiyi = "card:anniversary-jie-paiyi";
    private const string DrawAuthority = "draw-authority", DamageAuthority = "damage-authority";
    private const string Driver = "fixture:anniversary-jie-zhong-hui-driver";
    private const string Rende = "classic:rende";
    private const string Mode = "identity:classic-anniversary-jie-zhong-hui";
    private const string Deck = "fixture:anniversary-jie-zhong-hui-deck";
    private const int Owner = 0, Rival = 1, Other = 2;
    private static readonly string[] Generals = [General, "fixture:anniversary-jie-zhong-hui-rival",
        "fixture:anniversary-jie-zhong-hui-peer", "fixture:anniversary-jie-zhong-hui-fourth"];

    public static void QuanjiDistinguishesTakingGivingAndEachDamagePoint()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "wei", BaseHp: 4 } general &&
            general.SkillIds.SequenceEqual([Quanji, Zili]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General) &&
            standard.Generals.ContainsKey("card:jie-zhong-hui"),
            "The independently registered Wei edition enters the classic draft alongside the local OL edition and must acquire Paiyi.");

        var stock = Stock();
        var (probe, _) = Start(stock, awakening: false);
        ReachPlay(probe, Owner);
        var ownHand = View(probe, Owner).Hand;
        var rivalHand = View(probe, Rival).Hand;
        var weapon = ownHand[0].Id;
        var offeredGift = ownHand[1].Id;
        var firstAuthority = ownHand[2].Id;
        var secondAuthority = ownHand[3].Id;
        var snatch = rivalHand[0].Id;
        var alcohol = rivalHand[1].Id;
        var slash = rivalHand[2].Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[snatch - 1] = new("standard:snatch", Suit.Spade, 3);
        stock[alcohol - 1] = new("standard:alcohol", Suit.Heart, 8);
        stock[slash - 1] = new("standard:slash", Suit.Club, 7);

        var (game, registry) = Start(stock, awakening: false);
        ReachPlay(game, Owner);
        Play(game, Owner, weapon, LegalActionKind.Equip);
        ReachPlay(game, Owner);
        Accept(game, new UseProgramSkillCommand(Owner, Rende, "give-and-heal-after-two", [offeredGift], [Rival],
            game.Revision, P(game)!.PromptId));
        ReachPlay(game, Owner);
        Require(game.CardMovements.Any(move => move.CardId == offeredGift && move.From == CardLocation.Hand(Owner) &&
            move.To == CardLocation.Hand(Rival)) && !Facts<ProgramBindingStartedEvent>(game).Any(fact => fact.SkillId == Quanji),
            "The owner's real Give does not offer Quanji despite the rival receiving its physical card.");

        EndPlay(game, Owner);
        ReachPlay(game, Rival);
        Play(game, Rival, snatch, LegalActionKind.Snatch, Owner, weapon);
        Reach(game, IsQuanjiOffer);
        Require(game.CardMovements.Any(move => move.CardId == weapon && move.From == CardLocation.Equipment(Owner) &&
            move.To == CardLocation.Processing) && game.CardMovements.Any(move => move.CardId == weapon &&
            move.To == CardLocation.Hand(Rival)), "The gain trigger follows the completed native Snatch, including its intermediate zone.");
        game = Cold(game, registry);
        PlaceAuthority(game, firstAuthority);
        ReachPlay(game, Rival);

        Play(game, Rival, alcohol, LegalActionKind.Alcohol);
        ReachPlay(game, Rival);
        Play(game, Rival, slash, LegalActionKind.Slash, Owner);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner });
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Reach(game, IsQuanjiOffer);
        Require(Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Rival, TargetSeat: Owner, Amount: 2 },
            "The alcoholic Slash deals two actual points in a single damage application.");
        var firstOffer = P(game)!.PromptId;
        Skip(game);
        Reach(game, IsQuanjiOffer);
        Require(P(game)!.PromptId != firstOffer && Authority(game).SequenceEqual([firstAuthority]),
            "Declining one damage point leaves a distinct offer for the other point.");
        PlaceAuthority(game, secondAuthority);
        ReachPlay(game, Rival);
        Require(Authority(game).ToHashSet().SetEquals([firstAuthority, secondAuthority]) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact is { SkillId: Quanji, Activated: true, Completed: true }) == 2 &&
            Facts<ProgramBindingResolvedEvent>(game).Any(fact => fact is { SkillId: Quanji, BindingId: "taken-card-authority", Completed: true }) &&
            Facts<ProgramBindingResolvedEvent>(game).Any(fact => fact is { SkillId: Quanji, BindingId: "received-damage-authority", Completed: true }),
            "The take and accepted damage point each store exactly one of Zhong Hui's own original hand cards.");

        for (var seat = Rival; seat < game.PlayerCount; seat++)
        {
            EndPlay(game, seat);
            ReachPlay(game, (seat + 1) % game.PlayerCount);
        }
        var owner = View(game, Owner);
        Require(owner.HandLimit == owner.Hp + 2 && !owner.Skills!.Any(skill => skill.ContentId == Paiyi),
            "Two actual authority entries add two to the wounded owner's hand ceiling while still below the awakening threshold.");
        AssertReplay(game, registry);
    }

    public static void ZiliPaysBothBenefitsAndPaiyiRenewsEachOptionInAnInsertedPlay()
    {
        var (foreign, _) = Start(Stock(), awakening: true, zhongHuiSeat: Rival);
        ReachPlay(foreign, Owner);
        Require(View(foreign, Rival).Hp == 2 && View(foreign, Rival).MaxHp == 4 &&
            !Facts<SkillAwakenedEvent>(foreign).Any(fact => fact.SkillId == Zili),
            "Having three paid-zone cards cannot awaken Zhong Hui during another player's Preparation.");
        EndPlay(foreign, Owner);
        ReachPlay(foreign, Rival);
        Require(Facts<SkillAwakenedEvent>(foreign).Single(fact => fact.SkillId == Zili) is { PlayerSeat: Rival, MaximumHp: 3 },
            "The same seeded authority awakens the holder when their own Preparation is reached.");

        var (game, registry) = Start(Stock(), awakening: true);
        ReachPlay(game, Owner);
        var authority = Authority(game);
        var turn = game.State.TurnNumber;
        var owner = View(game, Owner);
        var awakening = Facts<ProgramBindingStartedEvent>(game).Single(fact =>
            fact is { SkillId: Zili, BindingId: "authority-awakening", OwnerSeat: Owner });
        Require(authority.Length == 3, "The awakening leaves all three original authority entities in their pile.");
        Require(owner is { Hp: 4, MaxHp: 4 } &&
            Facts<RecoveryAppliedEvent>(game).Single(fact => fact.TargetSeat == Owner)
                is { SourceSeat: Owner, Amount: 1, RemainingHp: 4 } &&
            Facts<MaximumHpChangedEvent>(game).Single(fact => fact.SkillId == Zili)
                is { PlayerSeat: Owner, Delta: -1, MaximumHp: 4 },
            $"The identity Lord enters at 3/5, heals one and loses one maximum health. Observed {owner.Hp}/{owner.MaxHp}.");
        Require(Facts<ProgramDrawCompletedEvent>(game).Single(fact => fact.FrameId == awakening.FrameId)
                is { RecipientSeat: Owner, RequestedCount: 2, ActualDrawCount: 2 },
            "The same real preparation draws two through Zili's original program.");
        Require(owner.Skills!.Any(skill => skill.ContentId == Paiyi) &&
            Facts<SkillAwakenedEvent>(game).Single(fact => fact.SkillId == Zili)
                .AcquiredSkillIds.SequenceEqual([Paiyi]),
            "The real awakening assembles the distinct Paiyi grant exactly once.");

        VerifyPaiyi(ref game, registry, authority);
        EndPlay(game, Owner);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Driver || prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
        if (P(game)!.SkillPrompt?.SkillId == Driver)
        {
            Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Owner]));
            ReachPlay(game, Owner);
        }
        Require(game.State.TurnNumber == turn &&
            Facts<ProgramPhaseScheduledEvent>(game).Count(fact => fact.SkillId == Driver && fact.Started) == 1,
            "A real inserted Play supplies a distinct phase inside the same actual turn.");
        VerifyLastAuthority(game, authority[1]);
        AssertReplay(game, registry);
    }

    private static void VerifyPaiyi(ref GameEngine game, ContentRegistry registry, int[] authority)
    {
        Require(OfferedOptions(game).Order().SequenceEqual([DamageAuthority, DrawAuthority]),
            "Both paid options are available in the first actual Play.");
        UsePaiyi(game, DamageAuthority, authority[2]);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Paiyi && prompt.Choices.Any(choice => Action(choice) == "select-targets"));
        var possibleGroups = P(game)!.Choices.Where(choice => Action(choice) == "select-targets").ToArray();
        Require(Authority(game).SequenceEqual(authority.Take(2)) &&
            possibleGroups.Max(choice => choice.Targets.Count) == 2 &&
            possibleGroups.Any(choice => choice.Targets.Count == 0) &&
            possibleGroups.Any(choice => choice.Targets.SequenceEqual([Owner])) &&
            game.CardMovements.Any(move => move.CardId == authority[2] && move.From == CardLocation.Authority(Owner) &&
                move.To == CardLocation.DiscardPile),
            "Paiyi discards the selected card before offering zero to two damage targets, which can include Zhong Hui.");
        game = Cold(game, registry);
        Answer(game, choice => Action(choice) == "select-targets" && choice.Targets.Order().SequenceEqual([Rival, Other]));
        ReachPlay(game, Owner);
        Require(Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceSeat == Owner)
                .Select(fact => (fact.TargetSeat, fact.Amount)).SequenceEqual([(Rival, 1), (Other, 1)]) &&
            OfferedOptions(game).SequenceEqual([DrawAuthority]),
            "The paid damage option settles once per designated target and leaves the draw option available.");

        var before = Draws(game, Owner);
        UsePaiyi(game, DrawAuthority, authority[0]);
        ChooseDrawTarget(game, Owner);
        ReachPlay(game, Owner);
        Require(Draws(game, Owner) == before + 1 && Authority(game).SequenceEqual([authority[1]]) && OfferedOptions(game).Length == 0,
            "The independent draw option can target Zhong Hui, uses its own after-payment count and consumes the final option for this phase.");
    }

    private static void VerifyLastAuthority(GameEngine game, int card)
    {
        Require(OfferedOptions(game).Order().SequenceEqual([DamageAuthority, DrawAuthority]),
            "Both used options reappear in another actual Play of the same turn.");
        var before = Draws(game, Rival);
        UsePaiyi(game, DrawAuthority, card);
        ChooseDrawTarget(game, Rival);
        ReachPlay(game, Owner);
        Require(Draws(game, Rival) == before + 1 && Authority(game).Length == 0 && OfferedOptions(game).Length == 0,
            "Spending the last authority still draws one because the post-payment X has a minimum of one.");
    }

    private static void UsePaiyi(GameEngine game, string option, int card) =>
        Accept(game, new UseProgramSkillCommand(Owner, Paiyi, option, [card], [], game.Revision, P(game)!.PromptId));

    private static void ChooseDrawTarget(GameEngine game, int seat)
    {
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Paiyi && prompt.Choices.Any(choice => Action(choice) == "select-target"));
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([seat]));
    }

    private static string[] OfferedOptions(GameEngine game) => game.GetLegalActions(Owner)
        .Where(action => action.ProgramSkillId == Paiyi).Select(action => action.ProgramActivationId!).Distinct().ToArray();

    private static void PlaceAuthority(GameEngine game, int card)
    {
        var before = Draws(game, Owner);
        Activate(game);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Quanji } &&
            prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card"));
        Require(Draws(game, Owner) == before + 1 && P(game)!.IsPrivate &&
            game.CreateSnapshot(Rival).PendingDecision is null,
            "The native draw completes and only Zhong Hui can choose the exact original hand payment.");
        Answer(game, choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([card]));
    }

    private static bool IsQuanjiOffer(PendingDecision prompt) =>
        prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Quanji } && prompt.Choices.Any(choice => Action(choice) == "activate");

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind,
        int? target = null, int? targetCard = null)
    {
        var action = game.GetLegalActions(actor).Single(legal => legal.CardId == card && legal.Kind == kind &&
            (target is null || legal.TargetSeats.SequenceEqual([target.Value])) && legal.TargetCardId == targetCard);
        Accept(game, new PlayCardCommand(actor, card, action.TargetSeats, game.Revision, P(game)!.PromptId,
            action.PlayedCardKind, action.TargetCardId));
    }

    private static void ReachPlay(GameEngine game, int seat) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat);

    private static void EndPlay(GameEngine game, int seat) =>
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();
    private static int Draws(GameEngine game, int seat) => game.CardMovements.Count(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));
    private static int[] Authority(GameEngine game) => game.CreateCardZoneDiagnostics()
        .Where(card => card.Location == CardLocation.Authority(Owner)).OrderBy(card => card.ZoneIndex).Select(card => card.CardId).ToArray();
    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 48)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void AssertReplay(GameEngine game, ContentRegistry registry) => AssertSame(game,
        GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(
        game.CardMovements.SequenceEqual(copy.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold restore and command replay keep movements, exact choice effects and every private seat view.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, bool awakening,
        int zhongHuiSeat = Owner)
    {
        var generals = Generals.ToArray();
        (generals[Owner], generals[zhongHuiSeat]) = (generals[zhongHuiSeat], generals[Owner]);
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, awakening, generals));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } draft)
        {
            Accept(game, new SelectGeneralCommand(draft.PlayerSeat, generals[draft.PlayerSeat], game.Revision, draft.PromptId));
            Reach(game, _ => true);
        }
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool awakening, IReadOnlyList<string> generals) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-zhong-hui", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var owner = new OwnerBuilder(builder, awakening);
            if (awakening)
            {
                CharacterFixtureContent.Register(owner, General);
                var helper = SkillProgramCatalog.LoadCurrent(
                    """
                    {"skills":[{"id":"fixture:anniversary-jie-zhong-hui-driver","revision":1,"triggers":[
                      {"id":"seed-authority","window":"gameStarting","subject":"owner","optional":false,"effects":[
                        {"op":"draw","target":"owner","amount":3,"resultBind":"fixture-drawn","awaitMovementTriggers":true},
                        {"op":"moveBoundCards","target":"owner","sourceBind":"fixture-drawn","destination":"ownerPersistentZone",
                         "destinationZone":"authority","awaitMovementTriggers":true}]},
                      {"id":"extra-play","window":"playEnding","subject":"owner","turnOwnerScope":"own","optional":false,"usageScope":"game","usageLimit":1,
                       "effects":[{"op":"selectTarget","target":"owner","targetKind":"currentTurnPlayer"},
                                  {"op":"insertPhase","target":"selectedTarget","phase":"play","phaseContinuation":"beforeNormalPreparation"}]}]}]}
                    """,
                    """
                    {"schemaVersion":3,"skills":{"fixture:anniversary-jie-zhong-hui-driver":{"name":"测试置权","description":"布置权并插入一次出牌阶段。"}}}
                    """);
                builder.AddSkill(new(Driver, "测试置权", "布置权并插入一次出牌阶段。")
                    { Program = helper.Programs[Driver], ProgramPresentation = helper.Presentations[Driver] });
            }
            else
            {
                CharacterFixtureContent.Register(owner, General, "classic:liu-bei");
            }

            foreach (var id in generals.Where(id => id != General))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "一将成名界钟会回归牌堆", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "一将成名界钟会回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: generals));
        }
    }

    private sealed class OwnerBuilder(IContentRegistryBuilder builder, bool awakening) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { InitialHp = awakening ? 2 : null, AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], awakening ? Driver : Rende] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
