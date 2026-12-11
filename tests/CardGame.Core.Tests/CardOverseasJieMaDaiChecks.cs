using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardOverseasJieMaDaiChecks
{
    private const string General = "card:overseas-jie-ma-dai", Qianxi = "card:overseas-jie-qianxi";
    private const string Qice = "classic:qice", AllHandAsOrdinaryTrick = "all-hand-as-ordinary-trick";
    private const string EndingWitness = "fixture:overseas-qianxi-ending", TurnOverDriver = "fixture:overseas-qianxi-turn-over";
    private const string Mode = "identity:classic-overseas-jie-ma-dai", Deck = "fixture:overseas-jie-ma-dai-deck";
    private const int Target = 0, Owner = 1, Other = 2, Intervening = 3;
    private static readonly string[] Generals = ["fixture:qianxi-target", General, "fixture:qianxi-other", "fixture:qianxi-intervening"];

    public static void SlashToMarkedTargetIssuesOppositeColorUntilTheirNextEndingCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        Require(classic.Generals[General] is { FactionId: "shu", BaseHp: 4 } general &&
            general.SkillIds.SequenceEqual(["classic:mashu", Qianxi]) &&
            classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(General),
            "The distinct overseas Shu edition joins the classic draft with Mashu and its exact Qianxi.");

        var stock = Enumerable.Range(0, 64).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock);
        var targetCards = View(probe, Target).Hand.Select(card => card.Id).ToArray();
        var ownerCards = View(probe, Owner).Hand.Select(card => card.Id).ToArray();
        var counterattack = View(probe, Intervening).Hand[0].Id;
        var (bagua, blackDodge, redDodge, blackSlash, redSlash) =
            (targetCards[0], targetCards[1], targetCards[2], targetCards[3], targetCards[4]);
        var (payment, firstSlash, secondSlash, duel) = (ownerCards[0], ownerCards[1], ownerCards[2], ownerCards[3]);
        stock[bagua - 1] = new("standard:bagua", Suit.Heart, 2);
        stock[blackDodge - 1] = new("standard:dodge", Suit.Club, 4);
        stock[redDodge - 1] = new("standard:dodge", Suit.Heart, 5);
        stock[blackSlash - 1] = new("standard:slash", Suit.Spade, 7);
        stock[redSlash - 1] = new("standard:slash", Suit.Diamond, 8);
        stock[payment - 1] = new("standard:dodge", Suit.Spade, 6);
        stock[firstSlash - 1] = new("standard:slash", Suit.Club, 10);
        stock[secondSlash - 1] = new("standard:slash", Suit.Spade, 11);
        stock[duel - 1] = new("standard:duel", Suit.Diamond, 1);
        stock[counterattack - 1] = new("standard:slash", Suit.Club, 9);

        var (game, registry) = Start(stock);
        Play(game, Target, bagua, LegalActionKind.Equip);
        ReachPlay(game, Target);
        EndPlay(game, Target);
        ReachEnding(game, Target);
        Skip(game);
        ReachPreparation(game);
        var issuingTurn = game.State.TurnNumber;
        var physicalDraws = Draws(game, Owner);
        Activate(game);
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Qianxi &&
            prompt.Choices.Any(choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([payment])));
        Require(Draws(game, Owner) == physicalDraws + 1, "The real preparation draw completes before selecting the discarded color.");
        Answer(game, choice => Action(choice) == "select-and-move-owned-card" && choice.Cards.SequenceEqual([payment]));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Qianxi && prompt.Choices.Any(choice => Action(choice) == "select-target"));
        Require(P(game)!.Choices.Any(choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Intervening])) &&
            game.CardMovements.Any(move => move.CardId == payment && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.DiscardPile),
            "Mashu makes even the opposite seat distance one after the physical discard has paid Qianxi.");
        Answer(game, choice => Action(choice) == "select-target" && choice.Targets.SequenceEqual([Target]));
        ReachPlay(game, Owner);
        Require(Grants(game).Single().Restriction is { AffectedSeat: Target, IsRed: false, MatchAllMaterials: true } &&
            Effects(game, Target).Single().Expiry == ActivePlayerEffectExpiry.CurrentTurnEnd && Effects(game, Other).Length == 0,
            "The preparation grant restricts only the chosen seat, with the original black material color and issuing-turn lifetime.");

        var dodged = Cold(game, registry);
        Attack(dodged, Owner, Target, firstSlash);
        CheckDodgeMenu(dodged, allowed: redDodge, blocked: blackDodge);
        Answer(dodged, choice => Response(choice) == "dodge" && choice.Cards.SequenceEqual([redDodge]));
        ReachPlay(dodged, Owner);
        Require(!Facts<DamageAppliedEvent>(dodged).Any(damage => damage.SourceSeat == Owner),
            "A legal opposite-color physical Dodge prevents the original Slash damage.");
        NoFollowup(dodged);

        var wrongTarget = Cold(game, registry);
        Attack(wrongTarget, Owner, Other, firstSlash);
        PassDodge(wrongTarget);
        ReachPlay(wrongTarget, Owner);
        CheckDamage(wrongTarget, firstSlash, CardKind.Slash, Other);
        NoFollowup(wrongTarget);

        var wrongChannel = Cold(game, registry);
        Play(wrongChannel, Owner, duel, LegalActionKind.Duel, Target);
        Reach(wrongChannel, prompt => prompt is { Kind: DecisionKind.RespondSlash, PlayerSeat: Target });
        Answer(wrongChannel, choice => choice.Cards.Count == 0);
        ReachPlay(wrongChannel, Owner);
        CheckDamage(wrongChannel, duel, CardKind.Duel, Target);
        NoFollowup(wrongChannel);

        Attack(game, Owner, Target, firstSlash);
        CheckDodgeMenu(game, allowed: redDodge, blocked: blackDodge);
        PassDodge(game);
        ReachPlay(game, Owner);
        CheckDamage(game, firstSlash, CardKind.Slash, Target);
        Require(Grants(game).Length == 1, "Actual Slash damage qualifies the ending grant without applying it during Play.");
        game = Cold(game, registry);
        EndPlay(game, Owner);
        ReachPlay(game, Other);

        var grant = game.Events.Single(entry => entry.Payload is HandCardColorRestrictionGrantedEvent
            { Restriction: { Source.SkillId: Qianxi, AffectedSeat: Target, IsRed: true, MatchAllMaterials: true } });
        var ended = game.Events.Single(entry => entry.Payload is TurnEndedEvent { ActorSeat: Owner } finish && finish.TurnNumber == issuingTurn);
        Require(grant.Sequence < ended.Sequence && Effects(game, Target).Single().Expiry == ActivePlayerEffectExpiry.AffectedNextTurnEnd,
            "The red restriction is issued in the owner's Ending and remains active in a different actor's turn.");
        CheckSkippedNextTurn(Cold(game, registry));
        game = Cold(game, registry);
        EndPlay(game, Other);
        ReachPlay(game, Intervening);
        Attack(game, Intervening, Target, counterattack);
        CheckDodgeMenu(game, allowed: blackDodge, blocked: redDodge);
        Require(View(game, Target).Equipment.Single().Id == bagua && P(game)!.Choices.Any(choice => Response(choice) == "bagua"),
            "The chosen target still has the red Bagua response from the Equipment zone while red hand responses are blocked.");
        Answer(game, choice => Response(choice) == "dodge" && choice.Cards.SequenceEqual([blackDodge]));
        ReachPlay(game, Intervening);
        EndPlay(game, Intervening);
        ReachPlay(game, Target);
        var legal = game.GetLegalActions(Target);
        Require(legal.Any(action => action.Kind == LegalActionKind.Slash && action.CardId == blackSlash) &&
            legal.All(action => action.CardId != redSlash) && View(game, Target).Hand.Any(card => card.Id == redSlash),
            "On the affected seat's next actual turn, black hand cards are usable while the still-held red Slash is unavailable.");
        CheckMixedQice(Cold(game, registry));
        EndPlay(game, Target, redDodge);
        ReachEnding(game, Target);
        Require(Effects(game, Target).Single().Expiry == ActivePlayerEffectExpiry.AffectedNextTurnEnd,
            "The opposite-color grant remains visible during the affected seat's own Ending.");
        game = Cold(game, registry);
        Skip(game);
        ReachPreparation(game);
        Require(Effects(game, Target).Length == 0, "The next target turn has ended and Qianxi's public effective restriction is gone.");
        Skip(game);
        ReachPlay(game, Owner);
        Attack(game, Owner, Target, secondSlash);
        Answer(game, choice => Response(choice) == "dodge" && choice.Cards.SequenceEqual([redDodge]));
        ReachPlay(game, Owner);
        Require(Facts<CardRespondedEvent>(game).Any(item => item.CardId == redDodge && item.ResponderSeat == Target),
            "The same red physical Dodge is accepted after the target's actual ending boundary.");
        AssertReplay(game, registry);

        void NoFollowup(GameEngine branch)
        {
            EndPlay(branch, Owner);
            ReachPlay(branch, Other);
            Require(Grants(branch).Length == 1 && Effects(branch, Target).Length == 0,
                "Without actual Slash damage to the original target, the same-color grant expires at the issuing turn's end.");
            AssertReplay(branch, registry);
        }

        void CheckMixedQice(GameEngine branch)
        {
            var materials = View(branch, Target).Hand.Select(card => card.Id).Order().ToArray();
            Require(materials.Contains(redSlash) && materials.Contains(blackSlash) &&
                branch.GetLegalActions(Target).Any(action => action.ProgramSkillId == Qice && action.ProgramActivationId == AllHandAsOrdinaryTrick),
                "The native all-hand Qice action is offered for the mixed-color physical hand while red singleton uses are restricted.");
            Accept(branch, new UseProgramSkillCommand(Target, Qice, AllHandAsOrdinaryTrick, materials, [], branch.Revision, P(branch)!.PromptId));
            Reach(branch, prompt => prompt.PlayerSeat == Target && prompt.Choices.Any(choice => Action(choice) == "use-all-hand-as-ordinary-trick"));
            Require(View(branch, Target).Hand.Select(card => card.Id).Order().SequenceEqual(materials),
                "Opening the ordinary-trick menu leaves the actual full hand unpaid until a legal name is chosen.");
            Answer(branch, choice => choice.Parameters.GetValueOrDefault("card-kind") == nameof(CardKind.DrawTwo));
            ReachPlay(branch, Target);
            Require(Facts<ProgramViewAsConvertedEvent>(branch).Single(item => item.SkillId == Qice) is
                { OwnerSeat: Target, OutputKind: CardKind.DrawTwo, IsUse: true } conversion && conversion.PhysicalCardIds.Order().SequenceEqual(materials),
                "The real Draw Two conversion commits the whole mixed-color material set under the hand restriction.");
            AssertReplay(branch, registry);
        }

        void CheckSkippedNextTurn(GameEngine branch)
        {
            Accept(branch, new UseProgramSkillCommand(Other, TurnOverDriver, "turn-over", [], [Target], branch.Revision, P(branch)!.PromptId));
            ReachPlay(branch, Other);
            Require(View(branch, Target).IsFaceDown && Effects(branch, Target).Single().Expiry == ActivePlayerEffectExpiry.AffectedNextTurnEnd,
                "A native turnover makes the affected participant face-down without changing its issued hand restriction.");
            EndPlay(branch, Other);
            ReachPlay(branch, Intervening);
            EndPlay(branch, Intervening);
            ReachEnding(branch, Target);
            Require(!View(branch, Target).IsFaceDown && Effects(branch, Target).Single().Expiry == ActivePlayerEffectExpiry.AffectedNextTurnEnd &&
                branch.ResolutionStack.OfType<ProgramLifecycleTriggerWindowFrame>().Any(frame => frame.Window == SkillProgramTriggerWindow.CharacterTurnedFaceUp),
                "The actual face-up window starts the skipped turn while the opposite-color restriction is still active.");
            Skip(branch);
            ReachPreparation(branch);
            var targetTurn = Facts<TurnStartedEvent>(branch).Last(turn => turn.ActorSeat == Target).TurnNumber;
            Require(Facts<TurnEndedEvent>(branch).Any(turn => turn.ActorSeat == Target && turn.TurnNumber == targetTurn) &&
                Effects(branch, Target).Length == 0,
                "The skipped actual turn's native end still clears the issued opposite-color restriction.");
            AssertReplay(branch, registry);
        }
    }

    private static void CheckDamage(GameEngine game, int cardId, CardKind kind, int target)
    {
        var use = Facts<CardUseDeclaredEvent>(game).Single(item => item.CardId == cardId && item.CardKind == kind);
        Require(Facts<DamageAppliedEvent>(game).Any(damage => damage.SourceSeat == Owner && damage.TargetSeat == target &&
            damage.Amount == 1 && damage.SourceCardUseResolutionId == use.ResolutionId),
            "The public damage receipt matches the original native card use, attacker and actual damaged target.");
    }

    private static void CheckDodgeMenu(GameEngine game, int allowed, int blocked) =>
        Require(P(game)!.Choices.Any(choice => Response(choice) == "dodge" && choice.Cards.SequenceEqual([allowed])) &&
            P(game)!.Choices.All(choice => !choice.Cards.Contains(blocked)),
            "The native Dodge prompt offers the permitted original hand material and excludes the restricted one.");

    private static void Attack(GameEngine game, int actor, int target, int card)
    {
        Play(game, actor, card, LegalActionKind.Slash, target);
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge && prompt.PlayerSeat == target);
    }

    private static void PassDodge(GameEngine game) => Answer(game, choice => Response(choice) is "pass" or "take-damage");

    private static void Play(GameEngine game, int actor, int card, LegalActionKind kind, int? target = null)
    {
        var legal = game.GetLegalActions(actor).Single(action => action.Kind == kind && action.CardId == card &&
            (target is null || action.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(actor, card, legal.TargetSeats, game.Revision, P(game)!.PromptId, legal.PlayedCardKind));
    }

    private static void EndPlay(GameEngine game, int actor, int? keepCard = null)
    {
        Accept(game, new EndPlayPhaseCommand(actor, game.Revision, P(game)!.PromptId));
        Reach(game, _ => true);
        if (P(game) is { Kind: DecisionKind.DiscardCards } discard && discard.PlayerSeat == actor)
            Accept(game, new DiscardCardsCommand(actor, discard.ValidCardIds.OrderBy(id => id == keepCard)
                .Take(discard.RequiredCardCount).ToArray(), discard.PromptId, game.Revision));
    }

    private static void ReachPreparation(GameEngine game) => Reach(game, prompt => prompt.PlayerSeat == Owner &&
        prompt.SkillPrompt?.SkillId == Qianxi && prompt.Choices.Any(choice => Action(choice) == "activate"));
    private static void ReachEnding(GameEngine game, int actor) => Reach(game, prompt => prompt.PlayerSeat == actor &&
        prompt.SkillPrompt?.SkillId == EndingWitness && prompt.Choices.Any(choice => Action(choice) == "skip"));
    private static void ReachPlay(GameEngine game, int actor) => Reach(game, prompt => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == actor);
    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? Response(PromptChoice choice) => choice.Parameters.GetValueOrDefault("response");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static ActivePlayerEffectSnapshot[] Effects(GameEngine game, int target) =>
        (View(game, target).ActiveEffects ?? []).Where(effect => effect.SkillId == Qianxi).ToArray();
    private static HandCardColorRestrictionGrantedEvent[] Grants(GameEngine game) =>
        Facts<HandCardColorRestrictionGrantedEvent>(game).Where(item => item.Restriction.Source.SkillId == Qianxi).ToArray();
    private static int Draws(GameEngine game, int seat) => game.CardMovements.Count(move =>
        move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(seat));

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
        "Cold restore and accepted-command replay retain exact movement order and all four private and public views.");

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = Target, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = true, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, _ => true);
        }
        ReachPlay(game, Target);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-overseas-jie-ma-dai", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, General, "classic:ma-chao", "classic:xun-you");
            var rules = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                    {"id":"{{EndingWitness}}","revision":1,"triggers":[
                        {"id":"observe-ending","window":"turnEnding","subject":"owner","optional":true,
                            "effects":[{"op":"draw","target":"owner","amount":1}]},
                        {"id":"observe-flip","window":"characterTurnedFaceUp","subject":"owner","optional":true,
                            "effects":[{"op":"draw","target":"owner","amount":1}]}]},
                    {"id":"{{TurnOverDriver}}","revision":1,"activations":[{"id":"turn-over","minCards":0,"maxCards":0,
                        "minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                        "effects":[{"op":"turnOver","target":"selectedTarget"}]}]}]}
                """;
            var presentation = $$"""
                {"schemaVersion":3,"skills":{
                    "{{EndingWitness}}":{"name":"Ending observer","description":"Pause an original turn boundary."},
                    "{{TurnOverDriver}}":{"name":"Turn-over driver","description":"Turn over the chosen participant."}
                } }
                """;
            var programs = SkillProgramCatalog.Load(rules, presentation).Programs;
            builder.AddSkill(new(EndingWitness, "Ending observer", "Pause an original turn boundary.") { Program = programs[EndingWitness] });
            builder.AddSkill(new(TurnOverDriver, "Turn-over driver", "Turn over the chosen participant.") { Program = programs[TurnOverDriver] });
            builder.AddGeneral(new(Generals[Target], "Marked target", "", EndingWitness, "qun", 4, [Qice]));
            builder.AddGeneral(new(Generals[Other], "Other target", "", TurnOverDriver, "qun", 4));
            builder.AddGeneral(new(Generals[Intervening], "Intervening attacker", "", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "潜袭测试牌堆", 5, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "潜袭测试场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
