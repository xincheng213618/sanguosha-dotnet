using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class OlHuangfuSongChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("ol-huangfu-song." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, t => t[0]!["optional"] = false);
        Reject(0, t => t[0]!["subject"] = "any");
        Reject(0, t => t[0]!["window"] = "turnEnding");
        Reject(0, t => { t[0]!["usageScope"] = "turn"; t[0]!["usageLimit"] = 1; });
        Reject(1, t => t[0]!["turnOwnerScope"] = "otherLiving");
        Reject(1, t => t[0]!["optional"] = false);
        Reject(1, t => t[0]!["window"] = "turnEnding");
        Reject(1, t => t[0]!["effects"]!.AsArray().RemoveAt(1));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!["triggers"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid OL Huangfu Song binding accepted for skill {index}.");
        }
    }
}
