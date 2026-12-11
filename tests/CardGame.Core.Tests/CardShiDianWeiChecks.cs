using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardShiDianWeiChecks
{
    private const string General = "card:shi-dian-wei", Kuangji = "card:shi-kuangji";
    private const string Activation = "discard-and-slash", Driver = "fixture:shi-dian-wei-driver";
    private const string Mode = "identity:classic-shi-dian-wei", Deck = "fixture:shi-dian-wei-deck";
    private const string FixtureLion = "fixture:shi-dian-wei-silver-lion";
    private const int Owner = 0, First = 1, Across = 2, Last = 3;
    private static readonly string[] Generals =
        [General, "fixture:shi-dian-wei-first", "fixture:shi-dian-wei-across", "fixture:shi-dian-wei-last"];

    public static void KuangjiPaysOneHolderAndSlashesAnotherWithReplay()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { BaseHp: 5, FactionId: "wei" } &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The Wei five-HP general is available in the classic identity pool.");

        var stock = Stock();
        var (probe, _) = Start(stock);
        var weapon = View(probe, Owner).Hand[^1].Id;
        stock[weapon - 1] = new("standard:crossbow", Suit.Club, 1);
        var (game, registry) = Start(stock);
        var equip = game.GetLegalActions(Owner).Single(action => action.CardId == weapon && action.Kind == LegalActionKind.Equip);
        Accept(game, new PlayCardCommand(Owner, weapon, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        Accept(game, new UseProgramSkillCommand(Owner, Driver, "take-hit", [], [], game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        var before = View(game, Owner);
        var payment = before.Hand[0].Id;
        StartKuangji(game, Owner);
        Reach(game, IsKuangji);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([payment]));
        Reach(game, prompt => IsKuangji(prompt) && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Across])));
        Answer(game, choice => choice.Targets.SequenceEqual([Across]));
        Reach(game, prompt => IsDodge(prompt, Across));
        var use = CurrentSlash(game, Across);
        game = Cold(game, registry);
        Answer(game, Pass);
        Reach(game, OwnerPlay);
        var after = View(game, Owner);
        Require(game.CardMovements.Count(move => move.CardId == payment && move.From == CardLocation.Hand(Owner) &&
            move.To == CardLocation.DiscardPile) == 1 &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceCardUseResolutionId == use.Id &&
                fact is { SourceSeat: Owner, TargetSeat: Across, Amount: 1 }) == 1 &&
            after.Hp == before.Hp + 1 && after.HandCount == before.HandCount,
            "Paying own Hand material and damaging a distant independent target heals and draws exactly one.");
        var repeat = game.GetLegalActions(Owner).Single(action => action.ProgramSkillId == Kuangji && action.ProgramActivationId == Activation);
        Require(!repeat.SelectableTargetSeats.Contains(Owner) && repeat.SelectableTargetSeats.Contains(First),
            "The payment holder's limit does not consume a different holder's activation.");
        var rejected = game.Submit(new UseProgramSkillCommand(Owner, Kuangji, Activation, [], [Owner], game.Revision, P(game)!.PromptId));
        Require(!rejected.Accepted, "The same payment holder is rejected by the public command in the current Play phase.");

        var priorHp = after.Hp;
        var priorDraws = Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner);
        var movementStart = game.CardMovements.Count;
        StartKuangji(game, First);
        Reach(game, IsKuangji);
        var hidden = P(game)!.Choices.Single(choice => choice.Id.Value.EndsWith(".hidden-hand", StringComparison.Ordinal));
        Require(hidden.Cards.Count == 0 && P(game)!.ValidCardIds.Count == 0,
            "The foreign payee's hidden Hand options do not expose physical card IDs.");
        Answer(game, choice => choice.Id == hidden.Id);
        Reach(game, prompt => IsKuangji(prompt) && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Last])));
        Answer(game, choice => choice.Targets.SequenceEqual([Last]));
        Reach(game, prompt => IsDodge(prompt, Last));
        var foreignUse = CurrentSlash(game, Last);
        Answer(game, Pass);
        Reach(game, OwnerPlay);
        Require(game.CardMovements.Skip(movementStart).Count(move => move.From == CardLocation.Hand(First) &&
            move.To == CardLocation.DiscardPile) == 1 &&
            Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceCardUseResolutionId == foreignUse.Id && fact.TargetSeat == Last) &&
            View(game, Owner).Hp == priorHp - 1 && Facts<CardsDrawnEvent>(game).Count(fact => fact.PlayerSeat == Owner) == priorDraws,
            "Paying another holder's card costs the owner one HP after its Slash even when that Slash hits.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (dodgedGame, _) = Start(stock);
        var dodgedBefore = View(dodgedGame, Owner);
        StartKuangji(dodgedGame, Owner);
        Reach(dodgedGame, IsKuangji);
        Answer(dodgedGame, choice => choice.Cards.SequenceEqual([dodgedBefore.Hand[0].Id]));
        Reach(dodgedGame, prompt => IsKuangji(prompt) && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Across])));
        Answer(dodgedGame, choice => choice.Targets.SequenceEqual([Across]));
        Reach(dodgedGame, prompt => IsDodge(prompt, Across));
        Answer(dodgedGame, choice => choice.Cards.Count == 1);
        Reach(dodgedGame, OwnerPlay);
        Require(View(dodgedGame, Owner).Hp == dodgedBefore.Hp - 1 && !Facts<DamageAppliedEvent>(dodgedGame).Any() &&
            View(dodgedGame, Owner).HandCount == dodgedBefore.HandCount - 1,
            "An own-paid Slash that misses costs one HP and issues no draw.");
    }

    public static void KuangjiSilverLionSettlesDiscardBeforeSlashReward()
    {
        var stock = Stock();
        var (probe, _) = Start(stock, ownerInitialHp: 1);
        var armor = View(probe, Owner).Hand[0].Id;
        stock[armor - 1] = new(FixtureLion, Suit.Club, 1);
        var (game, registry) = Start(stock, ownerInitialHp: 1);
        var equip = game.GetLegalActions(Owner).Single(action => action.Kind == LegalActionKind.Equip && action.CardId == armor);
        Accept(game, new PlayCardCommand(Owner, armor, equip.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);
        var before = View(game, Owner);
        Require(before.MaxHp - before.Hp >= 2, "The owner can receive both one-point recoveries.");

        StartKuangji(game, Owner);
        Reach(game, IsKuangji);
        Answer(game, choice => choice.Cards.SequenceEqual([armor]));
        Reach(game, prompt => IsKuangji(prompt) && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Across])));

        var discard = Facts<NativeLogicalDiscardInvocationRecordedEvent>(game)
            .Single(fact => fact.Reason.Value == "skill-program.card:shi-kuangji.cost");
        var material = Facts<NativeLogicalDiscardMaterialCompletedEvent>(game)
            .Single(fact => fact.InvocationId == discard.InvocationId);
        var armorRecovery = Facts<SilverLionRemovedRecoveryEvent>(game).Single();
        Require(discard is { SubjectSeat: Owner, ActualCount: 1, HandCount: 0 } && material.CardId == armor &&
            material.From == CardLocation.Equipment(Owner) && material.To == CardLocation.DiscardPile &&
            armorRecovery is { PlayerSeat: Owner, RecoveredAmount: 1 } && armorRecovery.Reason == discard.Reason &&
            View(game, Owner).Hp == before.Hp + 1 && !Facts<CardUseDeclaredEvent>(game)
                .Any(fact => fact is { CardId: 0, CardKind: CardKind.Slash, SourceSeat: Owner }),
            "The real discarded armor completes its native recovery before the independent Slash target is chosen.");

        game = Cold(game, registry);
        Answer(game, choice => choice.Targets.SequenceEqual([Across]));
        Reach(game, prompt => IsDodge(prompt, Across));
        var slash = CurrentSlash(game, Across);
        Answer(game, Pass);
        Reach(game, OwnerPlay);
        Require(Facts<RecoveryAppliedEvent>(game).Where(fact => fact.TargetSeat == Owner)
                .SequenceEqual([new(Owner, Owner, 1, before.Hp + 1), new(Owner, Owner, 1, before.Hp + 2)]) &&
            Facts<SilverLionRemovedRecoveryEvent>(game).Count() == 1 &&
            Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceCardUseResolutionId == slash.Id && fact.TargetSeat == Across) == 1 &&
            View(game, Owner).HandCount == before.HandCount + 1,
            "After the actual Slash hits, Kuangji applies its own one-point recovery and one draw without repeating the armor recovery.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    public static void KuangjiLethalLossResumesTypedActivationAfterRescue()
    {
        var stock = Stock();
        var (probe, _) = Start(stock, ownerInitialHp: 1);
        var hand = View(probe, Owner).Hand;
        var peach = hand[0].Id;
        var payment = hand[1].Id;
        stock[peach - 1] = new("standard:peach", Suit.Heart, 3);
        var (game, registry) = Start(stock, ownerInitialHp: 1);
        if (View(game, Owner).Hp == 2)
        {
            Accept(game, new UseProgramSkillCommand(Owner, Driver, "take-hit", [], [], game.Revision, P(game)!.PromptId));
            Reach(game, OwnerPlay);
        }
        Require(View(game, Owner).Hp == 1, "The active owner has one HP before the missed Slash.");
        var damageBefore = Facts<DamageAppliedEvent>(game).ToArray();
        StartKuangji(game, Owner);
        Reach(game, IsKuangji);
        Answer(game, choice => choice.Cards.SequenceEqual([payment]));
        Reach(game, prompt => IsKuangji(prompt) && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Across])));
        Answer(game, choice => choice.Targets.SequenceEqual([Across]));
        Reach(game, prompt => IsDodge(prompt, Across));
        var slash = CurrentSlash(game, Across);
        Answer(game, choice => choice.Cards.Count == 1);
        Reach(game, prompt => prompt is { Kind: DecisionKind.RescueDying, PlayerSeat: Owner });
        var dying = game.ResolutionStack.OfType<DyingFrame>().Single();
        var producer = game.ResolutionStack.OfType<KuangjiFrame>().Single(frame => frame.Id == dying.ParentFrameId);
        Require(dying is { VictimSeat: Owner, KillerSeat: null, Continuation: DyingContinuationKind.NativeRuleHpLoss } &&
            producer is { Stage: KuangjiStage.HpLoss, NativeRuleHpLossTargetSeat: Owner, SlashCausedDamage: false } &&
            producer.SlashUseId == slash.Id && View(game, Owner).Hp == 0 &&
            Facts<ProgramSkillHpLostEvent>(game).Count(fact => fact.FrameId == producer.Id && fact is
                { SkillId: Kuangji, TargetSeat: Owner, Amount: 1, RemainingHp: 0 }) == 1 &&
            Facts<DamageAppliedEvent>(game).SequenceEqual(damageBefore),
            "A missed Slash sends the paid activation into killerless, non-damage HP loss.");
        Require(game.CreateSnapshot(Owner).PendingDecision is { IsPrivate: true } rescue &&
            rescue.Choices.Any(choice => choice.Cards.SequenceEqual([peach])) &&
            new[] { First, Across, Last }.All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Only the owner sees the private rescue using the retained Peach.");

        var unrescued = Cold(game, registry);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([peach]));
        Reach(game, OwnerPlay);
        Require(View(game, Owner) is { Hp: 1, IsAlive: true } && !game.ResolutionStack.OfType<KuangjiFrame>().Any() &&
            Facts<DamageAppliedEvent>(game).SequenceEqual(damageBefore) &&
            Facts<ProgramSkillHpLostEvent>(game).Count(fact => fact.FrameId == producer.Id && fact.SkillId == Kuangji) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == slash.Id) == 1 &&
            Facts<CardUseDeclaredEvent>(game).Count(fact => fact is { CardId: 0, CardKind: CardKind.Slash, SourceSeat: Owner }) == 1 &&
            game.CardMovements.Count(move => move.CardId == peach && move.From == CardLocation.Hand(Owner)) == 1,
            "Rescue returns to the original Play phase without losing HP again or reissuing the completed Slash.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        Answer(unrescued, Pass);
        for (var step = 0; unrescued.State.Status != EngineStatus.Completed && step < 100; step++)
        {
            if (P(unrescued) is { Kind: DecisionKind.RescueDying })
                Answer(unrescued, Pass);
            else
                Accept(unrescued, new AdvanceOneStepCommand(unrescued.Revision));
        }
        Require(unrescued.State.Status == EngineStatus.Completed && unrescued.State.Winner != Winner.None &&
            !View(unrescued, Owner).IsAlive && !unrescued.ResolutionStack.OfType<KuangjiFrame>().Any() &&
            Facts<PlayerDiedEvent>(unrescued).Single() is { VictimSeat: Owner, KillerSeat: null },
            "Passing rescue resolves the lord's death and ends the match without an attributed killer.");
        _ = Cold(unrescued, registry);
        AssertSame(unrescued, GameReplay.Replay(unrescued.CreateCheckpoint().Options, unrescued.AcceptedCommands, registry));
    }

    public static void HuiruiUsesDamageCardOccurrencesAndExpiresAtTargetsTurnEnd()
    {
        var stock = Stock();
        var (probe, _) = Start(stock, handSize: 2, firstHp: 2);
        var duels = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var slashes = View(probe, First).Hand.Select(card => card.Id).ToArray();
        foreach (var id in duels)
            stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        foreach (var id in slashes)
            stock[id - 1] = new("standard:slash", Suit.Club, 2);

        var (game, registry) = Start(stock, handSize: 2, firstHp: 2);
        PlayFirstContestedDuel(game, duels[0], slashes[0]);
        var before = View(game, Owner);
        Require(View(game, First) is { Hp: 2, HandCount: 1 } && before.HandCount == 1,
            "The first Duel leaves the defender with an available Slash and both thresholds unmet at designation.");
        game = Cold(game, registry);
        PlayDuel(game, duels[1]);
        Reach(game, OwnerPlay);
        var second = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == duels[1]);
        Require(View(game, First) is { Hp: 1, HandCount: 1 } && View(game, Owner).HandCount == before.HandCount &&
            Facts<DamageAppliedEvent>(game).Any(fact => fact.SourceCardUseResolutionId == second.ResolutionId &&
                fact is { SourceSeat: Owner, TargetSeat: First, Amount: 1 }),
            "The second actual Duel meets both thresholds, draws one and resolves despite a live opposing Slash.");

        ReachNextPlay(game, First);
        Require(View(game, First).HandLimit == 0, "The accumulated hand limit penalty still applies on the target's own turn.");
        foreach (var next in new[] { Across, Last, Owner, First })
            ReachNextPlay(game, next);
        Require(View(game, First).HandLimit == 1, "The penalty expires after the target's actual turn ends.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        var (drawOnly, _) = Start(stock, handSize: 2, firstHp: 3);
        PlayFirstContestedDuel(drawOnly, duels[0], slashes[0]);
        var drawOnlyBefore = View(drawOnly, Owner);
        PlayDuel(drawOnly, duels[1]);
        Reach(drawOnly, IsDuelResponse);
        Require(View(drawOnly, Owner).HandCount == drawOnlyBefore.HandCount &&
            P(drawOnly)!.Choices.Any(choice => choice.Cards.SequenceEqual([slashes[1]])),
            "A hand-count-only qualifying designation draws while the second native Duel can still be answered.");
        Answer(drawOnly, Pass);
        Reach(drawOnly, OwnerPlay);
        ReachNextPlay(drawOnly, First);
        Require(View(drawOnly, First).HandLimit == View(drawOnly, First).Hp,
            "The independent hand-count effect leaves the defender's hand limit at normal HP.");

        var (limitOnly, _) = Start(stock, handSize: 2, firstHp: 1);
        PlayFirstContestedDuel(limitOnly, duels[0], slashes[0]);
        Require(View(limitOnly, Owner).HandCount == 1 && View(limitOnly, First).Hp == 1,
            "The independent HP threshold leaves the Duel response available and draws no card.");
        ReachNextPlay(limitOnly, First);
        Require(View(limitOnly, First).HandLimit == 0, "The HP-only branch reduces hand limit without the draw branch.");
    }

    private static void StartKuangji(GameEngine game, int holder) =>
        Accept(game, new UseProgramSkillCommand(Owner, Kuangji, Activation, [], [holder], game.Revision, P(game)!.PromptId));

    private static CardUseFrame CurrentSlash(GameEngine game, int target) => game.ResolutionStack.OfType<CardUseFrame>()
        .Single(frame => frame is { CardId: 0, CardKind: CardKind.Slash, SourceSeat: Owner } &&
            frame.TargetSeats.SequenceEqual([target]));

    private static void PlayFirstContestedDuel(GameEngine game, int duel, int slash)
    {
        PlayDuel(game, duel);
        Reach(game, IsDuelResponse);
        Answer(game, choice => choice.Cards.SequenceEqual([slash]));
        Reach(game, OwnerPlay);
    }

    private static void PlayDuel(GameEngine game, int card)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.CardId == card && item.Kind == LegalActionKind.Duel &&
            item.TargetSeats.SequenceEqual([First]) && item.ConversionSource is null);
        Accept(game, new PlayCardCommand(Owner, card, action.TargetSeats, game.Revision, P(game)!.PromptId));
    }

    private static void ReachNextPlay(GameEngine game, int next)
    {
        var play = P(game)!;
        Accept(game, new EndPlayPhaseCommand(play.PlayerSeat, game.Revision, play.PromptId));
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == next);
    }

    private static bool IsKuangji(PendingDecision prompt) => prompt is
        { Kind: DecisionKind.ProgramTrigger, PlayerSeat: Owner, SkillPrompt.SkillId: Kuangji };
    private static bool IsDodge(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.RespondDodge &&
        prompt.PlayerSeat == seat && prompt.IncomingCard == CardKind.Slash;
    private static bool IsDuelResponse(PendingDecision prompt) => prompt is
        { Kind: DecisionKind.RespondSlash, PlayerSeat: First, IncomingCard: CardKind.Duel };
    private static bool Pass(PromptChoice choice) => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage" ||
        choice.Cards.Count == 0 && choice.Targets.Count == 0;
    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(record => record.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        return restored;
    }

    private static void AssertSame(GameEngine game, GameEngine replay) => Require(
        game.CardMovements.SequenceEqual(replay.CardMovements) &&
        Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
        "Checkpoint restore and command replay preserve all views and the movement journal.");

    private static ContentDeckPhysicalCard[] Stock() => Enumerable.Range(0, 44)
        .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, int handSize = 4,
        int firstHp = 4, int? ownerInitialHp = null)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, handSize, firstHp, ownerInitialHp));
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

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, int handSize, int firstHp, int? ownerInitialHp) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shi-dian-wei", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            const string rules = """
                {"schemaVersion":__RULES_SCHEMA__,"skills":[{"id":"fixture:shi-dian-wei-driver","revision":1,
                  "activations":[{"id":"take-hit","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,
                    "targetKind":"anyLiving","usesPerTurn":1,"effects":[{"op":"damage","target":"owner","amount":1}]}]}]}
                """;
            const string presentation = """
                {"schemaVersion":3,"skills":{"fixture:shi-dian-wei-driver":{"name":"狂戟测试","description":"令技能拥有者受到伤害。"}}}
                """;
            var catalog = SkillProgramCatalog.Load(SkillProgramTestJson.CurrentSchema(rules), presentation);
            builder.AddSkill(new(Driver, "狂戟测试", "令技能拥有者受到伤害。") { Program = catalog.Programs[Driver] });
            CharacterFixtureContent.Register(new AdditionalSkillsBuilder(builder, ownerInitialHp), General);
            builder.AddGeneral(new(Generals[First], Generals[First], "", "standard:none", "qun", 4) { InitialHp = firstHp });
            foreach (var id in Generals.Skip(2))
                builder.AddGeneral(new(id, id, "", "standard:none", "qun", 4));
            if (stock.Any(card => card.CardDefinitionId == FixtureLion))
                builder.AddCard(new(FixtureLion, "白银狮子", "装备牌", "原生白银狮子", CardKind.SilverLion));
            builder.AddDeck(new(Deck, "势典韦回归牌堆", handSize, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "势典韦回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class AdditionalSkillsBuilder(IContentRegistryBuilder builder, int? ownerInitialHp) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == General
            ? general with { InitialHp = ownerInitialHp ?? general.InitialHp, AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Driver] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
