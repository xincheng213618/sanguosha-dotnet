using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardAnniversaryJieGuoHuaiChecks
{
    private const string General = "card:anniversary-jie-guo-huai", Jingce = "card:anniversary-jie-jingce";
    private const string EndingWitness = "fixture:jie-guo-huai-ending", PhaseDemand = "fixture:jie-guo-huai-phase-demand";
    private const string Mode = "identity:classic-fixture-jie-guo-huai", Deck = "fixture:jie-guo-huai-deck";
    private const int Owner = 0, Peer = 1, DrawPerPhase = 2;
    private static readonly string[] Generals = ["fixture:jie-guo-huai", "fixture:jie-guo-huai-peer",
        "fixture:jie-guo-huai-next", "fixture:jie-guo-huai-last"];

    public static void JingceRunsActualPhasesAfterEndingCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        Require(classic.Generals[General] is { CharacterId: "character:guo-huai", FactionId: "wei", BaseHp: 4 } edition &&
            edition.SkillIds.SequenceEqual([Jingce]) &&
            new[] { General, "boundary:guo-huai", "boundary:guo-huai-mobile" }.All(pool.Contains),
            "The anniversary general enters normal classic selection with its own Jingce alongside both existing boundary editions.");

        var stock = Enumerable.Range(0, 56).Select(index =>
            new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var own = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var peerResponse = View(probe, Peer).Hand[0].Id;
        var (firstSlash, secondSlash, sameSuitArmor, otherSuitArmor, duel) = (own[0], own[1], own[2], own[3], own[4]);
        stock[firstSlash - 1] = new("standard:slash", Suit.Club, 5);
        stock[secondSlash - 1] = new("standard:slash", Suit.Club, 7);
        stock[sameSuitArmor - 1] = new("standard:bagua", Suit.Club, 2);
        stock[otherSuitArmor - 1] = new("standard:bagua", Suit.Diamond, 2);
        stock[duel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[peerResponse - 1] = new("standard:slash", Suit.Spade, 6);

        var (game, registry) = Start(stock);
        var turn = game.State.TurnNumber;
        Require(View(game, Owner) is { Hp: 2, MaxHp: 5 }, "The test qualifies against current HP two rather than maximum HP five.");

        var playedOnly = Cold(game, registry);
        Play(playedOnly, duel, LegalActionKind.Duel, Peer);
        RespondInDuel(playedOnly, Peer, peerResponse);
        RespondInDuel(playedOnly, Owner, firstSlash);
        Reach(playedOnly, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Peer } or
            { Kind: DecisionKind.PlayCard, PlayerSeat: Owner });
        if (P(playedOnly)!.Kind == DecisionKind.RespondSlash)
            Answer(playedOnly, choice => choice.Cards.Count == 0);
        ReachPlay(playedOnly, Owner);
        var ownActions = Facts<CardActionAcceptedEvent>(playedOnly).Select(item => item.Action)
            .Where(action => action.ActorSeat == Owner).DistinctBy(action => action.ActionId).ToArray();
        Require(ownActions.Any(action => action is { Type: CardActionType.Response, EffectiveKind: CardKind.Slash }) &&
            ownActions.Count(action => action.Type == CardActionType.Use) == 1,
            "The owner physically plays a Slash for Duel during their own turn and actually uses only the Duel.");
        EndPlay(playedOnly, secondSlash);
        Require(NextPrompt(playedOnly).SkillPrompt?.SkillId == EndingWitness,
            "A played Duel response cannot satisfy Jingce's two actual uses.");
        Skip(playedOnly);
        ReachPlay(playedOnly, Peer);
        CheckOrder(playedOnly, turn);
        AssertReplay(playedOnly, registry);

        var counterStock = stock.ToArray();
        var counterspell = own[5];
        counterStock[counterspell - 1] = new("standard:nullification", Suit.Heart, 8);
        var (counter, counterRegistry) = Start(counterStock);
        Play(counter, duel, LegalActionKind.Duel, Peer);
        Reach(counter, prompt => prompt is { Kind: DecisionKind.Nullification, PlayerSeat: Owner });
        Answer(counter, candidate => candidate.Cards.SequenceEqual([counterspell]) &&
            candidate.Parameters.GetValueOrDefault("response") == "nullification");
        ReachPlay(counter, Owner);
        Require(Facts<CardActionAcceptedEvent>(counter).Any(item => item.Action is
                { ActorSeat: Owner, Type: CardActionType.Response, EffectiveKind: CardKind.Nullification, EffectiveSuit: Suit.Heart }) &&
            counter.CardMovements.Any(move => move.CardId == counterspell && move.From == CardLocation.Hand(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Nullification),
            "The native counterspell pays the exact Heart entity during its actor's own turn with its suit frozen.");
        EndPlay(counter, secondSlash);
        Require(NextPrompt(counter).SkillPrompt?.SkillId == Jingce,
            "Using a Spade Duel and a Heart counterspell qualifies Jingce for its upper tier.");
        Activate(counter);
        FinishAward(counter, counterRegistry, [ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Play]);

        Attack(game, firstSlash);
        Require(game.GetLegalActions(Owner).All(action => action.CardId != secondSlash || action.Kind != LegalActionKind.Slash),
            "A second Slash is unavailable in the original Play after the first Slash consumes its quota.");
        var lower = Cold(game, registry);
        Play(lower, sameSuitArmor, LegalActionKind.Equip);
        ReachPlay(lower, Owner);
        EndPlay(lower, secondSlash);
        Require(NextPrompt(lower).SkillPrompt?.SkillId == Jingce, "Two uses with one suit offer the lower tier.");

        foreach (var phase in new[] { ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Play })
        {
            var branch = Cold(lower, registry);
            Activate(branch);
            var choice = NextPrompt(branch);
            Require(choice.SkillPrompt?.SkillId == Jingce && choice.Choices.Select(Option).ToHashSet().SetEquals(["draw", "play"]),
                "The lower tier offers a choice of exactly one Draw or Play phase.");
            Answer(branch, candidate => StringComparer.OrdinalIgnoreCase.Equals(Option(candidate), phase.ToString()));
            FinishAward(branch, registry, [phase]);
        }

        Play(game, otherSuitArmor, LegalActionKind.Equip);
        ReachPlay(game, Owner);
        EndPlay(game, secondSlash);
        game = Cold(game, registry);
        Require(NextPrompt(game).SkillPrompt?.SkillId == Jingce, "Two used cards of two suits offer the upper tier.");
        var declined = Cold(game, registry);
        Skip(declined);
        Require(NextPrompt(declined).SkillPrompt?.SkillId == EndingWitness, "The upper tier remains optional.");
        Skip(declined);
        ReachPlay(declined, Peer);
        CheckOrder(declined, turn);
        AssertReplay(declined, registry);
        Activate(game);
        FinishAward(game, registry, [ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Play]);

        void FinishAward(GameEngine branch, ContentRegistry content, ActualDiscardRecoveryPhaseKind[] phases)
        {
            var endingTail = NextPrompt(branch);
            Require(endingTail.SkillPrompt?.SkillId == EndingWitness && endingTail.PlayerSeat == Owner &&
                Phases(branch, turn).Last().Phase.Kind == ActualDiscardRecoveryPhaseKind.Ending &&
                !Facts<ActualPhaseEndedEvent>(branch).Any(item => item.Phase.TurnNumber == turn &&
                    item.Phase.Kind == ActualDiscardRecoveryPhaseKind.Ending),
                "A later Ending skill still resolves before any granted phase can begin.");
            branch = Cold(branch, content);
            var before = branch.CardMovements.Count;
            Activate(branch);
            if (phases.Contains(ActualDiscardRecoveryPhaseKind.Draw))
            {
                var draw = NextPrompt(branch);
                Require(draw.SkillPrompt?.SkillId == EndingWitness && draw.PlayerSeat == Owner &&
                    Phases(branch, turn).Last().Phase.Kind == ActualDiscardRecoveryPhaseKind.Draw &&
                    View(branch, Owner).Hp == 3 && !Facts<TurnEndedEvent>(branch).Any(item => item.TurnNumber == turn),
                    "The granted Draw admits its native Draw-start observer after the original Ending and before TurnEnded.");
                branch = Cold(branch, content);
                Skip(branch);
            }
            if (phases.Contains(ActualDiscardRecoveryPhaseKind.Play))
            {
                ReachPlay(branch, Owner);
                Require(branch.State.TurnNumber == turn && View(branch, Owner).Hp == 3 &&
                    !Facts<TurnEndedEvent>(branch).Any(item => item.TurnNumber == turn && item.ActorSeat == Owner) &&
                    branch.GetLegalActions(Owner).Any(action => action.CardId == secondSlash && action.Kind == LegalActionKind.Slash),
                    "The extra Play starts in the same turn with a fresh native Slash allowance even after an Ending recovery changes HP.");
                branch = Cold(branch, content);
                Attack(branch, secondSlash);
                EndPlay(branch, secondSlash);
            }

            ReachPlay(branch, Peer);
            Require(View(branch, Owner).Hp == 3 && branch.CardMovements.Skip(before).Count(move =>
                    move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner)) ==
                (phases.Contains(ActualDiscardRecoveryPhaseKind.Draw) ? DrawPerPhase : 0),
                "Only a granted native Draw supplies the physical cards, after the later Ending recovery settles.");
            CheckOrder(branch, turn, phases);
            Require(Facts<ProgramBindingResolvedEvent>(branch).Count(item => item.SkillId == Jingce &&
                item.Window == SkillProgramTriggerWindow.TurnEnding && item.Activated && item.Completed) == 1,
                "One accepted Jingce invocation awards the requested phase sequence exactly once.");
            AssertReplay(branch, content);
        }
    }

    private static void CheckOrder(GameEngine game, int turn, params ActualDiscardRecoveryPhaseKind[] additional)
    {
        var phases = Phases(game, turn);
        ActualDiscardRecoveryPhaseKind[] normal = [ActualDiscardRecoveryPhaseKind.Preparation,
            ActualDiscardRecoveryPhaseKind.Judgment, ActualDiscardRecoveryPhaseKind.Draw, ActualDiscardRecoveryPhaseKind.Play,
            ActualDiscardRecoveryPhaseKind.Discard, ActualDiscardRecoveryPhaseKind.Ending];
        Require(phases.Select(item => item.Phase.Kind).SequenceEqual(normal.Concat(additional)) &&
            phases.Select(item => item.Phase.Token).Distinct().Count() == phases.Length &&
            phases.All(item => item.Phase.ActualTurnOwnerSeat == Owner),
            "The ordinary phases occur once and granted phases append in order with distinct actual phase identities.");
        var turnEnd = game.Events.Single(item => item.Payload is TurnEndedEvent { ActorSeat: Owner } ended && ended.TurnNumber == turn);
        for (var index = normal.Length - 1; index < phases.Length; index++)
        {
            var phase = phases[index];
            var end = game.Events.Single(item => item.Payload is ActualPhaseEndedEvent ended && ended.Phase == phase.Phase);
            var next = index + 1 < phases.Length ? phases[index + 1].Event.Sequence : turnEnd.Sequence;
            Require(phase.Event.Sequence < end.Sequence && end.Sequence < next,
                $"{phase.Phase.Kind} finishes its actual lifecycle before the next phase or TurnEnded.");
        }

        Require(!game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Any(item => item.TurnNumber == turn),
            "The original Ending boundary returns without leftovers.");
    }

    private static (ActualDiscardRecoveryPhaseKey Phase, EventEnvelope Event)[] Phases(GameEngine game, int turn) =>
        game.Events.Where(item => item.Payload is ActualDiscardRecoveryPhaseStartedEvent started &&
                started.Phase.TurnNumber == turn && started.Phase.ActorSeat == Owner)
            .Select(item => (((ActualDiscardRecoveryPhaseStartedEvent)item.Payload).Phase, item)).ToArray();

    private static void Attack(GameEngine game, int cardId)
    {
        Play(game, cardId, LegalActionKind.Slash, Peer);
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge && prompt.PlayerSeat == Peer);
        Answer(game, choice => choice.Cards.Count == 0);
        ReachPlay(game, Owner);
    }

    private static void RespondInDuel(GameEngine game, int actor, int cardId)
    {
        Reach(game, prompt => prompt is { Kind: DecisionKind.RespondSlash, IncomingCard: CardKind.Duel } && prompt.PlayerSeat == actor);
        Answer(game, choice => choice.Cards.SequenceEqual([cardId]));
    }

    private static void Play(GameEngine game, int cardId, LegalActionKind kind, int? target = null)
    {
        var action = game.GetLegalActions(Owner).Single(item => item.CardId == cardId && item.Kind == kind &&
            (target is null || item.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(Owner, cardId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void EndPlay(GameEngine game, int keepCard)
    {
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        if (NextPrompt(game) is { Kind: DecisionKind.DiscardCards, PlayerSeat: Owner } discard)
            Accept(game, new DiscardCardsCommand(Owner, discard.ValidCardIds.OrderBy(id => id == keepCard)
                .Take(discard.RequiredCardCount).ToArray(), discard.PromptId, game.Revision));
    }

    private static PendingDecision NextPrompt(GameEngine game)
    {
        if (P(game) is null)
            Reach(game, _ => true);
        return P(game)!;
    }

    private static void ReachPlay(GameEngine game, int actor) =>
        Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == actor);
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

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
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))) &&
        game.ResolutionStack.Select(frame => JsonSerializer.Serialize(frame, frame.GetType())).SequenceEqual(
            restored.ResolutionStack.Select(frame => JsonSerializer.Serialize(frame, frame.GetType()))),
        "Cold restore and command replay preserve physical movements, every viewer, and the original phase return stack.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (NextPrompt(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
        Require(NextPrompt(game).SkillPrompt?.SkillId == EndingWitness &&
            Phases(game, game.State.TurnNumber).Last().Phase.Kind == ActualDiscardRecoveryPhaseKind.Draw,
            "The real original Draw visits the same Draw-start observer as an extra Draw.");
        Skip(game);
        ReachPlay(game, Owner);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-guo-huai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General);
            var rules = $$$"""
                {"schemaVersion":{{{SkillProgramCatalog.RulesSchemaVersion}}},"skills":[
                    {"id":"{{{EndingWitness}}}","revision":1,"triggers":[
                        {"id":"ending-tail","window":"turnEnding","subject":"owner","priority":-100,"optional":true,
                            "effects":[{"op":"recover","target":"owner","amount":1}]},
                        {"id":"draw-observer","window":"drawPhaseStarting","subject":"owner","optional":true,
                            "effects":[{"op":"draw","target":"owner","amount":1}]}]},
                    {"id":"{{{PhaseDemand}}}","revision":1,"triggers":[
                        {"id":"demand-actual-ends","window":"gameStarting","subject":"owner","optional":false,
                            "effects":[{"op":"skillState","target":"owner","action":"suppress",
                                "match":{"skillIds":["standard:none"]},
                                "until":[{"event":"phaseEnded","participant":{"kind":"owner"},"phase":"play"}]}]}]}]}
                """;
            var presentation = $$$"""
                {"schemaVersion":3,"skills":{
                    "{{{EndingWitness}}}":{"name":"Ending witness","description":"Settle this native Ending after Jingce."},
                    "{{{PhaseDemand}}}":{"name":"Phase demand","description":"Track actual phase completion."}
                }}
                """;
            var catalog = SkillProgramCatalog.Load(rules, presentation);
            foreach (var (id, program) in catalog.Programs)
                builder.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description)
                    { Program = program, ProgramPresentation = catalog.Presentations[id] });
            builder.AddGeneral(new(Generals[Owner], "Guo Huai", "", Jingce, "wei", 4, [EndingWitness]) { InitialHp = 1 });
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, peer, "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "精策回归牌堆", 5, DrawPerPhase, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "精策回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
