using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class EliteOneShiWangChangChecks
{
    private const string Hero = "card:elite-i-shi-wang-chang", Shepan = "card:elite-i-shi-shepan";
    private const string Mobile = "mobile:shi-wang-chang", MobileShepan = "mobile:shi-shepan";
    private const string Actor = "fixture:elite-one-shepan-actor", Peer = "fixture:elite-one-shepan-peer";
    private const int Source = 0, Owner = 1;

    internal static void NonDamageTrickMixedZonesAndEqualHandsCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        Require(registry.Generals[Hero].SkillIds.SequenceEqual(["mobile:shi-kaiji", Shepan]),
            "Elite I keeps the mobile Kaiji and its own first-test Shepan.");
        var game = MixedStart(registry, Hero);
        var equipment = View(game, Source).Equipment.Single().Id;
        var lightning = View(game, Source).Judgment.Single().Id;
        OpenModes(game, Shepan);
        var ai = Cold(game, registry);
        Settle(ai);
        CheckNullified(ai, CardKind.IronChain, 2, equipment, CardLocation.Equipment(Source));
        ReplayAll(ai, registry);

        var draw = Cold(game, registry);
        Answer(draw, choice => Mode(choice) == "draw");
        PlayPrompt(draw);
        Require(Facts<MobileShiShepanResolvedEvent>(draw) is [{ OwnerHand: 3, ActorHand: 2, Ineffective: false }] &&
            View(draw, Owner).IsChained, "Drawing changes equal counts to unequal before the Iron Chain effect.");
        ReplayAll(draw, registry);

        var selection = TopChoices(game, [equipment, lightning], hiddenCount: 2);
        var opaque = selection.Choices.Last(choice => Zone(choice) == CardZoneKind.Hand.ToString()).Id;
        var hidden = Cold(game, registry);
        Answer(hidden, choice => choice.Id == opaque);
        PlayPrompt(hidden);
        Require(Facts<MobileShiShepanResolvedEvent>(hidden) is [{ OwnerHand: 2, ActorHand: 1, Ineffective: false }] &&
            hidden.CardMovements.Count(move => move.From == CardLocation.Hand(Source) && move.To == CardLocation.DrawPile) == 1 &&
            View(hidden, Owner).IsChained, "An opaque hand slot moves one actual card and leaves the trick effective.");
        ReplayAll(hidden, registry);

        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([equipment]));
        PlayPrompt(game);
        CheckNullified(game, CardKind.IronChain, 2, equipment, CardLocation.Equipment(Source));
        Require(!View(game, Owner).IsChained && View(game, 2).IsChained &&
            View(game, Source).Equipment.Count == 0 && View(game, Source).Judgment.Single().Id == lightning,
            "Only the chosen equipment leaves the field and the other Iron Chain target still resolves.");
        var start = game.CardMovements.Count;
        Play(game, CardKind.DrawTwo);
        PlayPrompt(game);
        Require(game.CardMovements.Skip(start).First(move => move.From == CardLocation.DrawPile).CardId == equipment,
            "The next real draw obtains the selected equipment from the deck top.");
        Play(game, CardKind.Slash, Owner);
        Dodge(game);
        Require(Facts<MobileShiShepanChosenEvent>(game).Length == 1, "A second card name cannot bypass the turn limit.");
        ReplayAll(game, registry);

        var mobile = MixedStart(registry, Mobile);
        PlayPrompt(mobile);
        Require(View(mobile, Owner).IsChained, "Mobile Shepan does not interrupt an ordinary non-damage trick.");
        Play(mobile, CardKind.Slash, Owner);
        OpenModes(mobile, MobileShepan);
        TopChoices(mobile, [], hiddenCount: 1);
        mobile = Cold(mobile, registry);
        Answer(mobile, choice => Zone(choice) == CardZoneKind.Hand.ToString());
        Dodge(mobile);
        Require(View(mobile, Source) is { HandCount: 0, Judgment.Count: 1, Equipment.Count: 1 } &&
            Facts<MobileShiShepanChosenEvent>(mobile) is [{ Source.SkillId: MobileShepan, Name: CardKind.Slash }],
            "The mobile version still offers only the source's hand when a damage card arrives.");
        ReplayAll(mobile, registry);
    }

    internal static void HandlessSourceJudgmentAndDelayedExclusionCold()
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(registry, Hero, [new(CardKind.Indulgence), new(CardKind.Lightning), new(CardKind.Slash)], [], []);
        Play(game, CardKind.Indulgence, Owner);
        PlayPrompt(game);
        Require(View(game, Owner).Judgment.Single().Kind == CardKind.Indulgence &&
            Facts<MobileShiWangChangStartedEvent>(game).Length == 0, "The incoming delayed trick bypasses Shepan.");
        Play(game, CardKind.Lightning);
        PlayPrompt(game);
        var lightning = View(game, Source).Judgment.Single().Id;
        var hp = View(game, Owner).Hp;
        Play(game, CardKind.Slash, Owner);
        OpenModes(game, Shepan);
        Require(View(game, Source) is { HandCount: 0, Equipment.Count: 0 },
            "Only the judgment card remains after paying the last hand card as a real Slash.");
        TopChoices(game, [lightning], hiddenCount: 0);
        game = Cold(game, registry);
        Answer(game, choice => choice.Cards.SequenceEqual([lightning]));
        PlayPrompt(game);
        CheckNullified(game, CardKind.Slash, 0, lightning, CardLocation.Judgment(Source));
        Require(View(game, Source).Judgment.Count == 0 && View(game, Owner).Hp == hp &&
            View(game, Owner).Judgment.Single().Kind == CardKind.Indulgence,
            "The source's Lightning moves once. Two empty hands nullify Slash without disturbing the defender's judgment.");
        ReplayAll(game, registry);

        var empty = Start(registry, Hero, [new(CardKind.IronChain)], [], []);
        Play(empty, CardKind.IronChain, Owner);
        Require(Next(empty).SkillPrompt?.SkillId == Shepan, "An empty source still permits drawing.");
        Activate(empty);
        Require(Next(empty).Choices is [var only] && Mode(only) == "draw",
            "An empty source cannot issue a top-deck request.");
        Answer(empty, choice => Mode(choice) == "draw");
        PlayPrompt(empty);
        ReplayAll(empty, registry);

        var coldSlash = Start(registry, Hero, [new(CardKind.ColdSlash)], [new(CardKind.Crossbow, Suit.Club, 1)], []);
        var equipment = View(coldSlash, Source).Equipment.Single().Id;
        Play(coldSlash, CardKind.ColdSlash, Owner);
        OpenModes(coldSlash, Shepan);
        TopChoices(coldSlash, [equipment], hiddenCount: 0);
        Answer(coldSlash, choice => choice.Cards.SequenceEqual([equipment]));
        PlayPrompt(coldSlash);
        Require(Facts<MobileShiShepanChosenEvent>(coldSlash) is [{ Name: CardKind.Slash }] &&
            Facts<MobileShiShepanResolvedEvent>(coldSlash) is [{ Ineffective: true }],
            "Cold Slash also consumes the shared Slash name, not a separate elemental allowance.");
        ReplayAll(coldSlash, registry);
    }

    private static void CheckNullified(GameEngine game, CardKind kind, int handCount, int card, CardLocation from)
    {
        var progress = View(game, Owner).SkillRuntimeStates!.Single(state => state.SkillId == Shepan).PublicRuleStates!;
        Require(progress.Any(state => state.StateId == "shepan-name-" + kind && state is { Scope: SkillUsageScope.Round, Used: 1 }) &&
            progress.Any(state => state.StateId == "shepan-adjust" && state is { Scope: SkillUsageScope.Turn, Used: 1 }),
            "The owner's published turn and round quotas include this exact activation and effective card name.");
        var chosen = Facts<MobileShiShepanChosenEvent>(game).Single();
        var resolved = Facts<MobileShiShepanResolvedEvent>(game).Single();
        Require(chosen is { Source.SkillId: Shepan, Source.BindingId: "shepan-adjust", Mode: "top" } && chosen.Name == kind &&
            resolved.UseId == chosen.UseId && resolved.ActionId == chosen.ActionId && resolved.Ineffective &&
            resolved.OwnerHand == handCount && resolved.ActorHand == handCount &&
            game.CardMovements.Count(move => move.CardId == card && move.From == from && move.To == CardLocation.DrawPile) == 1 &&
            Facts<CardEffectSkippedEvent>(game).Count(e => e.ResolutionId == chosen.UseId && e.TargetSeat == Owner &&
                e.CardKind == kind && e.Reason == CardEffectSkipReason.SkillNullified) == 1,
            "The shared adjustment uses live hand counts after the selected move and nullifies only the original use.");
    }

    private static void OpenModes(GameEngine game, string skill)
    {
        var offer = Next(game);
        Require(offer.PlayerSeat == Owner && offer.SkillPrompt?.SkillId == skill, "The targeted Wang Chang gets the optional offer.");
        Activate(game);
        var modes = Next(game);
        Require(modes.Choices.Any(choice => Mode(choice) == "draw") && modes.Choices.Any(choice => Mode(choice) == "top"),
            "Both drawing and topping a card are available while the source has an eligible card.");
    }

    private static PendingDecision TopChoices(GameEngine game, int[] visible, int hiddenCount)
    {
        Answer(game, choice => Mode(choice) == "top");
        var prompt = Next(game);
        var hidden = prompt.Choices.Where(choice => Zone(choice) == CardZoneKind.Hand.ToString()).ToArray();
        Require(prompt is { PlayerSeat: Owner, IsPrivate: true } && prompt.Choices.Count == visible.Length + hiddenCount &&
            prompt.Choices.All(choice => Key(choice) == "select-and-move-owned-card") &&
            prompt.ValidCardIds.Order().SequenceEqual(visible.Order()) &&
            prompt.Choices.SelectMany(choice => choice.Cards).Order().SequenceEqual(visible.Order()) &&
            hidden.Length == hiddenCount && hidden.All(choice => choice.Cards.Count == 0) &&
            Enumerable.Range(0, 4).All(seat => (game.CreateSnapshot(seat).PendingDecision != null) == (seat == Owner)),
            "Only the defender sees the private choice. Field cards carry their exact IDs and hand slots expose no cards.");
        return prompt;
    }

    private static string? Key(PromptChoice choice) => choice.Parameters.GetValueOrDefault("program-action");
    private static string? Mode(PromptChoice choice) => Key(choice) == "shi-wang-chang" ? choice.Parameters.GetValueOrDefault("branch") : null;
    private static string? Zone(PromptChoice choice) => choice.Parameters.GetValueOrDefault("source-zone");
    private static PlayerSnapshot View(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static T[] Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>().ToArray();

    private static PendingDecision Next(GameEngine game)
    {
        Reach(game, _ => true);
        return P(game)!;
    }

    private static void PlayPrompt(GameEngine game) =>
        Require(Next(game) is { Kind: DecisionKind.PlayCard, PlayerSeat: Source }, "The next decision returns to the source's Play phase.");

    private static void Dodge(GameEngine game)
    {
        Require(Next(game) is { Kind: DecisionKind.RespondDodge, PlayerSeat: Owner }, "Slash proceeds to a real Dodge response.");
        // The defender is an AI seat. Let its native response policy supply the Dodge.
        Settle(game);
    }

    private static void Play(GameEngine game, CardKind kind, params int[] targets)
    {
        var id = View(game, Source).Hand.Single(card => card.Kind == kind).Id;
        var action = game.GetLegalActions(Source).Single(item => item.CardId == id && item.ConversionSource == null &&
            (targets.Length == 0 || item.TargetSeats.SequenceEqual(targets)));
        Accept(game, new PlayCardCommand(Source, id, action.TargetSeats, game.Revision, P(game)!.PromptId,
            action.PlayedCardKind, action.TargetCardId));
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry registry)
    {
        var copy = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        AssertSame(game, copy);
        return copy;
    }

    private static void ReplayAll(GameEngine game, ContentRegistry registry) =>
        AssertSame(game, GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry));

    private static void AssertSame(GameEngine game, GameEngine copy) => Require(game.CardMovements.SequenceEqual(copy.CardMovements) &&
        Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) == SnapshotJson.Serialize(copy.CreateSnapshot(seat))),
        "Cold recovery and replay preserve all four views, private prompts and exact card movements.");

    private static GameEngine MixedStart(ContentRegistry registry, string hero)
    {
        var game = Start(registry, hero,
            [new(CardKind.Lightning), new(CardKind.IronChain), new(CardKind.Slash), new(CardKind.DrawTwo)],
            [new(CardKind.Crossbow, Suit.Club, 1)], [new(CardKind.Dodge, Suit.Heart, 2), new(CardKind.Dodge, Suit.Diamond, 3)]);
        Play(game, CardKind.Lightning);
        PlayPrompt(game);
        Play(game, CardKind.IronChain, Owner, 2);
        return game;
    }

    private static GameEngine Start(ContentRegistry registry, string hero, ShanheStartingCard[] hand,
        ShanheStartingCard[] equipped, ShanheStartingCard[] defending)
    {
        var setup = new ShanheBattleSetup(61, 1, "elite-one-shepan", Actor, 2, 0, 0, 0, 0, [], hand, equipped,
            [new(hero) { StartingHand = defending }, new(Peer) { StartingHand = [] }, new(Peer) { StartingHand = [] }],
            [], new string('a', 64));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Source, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, ConfirmOpeningHand = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        PlayPrompt(game);
        return game;
    }

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-elite-one-shepan", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero, Mobile);
            var cold = CardCatalog.Get(CardKind.ColdSlash);
            builder.AddCard(new("fixture:shepan-cold-slash", cold.DisplayName, cold.CategoryName, cold.Description, CardKind.ColdSlash));
            builder.AddGeneral(new(Actor, "使用者", "", "standard:none", "wei", 4));
            builder.AddGeneral(new(Peer, "同桌", "", "standard:none", "qun", 4));
            const string deck = "fixture:elite-one-shepan-deck";
            builder.AddDeck(new(deck, "慑叛实牌", 0, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Heart, 7), 24).ToArray() });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "慑叛不同区域", 4, 4, new Dictionary<string, int>(), deck,
                GeneralPoolIds: [Hero, Mobile, Actor, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 1, [ShanheBattleSetup.EnemyTeamId] = 3 }));
        }
    }
}
