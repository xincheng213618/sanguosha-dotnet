using CardGame.Core;
using static BianXiDunxiChecks;
using static BoundaryLiDianChecks;
using Phase = CardGame.Core.ActualDiscardRecoveryPhaseKind;

internal static partial class OlHuangfuSongChecks
{
    internal static void YanjingPhases()
    {
        Phase[] phases = [Phase.Preparation, Phase.Judgment, Phase.Draw, Phase.Play, Phase.Discard, Phase.Ending];
        for (var x = 1; x <= phases.Length; x++)
        {
            var (game, registry) = Opening(Stock(), hand: 1, draw: 2, targetHp: x + 1);
            if (x == 1)
            {
                Require(registry.Generals[Hero] is { BaseHp: 4, Gender: GeneralGender.Male, FactionId: "qun" } hero &&
                    hero.SkillIds.Order().SequenceEqual(new[] { Yanjing, Fenyue }.Order()) &&
                    registry.Skills[Fenyue].Tags.HasFlag(SkillTag.Conversion),
                    "OL Huangfu Song has Yanjing and conversion skill Fenyue.");
                var skipped = Cold(game, registry);
                Skip(skipped);
                AtPlay(skipped, 0);
                EndToNext(skipped, 0);
                AtPlay(skipped, 1);
                Require(View(skipped, 1).Hp == 2 && !Facts<ActualPhaseSkippedEvent>(skipped).Any() &&
                    Hand(skipped, 0).Length == 3 && Hand(skipped, 1).Length == 3,
                    "Declining neither injures the target nor skips phases on either turn.");
                ReplayAll(skipped, registry);
            }
            Activate(game);
            var targets = Next(game);
            Require(targets is { PlayerSeat: 0, IsPrivate: true, SkillPrompt.SkillId: Yanjing } &&
                targets.Choices.All(c => c.Parameters["program-action"] == "yanjing-target") &&
                targets.Choices.Select(c => c.Targets.Single()).Order().SequenceEqual([1, 2, 3]) &&
                Enumerable.Range(1, 3).All(s => game.CreateSnapshot(s).PendingDecision is null),
                "Only Huangfu Song can select one other living player.");
            game = Cold(game, registry);
            Choose(game, "yanjing-target", c => c.Targets.SequenceEqual([1]));
            if (x < 3)
            {
                AtPlay(game, 0);
                EndToNext(game, 0);
            }
            Require(Next(game) is { PlayerSeat: 0, SkillPrompt.SkillId: Fenyue } && View(game, 1).Hp == x &&
                Facts<DamageAppliedEvent>(game).Single() is { SourceSeat: 0, TargetSeat: 1, Amount: 1,
                    Nature: DamageNature.Fire, SourceLess: false } damage && damage.RemainingHp == x &&
                Hand(game, 0).Length == (x == 1 ? 3 : 1),
                $"The one fire damage leaves X={x}. Only X=1 retains the current Draw.");
            game = Cold(game, registry);
            Skip(game);
            if (x != 4)
            {
                AtPlay(game, 1);
                Require(Hand(game, 1).Length == (x == 3 ? 1 : 3), "Only the third natural phase is Draw.");
                EndToNext(game, 1);
            }
            AtPlay(game, 2);
            var skips = Facts<ActualPhaseSkippedEvent>(game).ToArray();
            Require(skips.All(s => !s.IsExtra && s.ActualTurnOwnerSeat == s.ActorSeat) &&
                skips.Where(s => s is { TurnNumber: 1, ActorSeat: 0 }).Select(s => s.Kind).SequenceEqual(phases.Skip(1).Take(x)) &&
                skips.Where(s => s is { TurnNumber: 2, ActorSeat: 1 }).Select(s => s.Kind).SequenceEqual([phases[x - 1]]) &&
                skips.Length == Math.Min(x, 5) + 1 && Hand(game, 2).Length == 3,
                $"X={x} skips only the remaining phases of this turn and {phases[x - 1]} of the target's next turn.");
            ReplayAll(game, registry);
        }
    }
}
