using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class MobileJiYueJinChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("mobile-ji-yue-jin." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, triggers => triggers[0]!["includeResponseUses"] = true);
        Reject(0, triggers => triggers[0]!["cardKinds"]![0] = "trick");
        Reject(0, triggers => triggers[0]!.AsObject().Remove("requireNoCardConversion"));
        Reject(1, triggers => triggers[0]!["ownerRelation"] = "actor");
        Reject(1, triggers => triggers[1]!["optional"] = true);
        Reject(0, triggers => triggers[1]!["damageOccurrence"] = "perDamagePoint");
        Reject(1, triggers => triggers.AsArray().RemoveAt(0));

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!["triggers"]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid Ji Yue Jin binding accepted for skill {index}.");
        }
    }
}
