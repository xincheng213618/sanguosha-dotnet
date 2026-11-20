using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiZhangRenFuanDamageChecks
{
    private const string ZhangRen = "mobile:shi-zhang-ren", Fuan = "mobile:shi-fuan", Guard = "classic:wusheng";
    private const string DamageChild = "fixture:fuan-independent-damage", Mode = "identity:classic-fuan-damage", Deck = "fixture:fuan-damage-deck";
    private static readonly string[] Generals = [ZhangRen, "fixture:fuan-discarder", "fixture:fuan-peer", "fixture:fuan-target"];

    internal static void FuanRequiresDamageFromItsOriginalSlashCold()
    {
        const int owner = 0, discarder = 1, target = 3;
        var (game, registry) = Start(relaunch: false);

        EndPlay(game, owner);
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan }, "Zhang Ren's own actual Ending offers Fuan.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "arm");
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan }, "The original Fuan offers a real suit held in Zhang Ren's hand.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "suit");
        var record = Facts<ShiZrFuanRecordedEvent>(game).Single();
        Require(record is { OwnerSeat: owner, Suit: Suit.Club, ViaRelaunch: false }, "The actual Club record is eligible for the first foreign-turn strike.");

        EndPlay(game, discarder);
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan } && game.State.CurrentSeat == discarder,
            "A physical Club discard during the other seat's real turn makes Fuan available at Ending.");
        Require(Facts<ShiZrFuanSuitDiscardedEvent>(game).Any(fact => fact.OwnerSeat == owner && fact.ActualTurn == game.State.TurnNumber &&
            fact.Suit == Suit.Club && game.CardMovements.Any(move => move.CardId == fact.CardId && move.From == CardLocation.Hand(discarder) &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.HandLimitDiscard)),
            "The strike comes from an actual Club hand discard by the other seat.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "arm");
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan }, "The original strike publishes a native Slash target choice.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([target]));

        var defense = Next(game);
        var issued = Facts<ShiZrFuanStrikeIssuedEvent>(game).Single();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == issued.UseId);
        var child = Facts<ProgramBindingStartedEvent>(game).Single(fact => fact.SkillId == DamageChild);
        var nestedDamage = Facts<DamageAppliedEvent>(game).Single();
        Require(defense is { PlayerSeat: target, Kind: DecisionKind.RespondDodge } && issued is { OwnerSeat: owner, TargetSeat: target } &&
            use is { CardId: 0, CardKind: CardKind.Slash, PhysicalCardIds.Count: 0, Action: { } action } &&
            action.ActionId == issued.ActionId && use.TargetSeats.SequenceEqual([target]) &&
            Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == child.FrameId && fact.Completed) == 1 &&
            child.Window == SkillProgramTriggerWindow.SlashBeforeResponse && child.FrameId != use.Id &&
            nestedDamage is { SourceSeat: owner, TargetSeat: target, Amount: 1, SourceCardUseResolutionId: null } &&
            !Facts<CardUseFinishedEvent>(game).Any(fact => fact.ResolutionId == use.Id),
            "A genuine nested damage program damages the same recipient before the original virtual Slash reaches its real Dodge decision.");
        var dodge = game.CreateSnapshot(target).Players[target].Hand.First(card => card.Kind == CardKind.Dodge).Id;
        Require(defense.Choices.Any(choice => choice.Cards.SequenceEqual([dodge])), "The live native Slash accepts the target's real printed Dodge.");

        var checkpoint = GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint()));
        var dodged = GameReplay.Restore(checkpoint, registry);
        Require(P(dodged)?.PromptId == defense.PromptId && Facts<DamageAppliedEvent>(dodged).SequenceEqual([nestedDamage]) &&
            dodged.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == use.Id).Action?.ActionId == issued.ActionId,
            "Cold replay preserves the original defense prompt and the already-applied independent damage.");
        Answer(dodged, choice => choice.Cards.SequenceEqual([dodge]));
        var afterDodge = Next(dodged);
        Require(dodged.CardMovements.Count(move => move.CardId == dodge && move.From == CardLocation.Hand(target) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Respond) == 1 &&
            Facts<CardActionAcceptedEvent>(dodged).Count(fact => fact.Action is { Type: CardActionType.Response, EffectiveKind: CardKind.Dodge, ActorSeat: target } response &&
                response.ParentActionId == issued.ActionId && response.PhysicalCards is [{ } cost] && cost.CardId == dodge) == 1 &&
            Facts<DamageAppliedEvent>(dodged).SequenceEqual([nestedDamage]) &&
            Facts<CardUseFinishedEvent>(dodged).Count(fact => fact.ResolutionId == use.Id) == 1,
            "The actual Dodge pays once and the original virtual Slash finishes without applying damage.");
        Require(afterDodge.SkillPrompt?.SkillId != Fuan &&
            Facts<ShiZrFuanStrikeSettledEvent>(dodged).SequenceEqual([new(issued.FrameId, use.Id, target, false, "none")]),
            "A dodged Fuan Slash must not offer seal or relaunch for standalone damage from the same source to the same target.");

        var hit = GameReplay.Restore(checkpoint, registry);
        Answer(hit, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        var reward = Next(hit);
        Require(reward is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan } && reward.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "seal") &&
            Facts<DamageAppliedEvent>(hit).Where(fact => fact.SourceCardUseResolutionId == use.Id).ToArray() is [{ SourceSeat: owner, TargetSeat: target, Amount: > 0 }] &&
            Facts<CardUseFinishedEvent>(hit).Count(fact => fact.ResolutionId == use.Id) == 1,
            "Allowing the same original Slash to hit produces its own applied damage and the real Fuan seal option.");
        Answer(hit, choice => choice.Parameters.GetValueOrDefault("branch") == "seal");
        var seal = Facts<SkillStateChangedEvent>(hit).Single(fact => fact.Action == SkillStateAction.Suppress && fact.Seat == target && fact.SkillId == Guard);
        Require(Facts<ShiZrFuanStrikeSettledEvent>(hit).SequenceEqual([new(issued.FrameId, use.Id, target, true, "seal")]) &&
            seal.SourceSeat == owner && seal.Origin is { } origin && origin.FrameId == issued.FrameId && origin.CardUseFrameId == use.Id &&
            origin.CardActionId == issued.ActionId && !Facts<SkillStateExpiredEvent>(hit).Any(fact => fact.SourceId == seal.SourceId),
            "The original positive damage branch issues a single native suppression bound to that card action.");
        EndPlay(hit, 2);
        Require(Next(hit) is { Kind: DecisionKind.PlayCard, PlayerSeat: target } &&
            !Facts<SkillStateExpiredEvent>(hit).Any(fact => fact.SourceId == seal.SourceId),
            "A different participant's Ending leaves the original seal active for the target's next Play phase.");
        EndPlay(hit, target);
        Require(Next(hit) is { Kind: DecisionKind.PlayCard, PlayerSeat: owner } &&
            Facts<SkillStateExpiredEvent>(hit).Count(fact => fact.Seat == target && fact.SourceId == seal.SourceId) == 1,
            "The target's own next Ending retires the exact suppression once.");
    }

    internal static void FuanRelaunchRecordsAnotherSuitAndCannotChainCold()
    {
        const int owner = 0, firstDiscarder = 1, secondDiscarder = 2, target = 3;
        var (game, registry) = Start(relaunch: true);
        var ownerHand = game.CreateSnapshot(owner).Players[owner].Hand;
        var firstHand = game.CreateSnapshot(firstDiscarder).Players[firstDiscarder].Hand;
        var secondHand = game.CreateSnapshot(secondDiscarder).Players[secondDiscarder].Hand;
        var suitPairs = (from first in ownerHand where firstHand.Any(card => card.Suit == first.Suit)
                     from second in ownerHand where second.Suit != first.Suit && secondHand.Any(card => card.Suit == second.Suit)
                     select (First: first, Second: second)).ToArray();
        Require(suitPairs.Length > 0, "The fixed opening hands provide two distinct recordable suits and their original foreign discard material.");
        var suits = suitPairs[0];
        var firstSuit = suits.First.Suit;
        var secondSuit = suits.Second.Suit;
        EndPlay(game, owner);
        DiscardKeeping(game, owner, [suits.First.Id, suits.Second.Id]);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "arm");
        Answer(game, choice => IsSuitChoice(choice, firstSuit));
        var original = Facts<ShiZrFuanRecordedEvent>(game).Single();
        Require(original is { OwnerSeat: owner, ViaRelaunch: false } && original.Suit == firstSuit,
            "The first recorded suit comes from the owner's actual Ending and held card.");

        var firstStrike = Hit(game, firstDiscarder, firstSuit, target);
        var reward = Next(game);
        Require(reward is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan } &&
            reward.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "relaunch"),
            $"The first Fuan Slash {firstStrike.UseId} dealt damage and used the naturally armed record. Its follow-up must include relaunch. Actual branches [{string.Join(", ", reward.Choices.Select(choice => choice.Parameters.GetValueOrDefault("branch")))}].");
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == reward.PromptId, "Cold replay preserves the original paid strike's relaunch choice.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "relaunch");
        var recordPrompt = Next(game);
        Require(recordPrompt is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan } &&
            recordPrompt.Choices.Any(choice => IsSuitChoice(choice, secondSuit)) &&
            !recordPrompt.Choices.Any(choice => IsSuitChoice(choice, firstSuit)),
            "The accepted relaunch must offer the newly held suit and keep the original suit's same-round quota spent.");
        var recording = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == firstStrike.FrameId).ShiZhangRen;
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(game)?.PromptId == recordPrompt.PromptId && recording is { Stage: ShiZrStage.RelaunchRecord } &&
            recording.UseId == firstStrike.UseId && recording.ActionId == firstStrike.ActionId && recording.TargetSeat == target &&
            game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == firstStrike.FrameId).ShiZhangRen == recording,
            "Cold replay of the new suit prompt preserves the relaunch and its original paid strike on the same frame.");
        Answer(game, choice => IsSuitChoice(choice, secondSuit));
        var rerecord = Facts<ShiZrFuanRecordedEvent>(game).Last();
        Require(rerecord is { OwnerSeat: owner, ViaRelaunch: true } && rerecord.FrameId == firstStrike.FrameId &&
            rerecord.Suit == secondSuit && rerecord.Round == original.Round &&
            Facts<ShiZrFuanStrikeSettledEvent>(game).SequenceEqual([new(firstStrike.FrameId, firstStrike.UseId, target, true, "relaunch")]),
            "The original paid strike records the distinct second suit once with exclusive relaunch provenance.");

        var refired = Hit(game, secondDiscarder, secondSuit, target);
        var refiredReward = Next(game);
        Require(refired.UseId != firstStrike.UseId && refired.ActionId != firstStrike.ActionId &&
            refiredReward is { PlayerSeat: owner, SkillPrompt.SkillId: Fuan } &&
            refiredReward.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "seal") &&
            !refiredReward.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "relaunch"),
            "A second real Slash that consumed the relaunch record may seal. It cannot publish another relaunch.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "decline");
        Require(Facts<ShiZrFuanStrikeSettledEvent>(game).Last() == new ShiZrFuanStrikeSettledEvent(refired.FrameId, refired.UseId, target, true, "none") &&
            Facts<ShiZrFuanRecordedEvent>(game).SequenceEqual([original, rerecord]), "Declining the refired hit returns its exact Slash without another record.");
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(bool relaunch)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(relaunch));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = 0, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = relaunch, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        return (game, registry);
    }

    private static bool IsSuitChoice(PromptChoice choice, Suit suit) => choice.Parameters.GetValueOrDefault("branch") == "suit" &&
        int.TryParse(choice.Parameters.GetValueOrDefault("value"), out var value) && value == (int)suit;

    private static void DiscardKeeping(GameEngine game, int seat, IReadOnlyList<int> protectedIds, int? requiredId = null)
    {
        var prompt = Next(game);
        Require(prompt is { Kind: DecisionKind.DiscardCards } && prompt.PlayerSeat == seat,
            $"Expected the actual hand-limit discard for seat {seat}, found {prompt.Kind} for seat {prompt.PlayerSeat}.");
        var cardIds = prompt.ValidCardIds.Where(id => !protectedIds.Contains(id)).OrderBy(id => id != requiredId).Take(prompt.RequiredCardCount).ToArray();
        Require(cardIds.Length == prompt.RequiredCardCount && (requiredId is null || cardIds.Contains(requiredId.Value)),
            "The actual discard prompt accepts all required physical payments while retaining the protected suits.");
        Accept(game, new DiscardCardsCommand(seat, cardIds, prompt.PromptId, game.Revision));
    }

    private static ShiZrFuanStrikeIssuedEvent Hit(GameEngine game, int discarder, Suit suit, int target)
    {
        var discard = game.CreateSnapshot(discarder).Players[discarder].Hand.First(card => card.Suit == suit).Id;
        EndPlay(game, discarder);
        DiscardKeeping(game, discarder, [], discard);
        var activation = Next(game);
        Require(activation is { PlayerSeat: 0, SkillPrompt.SkillId: Fuan } && game.State.CurrentSeat == discarder &&
            Facts<ShiZrFuanSuitDiscardedEvent>(game).Any(fact => fact.CardId == discard && fact.Suit == suit && fact.ActualTurn == game.State.TurnNumber) &&
            game.CardMovements.Any(move => move.CardId == discard && move.From == CardLocation.Hand(discarder) &&
                move.To == CardLocation.DiscardPile && move.Reason == CardMoveReasons.HandLimitDiscard),
            "A foreign seat's exact physical hand-limit discard enables the Fuan strike in that seat's actual Ending.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "arm");
        Next(game);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([target]));
        Require(Next(game) is { Kind: DecisionKind.RespondDodge } defense && defense.PlayerSeat == target,
            "The real distance-free virtual Slash opens the target's native Dodge response.");
        var strike = Facts<ShiZrFuanStrikeIssuedEvent>(game).Last();
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == strike.UseId);
        Require(use is { CardId: 0, PhysicalCardIds.Count: 0, CardKind: CardKind.Slash } && use.Action?.ActionId == strike.ActionId,
            "The real unpaid defense still belongs to the original virtual Slash's exact native action.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        Next(game);
        Require(Facts<DamageAppliedEvent>(game).Count(fact => fact.SourceCardUseResolutionId == strike.UseId &&
                fact.SourceSeat == 0 && fact.TargetSeat == target && fact.Amount > 0) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == strike.UseId) == 1,
            "The accepted original Slash applies its own one positive damage occurrence and finishes once.");
        return strike;
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static void EndPlay(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, $"Expected seat {seat}'s actual Play, found {prompt.Kind} for seat {prompt.PlayerSeat}.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture(bool relaunch) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-fuan-native-damage", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{DamageChild}}","revision":1,"triggers":[{"id":"separate-damage-before-dodge","window":"slashBeforeResponse",
                   "ownerRelation":"actor","cardKinds":["slash"],"optional":false,"isSkillInvocation":false,
                   "effects":[{"op":"damage","target":"owner","targetRef":{"kind":"eventTarget"},"amount":1}]}]}]}
                """, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                    skills = new Dictionary<string, object> { [DamageChild] = new { name = "Standalone damage", description = "Cause actual standalone damage before the Slash defense." } } }));
            builder.AddSkill(new(DamageChild, catalog.Presentations[DamageChild].Name, catalog.Presentations[DamageChild].Description)
                { Program = catalog.Programs[DamageChild], ProgramPresentation = catalog.Presentations[DamageChild] });
            CharacterFixtureContent.Register(new ZhangRenBuilder(builder), ZhangRen, "classic:guan-yu");
            builder.AddGeneral(new(Generals[1], "Discarder", "supporter", "standard:none", "wei", 2));
            builder.AddGeneral(new(Generals[2], "Fixed peer", "supporter", "standard:none", "wei", relaunch ? 2 : 6));
            builder.AddGeneral(new(Generals[3], "Held Dodge", "supporter", Guard, "wei", 6));
            builder.AddDeck(new(Deck, "Fixed Dodge deck", InitialHandSize: relaunch ? 8 : 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, relaunch ? 64 : 40).Select(index => new ContentDeckPhysicalCard("standard:dodge",
                    relaunch && index % 2 == 0 ? Suit.Heart : Suit.Club, index % 13 + 1)).ToArray()
            });
            builder.AddMode(new(Mode, "Fuan original native damage", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class ZhangRenBuilder(IContentRegistryBuilder inner) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => inner.AddGeneral(general.Id == ZhangRen
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], DamageChild] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => inner.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => inner.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => inner.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => inner.AddMode(mode);
    }
}
