using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class CardSimaFuDamageChecks
{
    private const string SimaFu = "card:sima-fu", Skill = "card:panxiang", Binding = "adjust-incoming-damage";
    private const string Chenjie = "card:chenjie";
    private const string Mode = "identity:classic-card-sima-fu", Deck = "fixture:card-sima-fu-deck";
    private const int Owner = 0, Source = 1, Target = 2, Peer = 3;
    private static readonly string[] Generals = [SimaFu, "fixture:sima-fu-duelist", "fixture:sima-fu-target", "fixture:sima-fu-peer"];

    public static void EmbeddedAdjustmentLeavesExactAwardsAndMemoryAfterColdReplay()
    {
        var standard = StandardContentRegistry.CreateWithClassicGenerals();
        Require(standard.Generals[SimaFu] is { CharacterId: "character:sima-fu", SkillId: Skill } &&
            standard.Modes["identity:classic-8"].GeneralSelectionPoolIds!.Contains(SimaFu),
            "The historical Sima Fu general and its embedded skill are available in the standard eight-player classic draft.");

        var draft = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 31, ModeId = "identity:classic-8", PlayerCount = 8, HumanSeat = Owner,
            HumanRole = Role.Lord, UseInteractiveSetup = true, AdvanceAfterHumanCommands = false
        }, standard);
        Accept(draft, new StartGameCommand());
        Accept(draft, new RequestGeneralRosterCommand(Owner, true, draft.Revision, P(draft)!.PromptId));
        Require(P(draft)!.ValidContentIds.Contains(SimaFu), "The public full roster offers the exact Card edition.");
        Accept(draft, new SelectGeneralCommand(Owner, SimaFu, draft.Revision, P(draft)!.PromptId));
        Require(Facts<GeneralSelectedEvent>(draft).Any(item => item is { ActorSeat: Owner, GeneralId: SimaFu }),
            "The standard mode accepts and records the exact selection.");

        var stock = Enumerable.Range(0, 24).Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var opening = Start(stock).Game.CreateSnapshot(Source).Players[Source].Hand;
        var firstDuel = opening[0].Id;
        var secondDuel = opening[1].Id;
        stock[firstDuel - 1] = new("standard:duel", Suit.Spade, 1);
        stock[secondDuel - 1] = new("standard:duel", Suit.Club, 1);
        var (game, registry) = Start(stock);
        Accept(game, new EndPlayPhaseCommand(Owner, game.Revision, P(game)!.PromptId));
        Reach(game, IsSourcePlay);

        Verify(firstDuel, "add", ["add", "reduce"], recipient: Target, drawCount: 3, damage: 2);
        Verify(secondDuel, "reduce", ["reduce"], recipient: Source, drawCount: 2, damage: 0);
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

        void Verify(int card, string option, string[] expectedOptions, int recipient, int drawCount, int damage)
        {
            var hp = game.CreateSnapshot(Target).Players[Target].Hp;
            var before = game.CardMovements.Count;
            var drawEvents = Facts<CardsDrawnEvent>(game).Count();
            var expectedCards = game.CreateCardZoneDiagnostics().Where(item => item.Location == CardLocation.DrawPile)
                .OrderByDescending(item => item.ZoneIndex).Take(drawCount).Select(item => item.CardId).ToArray();
            var action = game.GetLegalActions(Source).Single(item => item.Kind == LegalActionKind.Duel &&
                item.CardId == card && item.ConversionSource is null && item.TargetSeats.SequenceEqual([Target]));
            Accept(game, new PlayCardCommand(Source, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
            Reach(game, IsSimaFuPrompt);
            var use = game.ResolutionStack.OfType<CardUseFrame>().Single(item => item.CardId == card);
            var originalDamage = game.ResolutionStack.OfType<BeforeDamageProgramWindowFrame>().Single();
            Require(originalDamage is { SourceSeat: Source, TargetSeat: Target, Amount: 1 } && originalDamage.ParentFrameId == use.Id,
                "The shipped skill offers on the real physical Duel before its original damage is applied.");
            Activate(game);
            Reach(game, prompt => IsSimaFuPrompt(prompt) && prompt.Choices.Any(choice => choice.Parameters.ContainsKey("option-id")));
            var choice = game.CreateSnapshot(Owner).PendingDecision!;
            var binding = game.ResolutionStack.OfType<ProgramSkillFrame>().Single(item => item.SkillId == Skill);
            Require(choice.IsPrivate && choice.Choices.All(item => item.Parameters.GetValueOrDefault("result-bind") == "direction") &&
                choice.Choices.Select(Option).Order().SequenceEqual(expectedOptions) && binding is { TriggerId: Binding } &&
                binding.WindowContext?.ParentFrameId == originalDamage.Id,
                "The embedded program offers both directions for the first target hit and only the other direction for its next hit.");

            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            AssertSame(game, restored);
            game = restored;
            Accept(game, new AnswerPromptCommand(Owner, choice.PromptId, choice.Choices.Single(item => Option(item) == option).Id, game.Revision));
            Reach(game, IsSourcePlay);
            var draws = game.CardMovements.Skip(before).Where(item => item.From == CardLocation.DrawPile).ToArray();
            var applied = Facts<DamageAppliedEvent>(game).Where(item => item.SourceCardUseResolutionId == use.Id).ToArray();
            Require(draws.Select(item => item.CardId).SequenceEqual(expectedCards) && draws.All(item => item.To == CardLocation.Hand(recipient)) &&
                Facts<CardsDrawnEvent>(game).Skip(drawEvents).SequenceEqual([new(recipient, drawCount)]),
                "The chosen direction draws its exact normal top cards to the intended damage participant once.");
            Require((damage == 0 ? applied.Length == 0 : applied is [{ SourceSeat: Source, TargetSeat: Target, Amount: 2 }]) &&
                game.CreateSnapshot(Target).Players[Target].Hp == hp - damage &&
                Facts<ProgramBindingResolvedEvent>(game).Count(item => item.FrameId == binding.Id && item.SkillId == Skill && item.Completed) == 1 &&
                Facts<CardUseFinishedEvent>(game).Count(item => item.ResolutionId == use.Id && item.CardId == card) == 1,
                "The resumed binding and original Duel finish once, with their adjusted damage and no repeat payment.");
        }
    }

    public static void ChenjieRemembersAdjustedVictimsCold()
    {
        var stock = Enumerable.Range(0, 40)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, vulnerableTargets: true);
        var owner = Opening(Owner);
        var source = Opening(Source);
        var laterDuel = Opening(Peer)[0];
        stock[owner[0] - 1] = new("standard:crossbow", Suit.Club, 1);
        stock[owner[1] - 1] = new("standard:lightning", Suit.Spade, 1);
        foreach (var id in new[] { source[0], source[1], laterDuel })
            stock[id - 1] = new("standard:duel", Suit.Diamond, 1);

        var (game, registry) = Start(stock, vulnerableTargets: true);
        Require(registry.Generals[SimaFu].SkillIds.SequenceEqual([Skill, Chenjie]) &&
            registry.Skills[Chenjie].Tags.HasFlag(SkillTag.Locked),
            "Sima Fu pairs the existing Panxiang with locked Chenjie.");
        Play(game, Owner, owner[0]);
        Settle(game);
        Play(game, Owner, owner[1], Owner);
        Settle(game);
        (int CardId, CardLocation Location)[] owned =
        [
            (owner[0], CardLocation.Equipment(Owner)),
            (owner[1], CardLocation.Judgment(Owner)),
            (owner[2], CardLocation.Hand(Owner))
        ];
        Require(OriginalZonesIntact(game),
            "All three zones contain a distinct owned entity before the first damage.");
        EndTurn(game, Source);
        Play(game, Source, source[0], Target);
        Reach(game, IsSimaFuPrompt);

        var fatal = Cold(game);
        ChooseDirection(fatal, "add");
        Reach(fatal, IsSourcePlay);
        Require(Facts<DamageAppliedEvent>(fatal).Single() is { TargetSeat: Target, Amount: 2 },
            "Panxiang increases the very damage that kills its first recipient.");
        VerifyChenjie(fatal, Source);

        ChooseDirection(game, "reduce");
        Reach(game, IsSourcePlay);
        Require(!Facts<DamageAppliedEvent>(game).Any() && game.CreateSnapshot(Target).Players[Target].Hp == 1,
            "An accepted reduction that prevents all damage still records the recipient.");
        Play(game, Source, source[1], Peer);
        Reach(game, IsSimaFuPrompt);
        var skipped = Cold(game);
        Skip(skipped);
        Reach(skipped, IsSourcePlay);
        Require(Facts<PlayerDiedEvent>(skipped).Single().VictimSeat == Peer &&
            !Facts<ProgramBindingStartedEvent>(skipped).Any(item => item.SkillId == Chenjie) &&
            OriginalZonesIntact(skipped),
            "Declining Panxiang on a different character's fatal injury leaves Sima Fu's three zones untouched.");
        _ = Cold(skipped);

        ChooseDirection(game, "reduce");
        Reach(game, IsSourcePlay);
        EndTurn(game, Target);
        EndTurn(game, Peer);
        game = Cold(game);
        Play(game, Peer, laterDuel, Target);
        Reach(game, IsSimaFuPrompt);
        Skip(game);
        Reach(game, prompt => prompt is { PlayerSeat: Peer, Kind: DecisionKind.PlayCard });
        VerifyChenjie(game, Peer);

        int[] Opening(int seat) => probe.CreateSnapshot(seat).Players[seat].Hand.Select(card => card.Id).ToArray();

        bool OriginalZonesIntact(GameEngine current)
        {
            var cards = current.CreateCardZoneDiagnostics();
            return owned.All(item => cards.Single(card => card.CardId == item.CardId).Location == item.Location);
        }

        GameEngine Cold(GameEngine original)
        {
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(original.CreateCheckpoint())), registry);
            AssertSame(original, restored);
            return restored;
        }

        void VerifyChenjie(GameEngine resolved, int killer)
        {
            Require(Facts<PlayerDiedEvent>(resolved).Single() is { VictimSeat: Target } death && death.KillerSeat == killer &&
                Facts<ProgramBindingResolvedEvent>(resolved).Count(item => item.SkillId == Chenjie && item.Completed) == 1,
                "A previous Panxiang recipient's death resolves one locked Chenjie for its living owner.");
            var discards = resolved.CardMovements.Where(move => move.To == CardLocation.DiscardPile &&
                owned.Contains((move.CardId, move.From))).ToArray();
            Require(discards.Length == 3 && discards.Select(move => move.CardId).ToHashSet().SetEquals(owner),
                "The owner's hand, equipment and judgment entities each reach the discard pile once.");
            var lastDiscard = discards.Max(move => move.Sequence);
            var draws = resolved.CardMovements.Where(move =>
                move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(Owner) &&
                move.Sequence > lastDiscard).ToArray();
            var final = resolved.CreateSnapshot(Owner).Players[Owner];
            Require(draws.Length == 4 && final.Hand.Select(card => card.Id).ToHashSet().SetEquals(draws.Select(move => move.CardId)) &&
                final.Equipment.Count == 0 && final.Judgment.Count == 0,
                "Sima Fu discards his entire original hand, equipment and judgment area before receiving exactly four new cards.");
            _ = Cold(resolved);
        }
    }

    public static void ChenjieDrawsWithEmptyZonesCold()
    {
        var stock = Enumerable.Range(0, 40)
            .Select(index => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, index % 13 + 1)).ToArray();
        var (probe, _) = Start(stock, vulnerableTargets: true);
        var hand = probe.CreateSnapshot(Owner).Players[Owner].Hand.Select(card => card.Id).ToArray();
        var fatal = probe.CreateSnapshot(Source).Players[Source].Hand[0].Id;
        foreach (var id in hand.Append(fatal))
            stock[id - 1] = new("standard:duel", Suit.Spade, 1);
        var (game, registry) = Start(stock, vulnerableTargets: true);
        foreach (var card in hand)
        {
            Play(game, Owner, card, Source);
            Reach(game, IsSimaFuPrompt);
            Skip(game);
            Settle(game);
        }
        EndTurn(game, Source);
        Require(game.CreateSnapshot(Owner).Players[Owner] is { Hand.Count: 0, Equipment.Count: 0, Judgment.Count: 0 },
            "Sima Fu has no cards left to discard.");
        Play(game, Source, fatal, Target);
        Reach(game, IsSimaFuPrompt);
        ChooseDirection(game, "add");
        Reach(game, IsSourcePlay);
        Require(Facts<ProgramOwnedZoneCardsDiscardedEvent>(game).Single(item => item.SkillId == Chenjie).CardCount == 0 &&
            game.CreateSnapshot(Owner).Players[Owner].Hand.Count == 4,
            "Chenjie still draws four when the original three zones are empty.");
        AssertSame(game, GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry));
    }

    private static void Play(GameEngine game, int seat, int card, int? target = null)
    {
        var action = game.GetLegalActions(seat).Single(item => item.CardId == card &&
            (target is null || item.TargetSeats.SequenceEqual([target.Value])));
        Accept(game, new PlayCardCommand(seat, card, action.TargetSeats, game.Revision, P(game)!.PromptId, action.PlayedCardKind));
    }

    private static void EndTurn(GameEngine game, int next)
    {
        var prompt = P(game)!;
        Accept(game, new EndPlayPhaseCommand(prompt.PlayerSeat, game.Revision, prompt.PromptId));
        Reach(game, current => current.Kind == DecisionKind.PlayCard && current.PlayerSeat == next);
    }

    private static void ChooseDirection(GameEngine game, string option)
    {
        Activate(game);
        Reach(game, prompt => IsSimaFuPrompt(prompt) && prompt.Choices.Any(choice => Option(choice) == option));
        Answer(game, choice => Option(choice) == option);
    }

    private static bool IsSourcePlay(PendingDecision prompt) => prompt is { PlayerSeat: Source, Kind: DecisionKind.PlayCard };
    private static bool IsSimaFuPrompt(PendingDecision prompt) => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Skill };
    private static string? Option(PromptChoice choice) => choice.Parameters.GetValueOrDefault("option-id");
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(item => item.Payload).OfType<T>();

    private static void AssertSame(GameEngine game, GameEngine replayed)
    {
        Require(game.CardMovements.SequenceEqual(replayed.CardMovements) && Enumerable.Range(0, game.PlayerCount).All(seat =>
            SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(replayed.CreateSnapshot(seat))),
            "Replay preserves the accepted selections, exact card movements and every seat's view.");
    }

    private static (GameEngine Game, ContentRegistry Registry) Start(ContentDeckPhysicalCard[] stock, bool vulnerableTargets = false)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(stock, vulnerableTargets));
        var game = GameEngine.CreateStandard(new GameOptions { Seed = 7, PlayerCount = 4, HumanSeat = Owner,
            HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord, ModeId = Mode, UseInteractiveSetup = true,
            UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false }, registry);
        Accept(game, new StartGameCommand());
        Reach(game, _ => true);
        while (P(game) is { Kind: DecisionKind.SelectGeneral } setup)
        {
            Accept(game, new SelectGeneralCommand(setup.PlayerSeat, Generals[setup.PlayerSeat], game.Revision, setup.PromptId));
            Reach(game, _ => true);
        }
        Settle(game);
        return (game, registry);
    }

    private sealed class Fixture(ContentDeckPhysicalCard[] stock, bool vulnerableTargets) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-card-sima-fu", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, SimaFu);
            for (var seat = 1; seat < Generals.Length; seat++)
                builder.AddGeneral(new(Generals[seat], Generals[seat], "", "standard:none", "qun", 4)
                    { InitialHp = vulnerableTargets && seat is Target or Peer ? 1 : null });
            builder.AddDeck(new(Deck, "司马孚测试牌堆", 3, 0, []) { PhysicalCards = stock });
            builder.AddMode(new(Mode, "司马孚回归场景", 4, 4, new Dictionary<string, int>
            {
                [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2
            }, Deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
