using CardGame.Content.Standard;
using CardGame.Core;
using static BoundaryLiDianChecks;

internal static class XianweiExternalChecks
{
    private const int Actor = 0, Owner = 2;
    private const string Skill = "card:xianwei", Driver = "fixture:xianwei-slots", Mode = "identity:external-xianwei";
    private static readonly string[] Generals = ["fixture:slot-actor", "fixture:slot-next", "card:cao-an-min", "fixture:slot-last"];

    internal static void Run() => Play(wholeArea: false);
    internal static void WholeArea() => Play(wholeArea: true);

    private static void Play(bool wholeArea)
    {
        var registry = ContentRegistry.Build(new StandardContentPackage(), new Fixture(wholeArea));
        var game = GameEngine.CreateStandard(new GameOptions
        {
            Seed = 7, PlayerCount = 4, HumanSeat = Actor, HumanSeats = [0, 1, 2, 3], HumanRole = Role.Lord,
            ModeId = Mode, UseInteractiveSetup = true, UseInteractiveDiscard = false, AdvanceAfterHumanCommands = false
        }, registry);
        Accept(game, new StartGameCommand());
        while (Next() is { Kind: DecisionKind.SelectGeneral } pick)
            Accept(game, new SelectGeneralCommand(pick.PlayerSeat, Generals[pick.PlayerSeat], game.Revision, pick.PromptId));
        if (wholeArea)
        {
            Require(Next() is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } && CanSlash(Actor, Owner) &&
                game.Events.Select(e => e.Payload).OfType<PlayerAreasAbolishedEvent>().Where(e => e.Seat == Actor)
                    .Select(e => e.LastEquipmentSlotAbolished).SequenceEqual([true, false]) &&
                game.Events.Select(e => e.Payload).OfType<MaximumHpChangedEvent>().Count(e =>
                    e is { PlayerSeat: Actor, Delta: 2, SkillId: Skill }) == 1 && Policies().Length == 6,
                "Closing the whole equipment area at setup grants the range once. Judgment closure is independent.");
            var restored = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
            Require(SnapshotJson.Serialize(game.CreateSnapshot(Actor)) == SnapshotJson.Serialize(restored.CreateSnapshot(Actor)),
                "Whole-area closure and its range survive cold restoration.");
            return;
        }
        Require(Next() is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor } && !CanSlash(Actor, Owner),
            "The other player can alter distant slots but cannot yet Slash Cao Anmin.");

        Change("close");
        CheckRewards(1);
        var producer = game.Events.Select(e => e.Payload).OfType<ProgramSkillResolvedEvent>()
            .Single(e => e is { OwnerSeat: Actor, SkillId: Driver, ActivationId: "close", Completed: true });
        var grants = Policies();
        Require(grants.All(p => p.ParentFrameId == producer.FrameId && p.Source.OwnerSeat == Owner &&
                p.Source.SkillId == Skill && p.Source.SkillInstanceId == $"{CharacterState.PrimarySkillSource}:{Skill}" &&
                p is { Effects: DirectedTurnCardPolicyEffect.InAttackRange, Until.Count: 0, RequiresEffectiveSource: false }) &&
            Enumerable.Range(0, 4).Where(seat => seat != Owner).All(seat =>
                grants.Any(p => p.ActorSeat == Owner && p.TargetSeat == seat) &&
                grants.Any(p => p.ActorSeat == seat && p.TargetSeat == Owner)),
            "The foreign instruction issues both directions for every peer from Cao Anmin's own Xianwei instance.");

        Change("close");
        CheckRewards(1);
        Change("restore");
        Require(game.CreateSnapshot(Owner).Players[Owner].EquipmentSlotCapacities?[EquipmentSlot.Armor] == 1,
            "The other skill really reopened the armor slot.");
        game = GameReplay.Restore(GameCheckpointJson.Deserialize(GameCheckpointJson.Serialize(game.CreateCheckpoint())), registry);
        CheckRewards(1);
        Change("close");
        CheckRewards(2);

        for (var seat = Actor; seat < Owner; seat++)
        {
            Accept(game, new EndPlayPhaseCommand(seat, game.Revision, P(game)!.PromptId));
            Require(Next() is { Kind: DecisionKind.PlayCard } next && next.PlayerSeat == seat + 1,
                "No extra slot payment occurs when the holder's next preparation has no available slot.");
        }
        Require(CanSlash(Owner, Actor), "The reverse range still applies on Cao Anmin's own turn.");
        var replay = GameReplay.Replay(game.CreateCheckpoint().Options, game.AcceptedCommands, registry);
        Require(Enumerable.Range(0, 4).All(seat => SnapshotJson.Serialize(game.CreateSnapshot(seat)) ==
            SnapshotJson.Serialize(replay.CreateSnapshot(seat))), "All four views survive the external slot changes and replay.");

        PendingDecision Next() { Reach(game, _ => true); return P(game)!; }
        bool CanSlash(int seat, int target) => game.GetLegalActions(seat)
            .Any(action => action.Kind == LegalActionKind.Slash && action.TargetSeats.SequenceEqual([target]));
        DirectedTurnCardPolicy[] Policies() => game.Events.Select(e => e.Payload).OfType<DirectedTurnCardPolicyGrantedEvent>()
            .Select(grant => grant.Policy).ToArray();
        void Change(string activation)
        {
            Accept(game, new UseProgramSkillCommand(Actor, Driver, activation, [], [Owner], game.Revision, P(game)!.PromptId));
            Require(Next() is { Kind: DecisionKind.PlayCard, PlayerSeat: Actor }, "Slot payment returns to its actual actor.");
        }
        void CheckRewards(int expected)
        {
            var owner = game.CreateSnapshot(Owner).Players[Owner];
            var events = game.Events.Select(e => e.Payload).ToArray();
            Require(owner.Hp == 4 && owner.MaxHp == 4 + 2 * expected &&
                events.OfType<EquipmentSlotCapacityChangedEvent>().Count(e => e.LastEquipmentSlotAbolished && e.Seat == Owner) == expected &&
                events.OfType<MaximumHpChangedEvent>().Count(e => e is { PlayerSeat: Owner, Delta: 2, SkillId: Skill }) == expected &&
                Policies().Length == 6 && CanSlash(Actor, Owner),
                "Each final slot closure adds two maximum HP without healing or duplicating the six permanent relations.");
        }
    }

    private sealed class Fixture(bool wholeArea) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("fixture-external-xianwei", new(1, 0));
        public void Register(IContentRegistryBuilder builder)
        {
            CharacterFixtureContent.Register(builder, "card:cao-an-min");
            var area = wholeArea ? """
                "triggers":[{"id":"areas","window":"gameStarting","subject":"owner","optional":false,"effects":[
                  {"op":"abolishOwnerAreas","target":"owner","zones":["equipment"]},
                  {"op":"abolishOwnerAreas","target":"owner","zones":["judgment"]}]}],
                """ : "";
            var catalog = SkillProgramCatalog.LoadCurrent($$"""
                {"skills":[{"id":"{{Driver}}","revision":1,{{area}}"activations":[
                  {"id":"close","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":null,
                   "effects":[{"op":"alterEquipmentSlots","target":"selectedTarget","amount":0,
                   "equipmentSlots":["weapon","armor","offensiveHorse","defensiveHorse","treasure"]}]},
                  {"id":"restore","minCards":0,"maxCards":0,"minTargets":1,"maxTargets":1,"targetKind":"otherLiving","usesPerTurn":1,
                   "effects":[{"op":"alterEquipmentSlots","target":"selectedTarget","amount":1,"equipmentSlots":["armor"]}]}]}]}
                """, $$"""
                {"schemaVersion":{{SkillProgramCatalog.PresentationSchemaVersion}},"skills":{
                  "{{Driver}}":{"name":"装备栏测试","description":"更改其他角色的装备栏。"} } }
                """);
            builder.AddSkill(new(Driver, "装备栏测试", "更改其他角色的装备栏。") { Program = catalog.Programs[Driver] });
            foreach (var seat in new[] { 0, 1, 3 })
                builder.AddGeneral(new(Generals[seat], Generals[seat], "", seat == Actor ? Driver : "standard:none", "qun", 4)
                    { AdditionalSkillIds = wholeArea && seat == Actor ? [Skill] : null });
            const string deck = "fixture:external-xianwei-deck";
            builder.AddDeck(new(deck, "险卫外源", 2, 0, [])
                { PhysicalCards = Enumerable.Repeat(new ContentDeckPhysicalCard("standard:slash", Suit.Club, 7), 24).ToArray() });
            builder.AddMode(new(Mode, "险卫外源", 4, 4, new Dictionary<string, int>
                { [nameof(Role.Lord)] = 1, [nameof(Role.Loyalist)] = 1, [nameof(Role.Rebel)] = 2 },
                deck, GeneralCandidateCount: 4, GeneralPoolIds: Generals));
        }
    }
}
