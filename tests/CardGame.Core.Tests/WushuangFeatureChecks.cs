using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class WushuangModeChecks
{
    public static void OptionalFeatureOwnsMatchProgressAndRecovery()
    {
        var ordinary = GameEngine.CreateStandard(new GameOptions
        {
            PlayerCount = 5, ModeId = "identity:standard-5", HumanSeat = 0, HumanRole = Role.Lord, Seed = 17
        }, StandardContentRegistry.Create());
        Require(ordinary.CreateWushuangSnapshot(0) is null &&
            ordinary.WushuangRemainingMilliseconds is null,
            "An ordinary table has no shop feature, economy state or duel clock.");
        var revision = ordinary.Revision;
        Require(!ordinary.Submit(new BuyWushuangOfferCommand(0, "absent", null, revision)).Accepted &&
            ordinary.Revision == revision,
            "Submitting a disabled feature's command cannot allocate its progress or commit a revision.");

        var (first, registry) = Start(clock: false);
        Drive(first, () => Shop(first) is { CanShop: true, Phase: WushuangShopPhase.OpeningTactic });
        Buy(first, Shop(first).Offers[0].Id);
        Play(first);
        Accept(first, new TickWushuangClockCommand(1234, first.Revision));
        var restored = GameReplay.Restore(first.CreateCheckpoint(), registry);
        Require(restored.WushuangRemainingMilliseconds == first.WushuangRemainingMilliseconds &&
            SnapshotJson.Serialize(restored.CreateSnapshot(0)) == SnapshotJson.Serialize(first.CreateSnapshot(0)),
            "Current command replay reconstructs a fresh feature and its exact published state without serializing a second state store.");
    }
}
