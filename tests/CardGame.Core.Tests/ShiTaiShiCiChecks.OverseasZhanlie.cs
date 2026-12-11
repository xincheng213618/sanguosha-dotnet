using CardGame.Content.Standard;
using CardGame.Core;

internal static partial class ShiTaiShiCiChecks
{
    private const string ZhanlieRewardReason = "skill-program.mobile:shi-zhanlie.reward";

    public static void OverseasZhanlieOptionBudgetsAndNativeRewardsCold()
    {
        var classic = StandardContentRegistry.CreateWithClassicGenerals();
        var pool = classic.Modes["identity:classic-8"].GeneralSelectionPoolIds!;
        if (!pool.Contains(Hero) || !pool.Contains(Overseas) ||
            classic.Generals[Overseas] is not { CharacterId: "character:tai-shi-ci", FactionId: "wu", BaseHp: 4 } edition ||
            !edition.SkillIds.SequenceEqual([OverseasHanzhan, OverseasZhanlie, OverseasZhenfeng]))
            throw new InvalidOperationException("Classic selection offers both Shi Tai Shi Ci editions with their own three skill definitions.");

        foreach (var (general, skill, limit, reward) in new[] { (Hero, Zhanlie, 1, 2), (Overseas, OverseasZhanlie, 2, 3) })
        {
            var scene = Scene.Start("zhanlie-options-" + limit, general: general, rangeBonus: 3, fourStartingSlashes: true,
                responseGatePeers: general == Overseas);
            scene.Play();

            for (var count = 0; count < 4; count++)
            {
                scene.Slash(1);
                scene.Play();
            }
            var turn = scene.G.State.TurnNumber;
            scene.Need(scene.E<ShiTzRangeRecordedEvent>().Single(entry => entry.TurnNumber == turn).Range == 4 &&
                scene.E<ShiTzLieGainedEvent>().Count(entry => entry.TurnNumber == turn) == 4 &&
                RuleState(scene, skill, "zhanlie-lies").Used == 4 && RuleState(scene, skill, "zhanlie-y").Used == limit,
                "Four physical Slashes enter the discard pile and expose each edition's corresponding option budget.");

            scene.End();
            scene.Reach(() => scene.P?.SkillPrompt?.SkillId == skill && HasBranch(scene, "option"));
            if (general == Overseas)
            {
                CheckOverseasZhanlieWithNoOptions(scene.Fork(), turn);
                CheckOverseasZhanlieResponseGate(scene.Fork(), turn);
            }
            scene.Cold();
            scene.Answer(choice => Branch(choice) == "option" && choice.Parameters.GetValueOrDefault("option") == "reward-draw");
            scene.Need(HasBranch(scene, "option") == (limit == 2) && HasBranch(scene, "done"),
                "The domestic division by three stops after one enhancement and the overseas division by two leaves one more.");
            if (limit == 2)
                scene.Answer(choice => Branch(choice) == "option" && choice.Parameters.GetValueOrDefault("option") == "extra-damage");
            scene.Need(!HasBranch(scene, "option"), "The stage accepts no further option after reaching its own budget.");
            scene.Cold();
            FinishZhanlie(scene, turn);

            var use = scene.E<CardUseDeclaredEvent>().Single(entry => entry is { SourceSeat: 0, CardId: 0, CardKind: CardKind.Slash });
            var finished = scene.G.Events.Single(entry => entry.Payload is CardUseFinishedEvent fact && fact.ResolutionId == use.ResolutionId);
            var rewardMoves = scene.G.Events.Where(entry => entry.Payload is CardMovedEvent { From: var from, To: var to, Reason.Value: ZhanlieRewardReason } &&
                from == CardLocation.DrawPile && to == CardLocation.Hand(0)).ToArray();
            scene.Need(scene.E<ShiTzSlashIssuedEvent>().Single().Source.SkillId == skill &&
                scene.E<DamageAppliedEvent>().Single(entry => entry.SourceCardUseResolutionId == use.ResolutionId).Amount == limit &&
                rewardMoves.Length == reward && rewardMoves.All(entry => entry.Sequence > finished.Sequence),
                "The selected edition uses its actual virtual Slash, then pays its exact physical two-card or three-card reward after the use finishes.");
            if (general == Overseas)
                scene.Need(RuleState(scene, skill, "zhanlie-lies").Used == 0,
                    "The overseas activation has spent all four marks.");
            scene.Cold();
            scene.Replay();
        }

        CheckOverseasZhenfengAndRally();
    }

