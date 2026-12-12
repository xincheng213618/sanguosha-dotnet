internal static partial class ClanLuYuShengChecks
{
    internal static void Loader()
    {
        SkillBundleChecks.RejectChanges("clan-lu-yu-sheng", 0,
            skill => skill["triggers"]![0]!["optional"] = true,
            skill => skill["triggers"]![0]!["window"] = "cardUseCompleted",
            skill => skill["activations"]![0]!["maxCards"] = 1,
            skill => skill["activations"]![0]!["usesPerTurn"] = 1);
        SkillBundleChecks.RejectChanges("clan-lu-yu-sheng", 1,
            skill => skill["triggers"]![0]!["includeResponseUses"] = false,
            skill => skill["triggers"]![1]!["turnOwnerScope"] = "own",
            skill => skill["triggers"]![1]!["isSkillInvocation"] = true);
        SkillBundleChecks.RejectChanges("clan-lu-zelie", 0,
            skill => skill["triggers"]![0]!["movementOccurrence"] = "perBatch",
            skill => skill["triggers"]![0]!["sourceZones"]!.AsArray().RemoveAt(1),
            skill => skill["triggers"]![0]!["optional"] = false);
    }
}
