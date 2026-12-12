using CardGame.Content.Standard;
using CardGame.Core;
using System.Text.Json.Nodes;

internal static class ProgramCommittedUseContractChecks
{
    public static void RegistrationRejectsAmbiguousAndMutableContracts()
    {
        var first = new ValidContract();
        var catalog = ProgramCommittedUseContracts.Build([first]);
        Require(ReferenceEquals(catalog["fixture:committed-use"], first) &&
            ((IDictionary<string, IProgramCommittedUseContract>)catalog).IsReadOnly,
            "A contract is shared as immutable metadata and cannot be replaced by a caller.");
        Reject([first, new ValidContract()]);
        Reject([new MutableContract()]);
        Reject([new MissingIdentityContract()]);
        var trigger = StandardContentRegistry.CreateWithClassicGenerals().GetSkill("ol:taohuai").Program!.Triggers[0];
        Require(!ProgramCommittedUseContracts.TryValidate("fixture:unregistered", trigger),
            "An unregistered response-use contract must retain the normal validation boundary.");
        Require(ProgramCommittedUseContracts.TryValidate("ol:taohuai", trigger),
            "A discovered character contract must validate its actual registered trigger.");
        ResponseOnlyConversionsRequireExplicitUseAdmission();
        SingleActionAdmissionKeepsExactContractValidation();
        ShownCategoryResponseUsesKeepTheirOwnPlayAndSingleDrawGuards();
    }

