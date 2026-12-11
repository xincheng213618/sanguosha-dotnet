using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieBuLianShiChecks
{
    private const string General = "card:anniversary-jie-bu-lian-shi";
    private const string Anxu = "card:anniversary-jie-anxu", Zhuiyi = "card:anniversary-jie-zhuiyi";
    private const string Driver = "fixture:anniversary-jie-bu-lian-shi-driver";
    private const string Mode = "identity:anniversary-jie-bu-lian-shi", Deck = "fixture:anniversary-jie-bu-lian-shi-deck";
    private const int Actor = 0, Owner = 1, Lower = 2, Higher = 3;
    private static readonly string[] Generals = ["fixture:anxu-actor", General, "fixture:anxu-lower", "fixture:anxu-higher"];

    internal static void AnxuTransfersPrivateSlotAndAppliesIndependentBenefitsCold()
    {
        CheckAnxu(Suit.Heart, gap: 1, draw: 1, recover: 0);
        CheckAnxu(Suit.Spade, gap: 2, draw: 0, recover: 1);
        CheckAnxu(Suit.Heart, gap: 2, draw: 1, recover: 1);
    }

    internal static void ZhuiyiExcludesKillerAndUsesLivingCountCold()
    {
        var (game, registry) = Start(Suit.Heart);
        var firstVictim = new[] { Lower, Higher }.First(seat =>
            View(game, Owner).Role != Role.Rebel || View(game, seat).Role != Role.Rebel);
        var beneficiary = firstVictim == Lower ? Higher : Lower;
        Use(game, Actor, Driver, "fatal", firstVictim);
        FinishRescues(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        Require(!View(game, firstVictim).IsAlive, "The match is still running after an earlier actual death.");

        Use(game, Actor, Driver, "wound", beneficiary);
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        var before = View(game, beneficiary);
        Require(before.Hp == before.MaxHp - 1, "The surviving eligible beneficiary is wounded.");
        Use(game, Actor, Driver, "fatal", Owner);
        FinishRescues(game, prompt => prompt.SkillPrompt?.SkillId == Zhuiyi && HasAction(prompt, "activate"));
        Require(!View(game, Owner).IsAlive && View(game, Actor).IsAlive,
            "The owner's death opens Zhuiyi with its killer still alive.");
        game = Cold(game, registry);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Zhuiyi && HasAction(prompt, "select-target"));
        Require(P(game)!.Choices.Where(choice => choice.Targets.Count != 0)
            .SelectMany(choice => choice.Targets).SequenceEqual([beneficiary]),
            "Zhuiyi offers only the other living seat, excluding the living killer and the earlier dead seat.");
        Answer(game, choice => choice.Targets.SequenceEqual([beneficiary]));
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        var draw = game.Events.Single(entry => entry.Payload is CardsDrawnEvent { Count: 2 } drawn && drawn.PlayerSeat == beneficiary);
        var recovery = game.Events.Single(entry => entry.Payload is RecoveryAppliedEvent recovered && recovered.TargetSeat == beneficiary);
        Require(draw.Sequence < recovery.Sequence && View(game, beneficiary).HandCount == before.HandCount + 2 &&
            View(game, beneficiary).Hp == before.Hp + 1 && Facts<PlayerDiedEvent>(game).Last() is { VictimSeat: Owner, KillerSeat: Actor },
            "Zhuiyi draws exactly the two living seats' worth of cards and then heals its beneficiary.");
        _ = Cold(game, registry);
    }

    private static void CheckAnxu(Suit suit, int gap, int draw, int recover)
    {
        var (game, registry) = Start(suit);
        Use(game, Actor, Driver, "wound", Owner);
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        Use(game, Actor, Driver, gap == 1 ? "supply-one" : "supply-two", Higher);
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        Accept(game, new EndPlayPhaseCommand(Actor, game.Revision, P(game)!.PromptId));
        Reach(game, OwnerPlay);

        var owner = View(game, Owner);
        var lower = View(game, Lower);
        var higher = View(game, Higher);
        var picked = game.CreateCardZoneDiagnostics().Single(location => location.Location == CardLocation.Hand(Higher) && location.ZoneIndex == 0).CardId;
        Require(owner.Hp == owner.MaxHp - 1 && higher.HandCount - lower.HandCount == gap &&
            higher.Hand.Single(card => card.Id == picked).Suit == suit,
            "The fixture reaches actual Play with the intended wound, gap and suit at the selected physical slot.");
        Use(game, Owner, Anxu, "unequal-hand-transfer");
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Anxu && HasAction(prompt, "select-targets"));
        Require(!P(game)!.Choices.Any(choice => choice.Targets.Contains(Owner) || choice.Targets.SequenceEqual([Higher, Lower])),
            "The owner chooses two other seats and the native target choice assigns only the lower hand to receive.");
        Answer(game, choice => choice.Targets.SequenceEqual([Lower, Higher]));
        Reach(game, prompt => prompt is { PlayerSeat: Lower, SkillPrompt.SkillId: Anxu } && HasAction(prompt, "select-and-move-owned-card"));
        Require(P(game) is { IsPrivate: true } opaque && opaque.ValidCardIds.Count == 0 &&
            opaque.Choices.Count == higher.HandCount && opaque.Choices.All(choice => choice.Cards.Count == 0) &&
            Enumerable.Range(0, game.PlayerCount).Where(seat => seat != Lower)
                .All(seat => game.CreateSnapshot(seat).PendingDecision is null),
            "Only the lower-hand recipient sees the other player's opaque slots, with no physical card ids.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
        Reach(game, OwnerPlay);

        Require(game.CardMovements.Count(move => move.CardId == picked && move.To == CardLocation.Hand(Lower) &&
                move.Reason.Value == $"skill-program.{Anxu}.SelectAndMoveOwnedCard") == 1 &&
            Facts<ProgramCardsRevealedEvent>(game).Single(reveal => reveal.SkillId == Anxu).Cards.Select(card => card.Id).SequenceEqual([picked]) &&
            View(game, Lower).Hand.Any(card => card.Id == picked) && View(game, Lower).HandCount == lower.HandCount + 1 &&
            View(game, Higher).HandCount == higher.HandCount - 1,
            "The accepted slot moves its exact physical entity once, then publicly reveals that entity.");
        Require(View(game, Owner).HandCount == owner.HandCount + draw && View(game, Owner).Hp == owner.Hp + recover &&
            !game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Anxu),
            "The moved card's suit determines draw, the transfer's hand equality determines healing, and the phase use is consumed.");
        _ = Cold(game, registry);
    }

    private static void FinishRescues(GameEngine game, Func<PendingDecision, bool> ready)
    {
        while (true)
        {
            Reach(game, prompt => ready(prompt) || prompt.Kind == DecisionKind.RescueDying);
            if (ready(P(game)!)) return;
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "let-die");
        }
    }

    private static bool OwnerPlay(PendingDecision prompt) => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Owner };
    private static bool HasAction(PendingDecision prompt, string action) =>
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action);
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static void Use(GameEngine game, int seat, string skill, string activation, params int[] targets) =>
        Accept(game, new UseProgramSkillCommand(seat, skill, activation, [], targets, game.Revision, P(game)!.PromptId));

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "The accepted commands restore the exact movements and all four viewer projections.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(Suit suit)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(suit));
        Require(registry.Generals[General] is { BaseHp: 3, FactionId: "wu" } general && general.SkillIds.SequenceEqual([Anxu, Zhuiyi]),
            "The fixture selects the Wu three-HP edition with its own Anxu and Zhuiyi.");
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 13, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [Actor, Owner, Lower, Higher], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        for (var seat = 0; seat < Generals.Length; seat++)
        {
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral && prompt.PlayerSeat == seat);
            Accept(game, new SelectGeneralCommand(seat, Generals[seat], game.Revision, P(game)!.PromptId));
        }
        Reach(game, prompt => prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor });
        return (game, registry);
    }

    private sealed class Fixture(Suit suit) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-bu-lian-shi", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"wound","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":1}]},
                  {"id":"fatal","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"damage","target":"selectedTarget","amount":8}]},
                  {"id":"supply-one","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"draw","target":"selectedTarget","amount":1}]},
                  {"id":"supply-two","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"draw","target":"selectedTarget","amount":2}]}
                ]}]}
                """;
            var presentation = $$"""
                {"schemaVersion":3,"skills":{
                  "{{Driver}}":{"name":"回归驱动","description":"调整对局中的伤害和手牌。"}
                } }
                """;
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            builder.AddSkill(new(Driver, "回归驱动", "调整对局中的伤害和手牌。") { Program = catalog.Programs[Driver] });
            builder.AddGeneral(new(Generals[Actor], "验证驱动", "", Driver, "qun", 4));
            builder.AddGeneral(new(Generals[Lower], "验证同桌一", "", "standard:none", "qun", 4));
            builder.AddGeneral(new(Generals[Higher], "验证同桌二", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "固定牌堆", 4, 0, []) { PhysicalCards = Enumerable.Range(0, 44)
                .Select(index => new ContentDeckPhysicalCard("standard:dodge", suit, index % 13 + 1)).ToArray() });
            builder.AddMode(new(Mode, "界步练师回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
