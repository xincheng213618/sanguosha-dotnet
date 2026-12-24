using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Content.Standard;
using CardGame.Lan.Shanhe;
using CardGame.Presentation;
using Catalog = CardGame.Content.Standard.StandardShanheCampaignCatalog;

internal static class LanShanheChecks
{
    internal static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    internal static void StageBoundary()
    {
        var registry = Catalog.PlayerRosterRegistry;
        var former = registry.Generals["classic:guan-yu"];
        var latter = registry.Generals["classic:cao-cao"];
        var ally = registry.Generals["classic:liu-bei"];
        PlayerSnapshot Player(int seat, ContentGeneralDefinition g) => new(seat, $"席位 {seat}", seat == 0, null, true,
            g.Id, g.Name, g.PortraitKey, g.BaseHp, g.BaseHp, true, 0, []);
        var me = Player(0, ally);
        var boss = Player(1, latter);
        var current = new GameSnapshot(null, 0, EngineStatus.Running, Winner.None, 3, 1, default, 60, 0, [me, boss], null);
        var before = current with { Players = [me, Player(1, former) with { MaxHp = 7 }] };
        EventEnvelope Fact(long n, IGameEvent fact) => new(new(n), null, n, 3, "stage", fact);
        EventEnvelope[] events =
        [
            Fact(8, new DamageAppliedEvent(0, 1, 1, 0)),
            Fact(9, new ShanheBossStageStartedEvent(1, former.Id, latter.Id, 3, 5, 5)),
            Fact(10, new DamageAppliedEvent(1, 0, 1, 2)),
            Fact(11, new DamageAppliedEvent(0, 1, 1, 4))
        ];
        var feed = new ShanheBattleFeed();
        feed.Append(events, current, registry, before);
        var cues = feed.Snapshot;
        Require(cues.Select(c => c.Sequence).SequenceEqual([1L, 2, 3, 4]) &&
            cues[0].TargetNames?.Single() == former.Name && cues[0].MaximumHp == 7 &&
            cues[1] is { Kind: BattleCueKind.Stage, RemainingHp: 5, MaximumHp: 5 } &&
            cues[1].ActorName == former.Name && cues[1].Label.Contains(latter.Name) &&
            cues[2].ActorName == latter.Name && cues[3].TargetNames?.Single() == latter.Name,
            "Historical identities and HP bounds must change at the explicit stage event, not the lethal hit.");
        var hidden = new ShanheBattleFeed();
        hidden.Append(events, current with { TableOrder = [1,0], Players = [me, boss with
        {
            IsGeneralPublic = false, IdentityConcealed = true
        }] }, registry, before);
        Require(hidden.Snapshot.All(c => c.Kind != BattleCueKind.Stage) &&
            hidden.Snapshot[0].TargetNames?.Single() == "1 号位" && hidden.Snapshot[1].ActorName == "1 号位",
            "A historical event must not reveal a concealed identity or the original seat order.");
    }

    internal static void CodexEquipmentAndHulao()
    {
        // Liu Sandao depends on the Hulao bundle for 鏖战. A player's starting
        // equipment or the live market may simultaneously request the codex set.
        var setup = new ShanheBattleSetup(1, 1, "market", "classic:guan-yu", 4, 0, 0, 0, 0,
            [], [], [new(CardKind.LionBelt), new(CardKind.ShuraInfernoHalberd)],
            [new(StandardShanheSourceLiuSandaoPackage.MediumId)], [], new string('a',64));
        var combined = Catalog.CreateBattleRegistry(setup);
        var standalone = Catalog.CreateBattleRegistry(setup with { EnemyRoster = [new("classic:cao-cao")] });
        foreach (var registry in new[] { combined, standalone })
        {
            foreach (var kind in new[] { CardKind.LionBelt, CardKind.RedCottonRobe, CardKind.PurpleGoldCrown,
                         CardKind.WushuangHalberd, CardKind.ShuraInfernoHalberd })
                Require(registry.Cards.Values.Count(c => c.LegacyKind == kind) == 1,
                    $"Only one card definition should supply {kind}.");
            Require(registry.Skills.ContainsKey("hulao:lion-belt") && registry.Skills.ContainsKey("shenwu:shura-inferno-halberd"),
                "The same encounter can use both Hulao and other codex equipment.");
        }
        Require(combined.Skills.ContainsKey(StandardShanheSourceLiuSandaoPackage.AozhanSkillId) &&
            !standalone.Skills.ContainsKey(StandardShanheSourceLiuSandaoPackage.AozhanSkillId),
            "The Hulao dependency belongs only to encounters that requested it.");
    }

