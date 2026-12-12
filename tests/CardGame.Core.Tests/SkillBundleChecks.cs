using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static class SkillBundleChecks
{
    private static string Read(string bundle, string suffix)
    {
        var assembly = typeof(StandardContentPackage).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(n =>
            n.EndsWith(bundle + "." + suffix + ".json", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    internal static void RejectChanges(string bundle, int index, params Action<JsonNode>[] changes)
    {
        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read(bundle, "rules")))!;
        var presentation = Read(bundle, "presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        foreach (var change in changes)
        {
            var copy = rules.DeepClone();
            change(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException($"Invalid {bundle} binding accepted for skill {index}.");
        }
    }
}
