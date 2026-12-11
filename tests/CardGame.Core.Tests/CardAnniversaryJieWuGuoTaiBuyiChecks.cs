using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieWuGuoTaiBuyiChecks
{
    private const string General = "card:anniversary-jie-wu-guo-tai";
    private const string Buyi = "card:anniversary-jie-buyi", Ganlu = "card:anniversary-jie-ganlu";
    private const string Strike = "fixture:jie-wu-guo-tai-strike", Watch = "fixture:jie-wu-guo-tai-discard-watch";
    private const string DiscardReason = "skill-program." + Buyi + ".MoveBoundCards";
    private const string Mode = "identity:classic-fixture-jie-wu-guo-tai", Deck = "fixture:jie-wu-guo-tai-deck";
    private const int Actor = 0, Owner = 1, Victim = 2;
    private static readonly string[] Generals =
        ["fixture:jie-wu-guo-tai-attacker", General, "fixture:jie-wu-guo-tai-victim", "fixture:jie-wu-guo-tai-peer"];

    public static void BuyiRewardsOnlyTheLastDiscardedHandCardAfterRecoveryCold()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[General] is { FactionId: "wu", BaseHp: 3 } edition &&
            edition.SkillIds.SequenceEqual([Ganlu, Buyi]) &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The anniversary boundary Wu Guo Tai is selectable with Ganlu and Buyi in the eight-player pool.");

        CheckBranch(1, nonbasic: true);
        CheckBranch(2, nonbasic: true);
        CheckBranch(1, nonbasic: false);
    }

    private static void CheckBranch(int handCount, bool nonbasic)
    {
        var (game, registry) = Start(handCount, nonbasic);
        var originalHand = View(game, Victim).Hand.Select(card => card.Id).ToArray();
        Require(originalHand.Length == handCount, "The victim starts with the requested number of actual hand entities.");
        var start = game.Events.Count;
        Accept(game, new UseProgramSkillCommand(Actor, Strike, "strike", [], [Victim], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == Buyi);
        var dying = game.ResolutionStack.OfType<DyingFrame>().Single();
        Require(View(game, Victim).Hp == 0 && game.Events.Skip(start).Any(e =>
            e.Payload is PlayerDyingEvent entry && entry.ResolutionId == dying.Id && entry.VictimSeat == Victim),
            "Buyi is offered for the actual native dying.");
        Activate(game);
        if (P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Buyi, Choices: var targetChoices } &&
            targetChoices.Any(choice => choice.Targets.SequenceEqual([Victim])))
            Answer(game, choice => choice.Targets.SequenceEqual([Victim]));

        if (!nonbasic)
        {
            Settle(game);
            Require(game.Events.Skip(start).Select(e => e.Payload).OfType<ProgramCardsRevealedEvent>()
                .Single(e => e.SkillId == Buyi).Cards.Single() is { Kind: CardKind.Dodge } shown &&
                originalHand.Contains(shown.Id) && !View(game, Victim).IsAlive &&
                !game.Events.Skip(start).Any(e => e.Payload is RecoveryAppliedEvent { TargetSeat: Victim } or
                    CardsDrawnEvent { PlayerSeat: Victim } ||
                    e.Payload is CardMovedEvent move && move.CardId == shown.Id && move.Reason.Value == DiscardReason),
                "Revealing a lone basic card does not discard it through Buyi or grant a recovery or draw.");
            AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
            return;
        }

        Reach(game, prompt => prompt.PlayerSeat == Victim && prompt.SkillPrompt?.SkillId == Watch);
        var events = game.Events.Skip(start).ToArray();
        var reveal = events.Single(e => e.Payload is ProgramCardsRevealedEvent { SkillId: Buyi });
        var revealFact = (ProgramCardsRevealedEvent)reveal.Payload;
        var revealed = revealFact.Cards.Single();
        var discard = events.Single(e => e.Payload is CardMovedEvent move && move.CardId == revealed.Id &&
            move.From == CardLocation.Hand(Victim) && move.To == CardLocation.DiscardPile && move.Reason.Value == DiscardReason);
        var paid = events.Select(e => e.Payload).OfType<NativeLogicalDiscardInvocationRecordedEvent>()
            .Single(e => e.Reason.Value == DiscardReason);
        Require(originalHand.Contains(revealed.Id) && reveal.Sequence < discard.Sequence &&
            paid is { InitiatorSeat: Owner, ExecutorSeat: Victim, SubjectSeat: Victim, HandCount: 1 } &&
            paid.ParentFrameId == revealFact.FrameId &&
            View(game, Victim).Hp == 0 && View(game, Victim).HandCount == handCount - 1 &&
            !events.Any(e => e.Payload is RecoveryAppliedEvent or CardsDrawnEvent),
            "Buyi's initiator is Wu Guo Tai and its executor is the actual victim, whose discard precedes recovery.");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, restored);
        game = restored;
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "continue");
        Settle(game);

        events = game.Events.Skip(start).ToArray();
        var recovery = events.Single(e => e.Payload is RecoveryAppliedEvent
            { SourceSeat: Owner, TargetSeat: Victim, Amount: 1, RemainingHp: 1 });
        var draws = events.Where(e => e.Payload is CardsDrawnEvent { PlayerSeat: Victim, Count: 1 }).ToArray();
        var extra = handCount == 1 ? 1 : 0;
        Require(draws.Length == 1 + extra && discard.Sequence < draws[0].Sequence && draws[0].Sequence < recovery.Sequence &&
            draws.Skip(1).All(draw => draw.Sequence > recovery.Sequence) &&
            View(game, Victim) is { Hp: 1, IsAlive: true } survivor && survivor.HandCount == handCount + extra &&
            events.Count(e => e.Payload is DyingResolvedEvent result && result.ResolutionId == dying.Id && result.Survived) == 1,
            "The movement child draws before recovery, and Buyi still draws afterward exactly when the committed discard emptied the hand.");
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));
    }

    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];

    private static void AssertSame(GameEngine original, GameEngine restored) => Require(
        original.CardMovements.SequenceEqual(restored.CardMovements) &&
        Enumerable.Range(0, original.PlayerCount).All(seat =>
            SnapshotJson.Serialize(original.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
        "Checkpoint restoration and replay preserve each viewer's final state and every physical movement.");

    private static (GameEngine Game, ContentRegistry Registry) Start(int handCount, bool nonbasic)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(handCount, nonbasic));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 29, PlayerCount = Generals.Length, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3],
            HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(int handCount, bool nonbasic) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-jie-wu-guo-tai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General, "ol:meng-da");
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Strike}}","revision":1,"activations":[{"id":"strike","minCards":0,"maxCards":0,
                    "minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                    "effects":[{"op":"damage","target":"selectedTarget","amount":1}]}]},
                  {"id":"{{Watch}}","revision":1,"triggers":[
                    {"id":"watch-discard","window":"cardsMoved","subject":"owner","sourceZones":["hand"],
                     "movementOccurrence":"perOwnerBatch","movementReasons":["{{DiscardReason}}"],"optional":false,
                     "effects":[{"op":"chooseOption","target":"owner","resultBind":"continue-discard","options":[{"id":"continue"}]},
                                {"op":"draw","target":"owner","amount":1}]}]}]}
                """;
            var presentation = $$"""
                {"schemaVersion":3,"skills":{
                  "{{Strike}}":{"name":"测试伤害","description":"造成一点伤害。"},
                  "{{Watch}}":{"name":"观察弃牌","description":"弃牌子结算摸一张牌。","optionLabels":{"continue":"继续"} }
                } }
                """;
            var programs = SkillProgramCatalog.Load(rules, presentation).Programs;
            builder.AddSkill(new(Strike, "测试伤害", "造成一点伤害。") { Program = programs[Strike] });
            builder.AddSkill(new(Watch, "观察弃牌", "弃牌子结算摸一张牌。") { Program = programs[Watch] });
            builder.AddGeneral(new(Generals[Actor], "Attacker", "", Strike, "wei", 4));
            builder.AddGeneral(new(Generals[Victim], "Victim", "", Watch, "shu", 3) { InitialHp = 1 });
            builder.AddGeneral(new(Generals[3], "Peer", "", "standard:none", "qun", 4));
            var card = new ContentDeckPhysicalCard(nonbasic ? "standard:crossbow" : "standard:dodge", Suit.Club, 4);
            builder.AddDeck(new(Deck, "补益回归牌堆", handCount, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(card, 32).ToArray()
            });
            builder.AddMode(new(Mode, "补益回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
