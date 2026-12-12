using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class OlLiuYeChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("ol-liu-ye." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["optional"] = false);
        Reject(0, skill => skill["triggers"]![1]!["window"] = "turnStartBeforeNormalFlow");
        Reject(0, skill => skill["triggers"]![1]!["effects"]![1]!["amount"] = 2);
        Reject(0, skill => skill["triggers"]![0]!["effects"]![1]!["condition"]!["optionId"] = "move");
        Reject(1, skill => skill["triggers"]![0]!["onlyDesignatedCardTargets"] = false);
        Reject(1, skill => skill["triggers"]![0]!["effects"]![2]!["condition"]!["optionId"] = "draw");
        Reject(2, skill => skill["triggers"]![0]!["optional"] = false);
        Reject(2, skill => skill["triggers"]![0]!["effects"]![0]!["zones"]!.AsArray().RemoveAt(2));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid OL Liu Ye binding accepted for skill {index}.");
        }
    }
}
