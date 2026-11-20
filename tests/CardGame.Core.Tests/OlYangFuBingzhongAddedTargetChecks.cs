using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class OlYangFuBingzhongAddedTargetChecks
{
    private const string Bingzhong = "ol:bingzhong", Sheyan = "ol:sheyan";
    private const string Mode = "identity:classic-bingzhong-added-target", Deck = "fixture:bingzhong-target-deck";
    private static readonly string[] Generals = ["ol:yang-fu", "fixture:bingzhong-target-one", "ol:dong-yun", "fixture:bingzhong-target-three"];

    public static void BingzhongAddedDuelTargetReceivesSheyanCold()
    {
        const int actor = 0, original = 1, added = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode,
            HumanSeat = actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var control = Cold(game, registry);
        var (controlUse, _) = PlayDuel(control, actor, added);
        Answer(control, choice => choice.Parameters.GetValueOrDefault("branch") == "finish");
        Require(Next(control) is { PlayerSeat: added, SkillPrompt.SkillId: Sheyan } &&
            control.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == controlUse).TargetSeats.SequenceEqual([added]),
            "The real initial Duel target receives the registered Sheyan offer when Bingzhong adds no target.");

        var (useId, material) = PlayDuel(game, actor, original);
        var pending = Next(game);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == useId);
        var originalActionId = use.Action!.ActionId;
        Require(pending.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([added])) &&
            use.Action.EffectiveDesignatedTargetSeats.SequenceEqual([original]) &&
            Facts<CardActionAcceptedEvent>(game).Any(fact => fact.Action.ActionId == originalActionId && fact.Action.TargetSeats.SequenceEqual([original])),
            "The publicly accepted physical Duel begins with the sole original target, and Bingzhong publishes the other legal seat.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([added]));

        var next = Next(game);
        if (next.SkillPrompt?.SkillId == Bingzhong)
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "finish");
            next = Next(game);
        }
        var expansion = Facts<BingzhongTargetsAppliedEvent>(game).Single(fact => fact.UseId == useId);
        Require(expansion.ActionId == originalActionId &&
            Facts<BingzhongTargetSelectedEvent>(game).Any(fact => fact.FrameId == expansion.FrameId && fact.Seat == added),
            "The accepted Bingzhong choice commits the extra participant to the exact physical Duel action.");
        Require(next is { PlayerSeat: added, SkillPrompt.SkillId: Sheyan },
            $"Bingzhong added seat {added} to Duel {useId}/{originalActionId}. Its target-designation window must offer Sheyan to that seat. Actual prompt {next.Kind}/{next.SkillPrompt?.SkillId} for seat {next.PlayerSeat}.");
        Require(game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == useId) is { CardId: var cardId, Action: { } action } live &&
            cardId == material && action.ActionId == originalActionId && live.TargetSeats.SequenceEqual([original, added]) &&
            live.Action.EffectiveDesignatedTargetSeats.SequenceEqual([original, added]),
            "The Sheyan activation still belongs to the original material and action with both live targets in order.");
        game = Cold(game, registry);
        Answer(game, choice => choice.Parameters.GetValueOrDefault("program-action") == "activate");
        var adjustment = Next(game);
        Require(adjustment is { PlayerSeat: added, SkillPrompt.SkillId: Sheyan } &&
            adjustment.Choices.Any(choice => choice.Parameters.GetValueOrDefault("branch") == "ineffective" && choice.Targets.SequenceEqual([added])),
            "The newly added target has a real Sheyan choice that leaves the other original target effective.");
        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "ineffective" && choice.Targets.SequenceEqual([added]));
        FinishDuel(game);
        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == useId && fact.CardId == material) == 1 &&
            Facts<TargetedOrdinaryTrickResolvedEvent>(game).Count(fact => fact.CardUseFrameId == useId && fact.ActionId == originalActionId &&
                fact.Source.OwnerSeat == added && fact.IneffectiveTarget == added && fact.ResultTargets.SequenceEqual([original, added])) == 1 &&
            Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == useId).ToArray() is [{ SourceSeat: actor, TargetSeat: original, Amount: > 0 }] &&
            game.CardMovements.Count(move => move.CardId == material && move.From == CardLocation.Hand(actor) && move.To == CardLocation.Processing) == 1,
            "Only the original target takes Duel damage after the added target's accepted Sheyan. The original card pays and settles once.");
    }

    private static (long UseId, int CardId) PlayDuel(GameEngine game, int actor, int target)
    {
        var play = Next(game);
        Require(play is { Kind: DecisionKind.PlayCard } && play.PlayerSeat == actor, "The first actual Play belongs to Yang Fu.");
        var duel = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Duel && action.TargetSeats.SequenceEqual([target]));
        var material = duel.CardId!.Value;
        Accept(game, new PlayCardCommand(actor, material, duel.TargetSeats, game.Revision, play.PromptId));
        Require(Next(game) is { SkillPrompt.SkillId: Bingzhong } prompt && prompt.PlayerSeat == actor,
            "A real first physical Duel opens the native Bingzhong extra-target menu.");
        return (game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == material).Id, material);
    }

    private static void FinishDuel(GameEngine game)
    {
        for (var step = 0; step < 10; step++)
        {
            var prompt = Next(game);
            if (prompt is { Kind: DecisionKind.PlayCard, PlayerSeat: 0 })
                return;
            Require(prompt.Kind is DecisionKind.RespondSlash or DecisionKind.Nullification,
                $"Unexpected boundary before the original Duel returns to Play: {prompt.Kind}/{prompt.SkillPrompt?.SkillId}.");
            Answer(game, choice => choice.Cards.Count == 0);
        }
        throw new InvalidOperationException("The physical Duel did not return to the original Play phase.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))) &&
            game.CardMovements.SequenceEqual(restored.CardMovements), "Cold replay preserves original card payment and the current target-specific offer.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-bingzhong-added-target", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[0], Generals[2]);
            foreach (var peer in new[] { Generals[1], Generals[3] })
                builder.AddGeneral(new(peer, "Quiet Duel target", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Fixed physical Duels", 4, 2, []) { PhysicalCards = Enumerable.Range(0, 48)
                .Select(_ => new ContentDeckPhysicalCard("standard:duel", Suit.Club, 7)).ToArray() });
            builder.AddMode(new(Mode, "Bingzhong target designation", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
