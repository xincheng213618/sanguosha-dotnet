using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class ClassicCaoRuiHuituoJudgmentChecks
{
    private const string CaoRui = "classic:cao-rui", Huituo = "classic:huituo";
    private const string Mode = "identity:classic-huituo-judgment", Deck = "fixture:classic-huituo-judgment-deck";
    private const string JudgmentReason = "huituo";
    private const int Attacker = 0, Owner = 1;
    private static readonly string[] Generals = ["fixture:huituo-attacker", CaoRui, "fixture:huituo-peer", "fixture:huituo-reserve"];

    internal static void EmptyJudgmentHasNoBenefitAndReturnsOriginalSlashCold()
    {
        CheckNativeJudgment(hasRedCard: false);
        CheckNativeJudgment(hasRedCard: true);
    }

    private static void CheckNativeJudgment(bool hasRedCard)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(hasRedCard));
        var game = Start(registry);
        var turn = game.State.TurnNumber;
        var before = game.State.Players[Owner].Hp;
        var slash = game.CreateSnapshot(Attacker).Players[Attacker].Hand.Single();
        Require(slash.Kind == CardKind.Slash && game.State.Players[Owner].IsAlive, "The first actual Play has a physical Slash and a living Cao Rui.");
        Accept(game, new PlayCardCommand(Attacker, slash.Id, [Owner], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt.Kind == DecisionKind.RespondDodge || IsHuituoOffer(prompt));
        if (P(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner })
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") == "take-damage");
            Reach(game, IsHuituoOffer);
        }

        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash.Id);
        var damage = game.ResolutionStack.OfType<DamageFrame>().Single();
        var window = game.ResolutionStack.OfType<DamageTriggerWindowFrame>().Single();
        var wound = Facts<DamageAppliedEvent>(game).Single();
        var zones = game.CreateCardZoneDiagnostics();
        var judgmentCard = hasRedCard ? zones.Single(card => card.Location == CardLocation.DrawPile).CardId : (int?)null;
        Require(window.ParentFrameId == damage.Id && game.State.Players[Owner].Hp == before - 1 &&
            wound is { SourceSeat: Attacker, TargetSeat: Owner, Amount: 1 } && wound.SourceCardUseResolutionId == use.ResolutionId &&
            zones.Count(card => card.Location.Zone == CardZoneKind.Hand) == 3 && zones.Count(card => card.Location == CardLocation.Processing) == 1 &&
            zones.Single(card => card.CardId == slash.Id).Location == CardLocation.Processing &&
            zones.Count(card => card.Location == CardLocation.DrawPile) == (hasRedCard ? 1 : 0) &&
            zones.All(card => card.Location != CardLocation.DiscardPile) && Facts<CardUseFinishedEvent>(game).Length == 0,
            "Real Slash damage offers Huituo before that physical Slash leaves Processing, with the fixed judgment source still intact.");

        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Huituo } && prompt.ValidTargetSeats.Contains(Owner));
        var parent = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Huituo);
        var targetPrompt = P(game)!;
        Require(parent.WindowContext?.ParentFrameId == window.Id && Facts<JudgmentRequestedEvent>(game).Length == 0,
            "The original accepted Huituo waits at its target choice on the real AfterDamageApplied window.");
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == targetPrompt.PromptId && restored.ResolutionStack.Select(frame => frame.Id).SequenceEqual(game.ResolutionStack.Select(frame => frame.Id)) &&
            restored.CardMovements.SequenceEqual(game.CardMovements) && restored.CreateCardZoneDiagnostics().SequenceEqual(zones),
            "Cold replay preserves the original target choice, real damage cursor and exact judgment stock.");

        Answer(restored, choice => choice.Targets.SequenceEqual([Owner]));
        Settle(restored);
        var request = Facts<JudgmentRequestedEvent>(restored).Single();
        var result = Facts<JudgmentResolvedEvent>(restored).Single();
        Require(request.ParentResolutionId == parent.Id && request.TargetSeat == Owner && request.Reason == JudgmentReason &&
            result.ParentResolutionId == parent.Id && result.ResolutionId == request.ResolutionId && result.TargetSeat == Owner && result.Reason == JudgmentReason,
            "The judgment returns once to that exact Huituo instruction and chosen recipient.");
        if (hasRedCard)
        {
            Require(result.CardId == judgmentCard && result is { CardKind: CardKind.Slash, Suit: Suit.Heart, Rank: 9, Succeeded: true } &&
                Facts<RecoveryAppliedEvent>(restored).Single() == new RecoveryAppliedEvent(Owner, Owner, 1, before) &&
                restored.CardMovements.Count(move => move.CardId == judgmentCard && move.From == CardLocation.DrawPile &&
                    move.To == CardLocation.Judgment(Owner) && move.Reason == CardMoveReasons.JudgmentReveal) == 1 &&
                restored.CardMovements.Count(move => move.CardId == judgmentCard && move.From == CardLocation.Judgment(Owner) &&
                    move.To == CardLocation.Processing && move.Reason.Value == "skill-program.judgment.result") == 1 &&
                restored.CardMovements.Count(move => move.CardId == judgmentCard && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile) == 1,
                "The matched red judgment keeps its exact printed face and physical entity, and Huituo heals the wounded recipient once.");
        }
        else
        {
            Require(result is { CardId: null, CardKind: null, Suit: null, Rank: null, Succeeded: false } &&
                Facts<RecoveryAppliedEvent>(restored).Length == 0 && restored.State.Players[Owner].Hp == before - 1,
                "The explicit empty judgment resolves without the red recovery or an invented card face.");
        }

        var slashMoves = restored.CardMovements.Where(move => move.CardId == slash.Id &&
            (move.From == CardLocation.Hand(Attacker) || move.From == CardLocation.Processing)).ToArray();
        Require(slashMoves is [var payment, var retirement] && payment.To == CardLocation.Processing && payment.Reason == CardMoveReasons.Use &&
            retirement.From == CardLocation.Processing && retirement.To == CardLocation.DiscardPile && retirement.Reason == CardMoveReasons.UseFinished &&
            Facts<CardUseFinishedEvent>(restored).Single() == new CardUseFinishedEvent(use.ResolutionId, slash.Id, CardKind.Slash) &&
            Facts<DamageAppliedEvent>(restored).Single() == wound && Facts<AfterDamageEvent>(restored).Single().ResolutionId == damage.Id &&
            Facts<ProgramBindingResolvedEvent>(restored).Single(fact => fact.FrameId == parent.Id) is { Activated: true, Completed: true } &&
            restored.CardMovements.All(move => move.Reason.Value != "skill-program.judgment-color.draw") &&
            Facts<NativeDrawAttemptStartedEvent>(restored).All(fact => fact.Context.Reason.Value != "skill-program.judgment-color.draw") &&
            restored.State.TurnNumber == turn && restored.State.CurrentSeat == Attacker && restored.ResolutionStack.Count == 0,
            "Huituo, damage and the physical Slash finish once, with no black draw in either fixture and the original actual Play restored.");
    }

    private static bool IsHuituoOffer(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Huituo } &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");

    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static GameEngine Start(ContentRegistry registry)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Attacker, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        return game;
    }

    private sealed class Fixture(bool hasRedCard) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-classic-huituo-judgment", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, CaoRui);
            foreach (var id in Generals.Where(id => id != CaoRui))
                builder.AddGeneral(new(id, "固定同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定红色杀", 1, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Heart, 9), hasRedCard ? 5 : 4).ToArray()
            });
            builder.AddMode(new(Mode, "恢拓判定", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
