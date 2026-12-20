using System.Text.Json.Nodes;
using System.Text.Json;
using System.Reflection;
using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.EngineOwners;

internal static class ProgramTriggerResourceChecks
{
    public static void TriggerWindowAndFrozenSuitContracts()
    {
        var sidi = Read("classic-cao-zhen");
        var han = Read("classic-han-hao-shi-huan");
        SkillProgramCatalog.Load(sidi.Rules, sidi.Presentation);
        SkillProgramCatalog.Load(han.Rules, han.Presentation);

        var wrongDiscard = JsonNode.Parse(han.Rules)!;
        var discardTrigger = wrongDiscard["skills"]![0]!["triggers"]![0]!;
        discardTrigger["window"] = "cardsGained";
        discardTrigger.AsObject().Remove("discardOwnerScope");
        discardTrigger.AsObject().Remove("movementDiscardOnly");
        discardTrigger.AsObject().Remove("cardCategories");
        discardTrigger.AsObject().Remove("suits");
        discardTrigger["destinationZones"] = new JsonArray("hand");
        Reject(wrongDiscard, han.Presentation, "requires trigger window DiscardPileReceived");

        var wrongPhase = JsonNode.Parse(sidi.Rules)!;
        wrongPhase["skills"]![0]!["triggers"]![0]!["window"] = "judgmentPhaseStarting";
        Reject(wrongPhase, sidi.Presentation, "requires trigger window PlayPhaseStarting");

        var unfrozen = JsonNode.Parse(sidi.Rules)!;
        unfrozen["skills"]![0]!["triggers"]![0]!["effects"]![0] = JsonNode.Parse(
            """{"op":"selectOwnedCards","target":"owner","zones":["hand"],"amount":1,"resultBind":"cost"}""");
        Reject(unfrozen, sidi.Presentation, "previously frozen single-card metadata binding");
        CardActorDamageRequiresCardAction();
        OptionalFactsPreserveLegacyJson();
    }

    private static void CardActorDamageRequiresCardAction()
    {
        const string id = "fixture:card-actor-damage";
        var rules = $$"""{"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{id}}","revision":1,"triggers":[{"id":"after-use","window":"cardUseCompleted","ownerRelation":"observer","optional":false,"effects":[{"op":"damage","target":"owner","targetRef":{"kind":"actor"},"amount":1}]}]}]}""";
        var presentation = JsonSerializer.Serialize(new
        {
            schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
            skills = new Dictionary<string, object> { [id] = new { name = "Card actor", description = "Damage the actual card user." } }
        });
        SkillProgramCatalog.Load(rules, presentation);
        var wrongContext = JsonNode.Parse(rules)!;
        var trigger = wrongContext["skills"]![0]!["triggers"]![0]!;
        trigger["window"] = "judgmentFinalized";
        trigger.AsObject().Remove("ownerRelation");
        trigger["subject"] = "owner";
        trigger["suits"] = new JsonArray("spade");
        trigger["minimumRank"] = 1;
        trigger["maximumRank"] = 13;
        trigger["excludedReasons"] = new JsonArray();
        Reject(wrongContext, presentation, "requires context CardAction");
    }

    private static void OptionalFactsPreserveLegacyJson()
    {
        const string id = "fixture:optional-facts";
        var rules = $$"""{"schemaVersion":{{SkillProgramCatalog.RulesSchemaVersion}},"skills":[{"id":"{{id}}","revision":1,"triggers":[{"id":"before","window":"beforeDamageApplied","subject":"damageTarget","optional":true,"effects":[{"op":"draw","target":"owner","amount":1}]}]}]}""";
        const string presentation = """{"schemaVersion":3,"skills":{"fixture:optional-facts":{"name":"Facts","description":"Facts"}}}""";
        var program = SkillProgramCatalog.Load(rules, presentation).Programs[id];
        var registry = ContentRegistry.Build(new StandardContentPackage(), new FactsPackage(program));
        NativeAppearanceFactDemand(program);
        ActualPhaseFactDemand(registry);
        NativeDrawFactDemand();
        var invalid = JsonNode.Parse(rules)!;
        invalid["skills"]![0]!["triggers"]![0]!["window"] = "playPhaseStarting";
        invalid["skills"]![0]!["triggers"]![0]!["subject"] = "owner";
        invalid["skills"]![0]!["triggers"]![0]!["condition"] = JsonNode.Parse("""{"kind":"damageSourceGenderIs","gender":"male"}""");
        Reject(invalid, presentation, "requires a beforeDamageApplied trigger");
    }

