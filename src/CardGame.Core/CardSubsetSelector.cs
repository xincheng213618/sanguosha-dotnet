namespace CardGame.Core;

/// <summary>Only the physical identity, rank, and suit needed by a subset constraint.</summary>
public readonly record struct CardSubsetCandidate(int CardId, int Rank, Suit Suit);

public sealed record CardSubsetConstraint(
    int MinimumCards, int MaximumCards, int MaximumRankSum, bool AtMostOnePerSuit = false)
{
    internal bool IsSingleCard => MinimumCards == 1 && MaximumCards == 1 && !AtMostOnePerSuit;
}

/// <summary>The mask identifies a choice in the frozen, ordered candidate list.</summary>
public sealed record CardSubsetOption(int SelectionMask, IReadOnlyList<int> CardIds, int RankSum);

/// <summary>
/// Pure, bounded subset calculation. It neither reads game state nor creates a
/// prompt. No options means the constraint cannot be satisfied; the host owns
/// cancellation and card cleanup. Larger selections need a constraint-based UI.
/// </summary>
public static class CardSubsetSelector
{
    public const int MaximumCandidateCount = 8;
    public const int MaximumOptionCount = 1 << MaximumCandidateCount;

    // Program single choices use a linear scan, so their source need not fit the mask budget.
    internal static void ValidateProgramDefinition(int maximumSourceCount, CardSubsetConstraint constraint) =>
        ValidateDefinition(maximumSourceCount, constraint, enumerateMasks: !constraint.IsSingleCard);

    internal static IEnumerable<(string Key, IReadOnlyList<int> CardIds, int RankSum)> ProgramOptions(
        IReadOnlyList<CardSubsetCandidate> candidates, CardSubsetConstraint constraint)
    {
        if (!constraint.IsSingleCard)
        {
            foreach (var option in Enumerate(candidates, constraint))
                yield return ($"mask-{option.SelectionMask}", option.CardIds, option.RankSum);
            yield break;
        }

        ValidateProgramDefinition(candidates.Count, constraint);
        var source = FreezeCandidates(candidates);
        for (var index = 0; index < source.Length; index++)
        {
            var card = source[index];
            if (card.Rank > constraint.MaximumRankSum) continue;
            // Preserve existing command records for small sets. A large set needs no bit mask.
            var key = source.Length <= MaximumCandidateCount ? $"mask-{1 << index}" : $"single-{index}";
            yield return (key, [card.CardId], card.Rank);
        }
    }

    public static void ValidateDefinition(int maximumSourceCount, CardSubsetConstraint constraint) =>
        ValidateDefinition(maximumSourceCount, constraint, enumerateMasks: true);

    private static void ValidateDefinition(int maximumSourceCount, CardSubsetConstraint constraint, bool enumerateMasks)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSourceCount);
        if (enumerateMasks && maximumSourceCount > MaximumCandidateCount)
            throw new ArgumentOutOfRangeException(nameof(maximumSourceCount), maximumSourceCount,
                $"Enumerated subset selection supports at most {MaximumCandidateCount} candidates.");
        if (constraint.MinimumCards < 0 || constraint.MaximumCards < constraint.MinimumCards)
            throw new ArgumentException("Card counts must satisfy 0 <= minimum <= maximum.", nameof(constraint));
        if (constraint.MaximumRankSum < 0)
            throw new ArgumentException("The maximum rank sum must be non-negative.", nameof(constraint));
    }

    private static CardSubsetCandidate[] FreezeCandidates(IReadOnlyList<CardSubsetCandidate> candidates)
    {
        var source = candidates.ToArray();
        if (source.Select(card => card.CardId).Distinct().Count() != source.Length)
            throw new ArgumentException("Physical card identities must be unique.", nameof(candidates));
        if (source.Any(card => card.Rank is < 1 or > 13))
            throw new ArgumentException("Card ranks must be between 1 and 13.", nameof(candidates));
        return source;
    }

    public static IReadOnlyList<CardSubsetOption> Enumerate(
        IReadOnlyList<CardSubsetCandidate> candidates,
        CardSubsetConstraint constraint)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ValidateDefinition(candidates.Count, constraint);
        var source = FreezeCandidates(candidates);
        var options = new List<CardSubsetOption>();
        for (var mask = 0; mask < 1 << source.Length; mask++)
        {
            var selected = new List<int>();
            var rankSum = 0;
            var suits = new HashSet<Suit>();
            var violatedSuitConstraint = false;
            for (var index = 0; index < source.Length; index++)
            {
                if ((mask & (1 << index)) == 0) continue;
                selected.Add(source[index].CardId);
                rankSum += source[index].Rank;
                if (constraint.AtMostOnePerSuit && !suits.Add(source[index].Suit))
                {
                    violatedSuitConstraint = true;
                    break;
                }
            }
            if (violatedSuitConstraint ||
                selected.Count < constraint.MinimumCards || selected.Count > constraint.MaximumCards ||
                rankSum > constraint.MaximumRankSum)
                continue;
            options.Add(new CardSubsetOption(mask, Array.AsReadOnly(selected.ToArray()), rankSum));
        }
        return Array.AsReadOnly(options.ToArray());
    }
}
