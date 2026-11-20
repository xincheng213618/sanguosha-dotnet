using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlDengZhiSujianDiscardEligibilityChecks
{
    private const string Sujian = "ol:sujian", Xiuhao = "ol:xiuhao", Jilei = "ol:jilei";
    private const string Mode = "identity:sujian-discard-eligibility", Deck = "fixture:sujian-discard-eligibility";
    private const string Disposition = "program.old-hand-disposition";
    private static readonly string[] Generals = ["ol:deng-zhi", "ol:yang-xiu", "fixture:sujian-peer-2", "fixture:sujian-peer-3"];

    internal static void ProtectedOldBasicStaysOutOfDiscardBudgetAndCanBeGivenCold()
    {
        const int owner = 0, defender = 1;
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 17, PlayerCount = 4, HumanSeat = owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } selection)
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));

        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: owner }, "Deng Zhi reaches his first actual Play.");
        var original = game.CreateSnapshot(owner).Players[owner].Hand.Select(card => card.Id).ToArray();
        var slash = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Slash &&
            action.TargetSeats.SequenceEqual([defender]));
        var usedId = slash.CardId!.Value;
        var oldId = original.Single(id => id != usedId);
        var play = P(game)!;
        Accept(game, new PlayCardCommand(owner, usedId, slash.TargetSeats, game.Revision, play.PromptId, slash.PlayedCardKind));
        if (Next(game) is { Kind: DecisionKind.RespondDodge })
            Answer(game, choice => choice.Parameters.GetValueOrDefault("response") is "pass" or "take-damage");
        if (Next(game) is { SkillPrompt.SkillId: Xiuhao })
            Skip(game);
        Require(Next(game) is { PlayerSeat: defender, SkillPrompt.SkillId: Jilei } &&
            Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: owner, TargetSeat: defender, Amount: 1, SourceLess: false },
            "Deng Zhi's real Slash damages Yang Xiu and opens the original Jilei offer.");

        var control = Cold(game, content);
        Skip(control);
        var controlRoot = StartDisposition(control, owner);
        Require(controlRoot.OldHandDisposition!.OldIds.SequenceEqual([oldId]), "Sujian sees the untouched opening card as its only old hand card.");
        Answer(control, choice => Branch(choice) == "discard");
        Require(Next(control).Choices.Any(choice => Branch(choice) == "target") &&
            Facts<OldHandDispositionPaymentEvent>(control).Single(fact => fact.FrameId == controlRoot.Id).ActualCount == 1 &&
            Moves(control, oldId) is [var paid] && paid.From == CardLocation.Hand(owner) && paid.To == CardLocation.DiscardPile,
            "Without Jilei the same physical old card is actually discarded and funds one foreign discard.");

        Activate(game);
        Require(Next(game) is { PlayerSeat: defender, SkillPrompt.SkillId: Jilei }, "Yang Xiu chooses the real damage-source hand category.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("option-id") == "basic");
        Require(Facts<HandCategoryRestrictionGrantedEvent>(game).Single().Restriction is
            { Category: SkillProgramCardCategory.Basic, AffectedSeat: owner, TurnSeat: owner, Source.SkillId: Jilei },
            "The actual Jilei grant forbids Deng Zhi to discard the old Basic during this turn.");
        var root = StartDisposition(game, owner);
        var discard = Cold(game, content);
        if (Next(discard).Choices.Any(choice => Branch(choice) == "discard"))
            Answer(discard, choice => Branch(choice) == "discard");
        Require(Moves(discard, oldId).Length == 0 &&
            discard.CreateCardZoneDiagnostics().Single(card => card.CardId == oldId).Location == CardLocation.Hand(owner) &&
            !Facts<OldHandDispositionPaymentEvent>(discard).Any(fact => fact.FrameId == root.Id && fact.ActualCount != 0),
            "Sujian must leave the Jilei-protected physical Basic in hand and cannot count it toward a foreign discard.");

        game = Cold(game, content);
        Answer(game, choice => Branch(choice) == "give");
        Require(Next(game) is { PlayerSeat: owner, SkillPrompt.SkillId: Sujian } gift &&
            gift.Choices.Any(choice => choice.Cards.SequenceEqual([oldId]) && choice.Targets.SequenceEqual([defender])),
            "Jilei does not exclude the old Basic from Sujian's private distribution choices.");
        Answer(game, choice => choice.Cards.SequenceEqual([oldId]) && choice.Targets.SequenceEqual([defender]));
        Require(Moves(game, oldId) is [var given] && given.From == CardLocation.Hand(owner) && given.To == CardLocation.Hand(defender) &&
            game.CreateCardZoneDiagnostics().Single(card => card.CardId == oldId).Location == CardLocation.Hand(defender) &&
            Facts<OldHandDispositionPaymentEvent>(game).Count(fact => fact.FrameId == root.Id && fact.ActualCount == 1) == 1,
            "The same Basic can still be physically given once on the original Sujian frame.");
    }

    private static ProgramSkillFrame StartDisposition(GameEngine game, int owner)
    {
        var play = Next(game);
        Require(play is { Kind: DecisionKind.PlayCard } && play.PlayerSeat == owner, "The original Slash returns to the same actual Play.");
        Accept(game, new EndPlayPhaseCommand(owner, game.Revision, play.PromptId));
        Require(Next(game) is { SkillPrompt.SkillId: Sujian } disposition && disposition.PlayerSeat == owner &&
            disposition.Choices.Any(choice => Branch(choice) == "give"), "The original Discard entry opens the real locked Sujian choice.");
        return game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.OldHandDisposition is { Stage: "mode" });
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static CardMovementRecord[] Moves(GameEngine game, int cardId) => game.CardMovements
        .Where(move => move.CardId == cardId && move.Reason.Value == Disposition).ToArray();
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            JsonSerializer.Serialize(restored.ResolutionStack) == JsonSerializer.Serialize(game.ResolutionStack) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves the original actual phase, private choices and all physical cards.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-deng-zhi-sujian-discard-eligibility", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[0], Generals[1]);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 5));
            builder.AddDeck(new(Deck, "真实梅花杀", InitialHandSize: 2, DrawPerTurn: 0, [])
            {
                PhysicalCards = Enumerable.Range(1, 12).Select(rank => new ContentDeckPhysicalCard("standard:slash", Suit.Club, rank)).ToArray()
            });
            builder.AddMode(new(Mode, "邓芝素俭鸡肋", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
