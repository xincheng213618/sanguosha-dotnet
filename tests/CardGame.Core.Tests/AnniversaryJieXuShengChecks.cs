using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class AnniversaryJieXuShengChecks
{
    private const string Hero = "card:anniversary-jie-xu-sheng", Pojun = "card:anniversary-jie-pojun";
    private const string Boundary = "boundary:xu-sheng", BoundaryPojun = "boundary:pojun";
    private const string Peer = "fixture:jie-xu-sheng-peer", Deck = "fixture:jie-xu-sheng-deck";
    private const int Owner = 0, Target = 1;

    internal static void MixedHoldPrivateEquipmentDiscardDrawAndReturnCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(registry.Generals[Hero] is { FactionId: "wu", BaseHp: 4, SkillIds: [Pojun] },
            "The anniversary four-HP Wu general has only his own Pojun.");
        var game = Start(registry, Hero, new(Peer, Hp: 4)
        {
            StartingHand = [new(CardKind.OffensiveHorse, Suit.Heart, 13), new(CardKind.Duel, Suit.Club, 4),
                new(CardKind.Indulgence, Suit.Spade, 6), new(CardKind.Slash, Suit.Diamond, 7)],
            StartingEquipment = [new(CardKind.Crossbow, Suit.Club, 1)]
        });
        var target = Player(game, Target);
        var installed = target.Equipment.Single().Id;
        var hidden = target.Hand.Single(card => card.Kind == CardKind.OffensiveHorse).Id;
        var untouched = target.Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var held = target.Hand.Where(card => card.Id != untouched).Select(card => card.Id).Append(installed).Order().ToArray();
        var equipment = new[] { installed, hidden }.Order().ToArray();
        var handCount = Player(game, Owner).HandCount;
        SlashAndActivate(game, Pojun);
        var draft = P(game)!;
        Require(draft is { PlayerSeat: Owner, TargetSeat: Target, IsPrivate: true } &&
            draft.ValidCardIds.SequenceEqual([installed]) && draft.Choices.Count(IsHandSlot) == target.HandCount &&
            draft.Choices.Where(IsHandSlot).All(choice => choice.Cards.Count == 0) &&
            !draft.Choices.Any(IsFinish) && OtherSeatsHaveNoChoice(game),
            "The initial hold requires at least one card. The equipment is public and every foreign hand slot stays opaque.");
        Answer(game, choice => choice.Cards.SequenceEqual([installed]));
        game = Cold(game, registry);
        Require(P(game)!.Choices.Any(IsFinish) && Player(game, Target).Equipment.Single().Id == installed,
            "Drafting the first card permits an early finish without moving it.");
        // Remaining hand slots are renumbered after each draft, so pick them from the end.
        for (var index = target.HandCount - 1; index >= 0; index--)
        {
            if (target.Hand[index].Id == untouched) continue;
            var slot = P(game)!.Choices.Where(IsHandSlot).ElementAt(index);
            Answer(game, choice => choice.Id == slot.Id);
        }
        Reach(game, prompt => prompt.Choices.Any(choice => Action(choice) == "select-subset"));
        var placed = Facts<ProgramHoldCardsPlacedEvent>(game).Single();
        Require(placed is { OwnerSeat: Owner, HolderSeat: Target, SkillId: Pojun } &&
            placed.CardIds.Order().SequenceEqual(held) && held.Length == target.Hp && target.Hp < target.MaxHp &&
            Player(game, Target).Hand.Single().Id == untouched && Player(game, Target).Equipment.Count == 0 &&
            !Facts<DamageAppliedEvent>(game).Any() && Player(game, Owner).HandCount == handCount - 1,
            "The actual target HP caps this hold at four of five cards, before either the draw or Slash damage.");
        CheckHoldVisibility(game, held);
        game = Cold(game, registry);
        var selection = P(game)!;
        Require(selection is { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, PlayerSeat: Owner, SkillPrompt.SkillId: Pojun } &&
            OtherSeatsHaveNoChoice(game) && selection.ValidCardIds.Order().SequenceEqual(equipment) &&
            (game.CreateSnapshot(Owner).PrivateRevealedCards ?? []).Select(card => card.Id).Order().SequenceEqual(equipment) &&
            selection.Choices.All(choice => Action(choice) == "select-subset" && choice.Cards.Count == 1) &&
            selection.Choices.SelectMany(choice => choice.Cards).Order().SequenceEqual(equipment),
            "Only Xu Sheng privately chooses exactly one of the two held equipment cards, regardless of its original zone.");
        var rejected = game.Submit(new AnswerPromptCommand(Target, selection.PromptId, selection.Choices[0].Id, game.Revision));
        Require(!rejected.Accepted && P(game)!.PromptId == selection.PromptId && Player(game, Target).PojunHoldCount == 4,
            "The holder cannot answer the private equipment decision for Xu Sheng.");
        Answer(game, choice => choice.Cards.SequenceEqual([hidden]));
        Settle(game);
        var remaining = held.Where(id => id != hidden).ToArray();
        CheckHoldVisibility(game, remaining);
        Require(game.CreateSnapshot(Owner).PrivateRevealedCards is null or { Count: 0 },
            "The equipment view closes as soon as the private selection resolves.");
        var discard = game.CardMovements.Single(move => move.From == CardLocation.PojunHold(Target));
        var draw = game.CardMovements.Single(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner));
        Require(discard.CardId == hidden && discard.To == CardLocation.DiscardPile && discard.Sequence < draw.Sequence &&
            Facts<ProgramDrawCompletedEvent>(game).Single() is { RecipientSeat: Owner, RequestedCount: 1, ActualDrawCount: 1 } &&
            Player(game, Owner).HandCount == handCount && Player(game, Target).Hp == target.Hp - 1,
            "One selected equipment is discarded, two held tricks draw one card in total, and the Slash deals only one damage.");
        game = Cold(game, registry);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        for (var step = 0; step < 80 && !Facts<PojunHoldReturnedEvent>(game).Any(); step++)
            Accept(game, new AdvanceOneStepCommand(game.Revision));
        var returned = Facts<PojunHoldReturnedEvent>(game).Single();
        Require(returned.HolderSeat == Target && returned.CardIds.Order().SequenceEqual(remaining) &&
            game.CardMovements.Where(move => move.Reason == CardMoveReasons.PojunHoldReturn &&
                move.From == CardLocation.PojunHold(Target) && move.To == CardLocation.Hand(Target))
                .Select(move => move.CardId).Order().SequenceEqual(remaining) &&
            Player(game, Target).PojunHoldCount == 0 && Player(game, Target).Hand.Any(card => card.Id == installed) &&
            Player(game, Target).Hand.All(card => card.Id != hidden),
            "Turn end returns each remaining card once to the original holder's hand, including the former equipment.");
        _ = Cold(game, registry);
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(game.CardMovements.SequenceEqual(replay.CardMovements) &&
            Enumerable.Range(0, game.PlayerCount).All(seat =>
                SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replay.CreateSnapshot(seat))),
            "Replaying the opaque hand slots and equipment choice preserves movement and every seat's view.");

        // A delayed trick alone must work even when there is no equipment subset to select.
        var trickOnly = Start(registry, Hero, new(Peer, Hp: 4)
        {
            StartingHand = [new(CardKind.Indulgence, Suit.Spade, 6)]
        });
        SlashAndActivate(trickOnly, Pojun);
        Answer(trickOnly, IsHandSlot);
        Settle(trickOnly);
        Require(Facts<ProgramDrawCompletedEvent>(trickOnly).Single() is { RecipientSeat: Owner, ActualDrawCount: 1 } &&
            Player(trickOnly, Target).PojunHoldCards is [{ Kind: CardKind.Indulgence }] &&
            !trickOnly.CardMovements.Any(move => move.From == CardLocation.PojunHold(Target)),
            "A held delayed trick independently draws one card without an equipment discard.");
    }

    internal static void BasicOnlyStopsEarlyWithoutDamageBonus()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        foreach (var (hero, skill, damage) in new[] { (Hero, Pojun, 1), (Boundary, BoundaryPojun, 2) })
        {
            var game = Start(registry, hero, new(Peer, Hp: 4)
            {
                StartingHand = [new(CardKind.Slash), new(CardKind.Slash, Suit.Club, 8)]
            });
            SlashAndActivate(game, skill);
            Answer(game, IsHandSlot);
            Answer(game, IsFinish);
            Settle(game);
            Require(Player(game, Target) is { HandCount: 1, PojunHoldCount: 1, Equipment.Count: 0 } &&
                Player(game, Owner).HandCount >= Player(game, Target).HandCount &&
                !Facts<ProgramDrawCompletedEvent>(game).Any() &&
                !game.CardMovements.Any(move => move.From == CardLocation.PojunHold(Target)) &&
                Facts<DamageAppliedEvent>(game).Single().Amount == damage && Player(game, Target).Hp == 4 - damage,
                "Stopping after one basic card gives no extra benefit. Only the existing boundary skill adds Slash damage.");
            _ = Cold(game, registry);
        }
    }

    private static void CheckHoldVisibility(GameEngine game, int[] held)
    {
        for (var seat = 0; seat < game.PlayerCount; seat++)
        {
            Require(!game.CreateSnapshot(seat).PublicRevealedCards.Any(card => held.Contains(card.Id)),
                "No held card appears in the table's public reveal area.");
            var view = game.CreateSnapshot(seat).Players[Target];
            Require(view.PojunHoldCount == held.Length && (seat == Target
                ? view.PojunHoldCards!.Select(card => card.Id).Order().SequenceEqual(held)
                : view.PojunHoldCards is null or { Count: 0 }),
                "The private hold publishes only its count to non-holders.");
        }
        Require(game.CreateSnapshot(Owner, revealAll: true).Players[Target].PojunHoldCards!
            .Select(card => card.Id).Order().SequenceEqual(held), "Diagnostic reveal retains exact held entities.");
    }

    private static void SlashAndActivate(GameEngine game, string skill)
    {
        var slash = Player(game, Owner).Hand.Single(card => card.Kind == CardKind.Slash);
        Accept(game, new PlayCardCommand(Owner, slash.Id, [Target], game.Revision, P(game)!.PromptId, CardKind.Slash));
        Reach(game, prompt => prompt.PlayerSeat == Owner && prompt.SkillPrompt?.SkillId == skill);
        Activate(game);
        Reach(game, prompt => prompt.Choices.Any(IsHandSlot));
    }

    private static string? Action(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static bool IsHandSlot(PromptChoice choice) => Action(choice) == "select-owned-cards" &&
        choice.Parameters.GetValueOrDefault("source-zone") == nameof(CardZoneKind.Hand);
    private static bool IsFinish(PromptChoice choice) => Action(choice) == "finish-owned-cards";
    private static bool OtherSeatsHaveNoChoice(GameEngine game) =>
        Enumerable.Range(1, 3).All(seat => game.CreateSnapshot(seat) is
            { PendingDecision: null, PrivateRevealedCards: null or { Count: 0 } });
    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold restore preserves all private prompts, visible cards and paid movements.");
        return restored;
    }

    private static GameEngine Start(ContentRegistry registry, string hero, ShanheCombatantDefinition target)
    {
        var setup = new ShanheBattleSetup(83, 1, "jie-xu-sheng", hero, 4, 0, 0, 0, 0, [],
            [new(CardKind.Slash, Suit.Heart, 7), new(CardKind.Dodge, Suit.Heart, 8), new(CardKind.Dodge, Suit.Diamond, 4)], [],
            [target, new(Peer) { StartingHand = [] }, new(Peer) { StartingHand = [] }], [], new string('b', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        Settle(game);
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-anniversary-jie-xu-sheng", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Boundary);
            builder.AddGeneral(new(Peer, "破军目标", "", "standard:none", "qun", 5));
            builder.AddDeck(new(Deck, "破军固定牌堆", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 2), 16).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "界徐盛扣置测试", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Boundary, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
