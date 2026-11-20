using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiYangHongJijianChecks
{
    private const string YangHong = "mobile:shi-yang-hong", Jijian = "mobile:shi-jijian", Activation = "jijian-contest";
    private const string Mode = "identity:classic-jijian-dual-choice", Deck = "fixture:jijian-dual-choice-deck";
    private const int Owner = 0, First = 1, Second = 2;
    private static readonly string[] Generals = [YangHong, "fixture:jijian-first", "fixture:jijian-second", "fixture:jijian-peer"];

    internal static void OneSecretSlashChosenTwiceTiesAndDamagesBothCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 48).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var material = probe.CreateSnapshot(Owner).Players[Owner].Hand[0].Id;
        foreach (var (definition, kind) in new[]
        {
            ("standard:slash", CardKind.Slash),
            ("standard:fire_slash", CardKind.FireSlash),
            ("standard:dodge", CardKind.Dodge)
        })
        {
            stock[material - 1] = new(definition, Suit.Heart, 7);
            var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
            VerifyDualChoice(Start(content), content, material, kind);
        }
    }

    private static void VerifyDualChoice(GameEngine game, ContentRegistry content, int material, CardKind kind)
    {
        var beginning = game.CreateSnapshot(Owner);
        var turn = game.State.TurnNumber;
        var movementCount = game.CardMovements.Count;
        Require(beginning.Players[Owner].Hand.Any(card => card.Id == material && card.Kind == kind) &&
            beginning.Players[First].HandCount > 0 && beginning.Players[Second].HandCount > 0,
            "The original Yang Hong hand contains the exact selected physical card and both other participants have hand cards.");
        Accept(game, new UseProgramSkillCommand(Owner, Jijian, Activation, [material], [First, Second], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: First, SkillPrompt.SkillId: Jijian });
        var start = Facts<ProgramSkillStartedEvent>(game).Single(fact => fact.SkillId == Jijian);
        VerifyPrivateChoice(game, First, start.FrameId, material, ShiYhStage.SwapFirst, firstCommitted: false);
        Answer(game, choice => Branch(choice) == "swap");
        Reach(game, prompt => prompt is { PlayerSeat: Second, SkillPrompt.SkillId: Jijian });
        var secondPrompt = P(game)!.PromptId;
        VerifyPrivateChoice(game, Second, start.FrameId, material, ShiYhStage.SwapSecond, firstCommitted: true);
        Require(game.CardMovements.Count == movementCount && Facts<ShiYhJijianStartedEvent>(game).Length == 0 &&
            Facts<DamageAppliedEvent>(game).Length == 0, "The first choice neither reveals the selected material nor settles the private contest early.");

        game = Cold(game, content);
        Require(P(game)?.PromptId == secondPrompt, "Cold replay retains the exact second participant's outstanding private answer.");
        VerifyPrivateChoice(game, Second, start.FrameId, material, ShiYhStage.SwapSecond, firstCommitted: true);
        Answer(game, choice => Branch(choice) == "swap");
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard });

        var tie = new ShiYhJijianResolvedEvent(start.FrameId, Owner, "tied", null, null);
        var finished = new ProgramSkillResolvedEvent(start.FrameId, Owner, Jijian, Activation, Completed: true);
        Require(Facts<ShiYhJijianStartedEvent>(game).SequenceEqual([new(start.FrameId, Owner, material, First, Second, true, true)]) &&
            Facts<ShiYhJijianResolvedEvent>(game).SequenceEqual([tie]) && Facts<ProgramSkillResolvedEvent>(game).Count(fact => fact == finished) == 1 &&
            Facts<CardUseDeclaredEvent>(game).Length == 0 && Facts<PindianResultDeterminedEvent>(game).Length == 0 && game.State.TurnNumber == turn &&
            game.CardMovements.Count == movementCount && game.CreateSnapshot(Owner).Players[Owner].Hand.Any(card => card.Id == material && card.Kind == kind),
            "The two secret choices settle once as a tie on the original frame. No winner uses Slash and the one selected physical card stays with Yang Hong.");

        var timeline = game.Events.Select(entry => entry.Payload).Where(fact => fact is ShiYhJijianResolvedEvent or DamageRequestedEvent or DamageAppliedEvent ||
            fact is ProgramSkillResolvedEvent resolved && resolved.FrameId == start.FrameId).ToArray();
        if (kind == CardKind.Dodge)
        {
            Require(timeline.SequenceEqual([tie, finished]), "Two choices of the same Dodge settle the tie with neither a Slash nor retaliation damage.");
            return;
        }

        Require(timeline is [var resolvedTie,
                DamageRequestedEvent { SourceSeat: Owner, TargetSeat: First, Amount: 1, SourceCard: null, SourceLess: false } firstRequest,
                DamageAppliedEvent { SourceSeat: Owner, TargetSeat: First, Amount: 1, SourceCardUseResolutionId: null, SourceLess: false } firstHit,
                DamageRequestedEvent { SourceSeat: Owner, TargetSeat: Second, Amount: 1, SourceCard: null, SourceLess: false } secondRequest,
                DamageAppliedEvent { SourceSeat: Owner, TargetSeat: Second, Amount: 1, SourceCardUseResolutionId: null, SourceLess: false } secondHit,
                var completion] && resolvedTie.Equals(tie) && completion.Equals(finished) && firstRequest.ResolutionId != secondRequest.ResolutionId &&
            firstHit.RemainingHp == beginning.Players[First].Hp - 1 && secondHit.RemainingHp == beginning.Players[Second].Hp - 1,
            $"Jijian must return the tie and apply one sourced damage to each original chooser before completion. " +
            $"Selected {kind}, observed damage targets [{string.Join(", ", Facts<DamageAppliedEvent>(game).Select(fact => fact.TargetSeat))}].");
    }

    private static void VerifyPrivateChoice(GameEngine game, int chooser, long frameId, int material, ShiYhStage stage, bool firstCommitted)
    {
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == frameId);
        var prompt = game.CreateSnapshot(chooser).PendingDecision;
        Require(frame.YangHong is { FirstSeat: First, SecondSeat: Second, SecondSwap: false } receipt && receipt.Stage == stage &&
            receipt.CardId == material && receipt.FirstSwap == firstCommitted &&
            prompt is { IsPrivate: true, SkillPrompt.SkillId: Jijian } && prompt.PlayerSeat == chooser &&
            prompt.Choices.Select(Branch).SequenceEqual(["swap", "keep"]) && prompt.Choices.All(choice => choice.Cards.Count == 0) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                (seat == chooser || game.CreateSnapshot(seat).PendingDecision is null) &&
                (seat == Owner || game.CreateSnapshot(seat).Players[Owner].Hand.All(card => card.Id != material))),
            "Only the current participant sees their opaque choices. The original selected card and earlier commitment remain private.");
    }

    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay retains sealed prompts, original entities and every player's visible state.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry content)
    {
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 47, PlayerCount = 4, ModeId = Mode,
            HumanSeat = Owner, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, content);
        Accept(game, new StartGameCommand());
        Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } selection)
        {
            Accept(game, new SelectGeneralCommand(selection.PlayerSeat, Generals[selection.PlayerSeat], game.Revision, selection.PromptId));
            Reach(game, prompt => prompt.Kind is DecisionKind.SelectGeneral or DecisionKind.PlayCard);
        }
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The fixed identity match reaches real Yang Hong's Play phase.");
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-yang-hong-jijian", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, YangHong);
            foreach (var peer in Generals.Skip(1))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定间计实体牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "间计双选同一实体", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
