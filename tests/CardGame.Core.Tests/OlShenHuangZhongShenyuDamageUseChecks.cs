using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlShenHuangZhongShenyuDamageUseChecks
{
    private const string Hero = "ol:shen-huang-zhong", Shenyu = "ol:shenyu";
    private const string Mode = "identity:classic-shenyu-damage-use", Deck = "fixture:shenyu-damage-use-deck";
    private const int Owner = 0, Recipient = 1;
    private static readonly string[] Generals = [Hero, "fixture:shenyu-recipient", "fixture:shenyu-left", "fixture:shenyu-right"];

    internal static void ReclaimsAfterTwoDamageCardUsesWithoutDamageCold()
    {
        var stock = Enumerable.Range(0, 30).Select(index => new ContentDeckPhysicalCard("standard:peach", Suit.Spade, index % 13 + 1)).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var assaultId = Hand(probe, Owner)[0].Id;
        var dodgeId = Hand(probe, Recipient)[0].Id;
        stock[assaultId - 1] = new("standard:unexpected_assault", Suit.Spade, 7);
        stock[dodgeId - 1] = new("standard:dodge", Suit.Spade, 2);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);
        Require(Hand(game, Owner).Any(card => card.Id == assaultId && card.Kind == CardKind.UnexpectedAssault) &&
            Hand(game, Recipient).Any(card => card.Id == dodgeId && card.Kind == CardKind.Dodge),
            "The fixed opening provides an actual damage trick and the other seat's physical Dodge.");

        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Choices.Any(choice => choice.Targets.SequenceEqual([Recipient])));
        Answer(game, choice => choice.Targets.SequenceEqual([Recipient]));
        Reach(game, prompt => prompt.PlayerSeat == Recipient && prompt.Kind == DecisionKind.RespondDodge);
        var slash = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardKind == CardKind.Slash);
        var original = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Shenyu);
        Require(slash is { SourceSeat: Owner, CardId: 0 } &&
            game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == slash.ResolutionId).TargetSeats.SequenceEqual([Recipient]),
            "The original Shenyu starts one native virtual Slash with exactly the other seat as its target.");
        Answer(game, choice => choice.Cards.SequenceEqual([dodgeId]));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Kind == DecisionKind.PlayCard);
        var blade = game.CardMovements.Single(move => move.CardKind == CardKind.RedBloodBlade && move.To == CardLocation.Equipment(Recipient));
        var oneUseCheckpoint = game.CreateCheckpoint();
        Require(Facts<ProgramBindingResolvedEvent>(game).Count(fact => fact.FrameId == original.Id && fact.Completed) == 1 &&
            game.ResolutionStack.All(frame => frame.Id != slash.ResolutionId && frame.Id != original.Id) &&
            game.CardMovements.Count(move => move.CardId == dodgeId && move.From == CardLocation.Hand(Recipient) && move.Reason == CardMoveReasons.Respond) == 1 &&
            Facts<DamageAppliedEvent>(game).Length == 0,
            "The real Dodge prevents damage, the original Slash finishes once, and Shenyu equips the actual Red Blood Blade on its target.");

        var oneUse = Cold(oneUseCheckpoint, content);
        EndAndReachEndingOfferOrNextPlay(oneUse);
        Require(P(oneUse) is { PlayerSeat: not Owner, Kind: DecisionKind.PlayCard } &&
            oneUse.CreateCardZoneDiagnostics().Single(card => card.CardId == blade.CardId).Location == CardLocation.Equipment(Recipient),
            "One damage-card use without damage does not authorize Shenyu to reclaim the blade at this Ending.");

        var action = game.GetLegalActions(Owner).Single(choice => choice.Kind == LegalActionKind.UnexpectedAssault && choice.CardId == assaultId &&
            choice.ConversionSource is null && choice.TargetSeats.SequenceEqual([Recipient]));
        Accept(game, new PlayCardCommand(Owner, assaultId, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Kind == DecisionKind.SelectTargetCard);
        var assault = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardKind == CardKind.UnexpectedAssault);
        var reveal = P(game)!;
        game = Cold(game.CreateCheckpoint(), content);
        Require(P(game)?.PromptId == reveal.PromptId && assault is { SourceSeat: Owner, CardId: var paid } && paid == assaultId,
            "Cold restores the actual opaque hand selection on the original physical damage trick.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("slot-index") == "0");
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.Kind == DecisionKind.PlayCard);
        Require(Facts<UnexpectedAssaultRevealedEvent>(game).Single().Receipt is
            { EffectiveUseSuit: Suit.Spade, EffectiveRevealedSuit: Suit.Spade, CanCauseDamage: false, CardUseFrameId: var revealUse } &&
            revealUse == assault.ResolutionId && FinishCount(game, assault.ResolutionId) == 1 &&
            game.CardMovements.Count(move => move.CardId == assaultId && move.From == CardLocation.Hand(Owner) && move.To == CardLocation.Processing) == 1 &&
            game.CardMovements.Count(move => move.CardId == assaultId && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile) == 1 &&
            Facts<CardUseDeclaredEvent>(game).Select(fact => fact.CardKind).SequenceEqual([CardKind.Slash, CardKind.UnexpectedAssault]) &&
            Facts<DamageAppliedEvent>(game).Length == 0,
            "The same-suit reveal causes zero damage while both original damage cards are genuinely used and the trick's entity settles once.");

        var turn = game.State.TurnNumber;
        var ending = EndAndReachEndingOfferOrNextPlay(game);
        Require(ending is { PlayerSeat: Owner, SkillPrompt.SkillId: Shenyu } && game.State.TurnNumber == turn &&
            game.ResolutionStack.OfType<TurnEndingBoundaryFrame>().Single().OwnerSeat == Owner,
            $"Two completed damage-card uses must offer Shenyu while the blade remains with its original target. Observed {ending.Kind}/{ending.PlayerSeat}, turn {game.State.TurnNumber}.");
        game = Cold(game.CreateCheckpoint(), content);
        Require(P(game)?.PromptId == ending.PromptId, "Cold preserves the original actual Ending and Shenyu's admitted reclaim.");
        Activate(game);
        Reach(game, prompt => prompt.PlayerSeat != Owner && prompt.Kind == DecisionKind.PlayCard);
        Require(game.CardMovements.Count(move => move.CardId == blade.CardId && move.From == CardLocation.Equipment(Recipient) &&
                move.To == CardLocation.Equipment(Owner)) == 1 &&
            game.CardMovements.Count(move => move.From == CardLocation.Hand(Recipient) && move.To == CardLocation.Hand(Owner) &&
                move.Reason.Value == "skill.weapon-reclaim.obtain") == 1 &&
            FinishCount(game, assault.ResolutionId) == 1 && Facts<DamageAppliedEvent>(game).Length == 0,
            "Shenyu reclaims the same blade and gains one actual card from its former adjacent holder before returning to the next turn.");
    }

    private static PendingDecision EndAndReachEndingOfferOrNextPlay(GameEngine game)
    {
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt.SkillPrompt?.SkillId == Shenyu || prompt.PlayerSeat != Owner && prompt.Kind == DecisionKind.PlayCard);
        return P(game)!;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral or DecisionKind.SelectFaction } setup)
        {
            if (setup.Kind == DecisionKind.SelectFaction)
                Answer(game, choice => choice.Parameters.GetValueOrDefault("faction-id") == "shu");
            else
                Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }

        var opening = P(game);
        Require(opening is { PlayerSeat: Owner, SkillPrompt.SkillId: Shenyu } &&
            opening.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"),
            $"The registered OL God Huang Zhong reaches the original actual Play-start Shenyu. Observed {opening?.Kind}/{opening?.PlayerSeat}/{opening?.SkillPrompt?.SkillId}, phase {game.State.Phase}, turn {game.State.TurnNumber}.");
        return game;
    }

    private static IReadOnlyList<CardSnapshot> Hand(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat].Hand;
    private static int FinishCount(GameEngine game, long useId) => Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == useId);
    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();
    private static GameEngine Cold(GameCheckpoint checkpoint, ContentRegistry content) =>
        GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(checkpoint)), content);

    private sealed class Fixture(ContentDeckPhysicalCard[] stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-shenyu-damage-use", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "固定同桌", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "神御与原实体出其不意", InitialHandSize: 3, DrawPerTurn: 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "神御伤害牌计数", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
