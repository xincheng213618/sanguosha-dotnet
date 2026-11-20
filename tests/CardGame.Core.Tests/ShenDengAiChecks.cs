using System.Text.Json;
using CardGame.Content.Standard;
using CardGame.Core.Campaigns;

namespace CardGame.Core.Tests;

internal static class ShenDengAiChecks
{
    private const string Hero = "anniversary:shen-deng-ai", Driver = "fixture:shen-da-driver", Quiet = "fixture:shen-da-quiet",
        Ally = "fixture:shen-da-ally", Enemy = "fixture:shen-da-enemy", Deck = "fixture:shen-da-deck";
    private const string Xianjin = "anniversary-god:xianjin", Retaliation = "fixture:shen-da-retaliation";

    internal static (GameEngine Game, ContentRegistry Registry) CreateAwakenedTableFixture()
    { var s = Awaken(); return (s.G, s.Registry); }

    internal static void XianjinKeepsSecondOccurrenceAfterNestedThirdDamageCold()
    {
        var s = Scene.Start(retaliationHits: 1);
        s.Play();
        s.Tap(2);
        s.Play();
        s.Need(s.E<DamageAppliedEvent>() is [{ SourceSeat: 0, TargetSeat: 2, Amount: 1 }] &&
            s.E<ShenDengAiXianjinReservedEvent>().Length == 0, "The first real damage to the quiet enemy earns no development.");

        s.Tap(3);
        s.Reach(() => s.P?.SkillPrompt?.SkillId == Xianjin || s.P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var hits = s.E<DamageAppliedEvent>();
        s.Need(hits.Select(hit => (hit.SourceSeat, hit.TargetSeat, hit.Amount)).SequenceEqual([(0, 2, 1), (0, 3, 1), (3, 0, 1)]) &&
            hits.All(hit => !hit.SourceLess) && s.V().IsAlive && s.V(3).IsAlive,
            "The actual second damage is followed by a real nested third damage to Shen Deng Ai before the outer observer continues.");
        var parent = s.G.ResolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(frame => frame.SkillId == Xianjin);
        s.Need(s.P is { PlayerSeat: 0, SkillPrompt.SkillId: Xianjin } && parent is { ShenDengAi.DamageCount: 2 } &&
            s.G.ResolutionStack.OfType<DamageTriggerWindowFrame>().Any(window => window.Id == parent.WindowContext!.ParentFrameId &&
                window is { SourceSeat: 0, TargetSeat: 3, TriggerWindow: SkillProgramTriggerWindow.AfterDamageApplied }) &&
            s.E<ShenDengAiXianjinReservedEvent>() is [{ OwnerSeat: 0, DamageCount: 2 } reserved] && reserved.FrameId == parent.Id,
            $"The original second occurrence must still open Xianjin after all {hits.Length} actual damage events. Observed {s.P?.Kind}/{s.P?.SkillPrompt?.SkillId}.");

        var originalId = parent!.Id;
        s.Cold();
        s.Need(s.G.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.Id == originalId).ShenDengAi?.DamageCount == 2,
            "Cold restore preserves the original paid damage threshold and development choice.");
        s.Answer(choice => choice.Parameters.GetValueOrDefault("option") == "develop:1");
        s.Play();
        var gains = s.G.CardMovements.Where(move => move.Reason.Value == "skill-program.shen-deng-ai.xianjin.draw").ToArray();
        s.Need(s.E<ShenDengAiXianjinReservedEvent>().Length == 1 &&
            s.E<ShenDengAiDevelopedEvent>() is [{ OwnerSeat: 0, Domain: ShenDengAiDomain.Qingqu } developed] && developed.FrameId == originalId &&
            s.E<ShenDengAiDrawReturnedEvent>() is [{ OwnerSeat: 0, RequestedCount: 1, ActualCount: 1 } draw] && draw.FrameId == originalId &&
            gains is [{ From.Zone: CardZoneKind.DrawPile } gain] && gain.To == CardLocation.Hand(0) && gain.Sequence > draw.Before && gain.Sequence <= draw.After,
            "The original second damage develops one domain and settles one actual card to the original owner exactly once.");
    }