    private static void CheckOverseasZhanlieWithNoOptions(Scene scene, int turn)
    {
        FinishZhanlie(scene, turn);
        var issued = scene.E<ShiTzSlashIssuedEvent>().Single();
        scene.Need(issued is { Source.SkillId: OverseasZhanlie, Options: 0 } &&
            scene.E<CardUseFinishedEvent>().Count(entry => entry is { CardId: 0, CardKind: CardKind.Slash }) == 1 &&
            !scene.E<CardMovedEvent>().Any(entry => entry.Reason.Value == ZhanlieRewardReason) &&
            RuleState(scene, OverseasZhanlie, "zhanlie-lies").Used == 0,
            "Overseas Zhanlie can spend its marks for a plain Slash even when two enhancements were available.");
        scene.Replay();
    }

    private static void CheckOverseasZhanlieResponseGate(Scene scene, int turn)
    {
        var equipment = scene.G.CardMovements.Single(move => move.To == CardLocation.Equipment(1) && move.CardKind == CardKind.Crossbow);
        scene.Need(scene.V(1).HandCount == 0 && scene.V(2).HandCount == 0,
            "The first target can pay only with equipment while the second has no card to pay.");
        scene.Answer(choice => Branch(choice) == "option" && choice.Parameters.GetValueOrDefault("option") == "extra-target");
        scene.Answer(choice => Branch(choice) == "option" && choice.Parameters.GetValueOrDefault("option") == "respond-cost");
        scene.Answer(choice => Branch(choice) == "done");
        scene.Answer(choice => Branch(choice) == "pick" && choice.Targets.SequenceEqual([1]));
        scene.Answer(choice => Branch(choice) == "pick" && choice.Targets.SequenceEqual([2]));
        scene.Cold();
        scene.Answer(choice => Branch(choice) == "slash");
        scene.Reach(() => scene.E<ShiTzRangeRecordedEvent>().Any(entry => entry.TurnNumber > turn));

        var use = scene.E<CardUseDeclaredEvent>().Single(entry => entry is { SourceSeat: 0, CardId: 0, CardKind: CardKind.Slash });
        var gates = scene.E<ShiTzRespondGatePaidEvent>().OrderBy(entry => entry.TargetSeat).ToArray();
        scene.Need(scene.E<TargetsConfirmedEvent>().Any(entry => entry.ResolutionId == use.ResolutionId &&
                entry.TargetSeats.Order().SequenceEqual([1, 2])) &&
            scene.E<CardUseFinishedEvent>().Count(entry => entry is { CardId: 0, CardKind: CardKind.Slash } && entry.ResolutionId == use.ResolutionId) == 1 &&
            gates is [{ TargetSeat: 1, Paid: true }, { TargetSeat: 2, Paid: false }] &&
            gates.All(entry => entry.AttackResolutionId == use.ResolutionId) &&
            scene.G.CardMovements.Count(move => move.CardId == equipment.CardId && move.From == CardLocation.Equipment(1) &&
                move.To == CardLocation.DiscardPile && move.Reason.Value == "skill-program.mobile:shi-zhanlie.gate") == 1 &&
            scene.E<DamageAppliedEvent>().Where(entry => entry.SourceCardUseResolutionId == use.ResolutionId && entry.Amount == 1)
                .Select(entry => entry.TargetSeat).Order().SequenceEqual([1, 2]),
            "One native Slash confirms and hits both targets, identifies each gate on that use, accepts one equipment payment and still hits an unable target.");
        scene.Replay();
    }

    private static void FinishZhanlie(Scene scene, int turn)
    {
        scene.Answer(choice => Branch(choice) == "done");
        scene.Answer(choice => Branch(choice) == "pick" && choice.Targets.SequenceEqual([1]));
        scene.Cold();
        scene.Answer(choice => Branch(choice) == "slash");
        scene.Reach(() => scene.E<ShiTzRangeRecordedEvent>().Any(entry => entry.TurnNumber > turn));
    }

