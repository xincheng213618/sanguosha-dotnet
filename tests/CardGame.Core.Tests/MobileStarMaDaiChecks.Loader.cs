using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class MobileStarMaDaiChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-star-ma-dai." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["optional"] = true);
        Reject(0, skill => skill["triggers"]![0]!["effects"]![2]!["amount"] = 2);
        Reject(0, skill => skill["triggers"]![0]!["effects"]![3]!["condition"]!["optionId"] = "block");
        Reject(1, skill => skill["triggers"]![0]!["hpChangeOccurrence"] = "perPoint");
        Reject(1, skill => skill["triggers"]![0]!["condition"]!["hpChangeKind"] = "damage");
        Reject(1, skill => skill["triggers"]![0]!["effects"]![0]!["awaitMovementTriggers"] = false);
        Reject(2, skill => skill["activations"]![0]!["usesPerGame"] = 2);
        Reject(2, skill => skill["activations"]![0]!["maxTargets"] = 1);

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile Star Ma Dai binding accepted for skill {index}.");
        }
    }
}
