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
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, PlayerCount = 4, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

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

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static void EndPlay(GameEngine game, int seat)
    {
        var prompt = Next(game);
        Require(prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat, $"Expected seat {seat}'s actual Play, found {prompt.Kind} for seat {prompt.PlayerSeat}.");
        Accept(game, new EndPlayPhaseCommand(seat, game.Revision, prompt.PromptId));
    }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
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
            builder.AddGeneral(new(Generals[2], "Fixed peer", "supporter", "standard:none", "wei", 6));
            builder.AddGeneral(new(Generals[3], "Held Dodge", "supporter", Guard, "wei", 6));
            builder.AddDeck(new(Deck, "Club Dodge", InitialHandSize: 4, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(0, 40).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray()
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
