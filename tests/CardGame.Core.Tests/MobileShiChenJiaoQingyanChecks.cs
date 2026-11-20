using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class MobileShiChenJiaoQingyanChecks
{
    private const string ChenJiao = "mobile:shi-chen-jiao", LiuBei = "classic:liu-bei";
    private const string Qingyan = "mobile:shi-qingyan", Show = "qingyan-show", Rende = "classic:rende", Give = "give-and-heal-after-two";
    private const string Mode = "identity:classic-qingyan-hand-entry", Deck = "fixture:qingyan-hand-entry-deck";
    private const int Owner = 0, Giver = 1;
    private static readonly string[] Generals = [ChenJiao, LiuBei, "fixture:qingyan-peer-2", "fixture:qingyan-peer-3"];

    internal static void SamePhysicalCardReturnedDoesNotReviveOldQingyanCold()
    {
        var stock = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 2), 48).ToArray();
        var probe = Start(ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock)));
        var crossbow = probe.CreateSnapshot(Owner).Players[Owner].Hand[0].Id;
        var snatch = probe.CreateSnapshot(Giver).Players[Giver].Hand[0].Id;
        stock[crossbow - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[snatch - 1] = new("standard:snatch", Suit.Spade, 3);
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock));
        var game = Start(content);

        var originalEntry = game.CardMovements.Single(move => move.CardId == crossbow && move.To == CardLocation.Hand(Owner));
        var first = UseQingyan(game, crossbow);
        Require(Facts<ChenJiaoQingYanShownEvent>(game).Single().HandEntry == originalEntry.Sequence &&
            Marker(game) == 1 && MarkerCounts(game).SequenceEqual([1]) && !CanUseQingyan(game) &&
            game.CardMovements.Last(move => move.CardId == crossbow) == originalEntry,
            "The original Qingyan locks on the shown physical card's untouched hand entry after a real zero-material Dodge use.");

        var equip = game.GetLegalActions(Owner).Single(action => action.CardId == crossbow);
        Play(game, Owner, equip);
        Reach(game, prompt => IsPlay(prompt, Owner));
        var departure = game.CardMovements.Single(move => move.CardId == crossbow && move.From == CardLocation.Hand(Owner) &&
            move.To == CardLocation.Processing && move.Reason == CardMoveReasons.EquipmentUse);
        Require(departure.Sequence > originalEntry.Sequence &&
            game.CardMovements.Count(move => move.CardId == crossbow && move.From == CardLocation.Processing &&
                move.To == CardLocation.Equipment(Owner) && move.Reason == CardMoveReasons.EquipmentEnter) == 1 &&
            Marker(game) == 0 && MarkerCounts(game).SequenceEqual([1, 0]) && CanUseQingyan(game),
            "Equipping the only shown card ends that original hand entry, clears the marker and reopens Qingyan in the same Play.");
        EndPlay(game);
        Reach(game, prompt => IsPlay(prompt, Giver));

        var take = game.GetLegalActions(Giver).Single(action => action is { Kind: LegalActionKind.Snatch } &&
            action.CardId == snatch && action.TargetCardId == crossbow && action.TargetSeats.SequenceEqual([Owner]));
        Play(game, Giver, take);
        Reach(game, prompt => IsPlay(prompt, Giver));
        var taken = game.CardMovements.Single(move => move.CardId == crossbow && move.From == CardLocation.Processing &&
            move.To == CardLocation.Hand(Giver) && move.Reason == CardMoveReasons.SnatchFinished);
        Require(game.CardMovements.Count(move => move.CardId == crossbow && move.From == CardLocation.Equipment(Owner) &&
                move.To == CardLocation.Processing && move.Reason == CardMoveReasons.Snatch) == 1 && taken.Sequence > departure.Sequence &&
            game.CreateSnapshot(Giver).Players[Giver].Hand.Any(card => card.Id == crossbow) && Marker(game) == 0,
            "The real adjacent Snatch takes the exact Crossbow out of Equipment into Liu Bei's hand while the old marker stays cleared.");
        Accept(game, new UseProgramSkillCommand(Giver, Rende, Give, [crossbow], [Owner], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsPlay(prompt, Giver));
        var delivered = game.CardMovements.Single(move => move.CardId == crossbow && move.From == CardLocation.Hand(Giver) &&
            move.To == CardLocation.Hand(Owner));
        Require(delivered.Sequence > taken.Sequence && game.CardMovements.Last(move => move.CardId == crossbow) == delivered &&
            game.CreateSnapshot(Owner).Players[Owner].Hand.Any(card => card.Id == crossbow) &&
            Facts<ProgramSkillResolvedEvent>(game).Count(fact => fact is { OwnerSeat: Giver, SkillId: Rende, ActivationId: Give, Completed: true }) == 1,
            "One actual Rende delivery returns the same physical Crossbow to Chen Jiao's hand at a new movement entry.");

        game = Cold(game, content);
        Require(Marker(game) == 0 && MarkerCounts(game).SequenceEqual([1, 0]),
            $"The completed Qingyan expiry must survive the same card's new hand entry. Observed Qingyan marker {Marker(game)}.");

        for (var seat = Giver; seat < game.PlayerCount; seat++)
        {
            EndPlay(game);
            var next = (seat + 1) % game.PlayerCount;
            Reach(game, prompt => IsPlay(prompt, next));
        }
        Require(CanUseQingyan(game) && Marker(game) == 0, "The same returned card cannot prevent a fresh public Qingyan activation on Chen Jiao's next Play.");
        var second = UseQingyan(game, crossbow);
        Require(second.FrameId != first.FrameId && second.Round > first.Round && second.Ordinal == 1 &&
            Facts<ChenJiaoQingYanShownEvent>(game).Single(fact => fact.FrameId == second.FrameId).HandEntry == delivered.Sequence &&
            MarkerCounts(game).SequenceEqual([1, 0, 1]) && Marker(game) == 1 && !CanUseQingyan(game) &&
            game.CardMovements.Last(move => move.CardId == crossbow) == delivered,
            "Showing the same physical card in a new activation locks Qingyan again on its new hand entry without moving it.");
    }

    private static ChenJiaoQingYanUsedEvent UseQingyan(GameEngine game, int card)
    {
        Accept(game, new UseProgramSkillCommand(Owner, Qingyan, Show, [], [], game.Revision, P(game)!.PromptId));
        Reach(game, prompt => IsQingyanChoice(prompt, "show"));
        Answer(game, choice => Branch(choice) == "show" && choice.Cards.SequenceEqual([card]));
        Reach(game, prompt => IsQingyanChoice(prompt, "kind"));
        Answer(game, choice => Branch(choice) == "kind" && choice.Parameters.GetValueOrDefault("value") == "dodge");
        Reach(game, prompt => IsPlay(prompt, Owner));
        var use = Facts<ChenJiaoQingYanUsedEvent>(game).Last();
        Require(Facts<ChenJiaoQingYanShownEvent>(game).Single(fact => fact.FrameId == use.FrameId).CardId == card &&
            Facts<CardUseDeclaredEvent>(game).Count(fact => fact.ResolutionId == use.UseId &&
                fact is { CardId: 0, CardKind: CardKind.Dodge, SourceSeat: Owner }) == 1 &&
            Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.UseId) == 1,
            "The selected original card is shown once and its Qingyan issues one completed native virtual Dodge.");
        return use;
    }

    private static bool CanUseQingyan(GameEngine game) => game.GetLegalActions(Owner).Any(action => action.ProgramSkillId == Qingyan);
    private static bool IsPlay(PendingDecision prompt, int seat) => prompt.Kind == DecisionKind.PlayCard && prompt.PlayerSeat == seat;
    private static bool IsQingyanChoice(PendingDecision prompt, string branch) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Qingyan } &&
        prompt.Choices.Any(choice => Branch(choice) == branch);
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
    private static int Marker(GameEngine game) => game.CreateSnapshot(Owner).Players[Owner].Markers?.SingleOrDefault(marker =>
        marker.Kind == PlayerMarkerKind.ChenJiaoQingYanShown)?.Count ?? 0;
    private static int[] MarkerCounts(GameEngine game) => Facts<PlayerMarkerChangedEvent>(game).Where(fact =>
        fact is { PlayerSeat: Owner, Marker: PlayerMarkerKind.ChenJiaoQingYanShown }).Select(fact => fact.Count).ToArray();
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static void Play(GameEngine game, int seat, LegalAction action) => Accept(game, new PlayCardCommand(seat, action.CardId!.Value,
        action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind, action.TargetCardId));

    private static void EndPlay(GameEngine game)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold replay preserves both real hand entries, the original physical card and the marker in every player view.");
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
        Require(P(game) is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard }, "The fixed identity game reaches real Chen Jiao's opening Play.");
        return game;
    }

    private sealed class Fixture(IReadOnlyList<ContentDeckPhysicalCard> stock) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-mobile-shi-chen-jiao-qingyan", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, ChenJiao, LiuBei);
            foreach (var peer in Generals.Skip(2))
                builder.AddGeneral(new(peer, "同桌", "supporter", "standard:none", "wei", 4));
            builder.AddDeck(new(Deck, "固定清严实体牌", 4, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "清严原手牌记录", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