    private static void NativeAppearanceFactDemand(SkillProgram template)
    {
        var triggered = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.DrawHengwuFieldSuitEquipment).FactRequirements;
        var activated = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveWuyouContributionAndNamedReturn).FactRequirements;
        if ((triggered.Triggered & ProgramTrackedFact.NativeActionAppearance) == 0 ||
            (triggered.Activated & ProgramTrackedFact.NativeActionAppearance) != 0 ||
            (activated.Activated & ProgramTrackedFact.NativeActionAppearance) == 0 ||
            (activated.Triggered & ProgramTrackedFact.NativeActionAppearance) != 0)
            throw new InvalidOperationException("Native appearance demand must preserve the operation's trigger or activation scope.");

        var rank = WithViewAs(CharacterFixtureContent.EmbeddedProgramBundle("wumiao-guan-yu")
            .Programs["wumiao:juewu"].ViewAs.Where(rule => rule.RankTwoDamageUse).ToArray());
        var name = WithViewAs(CharacterFixtureContent.EmbeddedProgramBundle("le-mi-heng")
            .Programs["le:sirui"].ViewAs.Where(rule => rule.EqualNameLengthUse).ToArray());
        foreach (var program in new[] { rank, name })
            if (!new SkillProgramDependencies([Definition(program)]).RequiresFact(ProgramTrackedFact.NativeActionAppearance))
                throw new InvalidOperationException("A view-as declaration must request native appearance without a character capability callback.");
        if (new SkillProgramDependencies([Definition(WithViewAs([]))]).RequiresFact(ProgramTrackedFact.NativeActionAppearance))
            throw new InvalidOperationException("Programs without an appearance consumer must retain omitted legacy appearance facts.");

        SkillProgram WithViewAs(IReadOnlyList<SkillProgramViewAs> viewAs) => new(template.Id, template.Revision,
            template.GameplayHash, template.RuntimeVersion, template.MinimumRulesVersion, [], viewAs, [], [], [], []);
        static ContentSkillDefinition Definition(SkillProgram program) => new(program.Id, "Facts", "Facts") { Program = program };
    }

    private static void ActualPhaseFactDemand(ContentRegistry withoutPhaseDemand)
    {
        const ProgramTrackedFact phase = ProgramTrackedFact.ActualDiscardRecoveryPhase, end = ProgramTrackedFact.ActualPhaseEnd;
        var trigger = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ChooseLishiPunishments).FactRequirements;
        var activation = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveMouHuCheErKongwu).FactRequirements;
        Check((trigger.Triggered & end) != 0 && (trigger.Activated & end) == 0 &&
            (activation.Activated & end) != 0 && (activation.Triggered & end) == 0,
            "Phase-end operation demand must preserve trigger versus activation admission.");
        Check((ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.InitializeMouSimaShiSanshi).FactRequirements.Triggered & end) == 0 &&
            (ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveMouSimaShiChenlve).FactRequirements.Activated & end) != 0 &&
            (ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.RemoveMouSimaShiChenlve).FactRequirements.Triggered & end) != 0,
            "Only Sima Shi's real issued phase-end consumers require ends; initialization is not an end consumer.");

        var phaseEnd = Program("""{"triggers":[{"id":"end","window":"actualPhaseEnded","subject":"owner","optional":false,"effects":[{"op":"draw","target":"owner","amount":1}]}]}""");
        Check(Requires(phaseEnd, end) && Requires(phaseEnd, phase),
            "A pure phase-end window declares end facts and closes over phase identity, without a character operation.");
        var phaseStart = Program("""{"activations":[{"id":"state","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"otherLiving","usesPerTurn":null,"effects":[{"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["fixture:optional-facts"]},"until":[{"event":"phaseStarted","participant":{"kind":"owner"},"phase":"play"}]}]}]}""");
        Check(Requires(phaseStart, phase) && !Requires(phaseStart, end), "A phase-start lifetime needs identity without manufacturing end demand.");
        var declaration = JsonNode.Parse("""{"skillStates":[{"target":"owner","action":"suppress","on":{"event":"turnStarted","participant":{"kind":"owner"},"timing":"before"},"match":{"skillIds":["fixture:optional-facts"]},"until":[{"event":"turnEnded","participant":{"kind":"owner"},"timing":"after"}]}]}""")!;
        var turnOnly = Program(declaration.ToJsonString());
        Check(!Requires(turnOnly, phase) && !Requires(turnOnly, end), "A turn declaration does not request unrelated actual phases.");
        declaration["skillStates"]![0]!["until"]!.AsArray().Add(JsonNode.Parse("""{"event":"phaseEnded","participant":{"kind":"owner"},"phase":"play"}"""));
        Check(Requires(Program(declaration.ToJsonString()), end), "A legal event declaration's additional phase-end boundary participates in catalog demand.");
        var passive = new SkillProgramDependencies([new ContentSkillDefinition("ol:liangzhu", "Passive", "Passive")]);
        Check(passive.RequiresFact(phase) && !passive.RequiresFact(end), "A passive definition requests phase identity without an instruction or an end consumer.");

        string[] lifetimeConsumers =
        [
            """{"op":"skillState","target":"owner","action":"suppress","match":{"skillIds":["fixture:optional-facts"]}}""",
            """{"op":"grantTurnCardActionProhibition","target":"owner","cardKinds":["slash"],"actionTypes":["use"]}""",
            """{"op":"applyResponseRelation","target":"owner","relationId":"fixture:response","match":"any","captureKinds":["nativeUse"],"forbid":true,"until":[{"event":"turnEnded","participant":{"kind":"owner"}}]}""",
            """{"op":"grantDirectedTurnCardPolicy","target":"owner","actorRef":{"kind":"owner"},"targetRef":{"kind":"owner"},"effects":["ignoreDistance"]}""",
            """{"op":"grantDirectedTurnCardPolicy","target":"owner","actorRef":{"kind":"owner"},"targetRef":{"kind":"owner"},"effects":["inAttackRange"]}""",
            """{"op":"grantHandLimitExemption","target":"owner","relationId":"fixture:hand","handLimitMatch":{"cardKinds":["slash"]}}"""
        ];
        foreach (var fields in lifetimeConsumers)
        {
            var effect = JsonNode.Parse(fields)!.AsObject();
            var unscoped = WithEffect(effect);
            Check(!Requires(unscoped, phase) && !Requires(unscoped, end), "A rule without a phase lifetime does not capture unrelated phase facts.");
            effect["until"] = JsonNode.Parse("""[{"event":"phaseEnded","participant":{"kind":"owner"},"phase":"play"}]""");
            var scoped = WithEffect(effect);
            Check(Requires(scoped, end) && Requires(scoped, phase),
                $"{effect["op"]} must request phase identity and end facts for its phase-end lifetime.");
        }
        (SkillStateBoundarySpec Boundary, ProgramTrackedFact Expected)[] boundaryFacts =
        [
            (new(SkillStateBoundaryEvent.PhaseStarted, SkillStateSubject.Owner, Phase: ActualDiscardRecoveryPhaseKind.Play), phase),
            (new(SkillStateBoundaryEvent.PhaseEnded, SkillStateSubject.Owner, Phase: ActualDiscardRecoveryPhaseKind.Play), end),
            (new(SkillStateBoundaryEvent.RoundAdvanced, null), ProgramTrackedFact.ActualRound),
            (new(SkillStateBoundaryEvent.ActualUse, SkillStateSubject.Owner), ProgramTrackedFact.ActualCardUseHistory),
            (new(SkillStateBoundaryEvent.ActualTurnReturned, SkillStateSubject.TurnOwner), ProgramTrackedFact.ActualTurnReturn),
            (new(SkillStateBoundaryEvent.DyingStarted, null), ProgramTrackedFact.None),
            (new(SkillStateBoundaryEvent.DyingEnded, null), ProgramTrackedFact.None)
        ];
        foreach (var (boundary, expected) in boundaryFacts)
        {
            var requirements = ProgramRuleLifetimeFacts.ForBoundaries([boundary]);
            Check(requirements == new ProgramFactRequirements(expected, expected),
                "Lifetime fact mapping is independent of the consumer; unconditional dying boundaries request no optional history.");
        }
        var openHand = JsonNode.Parse(lifetimeConsumers[^1])!.AsObject();
        openHand["expiry"] = "actualTurnOpen";
        openHand["turnRequirements"] = new JsonArray("noTurnReturned");
        Check(Requires(WithEffect(openHand), ProgramTrackedFact.ActualTurnReturn),
            "An explicit no-return hand relation declares real turn-return demand without a fabricated Until boundary.");
        Check((ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveZhaohuoFirstVictimGift).FactRequirements.Triggered & ProgramTrackedFact.ActualTurnReturn) != 0 &&
            (ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveMouHuangYueyingJizhi).FactRequirements.Triggered & ProgramTrackedFact.ActualTurnReturn) != 0,
            "Native issued open-turn relations declare their real return reader at their own capability definition.");

        var plainMode = CardGame.Modes.Standard.StandardModeRuleProfiles.Create(withoutPhaseDemand.Modes["identity:standard-5"], new GameOptions());
        var closed = new MatchNativeFactDemand(end);
        Check(closed.RequiresFact(phase) && closed.RequiresFact(end) && !closed.RequiresFact(ProgramTrackedFact.NativeActionAppearance),
            "End-demand closure adds only its real identity dependency.");
        try { _ = new MatchNativeFactDemand((ProgramTrackedFact)int.MinValue); throw new InvalidOperationException("Unknown native fact bits were accepted."); }
        catch (ArgumentOutOfRangeException) { }
        try
        {
            _ = new ModeRuleSet(plainMode.Opening, plainMode.Death, plainMode.Cards, false, false, false, false,
                runtimeRequirements: new(RequiredFacts: (ProgramTrackedFact)int.MinValue));
            throw new InvalidOperationException("A mode profile accepted unknown native fact bits.");
        }
        catch (ArgumentException) { }

        static bool Requires(SkillProgram program, ProgramTrackedFact fact) =>
            new SkillProgramDependencies([new ContentSkillDefinition(program.Id, "Facts", "Facts") { Program = program }]).RequiresFact(fact);
        static SkillProgram WithEffect(JsonObject effect)
        {
            var fields = JsonNode.Parse("""{"activations":[{"id":"rule","minCards":0,"maxCards":0,"minTargets":0,"maxTargets":0,"targetKind":"otherLiving","usesPerTurn":null,"effects":[]}]}""")!.AsObject();
            fields["activations"]![0]!["effects"]!.AsArray().Add(effect.DeepClone());
            return Program(fields.ToJsonString());
        }
        static SkillProgram Program(string fields)
        {
            var skill = JsonNode.Parse(fields)!.AsObject();
            skill["id"] = "fixture:optional-facts"; skill["revision"] = 1;
            var rules = new JsonObject { ["schemaVersion"] = SkillProgramCatalog.RulesSchemaVersion, ["skills"] = new JsonArray(skill) };
            var presentation = JsonSerializer.Serialize(new { schemaVersion = SkillProgramCatalog.PresentationSchemaVersion,
                skills = new Dictionary<string, object> { ["fixture:optional-facts"] = new { name = "Facts", description = "Facts" } } });
            return SkillProgramCatalog.Load(rules.ToJsonString(), presentation).Programs["fixture:optional-facts"];
        }
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }

    private static void NativeDrawFactDemand()
    {
        const ProgramTrackedFact draw = ProgramTrackedFact.NativeDrawInvocation, phase = ProgramTrackedFact.ActualDiscardRecoveryPhase;
        var triggered = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.DiscardHellOutsideDrawGain).FactRequirements;
        var activated = ProgramOperationCatalog.Default.Resolve(SkillProgramEffectOp.ResolveWenrenSequentialDraw).FactRequirements;
        Check((triggered.Triggered & draw) != 0 && (triggered.Activated & draw) == 0 &&
            (triggered.Triggered & phase) == 0 && (activated.Activated & draw) != 0 && (activated.Triggered & draw) == 0,
            "Native draw descriptors retain trigger/activation demand; pure invoice demand does not invent phase identity.");
        var passive = new SkillProgramDependencies([new ContentSkillDefinition("mou-ol:yangwei", "Passive", "Passive")]);
        Check(passive.RequiresFact(draw) && passive.RequiresFact(phase), "Yangwei retains its independent passive draw and phase requirements.");
        var trait = CharacterFixtureContent.EmbeddedProgramBundle("shanhe-current-jinnangji").Programs.Values.Single();
        Check(Dependencies(trait).RequiresFact(draw) && Dependencies(trait).RequiresFact(phase),
            "The actual draw-phase hand-limit trait requests both its native invoices and existing phase identity.");
        var ordinal = CharacterFixtureContent.EmbeddedProgramBundle("shanhe-current-duoduo-yishan").Programs.Values.First();
        Check(Dependencies(ordinal).RequiresFact(draw) && !Dependencies(ordinal).RequiresFact(phase),
            "A native draw ordinal condition requests invoices without requiring actual phase identity.");
        var acquisition = new MatchNativeFactDemand(ProgramTrackedFact.HandGainOccurrence);
        Check(acquisition.RequiresFact(draw) && !acquisition.RequiresFact(phase) &&
            !acquisition.RequiresFact(ProgramTrackedFact.MovementTiming),
            "Whole acquisitions require real draw invoices for grouping, without manufacturing phase identity or movement timing.");
        var pure = new MatchNativeFactDemand(draw);
        Check(pure.RequiresFact(draw) && !pure.RequiresFact(phase) && !pure.RequiresFact(ProgramTrackedFact.ActualPhaseEnd),
            "Native draw demand has no phase-end or phase-identity closure.");
        static SkillProgramDependencies Dependencies(SkillProgram program) =>
            new([new ContentSkillDefinition(program.Id, "Facts", "Facts") { Program = program }]);
        static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }

    private sealed class FactsPackage(SkillProgram program) : IGameContentPackage
    {
        public PackageManifest Manifest { get; } = new("optional-facts-test", new Version(1, 0, 0));
        public void Register(IContentRegistryBuilder builder) => builder.AddSkill(new ContentSkillDefinition(
            program.Id, "Facts", "Facts") { Program = program, ExecutionForms = SkillExecutionForm.Trigger });
    }

    private static void Reject(JsonNode rules, string presentation, string expected)
    {
        try { SkillProgramCatalog.Load(rules.ToJsonString(), presentation); }
        catch (InvalidOperationException error) when (error.Message.Contains(expected, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"Invalid composition was accepted instead of rejecting: {expected}");
    }

    private static (string Rules, string Presentation) Read(string bundle)
    {
        var assembly = typeof(StandardContentPackage).Assembly;
        string Text(string suffix)
        {
            using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
                .Single(name => name.EndsWith(bundle + suffix, StringComparison.Ordinal)))!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        return (SkillProgramTestJson.VersionedEmbeddedRules(Text(".rules.json")), Text(".presentation.json"));
    }
}