    private static void ResponseOnlyConversionsRequireExplicitUseAdmission()
    {
        var rules = JsonNode.Parse(ReadResource("mobile-shen-zhao-yun.rules.json"))!;
        var presentation = ReadResource("mobile-shen-zhao-yun.presentation.json");
        var admitted = SkillProgramCatalog.Load(rules.ToJsonString(), presentation).Programs["mobile:longhun"];
        Require(admitted.ViewAs.Any(rule => rule.Id == "2-club" && rule.ForResponse && !rule.ForPlay) &&
            admitted.Triggers.Any(t => t.SourceViewAsId == "2-club" && t.Window == SkillProgramTriggerWindow.CardUseCommitted && t.IncludeResponseUses),
            "An admitted committed-use contract must support a real response-only conversion without pretending it is playable.");
        var noOptIn = rules.DeepClone();
        var skill = noOptIn["skills"]!.AsArray().Single(skill => skill!["id"]!.GetValue<string>() == "mobile:longhun")!;
        foreach (var candidate in skill["triggers"]!.AsArray()) candidate!.AsObject().Remove("includeResponseUses");
        try { _ = SkillProgramCatalog.Load(noOptIn.ToJsonString(), presentation); }
        catch (InvalidOperationException e) when (e.Message.Contains("source viewAs does not support window", StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("A response-only conversion must still reject a committed-use observer without explicit response-use admission.");
    }

    private static void SingleActionAdmissionKeepsExactContractValidation()
    {
        Require(!ProgramCommittedUseContracts.AllowsSingleActionInstance("fixture:unregistered") &&
            !ProgramCommittedUseContracts.AllowsSingleActionInstance("mobile:longhun") &&
            ProgramCommittedUseContracts.AllowsSingleActionInstance("happy:longhun"),
            "Single-action admission is immutable registered metadata; existing contracts retain their default restriction.");
        var rules = JsonNode.Parse(ReadResource("happy-shen-zhao-yun.rules.json"))!;
        var presentation = ReadResource("happy-shen-zhao-yun.presentation.json");
        var admitted = SkillProgramCatalog.Load(rules.ToJsonString(), presentation).Programs["happy:longhun"];
        Require(admitted.Triggers.Count(t => t.SingleActionInstance && t.IncludeResponseUses &&
            t.Window == SkillProgramTriggerWindow.CardUseCommitted && t.Effects is [{ Op: SkillProgramEffectOp.Draw, Amount: 1 }]) == 2,
            "Both exact red conversions issue one draw per original use, including multi-target uses.");
        var changed = rules["skills"]!.AsArray().Single(skill => skill!["id"]!.GetValue<string>() == "happy:longhun")!["triggers"]!
            .AsArray().First(trigger => trigger!["singleActionInstance"]?.GetValue<bool>() == true)!;
        changed["effects"]![0]!["amount"] = 2;
        try { _ = SkillProgramCatalog.Load(rules.ToJsonString(), presentation); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Registered single-action metadata must still validate the complete exact trigger shape.");
    }

    private static void ShownCategoryResponseUsesKeepTheirOwnPlayAndSingleDrawGuards()
    {
        var rules = JsonNode.Parse(ReadResource("shanhe-source-qiangzhi-484.rules.json"))!;
        var presentation = ReadResource("shanhe-source-qiangzhi-484.presentation.json");
        var admitted = SkillProgramCatalog.Load(rules.ToJsonString(), presentation).Programs["shanhe:source-qiangzhi-484"];
        Require(admitted.Triggers.Single(t => t.Id == "draw-on-matching-category") is
            { IncludeResponseUses: true, Optional: true, Effects: [{ Op: SkillProgramEffectOp.Draw, Amount: 1 }] },
            "The displayed-category contract admits an actual matching response Use without changing its optional single draw.");
        foreach (var mutation in Enumerable.Range(0, 3))
        {
            var copy = rules.DeepClone();
            var trigger = copy["skills"]![0]!["triggers"]!.AsArray().Single(t =>
                t!["id"]!.GetValue<string>() == "draw-on-matching-category")!;
            if (mutation == 0) trigger["effects"]![0]!["amount"] = 2;
            else if (mutation == 1) trigger["optional"] = false;
            else trigger["condition"]!["children"]![1]!["kind"] = "always";
            var rejected = false;
            try { _ = SkillProgramCatalog.Load(copy.ToJsonString(), presentation); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Response-use admission cannot widen the amount, remove its choice, or escape the owner's actual Play phase.");
        }
    }

    internal static void PredictionContracts()
    {
        var rules = JsonNode.Parse(ReadResource("card-fei-yao.rules.json"))!;
        var presentation = ReadResource("card-fei-yao.presentation.json");
        var admitted = SkillProgramCatalog.Load(rules.ToJsonString(), presentation).Programs["card:zhenfeng"];
        Require(admitted.Triggers.Single() is { SingleActionInstance: true, IncludeResponseUses: true },
            "One prediction observes a committed card, including a response Use.");
        Reject(t => t["usageLimit"] = 2);
        Reject(t => t["condition"]!["children"]![2]!["expr"]![2]![0] = ">=");
        Reject(t => t["effects"]![0]!["maxStreak"] = 0);
        Reject(t => t["effects"]![0]!["outcomeBind"] = "streak");
        Reject(t => t["effects"]![1]!["amountExpr"]![1] = "error");
        Reject(t => t["effects"]![2]!["actorRef"] = new JsonObject { ["kind"] = "eventSource" });
        Reject(t => t["effects"]![3]!["condition"]!["expr"]![2] = 0);
        Reject(t => t["effects"]![3]!["actorRef"]!["kind"] = "eventTarget");

        void Reject(Action<JsonNode> mutate)
        {
            var altered = rules.DeepClone();
            mutate(altered["skills"]![0]!["triggers"]![0]!);
            try { _ = SkillProgramCatalog.Load(altered.ToJsonString(), presentation); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("An unsafe prediction or Slash binding passed the loader.");
        }
    }

    private static string ReadResource(string suffix)
    {
        var assembly = typeof(StandardClassicGeneralPackage).Assembly;
        var name = assembly.GetManifestResourceNames().Single(name => name.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return suffix.EndsWith(".rules.json", StringComparison.Ordinal) ? SkillProgramTestJson.VersionedEmbeddedRules(json) : json;
    }

    private static void Reject(IProgramCommittedUseContract[] contracts)
    {
        try { _ = ProgramCommittedUseContracts.Build(contracts); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Ambiguous, mutable or anonymous contracts must fail before content registration.");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class ValidContract : IProgramCommittedUseContract
    {
        public string SkillId => "fixture:committed-use";
        public void ValidateTrigger(SkillProgramTrigger trigger) { }
    }
    private sealed class MutableContract : IProgramCommittedUseContract
    {
        public int Calls;
        public string SkillId => "fixture:mutable";
        public void ValidateTrigger(SkillProgramTrigger trigger) => Calls++;
    }
    private sealed class MissingIdentityContract : IProgramCommittedUseContract
    {
        public string SkillId => "";
        public void ValidateTrigger(SkillProgramTrigger trigger) { }
    }
}
