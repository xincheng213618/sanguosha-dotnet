using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using static BoundaryLiDianChecks;

internal static class OlTianYuZhuitaoIssuedDistanceChecks
{
    private const string Hero = "ol:tian-yu", Zhuitao = "ol:zhuitao", Saodi = "ol:saodi";
    private const string Driver = "fixture:zhuitao-source-suppression", Peer = "fixture:zhuitao-peer", Deck = "fixture:zhuitao-deck";
    private const int Owner = 0, Target = 2;

    internal static void IssuedZhuitaoExpiresOnActualDamageWhileSourceIsSuppressedCold()
    {
        var content = ContentRegistry.Build(new StandardContentPackage(), new Fixture());
        var game = Start(content);
        Reach(game, prompt => prompt is { PlayerSeat: Owner, SkillPrompt.SkillId: Zhuitao } &&
            prompt.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "activate"));
        Require(game.GetSeatDistance(Owner, Target) == 2 && game.GetCombatDistance(Owner, Target) == 2 && game.GetAttackRange(Owner) == 1,
            "The original target starts opposite the unarmed Tian Yu, outside ordinary Slash and Snatch distance.");
        Activate(game);
        Answer(game, choice => choice.Targets.SequenceEqual([Target]));
        Settle(game);
        var grant = Facts<ProgramDirectedDistanceGrantedEvent>(game).Single();
        var slash = Player(game, Owner).Hand.Single(card => card.Kind == CardKind.Slash).Id;
        var snatch = Player(game, Owner).Hand.Single(card => card.Kind == CardKind.Snatch).Id;
        Require(grant is { SkillId: Zhuitao, OwnerSeat: Owner, TargetSeat: Target, Amount: -1 } &&
            Player(game, Owner).GeneralId == Hero && HasSnatchTarget(game, snatch),
            "The printed Zhuitao grants the original directed distance and makes a real Snatch legal against the marked seat.");
        var control = Cold(game, content);

