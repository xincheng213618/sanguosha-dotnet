using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieZhuZhiAnguoChecks
{
    private const string Hero = "card:anniversary-jie-zhu-zhi";
    private const string Anguo = "card:anniversary-jie-anguo";
    private const string Activation = "three-minimum-benefits";
    private const string Target = "fixture:anniversary-jie-anguo-target";
    private const string Peer = "fixture:anniversary-jie-anguo-peer";
    private const string Other = "fixture:anniversary-jie-anguo-other";
    private const string Deck = "fixture:anniversary-jie-anguo-deck";
    private const int Owner = 0;

    internal static void ComplementaryMinimumsAllowPrivateMixedRecastCold()
    {
        var (game, content, target) = Start();
        var startingHand = game.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).ToArray();
        var weapon = game.CreateSnapshot(Owner).Players[Owner].Equipment.Single().Id;

        Invoke(game, target);
        Reach(game, prompt => prompt.Choices.Any(choice => RecastChoice(choice, "select-owned-cards")));
        var frame = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Anguo);
        CheckBenefits(game, target, shouldRecoverOwner: true);
        var choices = game.CreateSnapshot(Owner).PendingDecision!;
        Require(choices.IsPrivate && choices.Choices.Any(choice => RecastChoice(choice, "finish-owned-cards")) &&
            choices.ValidCardIds.ToHashSet().SetEquals(startingHand.Append(weapon)) &&
            Enumerable.Range(1, 3).All(viewer => game.CreateSnapshot(viewer).PendingDecision is null &&
                game.CreateSnapshot(viewer).Players[Owner].Hand.Count == 0),
            "Only Zhu Zhi sees the original hand and equipment candidates, and the optional recast permits zero cards.");

        var payments = new[] { startingHand[0], weapon, startingHand[1] };
        var movementCount = game.CardMovements.Count;
        foreach (var id in payments)
            Answer(game, choice => RecastChoice(choice, "select-owned-cards") && choice.Cards.SequenceEqual([id]));

        var draft = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.Id == frame.Id).OwnedCardSelection;
        Require(draft is { MinimumCount: 0, AllowEarlyFinish: true } && draft.SelectedCardIds.SequenceEqual(payments) &&
            game.CardMovements.Count == movementCount && P(game)!.ValidCardIds.SequenceEqual([startingHand[2]]),
            "The same uncommitted draft retains the exact third pick and leaves the remaining hand card available.");

        game = Cold(game, content);
        Answer(game, choice => RecastChoice(choice, "finish-owned-cards"));
        Settle(game);

        var afterSelection = game.CardMovements.Skip(movementCount).ToArray();
        var costs = afterSelection.Where(move => move.Reason == CardMoveReasons.RecastDiscard).ToArray();
        var draws = afterSelection.Where(move => move.Reason == CardMoveReasons.RecastDraw).ToArray();
        Require(costs.Select(move => move.CardId).SequenceEqual(payments) &&
            costs.Select(move => move.From).SequenceEqual([CardLocation.Hand(Owner), CardLocation.Equipment(Owner), CardLocation.Hand(Owner)]) &&
            costs.All(move => move.BatchId > 0 && move.BatchId == costs[0].BatchId && move.To == CardLocation.DiscardPile) &&
            draws.Length == 3 && draws.All(move => move.Sequence > costs[^1].Sequence &&
                move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner)),
            "The three exact materials pay one native recast batch from both zones before three replacement draws. " +
            $"Selected: [{string.Join(", ", payments)}]. Movements after selection: [{string.Join(", ", afterSelection.Select(move =>
                $"{move.Sequence}/{move.BatchId} {move.CardId} {move.From}->{move.To} ({move.Reason.Value})"))}]. " +
            $"Active frames: [{string.Join(", ", game.ResolutionStack.Select(item => $"{item.GetType().Name}/{item.Id}"))}]. Prompt: {P(game)?.Kind}.");
        var recasts = Facts<CardRecastEvent>(game).ToArray();
        Require(recasts.Select(item => item.CardId).SequenceEqual(payments) &&
            recasts.All(item => item is { ActorSeat: Owner, DrawCount: 1 }) &&
            game.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).ToHashSet()
                .SetEquals(draws.Select(move => move.CardId).Append(startingHand[2])) &&
            game.CreateSnapshot(Owner).Players[Owner].Equipment.Count == 0 &&
            CompletedAnguo(game, frame.Id),
            "The selected mixed-zone group and replacement draw complete once on the original Anguo activation.");
        _ = Cold(game, content);
    }

    internal static void MissingMinimumSuppressesRecastAndZeroFinishesCleanly()
    {
        var (uncovered, content, target) = Start(peerHp: 1);
        Invoke(uncovered, target);
        Settle(uncovered);
        CheckBenefits(uncovered, target, shouldRecoverOwner: false);
        Require(NoRecast(uncovered), "Neither eligible participant has minimum HP, so Anguo completes without a recast.");
        _ = Cold(uncovered, content);

        var (declined, declineContent, declineTarget) = Start();
        Invoke(declined, declineTarget);
        Reach(declined, prompt => prompt.Choices.Any(choice => RecastChoice(choice, "finish-owned-cards")));
        var frame = declined.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Anguo);
        var movementCount = declined.CardMovements.Count;
        Answer(declined, choice => RecastChoice(choice, "finish-owned-cards"));
        Settle(declined);
        Require(NoRecast(declined) && declined.CardMovements.Count == movementCount && CompletedAnguo(declined, frame.Id),
            "Completing the optional draft with zero cards yields no payment, draw, or native recast invocation.");
        _ = Cold(declined, declineContent);
    }

    internal static void FullHealthTargetLeavesRecoveryForInjuredOwner()
    {
        var (game, content, target) = Start(tiedAtFullHealth: true);
        var before = game.CreateSnapshot(Owner).Players;
        Require(before[target] is { Hp: 4, MaxHp: 4 } && before[Owner] is { Hp: 4, MaxHp: 5 } &&
            before.All(player => player.Hp >= 4),
            "Both eligible participants tie the health minimum, but only Zhu Zhi is injured.");

        Invoke(game, target);
        Reach(game, prompt => prompt.Choices.Any(choice => RecastChoice(choice, "finish-owned-cards")));
        var after = game.CreateSnapshot(Owner).Players;
        Require(after[target] is { Hp: 4, MaxHp: 4 } && after[Owner] is { Hp: 5, MaxHp: 5 },
            "The full-health target leaves recovery unfulfilled, so Zhu Zhi completes it and can recast.");

        game = Cold(game, content);
        Answer(game, choice => RecastChoice(choice, "finish-owned-cards"));
        Settle(game);
        Require(NoRecast(game), "Declining after the fallback recovery leaves the benefits intact without any recast.");
    }

    private static void CheckBenefits(GameEngine game, int target, bool shouldRecoverOwner)
    {
        var players = game.CreateSnapshot(Owner).Players;
        var benefits = game.Events.Select(item => item.Payload).Select(payload => payload switch
        {
            ProgramDrawCompletedEvent { RequestedCount: 1, ActualDrawCount: 1 } draw when draw.RecipientSeat == target => "target-draw",
            CardMovedEvent move when move.To == CardLocation.Equipment(target) && move.Reason == CardMoveReasons.EquipmentEnter => "target-equipment",
            RecoveryAppliedEvent { SourceSeat: Owner, TargetSeat: Owner, Amount: 1 } => "owner-recovery",
            _ => null
        }).OfType<string>().ToArray();
        Require(benefits.SequenceEqual(shouldRecoverOwner
                ? ["target-draw", "target-equipment", "owner-recovery"] : ["target-draw", "target-equipment"]) &&
            players[target] is { HandCount: 2, Hp: 3 } && players[target].Equipment.Single().Kind == CardKind.Crossbow &&
            players[Owner].Hp == (shouldRecoverOwner ? 3 : 2),
            "The target gets minimum-hand draw and native equipment first, then Zhu Zhi receives only an eligible unserved recovery.");
    }

    private static bool NoRecast(GameEngine game) =>
        !game.CardMovements.Any(move => move.Reason == CardMoveReasons.RecastDiscard || move.Reason == CardMoveReasons.RecastDraw) &&
        !Facts<CardRecastEvent>(game).Any();

    private static bool CompletedAnguo(GameEngine game, long frameId) => Facts<ProgramSkillResolvedEvent>(game).Count(item =>
        item.FrameId == frameId && item.SkillId == Anguo && item.ActivationId == Activation && item.OwnerSeat == Owner && item.Completed) == 1;

    private static void Invoke(GameEngine game, int target) =>
        Accept(game, new UseProgramSkillCommand(Owner, Anguo, Activation, [], [target], game.Revision, P(game)!.PromptId));

    private static bool RecastChoice(PromptChoice choice, string action) =>
        choice.Parameters.GetValueOrDefault("program-action") == action &&
        choice.Parameters.GetValueOrDefault("result-bind") == "anguo-recast";

    private static IEnumerable<T> Facts<T>(GameEngine game) where T : IGameEvent =>
        game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(game.CardMovements.SequenceEqual(restored.CardMovements) &&
            Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
                SnapshotJson.Serialize(restored.CreateSnapshot(seat))),
            "Cold accepted-command replay preserves the movement ledger and all four private projections.");
        return restored;
    }

    private static (GameEngine Game, ContentRegistry Content, int TargetSeat) Start(int peerHp = 4, bool tiedAtFullHealth = false)
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var setup = new ShanheBattleSetup(237, 1, "anniversary-jie-anguo", Hero, tiedAtFullHealth ? 4 : 2,
            tiedAtFullHealth ? 1 : 0, 0, 0, 0, [],
            [new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Peach, Suit.Heart, 8)],
            [new(CardKind.Crossbow, Suit.Club, 1)],
            [new(Target, Hp: tiedAtFullHealth ? 4 : 3) { StartingHand = [new(CardKind.Dodge, Suit.Heart, 3)] },
                new(Peer, Hp: peerHp) { StartingHand = [new(CardKind.Dodge, Suit.Heart, 4), new(CardKind.Dodge, Suit.Heart, 5)] },
                new(Other, Hp: 4) { StartingHand = [new(CardKind.Dodge, Suit.Heart, 6), new(CardKind.Dodge, Suit.Heart, 7)] }],
            [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false,
            AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        Settle(game);
        return (game, content, game.CreateSnapshot(Owner).Players.Single(player => player.GeneralId == Target).Seat);
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-anguo", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            builder.AddGeneral(new(Target, "安国目标", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(Peer, "旁座", "supporter", "standard:none", "qun", 4));
            builder.AddGeneral(new(Other, "另一旁座", "supporter", "standard:none", "qun", 4));
            builder.AddDeck(new(Deck, "安国回归牌堆", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Diamond, 9), 16)
                    .Concat([new("standard:crossbow", Suit.Club, 1), new("standard:crossbow", Suit.Diamond, 1)]).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "安国三项收益", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Target, Peer, Other], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