    // The same codec is used by import, export and the durable account file.
    internal sealed class MemoryStore
    {
        private string? _json;
        public bool Exists => _json is not null;
        public ShanheCodexProfile Read() => FileShanheCodexStore.Decode(_json ?? throw new FileNotFoundException());
        public void Write(ShanheCodexProfile profile) => _json = FileShanheCodexStore.Encode(profile);
    }

    internal static void LoadoutsAndResearch()
    {
        var first = ShanheCodexTree.Entries.Single(n => n.Id == 1);
        var second = ShanheCodexTree.Entries.Single(n => n.Id == 2);
        var chain = ShanheCodexTree.RequiredPath(6, []);
        Require(chain.Select(n => n.Id).Order().SequenceEqual([1, 2, 3, 4, 6]) && chain.Last().Id == 6,
            "Study must include both branches exactly once, with prerequisites before the target.");
        Require(ShanheCodexTree.RequiredPath(6, [ShanheCodexTree.Key(first.Id), ShanheCodexTree.Key(second.Id)])
            .Select(n => n.Id).Order().SequenceEqual([3, 4, 6]), "Research cannot double-charge ancestors.");
        var reward = ShanheCodexTree.RuntimeRewardId(second.Id)!;
        var legacy = new ShanheCodexProfile
        {
            Books = 17, UnlockedRewardIds = [reward, ShanheCodexTree.Key(second.Id)],
            EquippedTacticIds = [reward, null, null, null, null, null]
        };
        var original = ShanheCodexLoadouts.EnsurePlans(legacy);
        var copy = ShanheCodexLoadouts.Create(original, "进攻预备", true);
        var slotless = ShanheCodexLoadouts.UpdateActiveSlots(copy, new string?[6]);
        var renamed = ShanheCodexLoadouts.Rename(slotless, slotless.SelectedLoadoutPlanId!, "备用");
        var store = new MemoryStore();
        store.Write(renamed);
        var cold = store.Read();
        Require(cold.EquippedTacticIds.All(id => id is null) && cold.LoadoutPlans!.Single(p =>
                p.Id == cold.SelectedLoadoutPlanId).Name == "备用" && cold.Books == 17,
            "Editing a copy persists separately and cannot consume account books.");
        var selected = ShanheCodexLoadouts.Select(cold, original.SelectedLoadoutPlanId!);
        Require(selected.EquippedTacticIds.SequenceEqual(legacy.EquippedTacticIds) &&
            legacy.LoadoutPlans is null && legacy.FormatVersion == FileShanheCodexStore.LegacyFormatVersion,
            "Legacy conversion must preserve the source and keep independent loadouts.");
        var remaining = ShanheCodexLoadouts.Delete(selected, selected.SelectedLoadoutPlanId!);
        Require(remaining.LoadoutPlans!.Length == 1 && remaining.SelectedLoadoutPlanId == cold.SelectedLoadoutPlanId,
            "Deleting the selected plan must move the active slots to another saved plan.");
        var rejected = false;
        try { store.Write(cold with { EquippedTacticIds = legacy.EquippedTacticIds }); }
        catch (InvalidDataException) { rejected = true; }
        Require(rejected && store.Read().EquippedTacticIds.All(id => id is null),
            "An inconsistent imported plan must fail without changing the previous account.");
    }
}
