using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class MobileStarWangLangChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-star-wang-lang." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["triggers"]![0]!["usageLimit"] = 2);
        Reject(0, skill => skill["triggers"]![0]!["cardCategories"]![1] = "trick");
        Reject(0, skill => skill["triggers"]![1]!["ownerRelation"] = "target");
        Reject(0, skill => skill["triggers"]![1]!["effects"]![0]!["opponentRef"]!["kind"] = "actor");
        Reject(0, skill => skill["triggers"]![0]!["effects"]![1]!["sourceBind"] = "other-contest");
        Reject(0, skill => skill["triggers"]![0]!["effects"]![1]!["amount"] = 3);
        Reject(1, skill => skill["triggers"]![0]!["optional"] = false);
        Reject(1, skill => skill["triggers"]![0]!["effects"]![0]!["amount"] = 2);

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid mobile Star Wang Lang binding accepted for skill {index}.");
        }
    }
}
