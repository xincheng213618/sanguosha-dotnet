using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record DiscussionOpinion(int Seat, int CardId, Suit Suit, int Votes)
{
    internal bool? Red => Suit switch
    {
        Suit.Diamond or Suit.Heart => true,
        Suit.Club or Suit.Spade => false,
        _ => null
    };
}

internal sealed record DiscussionBallot(IReadOnlyList<int> Participants, IReadOnlyList<DiscussionOpinion> Opinions)
{
    internal bool Complete => Opinions.Count == Participants.Count;
    internal int CurrentSeat => Participants[Opinions.Count];

    internal bool? Result
    {
        get
        {
            if (!Complete) throw new InvalidOperationException("Private opinions have no result until all participants commit.");
            var difference = Opinions.Sum(o => o.Red switch { true => o.Votes, false => -o.Votes, _ => 0 });
            return difference == 0 ? null : difference > 0;
        }
    }
}

// Callers retain the ballot on their original frame. Only the active seat sees
// the candidate cards. A second vote never introduces a second physical card.
internal interface IHandDiscussion : IProgramRuntimeOperations
{
    DiscussionBallot Start(int firstSeat, IEnumerable<int> seats);
    IReadOnlyList<Card> Choices(DiscussionBallot ballot);
    DiscussionBallot Commit(DiscussionBallot ballot, int seat, int cardId);
    void Reveal(ProgramSkillFrame owner, DiscussionBallot ballot);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class HandDiscussion(IMatchParticipantStateAccess players, ICardZoneQueries zones,
    CoreGameEngineTableOrderEntries table, CoreNativeCardAppearanceEntries appearance,
    CoreGameEngineRuleQueriesEntries rules, IProgramCardSnapshotQueries snapshots, IProgramRuntimeEvents events)
    : IHandDiscussion
{
    public DiscussionBallot Start(int firstSeat, IEnumerable<int> seats)
    {
        var participants = seats.Distinct().Where(seat =>
            players.At(seat).IsAlive && zones.Count(CardLocation.Hand(seat)) > 0)
            .OrderBy(seat => table.RelativeTableOrder(firstSeat, seat)).ToArray();
        return new(Array.AsReadOnly(participants), []);
    }

    public IReadOnlyList<Card> Choices(DiscussionBallot ballot) =>
        !ballot.Complete && players.At(ballot.CurrentSeat).IsAlive
            ? zones.CardsAt(CardLocation.Hand(ballot.CurrentSeat)) : [];

    public DiscussionBallot Commit(DiscussionBallot ballot, int seat, int cardId)
    {
        if (ballot.Complete || ballot.CurrentSeat != seat ||
            Choices(ballot).SingleOrDefault(card => card.Id == cardId) is not { } selected)
            throw new InvalidOperationException("A discussion requires the next participant's own hand card.");
        var player = players.At(seat);
        var suit = appearance.EffectiveSuit(player, selected);
        var votes = CoreGameEngineRuleQueriesRuntime.ConvertRuleValue(RuleQueryService.Evaluate(
            SkillRuleQuery.DiscussionVotes, new RuleQueryBounds(1, int.MaxValue),
            [new RuleQueryBaseTerm("discussion:one-vote", 1)],
            rules.CollectNumericRuleContributions(player, SkillRuleQuery.DiscussionVotes)));
        var opinion = new DiscussionOpinion(seat, cardId, suit, votes);
        return ballot with { Opinions = Array.AsReadOnly<DiscussionOpinion>([.. ballot.Opinions, opinion]) };
    }

    public void Reveal(ProgramSkillFrame owner, DiscussionBallot ballot)
    {
        if (!ballot.Complete || ballot.Participants.Count == 0 ||
            !ballot.Participants.SequenceEqual(ballot.Opinions.Select(opinion => opinion.Seat)))
            throw new InvalidOperationException("Only a complete discussion can reveal its cards.");
        var cards = ballot.Opinions.Select(opinion =>
        {
            var card = zones.CardsAt(CardLocation.Hand(opinion.Seat)).Single(c => c.Id == opinion.CardId);
            return snapshots.Snapshot(card) with { Suit = opinion.Suit };
        }).ToArray();
        events.AdvanceFact(new ProgramCardsRevealedEvent(owner.Id, owner.SkillId, owner.TriggerId ?? owner.ActivationId,
            owner.OwnerSeat, "discussion", Array.AsReadOnly(cards)));
    }
}
