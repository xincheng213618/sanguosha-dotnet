using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLiuQiWenjiActorReplacementChecks
{
    private const string Hero = "ol:liu-qi", Wenji = "ol:wenji", Zenhui = "classic:zenhui";
    private const string Mode = "identity:classic-wenji-actor", Deck = "fixture:wenji-actor-deck";
    private const int Owner = 0, Target = 1, NewActor = 2;
    private static readonly string[] Generals = [Hero, "fixture:wenji-actor-target", "fixture:wenji-actor-new", "fixture:wenji-actor-peer"];

    internal static void PaidSameNameRestrictionFollowsLiuQiAsUserCold()
    {
        var stock = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:crossbow", Suit.Club, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var duelMaterial = Hand(probe, Owner)[0].Id;
        var wenjiGift = Hand(probe, Target)[0].Id;
        var slash = Hand(probe, Target)[1].Id;
        var zenhuiGift = Hand(probe, NewActor)[0].Id;
        stock[duelMaterial - 1] = new("standard:duel", Suit.Spade, 1);
        stock[wenjiGift - 1] = new("standard:duel", Suit.Club, 1);
        stock[slash - 1] = new("standard:slash", Suit.Spade, 7);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        Require(Hand(game, Owner).Any(card => card.Id == duelMaterial && card.Kind == CardKind.Duel) &&
            Hand(game, Target).Any(card => card.Id == wenjiGift && card.Kind == CardKind.Duel) &&
            Hand(game, Target).Any(card => card.Id == slash && card.Kind == CardKind.Slash) &&
            Hand(game, NewActor).Any(card => card.Id == zenhuiGift),
            "The fixed opening has the separate original Duel, paid Wenji gift, true target reply and actual Zenhui payment.");

        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Wenji }, "Liu Qi chooses the gift giver in the original Play-start frame.");
        Answer(game, choice => choice.Targets.SequenceEqual([Target]));
        Require(Next(game) is { PlayerSeat: Target, SkillPrompt.SkillId: Wenji }, "The giver chooses the original physical card privately.");
        Answer(game, choice => choice.Cards.SequenceEqual([wenjiGift]));
        var play = Next(game);
        var paid = Facts<WenjiGiftPaidEvent>(game).Single();
        Require(play is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } && paid is
            { Source.OwnerSeat: Owner, RecipientSeat: Target, CardId: var received, Name: CardKind.Duel } && received == wenjiGift &&
            paid.From == CardLocation.Hand(Target) && game.CardMovements.Count(move => move.CardId == wenjiGift &&
                move.Sequence == paid.After && move.To == CardLocation.Hand(Owner)) == 1,
            "A genuine gift of the named physical Duel reaches Liu Qi and pays the original turn restriction.");

        var action = game.GetLegalActions(Owner).Single(choice => choice.Kind == LegalActionKind.Duel && choice.CardId == duelMaterial &&
            choice.ConversionSource is null && choice.TargetSeats.SequenceEqual([Target]));
        Accept(game, new PlayCardCommand(Owner, duelMaterial, action.TargetSeats, game.Revision, play.PromptId, action.PlayedCardKind));
        var option = Next(game);
        var original = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == duelMaterial);
        var originalAction = original.Action ?? throw new InvalidOperationException("The original physical Duel lost its accepted action.");
        Require(option is { PlayerSeat: Owner, SkillPrompt.SkillId: Zenhui } && original.SourceSeat == Owner &&
            original.TargetSeats.SequenceEqual([Target]) && originalAction is { ActorSeat: Owner, ProviderSeat: Owner, Type: CardActionType.Use,
                EffectiveKind: CardKind.Duel, PhysicalCards: [{ CardId: var initialId, From: { Zone: CardZoneKind.Hand, OwnerSeat: Owner } }] } && initialId == duelMaterial &&
            Facts<CardActionAcceptedEvent>(game).Count(fact => fact.Action.ActionId == originalAction.ActionId) == 1,
            "The same accepted physical Duel offers real classic Zenhui before its original target can reply.");

        var beforeRoleChoice = game.CreateCheckpoint();
        var control = Cold(beforeRoleChoice, content);
        Skip(control);
        Require(Next(control) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            Facts<DamageAppliedEvent>(control).Single() is { SourceSeat: Owner, TargetSeat: Target, Amount: 1 } damage && damage.SourceCardUseResolutionId == original.Id &&
            Facts<ResponseRequestedEvent>(control).All(fact => fact.IncomingCard != CardKind.Duel) &&
            Hand(control, Target).Any(card => card.Id == slash) && FinishCount(control, original.Id) == 1,
            "When Liu Qi remains the user, the paid restriction prevents the original target's physical reply and the Duel settles once.");

        game = Cold(beforeRoleChoice, content);
        Require(P(game)?.PromptId == option.PromptId, "Cold restores the same original Zenhui offer and owning use.");
        Activate(game);
        Require(Next(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Zenhui }, "Liu Qi selects the legal new participant.");
        Answer(game, choice => choice.Targets.SequenceEqual([NewActor]));
        Require(Next(game) is { PlayerSeat: NewActor, SkillPrompt.SkillId: Zenhui }, "The other participant decides whether to become the original card's user.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "become-user");
        Require(Next(game) is { PlayerSeat: NewActor, SkillPrompt.SkillId: Zenhui }, "The other participant pays for the actual user change.");
        Answer(game, choice => choice.Cards.SequenceEqual([zenhuiGift]));
        var response = Next(game);
        Require(Facts<ProgramCardUseActorReplacedEvent>(game).Single() is
            { PreviousActorSeat: Owner, ActorSeat: NewActor, ProviderSeat: Owner, CardUseFrameId: var useId } && useId == original.Id &&
            game.CardMovements.Count(move => move.CardId == zenhuiGift && move.From == CardLocation.Hand(NewActor) && move.To == CardLocation.Hand(Owner)) == 1 &&
            Facts<CardUsedEvent>(game).Single(fact => fact.CardId == duelMaterial) is { SourceSeat: NewActor, TargetSeat: Target },
            "The paid Zenhui branch makes the other seat the true user while the same Duel's original response target and physical provider remain unchanged.");
        Require(response is { PlayerSeat: Target, Kind: DecisionKind.RespondSlash } && response.Choices.Any(choice => choice.Cards.SequenceEqual([slash])),
            $"After the paid actor change, the original Duel target must be able to answer the new user with physical Slash {slash}. Observed {response.Kind}/{response.PlayerSeat}.");
        game = Cold(game.CreateCheckpoint(), content);
        var continued = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == original.Id);
        Require(P(game)?.PromptId == response.PromptId && continued.SourceSeat == NewActor && continued.TargetSeats.SequenceEqual([Target]) &&
            continued.Action is { ActorSeat: NewActor, ProviderSeat: Owner, PhysicalCards: [{ CardId: var resumedId }] } &&
            continued.Action.ActionId == originalAction.ActionId && resumedId == duelMaterial,
            "Cold retains the real responder and the original native action, material and immutable payment provider.");
        Answer(game, choice => choice.Cards.SequenceEqual([slash]));
        Require(Next(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } &&
            Facts<CardActionAcceptedEvent>(game).Single(fact => fact.Action.ParentActionId == originalAction.ActionId).Action is
                { Type: CardActionType.Response, ActorSeat: Target, OpponentSeat: NewActor, PhysicalCards: [{ CardId: var cost }] } && cost == slash &&
            game.CardMovements.Count(move => move.CardId == slash && move.From == CardLocation.Hand(Target) && move.Reason == CardMoveReasons.Respond) == 1 &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: Target, TargetSeat: NewActor, Amount: 1 } hit && hit.SourceCardUseResolutionId == original.Id &&
            FinishCount(game, original.Id) == 1,
            "The recipient actually pays the exact Slash to the replacement user, reverses the Duel and completes the same original use once.");
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Wenji }, "The first actual Play opens the original OL Wenji.");
        return game;
    }

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand;
    private static int FinishCount(GameEngine game, long useId) => Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == useId);
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-wenji-actor-replacement", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(new WithZenhui(builder), Hero, "classic:sun-lu-ban");
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "固定同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "原决斗与响应", InitialHandSize: 3, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "问计已付与原决斗换使用者", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }

    private sealed class WithZenhui(IContentRegistryBuilder builder) : IContentRegistryBuilder
    {
        public void AddGeneral(ContentGeneralDefinition general) => builder.AddGeneral(general.Id == Hero
            ? general with { AdditionalSkillIds = [.. general.AdditionalSkillIds ?? [], Zenhui] }
            : general);
        public void AddSkill(ContentSkillDefinition skill) => builder.AddSkill(skill);
        public void AddCard(ContentCardDefinition card) => builder.AddCard(card);
        public void AddDeck(ContentDeckRecipe deck) => builder.AddDeck(deck);
        public void AddMode(ContentModeDefinition mode) => builder.AddMode(mode);
    }
}