        Accept(game, new UseProgramSkillCommand(Owner, Driver, "suppress", [], [], game.Revision, P(game)!.PromptId));
        Settle(game);
        var suppression = Facts<SkillStateChangedEvent>(game).Single(fact => fact.SkillId == Zhuitao);
        Require(suppression is { Seat: Owner, Action: SkillStateAction.Suppress } && suppression.IssuedTurn == game.State.TurnNumber &&
            game.GetCombatDistance(Owner, Target) == 1 && HasSnatchTarget(game, snatch),
            "A real temporary suppression disables the printed source while its already-issued directed distance remains effective.");
        game = Cold(game, content);
        AssertOriginalDamageExpiresMark(game, content, grant, slash, snatch, suppression.SourceId);
        AssertOriginalDamageExpiresMark(control, content, grant, slash, snatch, null);
    }

    private static void AssertOriginalDamageExpiresMark(GameEngine game, ContentRegistry content,
        ProgramDirectedDistanceGrantedEvent grant, int slash, int snatch, string? suppression)
    {
        var hp = Player(game, Target).Hp;
        var action = game.GetLegalActions(Owner).Single(item => item.Kind == LegalActionKind.Slash && item.CardId == slash &&
            item.PlayedCardKind is null && item.ConversionSource is null && item.TargetSeats.SequenceEqual([Target]));
        Accept(game, new PlayCardCommand(Owner, slash, action.TargetSeats, game.Revision, P(game)!.PromptId));
        Reach(game, prompt => prompt is { PlayerSeat: Owner, Kind: DecisionKind.PlayCard } or { PlayerSeat: Owner, SkillPrompt.SkillId: Saodi });
        if (P(game)?.SkillPrompt?.SkillId == Saodi)
            Skip(game);
        Settle(game);

        var use = Facts<CardUseDeclaredEvent>(game).Single(fact => fact.CardId == slash);
        var damage = Facts<DamageAppliedEvent>(game).Single();
        Require(use is { SourceSeat: Owner, CardKind: CardKind.Slash } &&
            damage is { SourceSeat: Owner, TargetSeat: Target, Amount: 1, SourceLess: false } &&
            damage.SourceCardUseResolutionId == use.ResolutionId && Player(game, Target) is { IsAlive: true, HandCount: 1 } &&
            Player(game, Target).Hp == hp - 1 && Facts<CardUseFinishedEvent>(game).Count(fact => fact.ResolutionId == use.ResolutionId) == 1 &&
            !Facts<SkillStateExpiredEvent>(game).Any(fact => fact.SourceId == suppression),
            "The actual Slash used through the directed grant applies one nonlethal damage to the original marked seat and returns during the same Play.");

        game = Cold(game, content);
        var distance = game.GetCombatDistance(Owner, Target);
        var revocations = Facts<ProgramDirectedDistanceRevokedEvent>(game).ToArray();
        Require(distance == 2 && !HasSnatchTarget(game, snatch) && revocations is [var revoked] &&
            revoked.SkillId == grant.SkillId && revoked.SkillInstanceId == grant.SkillInstanceId &&
            revoked.OwnerSeat == grant.OwnerSeat && revoked.TargetSeat == grant.TargetSeat,
            $"The exact paid Zhuitao mark must expire on real damage (source suppressed: {suppression is not null}). Distance {distance}, revokes {revocations.Length}.");
    }

    private static bool HasSnatchTarget(GameEngine game, int cardId) => game.GetLegalActions(Owner).Any(action =>
        action.Kind == LegalActionKind.Snatch && action.CardId == cardId && action.TargetSeats.SequenceEqual([Target]));

    private static GameEngine Start(ContentRegistry content)
    {
        var peer = new ShanheCombatantDefinition(Peer) { StartingHand = [] };
        var marked = peer with { StartingHand = [new(CardKind.Peach, Suit.Heart, 3)] };
        var setup = new ShanheBattleSetup(47, 1, "zhuitao-paid-distance", Hero, 4, 0, 0, 0, 0, [Driver],
            [new(CardKind.Slash, Suit.Diamond, 7), new(CardKind.Snatch, Suit.Spade, 4)], [],
            [marked, peer], [peer], new string('c', 64)) { ExtraSkillSlots = 1 };
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = Owner, HumanRole = null,
            HumanTeamId = ShanheBattleSetup.PlayerTeamId, ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup,
            UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, content);
        Accept(game, new StartGameCommand());
        return game;
    }

    private static GameEngine Cold(GameEngine game, ContentRegistry content)
    {
        var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), content);
        Require(restored.CardMovements.SequenceEqual(game.CardMovements) &&
            Facts<ProgramDirectedDistanceGrantedEvent>(restored).SequenceEqual(Facts<ProgramDirectedDistanceGrantedEvent>(game)) &&
            Facts<ProgramDirectedDistanceRevokedEvent>(restored).SequenceEqual(Facts<ProgramDirectedDistanceRevokedEvent>(game)) &&
            Facts<SkillStateChangedEvent>(restored).SequenceEqual(Facts<SkillStateChangedEvent>(game)) &&
            Enumerable.Range(0, game.PlayerCount).All(seat => SnapshotJson.Serialize(restored.CreateSnapshot(seat)) == SnapshotJson.Serialize(game.CreateSnapshot(seat))),
            "Cold recovery preserves the directed mark, its source's temporary suppression and the original card resolution.");
        return restored;
    }

    private static PlayerSnapshot Player(GameEngine game, int seat) => game.CreateSnapshot(seat).Players[seat];
    private static IEnumerable<T> Facts<T>(GameEngine game) => game.Events.Select(entry => entry.Payload).OfType<T>();

    private sealed class Fixture : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-ol-tian-yu-zhuitao-distance", new(1, 0));

        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, Hero);
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,"activations":[
                  {"id":"suppress","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":1,
                   "effects":[{"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["{{Zhuitao}}"]},
                    "until":[{"event":"turnCleanup","participant":{"kind":"turnOwner"},"timing":"before"}]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{Driver}}":{"name":"暂时封锁追讨","description":"本回合内使追讨暂时失效。"} } }
                """);
            var skill = catalog.Presentations[Driver];
            builder.AddSkill(new(Driver, skill.Name, skill.Description)
                { Program = catalog.Programs[Driver], ProgramPresentation = skill });
            builder.AddGeneral(new(Peer, "同桌", "supporter", "standard:none", "shu", 4));
            builder.AddDeck(new(Deck, "追讨原生距离场", 0, 0, [])
            {
                PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 6), 24).ToArray()
            });
            builder.AddMode(new(ShanheBattleSetup.BattleModeId, "追讨原生距离", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Peer], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
}
