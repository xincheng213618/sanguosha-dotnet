using System.Text.Json;
using System.Text.Json.Nodes;
using CardGame.Core;

internal static class ActorTopDeckProgramChecks
{
    internal static void OnlyAcceptsUnfilteredSingleActorCard()
    {
        const string skill = "fixture:actor-top-deck";
        var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
            skills = new Dictionary<string, object> { [skill] = new { name = skill, description = "Actor top-deck fixture",
                optionLabels = new { top = "置顶", skip = "跳过" } } } });
        var template = JsonNode.Parse("""
            {"skills":[{"id":"fixture:actor-top-deck","revision":1,"triggers":[{
              "id":"adjust","window":"cardUseBeforeTargetEffects","ownerRelation":"target","optional":true,
              "effects":[
                {"op":"chooseOption","target":"owner","resultBind":"mode","options":[{"id":"top"},{"id":"skip"}]},
                {"op":"selectAndMoveOwnedCard","target":"owner","chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"actor"},
                 "zones":["hand","equipment","judgment"],"count":1,"destination":"drawPileTop",
                 "resultBind":"paid","awaitMovementTriggers":true,
                 "condition":{"kind":"choiceIs","sourceBind":"mode","optionId":"top"}}
              ]}]}]}
            """)!;

        SkillProgramEffect Load(Action<JsonObject>? edit = null)
        {
            var rules = template.DeepClone();
            edit?.Invoke(rules["skills"]![0]!["triggers"]![0]!["effects"]![1]!.AsObject());
            return SkillProgramCatalog.LoadCurrent(rules.ToJsonString(), presentation).Programs[skill].Triggers.Single().Effects[1];
        }

        void Reject(Action<JsonObject> edit, string expected = ": a top-deck move")
        {
            try { Load(edit); }
            catch (InvalidOperationException error) when (error.Message.Contains(
                ".triggers[0].effects[1]" + expected, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException($"Expected the actor top-deck instruction to reject {expected}.");
        }

        var mixed = Load();
        var hand = Load(move => move["zones"] = new JsonArray("hand"));
        if (mixed.Zones is not [CardZoneKind.Hand, CardZoneKind.Equipment, CardZoneKind.Judgment] ||
            hand.Zones is not [CardZoneKind.Hand] || new[] { mixed, hand }.Any(e => e is not
                { ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.Actor,
                    Destination: SkillProgramCardDestination.DrawPileTop, Condition.Kind: SkillProgramConditionKind.ChoiceIs,
                    Amount: 1, ResultBind: "paid", AwaitMovementTriggers: true }))
            throw new InvalidOperationException("Both allowed source sets must retain the gated single-card payment.");

        Reject(move => move["zones"] = new JsonArray("hand", "equipment"));
        Reject(move => move["zones"] = new JsonArray("hand", "judgment"));
        Reject(move => move["zones"] = new JsonArray("equipment", "judgment"));
        Reject(move => move["zones"] = new JsonArray("hand", "hand", "judgment"), ".zones: contains duplicate values");
        Reject(move => move["cardOwnerRef"]!["kind"] = "owner");
        Reject(move => move["chooserRef"]!["kind"] = "actor");
        foreach (var (field, value) in new[] { ("cardKinds", "slash"), ("suits", "heart") })
        {
            Reject(move => move[field] = new JsonArray(value));
            Reject(move => { move["zones"] = new JsonArray("hand"); move[field] = new JsonArray(value); });
        }
        Reject(move => move["cardCategories"] = new JsonArray("basic"), ".cardCategories: category filtering");
        Reject(move => move["freezeMovedCardSuit"] = true);
        Reject(move => move["count"] = 2, ": exact card requests");
        Reject(move => move.Remove("resultBind"));
        Reject(move => move.Remove("awaitMovementTriggers"));
        Reject(move => move["awaitMovementTriggers"] = false);
        Reject(move => move.Remove("condition"));
    }
}
