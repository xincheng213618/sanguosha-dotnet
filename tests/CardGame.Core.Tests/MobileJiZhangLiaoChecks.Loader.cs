using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class MobileJiZhangLiaoChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-ji-zhang-liao." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, t => t[0]!["optional"] = true);
        Reject(0, t => t[0]!["ownerRelation"] = "actor");
        Reject(0, t => t[0]!["window"] = "cardResponseAccepted");
        Reject(0, t => { t[0]!["usageScope"] = "turn"; t[0]!["usageLimit"] = 1; });
        Reject(1, t => t[0]!["ownerRelation"] = "observer");
        Reject(1, t => t[0]!["optional"] = false);
        Reject(1, t => t[0]!["window"] = "cardUseTargetsFinalized");

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!["triggers"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Ji Zhang Liao binding accepted for skill {index}.");
        }
    }
}