    private static void CheckOverseasZhenfengAndRally()
    {
        var scene = Scene.Start("overseas-zhenfeng-rally", general: Overseas);
        scene.Play();
        var result = scene.G.Submit(new UseProgramSkillCommand(0, OverseasZhenfeng, "spearhead", [], [], scene.G.Revision, scene.P!.PromptId));
        scene.Need(result.Accepted, result.Error?.Message ?? "The overseas Zhenfeng activation must be accepted.");
        scene.Reach(() => scene.P?.SkillPrompt?.SkillId == OverseasZhenfeng && HasBranch(scene, "modify"));
        scene.Answer(choice => Branch(choice) == "modify");
        scene.Answer(choice => Branch(choice) == "fix-hanzhan-hp");
        scene.Cold();
        scene.Answer(choice => Branch(choice) == "fix-zhanlie-lost");
        scene.Play();
        var fixes = scene.E<ShiTzZhenfengFixedEvent>();
        scene.Need(fixes.Any(entry => entry is { Kind: "hp", Value: 4 }) &&
            fixes.Any(entry => entry is { Kind: "lost", Value: 0 }), "Overseas Zhenfeng completes two independently chosen fixes.");

        var turn = scene.G.State.TurnNumber;
        for (var remaining = scene.V(0).Hand.Count; remaining > 0; remaining--)
        {
            scene.Slash(1);
            scene.Play();
        }
        scene.Need(scene.V(0).Hand.Count == 0, "The native rally test begins with an empty owner hand.");
        result = scene.G.Submit(new UseProgramSkillCommand(0, OverseasHanzhan, "rally", [], [1], scene.G.Revision, scene.P!.PromptId));
        scene.Need(result.Accepted, result.Error?.Message ?? "The overseas Hanzhan activation must be accepted.");
        scene.Play();
        var rallies = scene.E<ShiTzHanzhanRallyDrawnEvent>();
        var duel = scene.E<CardUseDeclaredEvent>().Single(entry => entry is { SourceSeat: 0, CardId: 0, CardKind: CardKind.Duel });
        scene.Need(scene.E<ShiTzHanzhanStartedEvent>().Single().CounterpartSeat == 1 &&
            rallies is [{ Seat: 0, Requested: 3, ActualCount: 3 }] &&
            scene.E<TargetsConfirmedEvent>().Any(entry => entry.ResolutionId == duel.ResolutionId && entry.TargetSeats.SequenceEqual([1])) &&
            scene.E<CardUseFinishedEvent>().Count(entry => entry is { CardId: 0, CardKind: CardKind.Duel } && entry.ResolutionId == duel.ResolutionId) == 1,
            "Hanzhan draws at most three cards, then declares and completes one native virtual Duel against the exact selected counterpart.");

        scene.End();
        scene.Reach(() => scene.P?.SkillPrompt?.SkillId == OverseasZhanlie &&
            scene.P.Choices.Any(choice => choice.Parameters.GetValueOrDefault("program-action") == "skip"));
        scene.Answer(choice => choice.Parameters.GetValueOrDefault("program-action") == "skip");
        scene.Reach(() => scene.E<ShiTzRangeRecordedEvent>().Any(entry => entry.TurnNumber > turn));
        scene.Need(scene.E<ShiTzRangeRecordedEvent>().First(entry => entry.TurnNumber > turn) is { Range: 0, FixedValue: 0 },
            "The next Zhanlie range records its own lost-health value of zero rather than Hanzhan's value.");
        scene.Replay();
    }

    private static ProgramPublicRuleStateSnapshot RuleState(Scene scene, string skill, string state) =>
        scene.V(0).SkillRuntimeStates!.Single(entry => entry.SkillId == skill).PublicRuleStates!.Single(entry => entry.StateId == state);

    private static bool HasBranch(Scene scene, string branch) => scene.P?.Choices.Any(choice => Branch(choice) == branch) == true;
    private static string? Branch(PromptChoice choice) => choice.Parameters.GetValueOrDefault("branch");
}
