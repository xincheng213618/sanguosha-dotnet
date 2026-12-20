using CardGame.Core;
using System.Text.Json;

internal static class CardSkillMarkProjectionChecks
{
    internal static void PresentationLabelsAreFrozenAndValidated()
    {
        var rules = $$"""{"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"fixture:mark-label","revision":1,"triggers":[{"id":"opening","window":"gameStarting","subject":"owner","optional":false,"effects":[{"op":"draw","target":"owner","amount":1}]}]}]}""";
        string Presentation(string value)
        {
            using var labelDocument = JsonDocument.Parse(value);
            return JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { ["fixture:mark-label"] = new { name = "Mark", description = "Declared physical names", cardMarks = labelDocument.RootElement } } });
        }
        var labels = SkillProgramCatalog.Load(rules, Presentation("{\"mark\":\"Label\"}")).Presentations["fixture:mark-label"].CardMarks!;
        var frozen = false;
        try { ((IDictionary<string, string>)labels)["mark"] = "changed"; } catch (NotSupportedException) { frozen = true; }
        Require(frozen && labels["mark"] == "Label", "A loaded presentation freezes its mark-label map.");
        foreach (var value in new[] { "{\"mark\":\"\"}", "{\"mark\":\"A\",\"mark\":\"B\"}", "{\"mark\":17}" })
        {
            try { SkillProgramCatalog.Load(rules, Presentation(value)); }
            catch (InvalidOperationException error) when (error.Message.Contains("cardMarks", StringComparison.Ordinal)) { continue; }
            throw new InvalidOperationException("Invalid declared card mark labels were accepted.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