    internal static void XianjinKeepsSecondOccurrenceAfterNestedFourthReservationCold()
    {
        var s = Scene.Start(retaliationHits: 2);
        s.Play();
        s.Tap(2);
        s.Play();
        s.Tap(3);
        s.Reach(() => s.P?.SkillPrompt?.SkillId == Xianjin);
        s.Need(s.E<DamageAppliedEvent>().Select(hit => (hit.SourceSeat, hit.TargetSeat, hit.Amount))
                .SequenceEqual([(0, 2, 1), (0, 3, 1), (3, 0, 1), (3, 0, 1)]) &&
            s.E<ShenDengAiXianjinReservedEvent>() is [{ DamageCount: 4 }] && s.V().IsAlive,
            "The two real retaliation effects give the later fourth threshold first access to development.");
        var fourth = s.G.ResolutionStack.OfType<ProgramSkillFrame>().Single(frame => frame.SkillId == Xianjin);
        s.Need(s.G.ResolutionStack.OfType<DamageTriggerWindowFrame>().Any(window =>
                window.Id == fourth.WindowContext!.ParentFrameId && window is { SourceSeat: 3, TargetSeat: 0 }),
            "The fourth threshold belongs to the actual incoming retaliation.");
        s.Answer(choice => choice.Parameters.GetValueOrDefault("option") == "develop:1");
        s.Reach(() => s.P?.SkillPrompt?.SkillId == Xianjin || s.P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard });
        var second = s.G.ResolutionStack.OfType<ProgramSkillFrame>().SingleOrDefault(frame => frame.SkillId == Xianjin);
        s.Need(second is { ShenDengAi.DamageCount: 2 } && second.Id != fourth.Id &&
            s.G.ResolutionStack.OfType<DamageTriggerWindowFrame>().Any(window =>
                window.Id == second.WindowContext!.ParentFrameId && window is { SourceSeat: 0, TargetSeat: 3 }) &&
            s.E<ShenDengAiXianjinReservedEvent>().Select(fact => (fact.FrameId, fact.DamageCount)).SequenceEqual([(fourth.Id, 4), (second.Id, 2)]) &&
            s.V().HandCount < s.V(2).HandCount,
            "After the fourth threshold has spent its own reservation, the original second still qualifies and its owner has fewer cards than a living peer.");

