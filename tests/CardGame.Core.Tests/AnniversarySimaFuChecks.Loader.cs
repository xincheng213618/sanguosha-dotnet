using System.Text.Json.Nodes;
using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class AnniversarySimaFuChecks
{
    internal static void Loader()
    {
        static string Read(string suffix)
        {
            var assembly = typeof(StandardContentPackage).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(n =>
                n.EndsWith("anniversary-sima-fu." + suffix + ".json", StringComparison.Ordinal));
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            return reader.ReadToEnd();
        }

        var rules = JsonNode.Parse(SkillProgramTestJson.VersionedEmbeddedRules(Read("rules")))!;
        var presentation = Read("presentation");
        _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation);
        Reject(0, skill => skill["activations"]![0]!["usesPerPhase"] = 2);
        Reject(0, skill => skill["activations"]![0]!["effects"]![0]!["amountExpr"]![2]![1]![0] = "hp");
        Reject(0, skill => skill["activations"]![0]!["effects"]![0]!["awaitMovementTriggers"] = false);
        Reject(0, skill => skill["activations"]![0]!["effects"]!.AsArray().RemoveAt(1));
        Reject(1, skill => skill["triggers"]![0]!["usageLimit"] = 2);
        Reject(1, skill => skill["triggers"]![0]!["effects"]![0]!["awaitMovementTriggers"] = false);
        Reject(1, skill => skill["triggers"]![0]!["effects"]![0]!.AsObject().Remove("fromBottom"));
        Reject(1, skill => skill["triggers"]![0]!["effects"]!.AsArray().RemoveAt(2));
        Reject(1, skill => skill["triggers"]![0]!["condition"]!["children"]![0]!["kind"] = "cardActionCardIsBlack");

        void Reject(int index, Action<JsonNode> mutate)
        {
            var copy = rules.DeepClone();
            mutate(copy["skills"]![index]!);
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"Invalid anniversary Sima Fu binding accepted for skill {index}.");
        }
    }
}
