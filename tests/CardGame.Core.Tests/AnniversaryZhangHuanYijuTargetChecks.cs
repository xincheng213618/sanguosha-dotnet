using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class AnniversaryZhangHuanYijuTargetChecks
{
    private const string Yiju = "anniversary:yiju", Bingzhong = "ol:bingzhong";
    private const string Mode = "identity:classic-yiju-target", Deck = "fixture:yiju-target-deck";
    private const string Tax = "skill-program.anniversary:yiju.SelectAndMoveOwnedCard";
    private static readonly string[] Generals = ["ol:yang-fu", "anniversary:zhang-huan", "fixture:yiju-peer-two", "fixture:yiju-peer-three"];

    public static void YijuTaxesOnlyTheCurrentSoleDuelTargetCold()
    {
        const int actor = 0, owner = 1, added = 2;
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 31, PlayerCount = 4, ModeId = Mode,
            HumanSeat = actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        while (Next(game) is { Kind: DecisionKind.SelectGeneral } setup)
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));

        var play = Next(game);
        Require(play is { PlayerSeat: actor, Kind: DecisionKind.PlayCard }, "The first actual Play belongs to Yang Fu.");
        var taxCard = game.CreateSnapshot(owner).Players[owner].Hand.First().Id;
        var duel = game.GetHumanLegalActions().First(action => action.Kind == LegalActionKind.Duel && action.TargetSeats.SequenceEqual([owner]));
        var material = duel.CardId!.Value;
        Accept(game, new PlayCardCommand(actor, material, duel.TargetSeats, game.Revision, play.PromptId));
        var choose = Next(game);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.CardId == material);
        var actionId = use.Action!.ActionId;
        Require(choose is { PlayerSeat: actor, SkillPrompt.SkillId: Bingzhong } &&
            choose.Choices.Any(choice => choice.Targets.SequenceEqual([added])) &&
            use.Action.EffectiveDesignatedTargetSeats.SequenceEqual([owner]) &&
            Facts<CardActionAcceptedEvent>(game).Count(fact => fact.Action.ActionId == actionId && fact.Action.TargetSeats.SequenceEqual([owner])) == 1 &&
            game.CardMovements.Count(move => move.CardId == material && move.From == CardLocation.Hand(actor) && move.To == CardLocation.Processing) == 1,
            "Bingzhong precedes the target's candidate in the same paid physical Duel, which still has one original designated target.");

        var sole = Cold(game, registry);
        Answer(sole, choice => choice.Parameters.GetValueOrDefault("branch") == "finish");
        RequireYiju(sole, owner, use.Id, actionId, [owner]);
        sole = Cold(sole, registry);
        Answer(sole, choice => choice.Cards.SequenceEqual([taxCard]));
        FinishDuel(sole);
        Require(TaxPaid(sole, owner).Single().CardId == taxCard &&
            Facts<CardUseFinishedEvent>(sole).Count(fact => fact.ResolutionId == use.Id && fact.CardId == material) == 1,
            "The genuine sole target pays exactly the selected physical discard after cold and the original Duel finishes once.");

        Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "target" && choice.Targets.SequenceEqual([added]));
        var next = Next(game);
        if (next.SkillPrompt?.SkillId == Bingzhong)
        {
            Answer(game, choice => choice.Parameters.GetValueOrDefault("branch") == "finish");
            next = Next(game);
        }
        var committed = Facts<BingzhongTargetsAppliedEvent>(game).Single(fact => fact.UseId == use.Id);
        Require(committed.ActionId == actionId && committed is { OriginalCount: 1, AddedCount: 1 } &&
            Facts<BingzhongTargetSelectedEvent>(game).Any(fact => fact.FrameId == committed.FrameId && fact.Seat == added),
            "The actual public choice commits the second designated target to the already-paid Duel action.");
        if (next.SkillPrompt?.SkillId == Yiju)
        {
            RequireYiju(game, owner, use.Id, actionId, [owner, added]);
            game = Cold(game, registry);
            Answer(game, choice => choice.Cards.SequenceEqual([taxCard]));
        }
        FinishDuel(game);
        var incorrectPayment = TaxPaid(game, owner).ToArray();
        Require(incorrectPayment.Length == 0 && !Facts<ProgramBindingStartedEvent>(game).Any(fact => fact.SkillId == Yiju),
            $"Duel {use.Id}/{actionId} now designates seats {owner} and {added}. No Yiju tax can be issued to the original target. Actual paid entities [{string.Join(", ", incorrectPayment.Select(move => move.CardId))}].");
        Require(Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.Id && fact.CardId == material) == 1 &&
            Facts<DamageAppliedEvent>(game).Where(fact => fact.SourceCardUseResolutionId == use.Id && fact.SourceSeat == actor && fact.Amount > 0)
                .Select(fact => fact.TargetSeat).SequenceEqual([owner, added]) &&
            game.CreateSnapshot(owner).Players[owner].Hand.Any(card => card.Id == taxCard),
            "The one physical Duel still resolves in target order and Zhang Huan retains the original untaxed hand card.");
    }

    private static void RequireYiju(GameEngine game, int owner, long useId, long actionId, IReadOnlyList<int> targets)
    {
        var prompt = Next(game);
        var program = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Yiju);
        var use = game.ResolutionStack.OfType<CardUseFrame>().Single(frame => frame.Id == useId);
        Require(prompt.SkillPrompt?.SkillId == Yiju && prompt.PlayerSeat == owner &&
            program.WindowContext?.CardUse is { ParentCardUseFrameId: var parent, CardActionId: var action } &&
            parent == useId && action == actionId && use.Action?.ActionId == actionId &&
            use.Action.EffectiveDesignatedTargetSeats.SequenceEqual(targets),
            "A private Yiju payment prompt retains the exact original use, action and current designated targets.");
    }

    private static IEnumerable<CardMovementRecord> TaxPaid(GameEngine game, int owner) => game.CardMovements.Where(move =>
        move.Reason.Value == Tax && move.From == CardLocation.Hand(owner) && move.To == CardLocation.DiscardPile);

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
        throw new InvalidOperationException("The physical Duel did not return to its original Play phase.");
    }

    private static PendingDecision Next(GameEngine game) { Reach(game, _ => true); return P(game)!; }

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent => game.Events.Select(entry => entry.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(restored.CreateSnapshot(seat))) &&
            game.CardMovements.SequenceEqual(restored.CardMovements), "Cold replay preserves the original paid card and actual seat-specific choice.");
        return restored;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-yiju-current-target", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Generals[0], Generals[1]);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "Quiet Duel target", "supporter", "standard:none", "wei", 6));
            builder.AddDeck(new(Deck, "Fixed physical Duels", 4, 2, []) { PhysicalCards = Enumerable.Range(0, 48)
                .Select(_ => new ContentDeckPhysicalCard("standard:duel", Suit.Club, 7)).ToArray() });
            builder.AddMode(new(Mode, "Yiju current designation", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 }, Deck,
                GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