        var secondId = second!.Id;
        s.Cold();
        s.Answer(choice => choice.Parameters.GetValueOrDefault("option") == "develop:2");
        s.Play();
        var gains = s.G.CardMovements.Where(move => move.Reason.Value == "skill-program.shen-deng-ai.xianjin.draw").ToArray();
        s.Need(s.E<ShenDengAiDevelopedEvent>().Select(fact => fact.FrameId).SequenceEqual([fourth.Id, secondId]) &&
            s.E<ShenDengAiDrawReturnedEvent>().Select(fact => (fact.FrameId, fact.OwnerSeat, fact.RequestedCount, fact.ActualCount))
                .SequenceEqual([(fourth.Id, 0, 1, 1), (secondId, 0, 2, 2)]) && gains.Length == 3 &&
            gains.All(move => move.From == CardLocation.DrawPile && move.To == CardLocation.Hand(0)),
            "After cold, both original reservations settle once. Two developed domains below the highest hand count give the owner two real cards.");
    }

    private static Scene ReadyToAllocate()
    {
        var s = Scene.Start(); s.Play();
        for (var domain = 1; domain <= 3; domain++)
        {
            s.Tap(2); s.Play(); s.Tap(2); s.Reach(() => s.P?.SkillPrompt?.SkillId == "anniversary-god:xianjin");
            if (domain == 1) s.Cold();
            s.Answer(c => c.Parameters.GetValueOrDefault("option") == "develop:" + domain); s.Play();
        }
        s.Need(s.E<ShenDengAiDevelopedEvent>().Select(e => e.Domain).SequenceEqual(Enum.GetValues<ShenDengAiDomain>()) &&
            s.E<ShenDengAiXianjinReservedEvent>().Select(e => e.DamageCount).SequenceEqual([2, 4, 6]),
            "Six true damage occurrences develop the selected three regions at exactly two, four and six.");
        s.End(); s.Reach(() => s.P?.SkillPrompt?.SkillId == "anniversary-god:tuoyu"); s.Cold();
        return s;
    }

    internal static (GameEngine Game, ContentRegistry Registry) CreateAllocationTableFixture()
    { var s = ReadyToAllocate(); return (s.G, s.Registry); }

    private static Scene Awaken()
    {
        var s = ReadyToAllocate();
        var slashes = s.V().Hand.Where(c => c.Kind == CardKind.Slash).Select(c => c.Id).ToArray();
        while (s.P?.SkillPrompt?.SkillId == "anniversary-god:tuoyu")
        {
            var id = s.P.ValidCardIds.First(); var index = Array.IndexOf(slashes, id);
            var domain = index is >= 0 and <= 2 ? index + 1 : s.V().Hand.Single(c => c.Id == id).Kind == CardKind.Peach ? 2 : 3;
            s.Answer(c => c.Parameters.GetValueOrDefault("option") == "assign:" + domain);
            if (s.P is null) s.Reach(() => s.P?.SkillPrompt?.SkillId is "anniversary-god:tuoyu" or "anniversary-god:qijing");
        }
        s.Reach(() => s.P?.SkillPrompt?.SkillId == "anniversary-god:qijing"); s.Cold();
        s.Answer(c => c.Targets.SequenceEqual([2, 3])); s.Play(); return s;
    }

    private sealed class Fixture(int retaliationHits) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-shen-deng-ai", new(1, 0, 0));
        public void Register(IContentRegistryBuilder b)
        {
            CharacterFixtureContent.Register(b, Hero);
            const string retaliationDamage = """{"op":"damage","target":"owner","targetRef":{"kind":"eventSource"},"amount":1}""";
            var retaliation = retaliationHits > 0 ? $$$"""
                ,{"id":"{{{Retaliation}}}","revision":1,"triggers":[{"id":"counter","window":"afterDamageApplied","subject":"owner",
                  "damageOccurrence":"perDamage","usageScope":"game","usageLimit":1,"optional":false,"isSkillInvocation":false,"priority":100,
                  "effects":[{{{string.Join(",", Enumerable.Repeat(retaliationDamage, retaliationHits))}}}]}]}
                """ : "";
            var json = $$"""
                {"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[
                  {"id":"{{Driver}}","revision":1,"modifiers":[{"id":"keep-samples","query":"handLimit","operation":"add","value":20,"priority":0}],"activations":[
                    {"id":"tap","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,"effects":[{"op":"damageParticipants","target":"selectedTarget","amount":1}]},
                    {"id":"hurt","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"anyLiving","usesPerTurn":null,"effects":[{"op":"loseHp","target":"owner","amount":2}]}]},
                  {"id":"fixture:shen-da-no-draw","revision":1,"triggers":[{"id":"no-draw","window":"drawPhaseStarting","subject":"owner","optional":false,"effects":[{"op":"adjustNormalDraw","target":"owner","amount":-2}]}]},
                  {"id":"{{Quiet}}","revision":1,"triggers":[{"id":"quiet","window":"afterNormalDraw","subject":"owner","optional":false,"effects":[{"op":"skipTurnPhases","target":"owner","phases":["play"]}]}]}{{retaliation}}]}
                """;
            var labels = new Dictionary<string, object> { [Driver] = new { name = "真实伤害驱动", description = "保留规则手牌" },
                ["fixture:shen-da-no-draw"] = new { name = "固定牌例", description = "取消正常摸牌" }, [Quiet] = new { name = "安静同行", description = "跳过无关出牌" } };
            if (retaliationHits > 0)
                labels.Add(Retaliation, new { name = "原伤害后反击", description = "对本次伤害的原来源实际造成伤害。" });
            var catalog = SkillProgramCatalog.Load(json, JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels }));
            foreach (var (id, p) in catalog.Programs) b.AddSkill(new(id, catalog.Presentations[id].Name, catalog.Presentations[id].Description) { Program = p, ProgramPresentation = catalog.Presentations[id] });
            b.AddGeneral(new(Ally, "实际盟友", "", Quiet, "wu", 12)); b.AddGeneral(new(Enemy, "实际对手", "", Quiet, "wei", 12));
            b.AddDeck(new(Deck, "固定牌堆", 0, 2, []) { PhysicalCards = Enumerable.Range(0, 80).Select(_ => new ContentDeckPhysicalCard("standard:dodge", Suit.Club, 7)).ToArray() });
            b.AddMode(new(ShanheBattleSetup.BattleModeId, "神邓艾原生小局", 4, 4, new Dictionary<string, int>(), Deck,
                GeneralPoolIds: [Hero, Ally, Enemy], ModeKind: ContentModeKind.Team,
                TeamCounts: new Dictionary<string, int> { [ShanheBattleSetup.PlayerTeamId] = 2, [ShanheBattleSetup.EnemyTeamId] = 2 }));
        }
    }
    private sealed class Scene(GameEngine game, ContentRegistry registry)
    {
        public GameEngine G { get; private set; } = game;
        public ContentRegistry Registry => registry;
        public PendingDecision? P => Enumerable.Range(0, 4).Select(s => G.CreateSnapshot(s).PendingDecision).FirstOrDefault(p => p is not null);
        public PlayerSnapshot V(int seat = 0) => G.CreateSnapshot(seat).Players[seat];
        public T[] E<T>() => G.Events.Select(e => e.Payload).OfType<T>().ToArray();
        public void Tap(int target) => Accept(new UseProgramSkillCommand(0, Driver, "tap", [], [target], G.Revision, P!.PromptId));
        public void End() => Accept(new EndPlayPhaseCommand(0, G.Revision, P!.PromptId));
        public void Play(bool skipCuixin = false) => Reach(() => P is { PlayerSeat: 0, Kind: DecisionKind.PlayCard }, skipCuixin);
        public void PlayCard(int id, int target)
        { var a = G.GetHumanLegalActions().First(a => a.CardId == id && a.TargetSeats.SequenceEqual([target])); Accept(new PlayCardCommand(0, id, a.TargetSeats, G.Revision, P!.PromptId, a.PlayedCardKind, a.TargetCardId)); }
        public void Answer(Func<PromptChoice, bool> predicate)
        { var p = P!; var c = p.Choices.First(predicate); Accept(new AnswerPromptCommand(0, p.PromptId, c.Id, G.Revision)); }
        public void Reach(Func<bool> done, bool skipCuixin = false)
        {
            for (var i = 0; i < 160; i++)
            {
                if (done()) return;
                if (P is not { PlayerSeat: 0 } p) Accept(new AdvanceOneStepCommand(G.Revision));
                else if (skipCuixin && p.SkillPrompt?.SkillId == "anniversary-god:cuixin") Answer(c => c.Parameters.GetValueOrDefault("option") == "skip");
                else if (p.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash or DecisionKind.Nullification or DecisionKind.RescueDying)
                    Answer(c => c.Parameters.GetValueOrDefault("response") is "pass" or "take-damage" or "let-die");
                else throw new InvalidOperationException("Unexpected Shen Deng Ai boundary " + JsonSerializer.Serialize(p));
            }
            throw new InvalidOperationException("Bounded Shen Deng Ai occurrence not reached " + JsonSerializer.Serialize(P));
        }
        public void Cold()
        {
            var before = SnapshotJson.Serialize(G.CreateSnapshot(0)); G = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(G.CreateCheckpoint())), registry);
            Need(before == SnapshotJson.Serialize(G.CreateSnapshot(0)), "Cold restore preserves the original native receipt and private chooser.");
        }
        public void Accept(GameCommand c)
        { var result = G.Submit(CommandJson.Deserialize(CommandJson.Serialize([c])).Single()); Need(result.Accepted, result.Error?.Message ?? "Rejected command."); }
        public void Need(bool ok, string reason)
        { if (!ok) throw new InvalidOperationException(reason + JsonSerializer.Serialize(new { G.State.CurrentSeat, G.State.TurnNumber, G.State.Phase, P, Facts = G.Events.TakeLast(8).Select(e => JsonSerializer.Serialize(e.Payload, e.Payload.GetType())) })); }
        public static Scene Start(int retaliationHits = 0)
        {
            var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(retaliationHits));
            var quietEnemy = new ShanheCombatantDefinition(Enemy)
            {
                StartingHand = retaliationHits == 2 ? Enumerable.Range(1, 8).Select(rank => new ShanheStartingCard(CardKind.Dodge, Suit.Club, rank)).ToArray() : []
            };
            var setup = new ShanheBattleSetup(31, 1, "shen-da-native", Hero, 4, 0, 0, 0, 0, [Driver, "fixture:shen-da-no-draw"],
                [new(CardKind.Slash, Suit.Spade, 7), new(CardKind.Slash, Suit.Heart, 8), new(CardKind.Slash, Suit.Club, 9), new(CardKind.Indulgence, Suit.Heart, 6), new(CardKind.Peach, Suit.Heart, 3)], [],
                [quietEnemy, new(Enemy, ExtraSkillIds: retaliationHits > 0 ? [Retaliation] : null) { StartingHand = [] }],
                [new(Ally) { StartingHand = [] }], new string('d', 64)) { DefaultGodFactionId = "wu" };
            var g = GameEngine.CreateStandard(new GameOptions { Seed = setup.BattleSeed, PlayerCount = 4, HumanSeat = 0, HumanRole = null, HumanTeamId = ShanheBattleSetup.PlayerTeamId,
                ModeId = ShanheBattleSetup.BattleModeId, ShanheBattle = setup, UseInteractiveSetup = false, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false, MaxTurns = 12 }, registry);
            var s = new Scene(g, registry); s.Accept(new StartGameCommand()); return s;
        }
    }
}
