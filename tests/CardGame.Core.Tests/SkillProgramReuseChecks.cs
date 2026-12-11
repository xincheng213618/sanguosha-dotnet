using System.Text.Json;
using CardGame.Core;

internal static class SkillProgramReuseChecks
{
    private const string Source = "fixture:reuse-source", Receiver = "fixture:reuse-receiver", Partial = "fixture:reuse-partial";

    internal static void ReusesSectionsWithInlineSemantics()
    {
        var states = new[] { new { id = "ready", initialValue = false, visibility = "public",
            resetScope = "playPhase", reacquirePolicy = "preserveUntilGameEnd" } };
        var modifiers = new[] { new { id = "extra", query = "slashLimit", operation = "add", value = 1, priority = 0 } };
        static object Triggers(int amount) => new[]
        {
            new { id = "reward", window = "playEnding", subject = "owner", optional = true,
                condition = new { kind = "booleanState", stateId = "ready", expectedValue = true },
                effects = new[] { new { op = "draw", target = "owner", amount } } }
        };
        static object Activations(int amount) => new[]
        {
            new { id = "prepare", minCards = 0, maxCards = 0, minTargets = 0, maxTargets = 0,
                targetKind = "anyLiving", usesPerTurn = 1, effects = new object[]
                {
                    new { op = "draw", target = "owner", amount },
                    new { op = "setBooleanState", target = "owner", stateId = "ready", value = true }
                } }
        };
        object Donor(int reward = 1, int draw = 1) => new { id = Source, revision = 1,
            states, triggers = Triggers(reward), activations = Activations(draw), modifiers };
        static object Receive(object reuse) => new { id = Receiver, revision = 2, reuse };
        static object FromSource(params string[] sections) => new { @from = Source, sections };

        var full = Receive(FromSource("triggers", "activations", "states"));
        var partial = new { id = Partial, revision = 3, states, reuse = FromSource("triggers") };
        var bundle = Load(Donor(), partial, full);
        var inline = Load(new { id = Receiver, revision = 2, states, activations = Activations(1), triggers = Triggers(1) });
        var received = bundle.Programs[Receiver];
        Require(received.GameplayHash == inline.Programs[Receiver].GameplayHash &&
            received.Revision == 2 && received.Modifiers.Count == 0 &&
            received.BooleanStates.Single().Id == "ready" && received.Triggers.Single().Id == "reward" &&
            received.Activations.Single().Id == "prepare" && bundle.Presentations[Receiver].Name == Receiver,
            "The receiving skill keeps its own metadata and hashes exactly like the same sections written inline.");
        Require(!ReferenceEquals(received.Triggers.Single(), bundle.Programs[Source].Triggers.Single()) &&
            !ReferenceEquals(received.Activations.Single(), bundle.Programs[Source].Activations.Single()) &&
            bundle.Programs[Partial].Activations.Count == 0 && bundle.Programs[Partial].Triggers.Single().Condition.StateId == "ready",
            "Each declaration parses its own bindings, including a reused trigger that reads a receiver-local state.");

        var changedTrigger = Load(Donor(reward: 2), partial, full);
        var changedActivation = Load(Donor(draw: 2), partial, full);
        Require(changedTrigger.Programs[Receiver].Triggers.Single().Effects.Single().Amount == 2 &&
            changedTrigger.Programs[Receiver].GameplayHash != received.GameplayHash &&
            changedTrigger.Programs[Partial].GameplayHash != bundle.Programs[Partial].GameplayHash,
            "Changing the shared trigger affects both consumers.");
        Require(changedActivation.Programs[Source].GameplayHash != bundle.Programs[Source].GameplayHash &&
            changedActivation.Programs[Receiver].GameplayHash != received.GameplayHash &&
            changedActivation.Programs[Partial].GameplayHash == bundle.Programs[Partial].GameplayHash,
            "An edit to an activation affects only the skill that imports that section and its source.");

        const string badFirst = "rules.skills[0].reuse", badSecond = "rules.skills[1].reuse";
        Reject(badFirst, full); // A previous load cannot supply the missing source.
        Reject(badFirst, full, Donor());
        Reject(badFirst, Receive(new { @from = Receiver, sections = new[] { "triggers" } }));
        Reject("rules.skills[2].reuse", Donor(), partial,
            new { id = Receiver, revision = 2, triggers = Triggers(1), reuse = new { @from = Partial, sections = new[] { "states" } } });
        Reject(badSecond, Donor(), new { id = Receiver, revision = 2, states, reuse = FromSource("states", "triggers") });
        Reject(badSecond, Donor(), new { id = Receiver, revision = 2, triggers = Array.Empty<object>(), reuse = FromSource("triggers") });
        Reject(badSecond, new { id = Source, revision = 1, modifiers }, Receive(FromSource("triggers")));
        Reject(badSecond, new { id = Source, revision = 1, modifiers, triggers = Array.Empty<object>() }, Receive(FromSource("triggers")));
        foreach (var invalid in new object[]
        {
            FromSource(), FromSource("states", "states", "triggers"), FromSource("triggers", "states", "activations", "states"),
            FromSource("modifiers"), FromSource("revision"), FromSource("Triggers"),
            new { @from = Source, sections = new[] { "triggers" }, extra = true },
            new { @from = Source }, new { sections = new[] { "triggers" } },
            new { @from = 1, sections = new[] { "triggers" } }, new { @from = Source, sections = "triggers" },
            new { @from = Source, sections = new object[] { "triggers", 1 } }, false, Array.Empty<string>()
        })
            Reject(badSecond, Donor(), Receive(invalid));

        // The donor's valid state declaration cannot satisfy an omitted section in the receiver.
        Reject($"skill '{Receiver}' (rules.skills[1]).triggers", Donor(), Receive(FromSource("triggers")));
        Reject($"skill '{Receiver}' (rules.skills[1]): effect references undeclared state 'ready'",
            Donor(), Receive(FromSource("activations")));
    }

    private static SkillProgramCatalog Load(params object[] skills)
    {
        var entries = JsonSerializer.SerializeToElement(skills);
        var labels = entries.EnumerateArray().Select(entry => entry.GetProperty("id").GetString()!)
            .ToDictionary(id => id, id => new { name = id, description = "Section reuse fixture" });
        return SkillProgramCatalog.LoadCurrent(JsonSerializer.Serialize(new { skills = entries }),
            JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion, skills = labels }));
    }

    private static void Reject(string expected, params object[] skills)
    {
        try { Load(skills); }
        catch (InvalidOperationException exception) when (exception.Message.Contains(expected, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"Expected a validation error at {expected} for {JsonSerializer.Serialize(skills)}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
