using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class ClanLuYuShengChecks
{
    internal static void Loader()
    {
        static string Read(string bundle, string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith(bundle + "." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        Check("clan-lu-yu-sheng", 0,
            skill => skill["triggers"]![0]!["optional"] = true,
            skill => skill["triggers"]![0]!["window"] = "cardUseCompleted",
            skill => skill["activations"]![0]!["maxCards"] = 1,
            skill => skill["activations"]![0]!["usesPerTurn"] = 1);
        Check("clan-lu-yu-sheng", 1,
            skill => skill["triggers"]![0]!["includeResponseUses"] = false,
            skill => skill["triggers"]![1]!["turnOwnerScope"] = "own",
            skill => skill["triggers"]![1]!["isSkillInvocation"] = true);
        Check("clan-lu-zelie", 0,
            skill => skill["triggers"]![0]!["movementOccurrence"] = "perBatch",
            skill => skill["triggers"]![0]!["sourceZones"]!.AsArray().RemoveAt(1),
            skill => skill["triggers"]![0]!["optional"] = false);

        static void Check(string bundle, int index, params Action<JsonNode>[] changes)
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
}
