using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlLvKaiTunanSlashTargetChecks
{
    private const string LvKai = "ol:lv-kai", ZhugeLiang = "classic:zhuge-liang", Tunan = "ol:tunan";
    private const string Mode = "identity:ol-tunan-slash-target", Deck = "fixture:ol-tunan-slash-target-deck";
    private const int Owner = 0, User = 1, EmptyHand = 2, Distant = 3;
    private static readonly string[] Generals = [LvKai, "fixture:tunan-user", ZhugeLiang, "fixture:tunan-distant"];

    internal static void ConvertedAndPrintedSlashExcludeActualKongchengCold()
    {
        VerifyBranch(asSlash: true);
        VerifyBranch(asSlash: false);
    }

    private static void VerifyBranch(bool asSlash)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(asSlash));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || HasAction(prompt, "activate"));
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind == DecisionKind.SelectGeneral || HasAction(prompt, "activate"));
        }

        var turn = game.State.TurnNumber;
        var opening = game.ResolutionStack.OfType<PlayPhaseStartingBoundaryFrame>().Single();
        Require(P(game) is { PlayerSeat: Owner, SkillPrompt.SkillId: Tunan } && opening.OwnerSeat == Owner &&
            game.State.CurrentSeat == Owner && game.CreateSnapshot(EmptyHand).Players[EmptyHand].HandCount == 0 &&
            game.GetCombatDistance(User, Owner) == 1 && game.GetCombatDistance(User, EmptyHand) == 1 && game.GetCombatDistance(User, Distant) > 1,
            "The real first Play-start offer gives the foreign user one ordinary adjacent victim, one empty-handed Kongcheng neighbor and one distant victim.");
        Activate(game);
        Reach(game, prompt => HasAction(prompt, "select-target"));
        Answer(game, choice => choice.Targets.SequenceEqual([User]));
        Reach(game, prompt => HasAction(prompt, "tunan-branch"));

        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Tunan);
        var card = Facts<ProgramCardsRevealedEvent>(game).Single().Cards.Single();
        var arrival = game.CardMovements.Single(move => move.CardId == card.Id && move.To == CardLocation.Processing);
        Require(P(game) is { PlayerSeat: User } && frame.WindowContext?.ParentFrameId == opening.Id &&
            frame.SelectedTargetSeats.SequenceEqual([User]) && card.Kind == (asSlash ? CardKind.Dodge : CardKind.Slash) &&
            arrival.From == CardLocation.DrawPile && frame.CardSetBindings.Single(binding => binding.Name == "tunan-card") is
                { CardIds: [var revealedId], SourceLocations: [var revealedFrom] } && revealedId == card.Id && revealedFrom == arrival.To &&
            P(game)!.Choices.Select(choice => choice.Parameters.GetValueOrDefault("branch")).Order().SequenceEqual(asSlash ? ["slash"] : ["slash", "use"]),
            "The foreign player chooses how to use the single original physical entity still bound in Processing.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == (asSlash ? "slash" : "use"));
        Reach(game, prompt => HasAction(prompt, "tunan-target"));

        var targets = P(game)!;
        int[] expected = asSlash ? [Owner] : [Owner, Distant];
        var actual = targets.Choices.Select(choice => choice.Targets.Single()).ToArray();
        Require(targets.PlayerSeat == User && actual.SequenceEqual(expected),
            $"Tunan's {(asSlash ? "converted" : "printed")} Slash must exclude the adjacent empty-handed Kongcheng while retaining legal victims. Expected [{string.Join(", ", expected)}]; offered [{string.Join(", ", actual)}].");

        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(P(restored)?.PromptId == targets.PromptId && P(restored)!.Choices.Select(choice => choice.Targets.Single()).SequenceEqual(expected) &&
            restored.ResolutionStack.OfType<ProgramSkillFrame>().Any(item => item.Id == frame.Id && item.WindowContext?.ParentFrameId == opening.Id) &&
            restored.CardMovements.SequenceEqual(game.CardMovements),
            "Cold replay keeps the original target choice, bound Processing entity and Play-start parent.");

        var victim = asSlash ? Owner : Distant;
        Answer(restored, choice => choice.Targets.SequenceEqual([victim]));
        Reach(restored, prompt => prompt.Kind == DecisionKind.RespondDodge || prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard });
        if (P(restored) is { Kind: DecisionKind.RespondDodge, PlayerSeat: var defender })
        {
            Require(defender == victim, "The actual Slash asks its selected legal victim for the response.");
            Answer(restored, choice => choice.Parameters.GetValueOrDefault("response") is "take-damage" or "pass");
            Reach(restored, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard });
        }

        var accepted = Facts<CardActionAcceptedEvent>(restored).Single(fact => fact.Action.PhysicalCards.Any(cost => cost.CardId == card.Id)).Action;
        var declared = Facts<CardUseDeclaredEvent>(restored).Single(fact => fact.CardId == card.Id);
        var finished = Facts<CardUseFinishedEvent>(restored).Single(fact => fact.ResolutionId == declared.ResolutionId);
        Require(accepted is { ActorSeat: User, ProviderSeat: User, EffectiveKind: CardKind.Slash } &&
            accepted.TargetSeats.SequenceEqual([victim]) && accepted.PhysicalCards is [{ From: var from }] && from == CardLocation.Processing &&
            (asSlash ? accepted.ConversionChain is [{ SkillId: Tunan, OwnerSeat: User }] : accepted.ConversionChain.Count == 0) &&
            Facts<DamageAppliedEvent>(restored).Single(fact => fact.SourceCardUseResolutionId == finished.ResolutionId) is
                { SourceSeat: User, TargetSeat: var hit, Amount: 1 } && hit == victim &&
            restored.CardMovements.Count(move => move.CardId == card.Id && move.From == CardLocation.Processing && move.To == CardLocation.DiscardPile) == 1 &&
            restored.State.TurnNumber == turn && restored.State.CurrentSeat == Owner &&
            restored.ResolutionStack.All(item => item.Id != frame.Id && item.Id != opening.Id),
            "The chosen legal use keeps the exact physical material and foreign actor, settles once and returns to Lü Kai's original Play.");
    }

    private static bool HasAction(PendingDecision prompt, string action) => prompt.SkillPrompt?.SkillId == Tunan &&
        prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == action);

    private static T[] Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private sealed class Fixture(bool asSlash) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-tunan-slash-target", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, LvKai, ZhugeLiang);
            foreach (var seat in new[] { User, Distant })
                builder.AddGeneral(new(Generals[seat], "同桌", "supporter", "standard:none", "shu", 4));
            builder.AddDeck(new(Deck, "固定图南实体", 0, 0, [new(asSlash ? "standard:dodge" : "standard:slash", 24)]));
            builder.AddMode(new(Mode, "图南实际杀目标", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
