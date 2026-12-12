using System.Collections.Frozen;
using System.Reflection;

namespace CardGame.Core;

internal readonly record struct AssignedDraw(int Seat, int Count);
internal readonly record struct EndingDrawParticipant(int Seat, int LossCount, bool ReceivedDamage);

// Stateless rules calculate one amount per living seat. The original ending
// candidate owns the entire ordered result before the first child can run.
internal interface IEndingDrawRule
{
    string SkillId { get; }
    string TriggerId { get; }
    int Count(int ownerSeat, EndingDrawParticipant participant);
}

internal static class EndingDrawRules
{
    private static readonly FrozenDictionary<(string, string), IEndingDrawRule> Rules =
        typeof(IEndingDrawRule).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface && typeof(IEndingDrawRule).IsAssignableFrom(t))
            .Select(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length == 0
                ? (IEndingDrawRule)Activator.CreateInstance(t, nonPublic: true)!
                : throw new InvalidOperationException($"Ending draw rule {t.Name} cannot retain instance state."))
            .ToDictionary(rule => (rule.SkillId, rule.TriggerId)).ToFrozenDictionary();

    internal static IEndingDrawRule? Find(string skill, string trigger) => Rules.GetValueOrDefault((skill, trigger));
}

public sealed partial class SkillProgramTrigger
{
    internal IEndingDrawRule? EndingDrawRule { get; init; }
}

internal sealed partial class ProgramPhaseBoundaryRuntime
{
    private IReadOnlyList<AssignedDraw> AssignEndingDraws(IEndingDrawRule rule, int owner) =>
        Array.AsReadOnly(participants.Players.Where(p => p.IsAlive)
            .OrderBy(p => facts.RelativeTableOrder(owner, p.Seat))
            .Select(p => new AssignedDraw(p.Seat, rule.Count(owner,
                new(p.Seat, losses.Count(p.Seat), damageRecipients.HasReceivedDamage(p.Seat)))))
            .Where(draw => draw.Count > 0).ToArray());
}
