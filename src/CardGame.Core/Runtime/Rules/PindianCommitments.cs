using System.Collections.ObjectModel;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed record PaidPindianPrediction(CardConversionSource Source, IReadOnlyList<int> Seats,
    IReadOnlyList<int> DiscardedCards, int DrawPerWinner);

// Original selections can be placeholders for a paid replacement. Resume with
// the same selections but exclude the final physical materials from payments.
internal sealed record PindianCommitment(long WindowId, IReadOnlyList<int> Seats, IReadOnlyList<int> Selections,
    IReadOnlyList<int> CardIds, bool OpponentTop, PindianProcessingEntry? OpponentReservation,
    IReadOnlyList<PaidPindianPrediction> Paid, IReadOnlyList<int> Winners)
{
    internal PindianCommitment Compare(PindianResult result)
    {
        if (Paid.Count == 0 || result.SourceRank == result.OpponentRank) return this;
        var winner = result.SourceWon ? result.SourceSeat : result.OpponentSeat;
        return Winners.Contains(winner) ? this : this with { Winners = Array.AsReadOnly<int>([.. Winners, winner]) };
    }
}

public sealed partial record PindianFrame
{
    internal PindianCommitment? Commitment { get; init; }

    internal CardLocation OpponentPindianLocation(bool top) => !top ? CardLocation.Hand(OpponentSeat!.Value) :
        Commitment?.OpponentReservation is null ? CardLocation.DrawPile : CardLocation.Processing;
}

public sealed partial record ProgramSkillFrame
{
    internal PindianCommitment? PindianCommitment { get; init; }
}

internal interface IPindianCommitments : IProgramRuntimeOperations
{
    bool OpenPair(PindianFrame frame, int opponentCardId, bool opponentTop, int sourceMaterial, int opponentMaterial,
        CardLocation opponentFrom);
    bool OpenGroup(ProgramSkillFrame frame, IEnumerable<int> materials);
    bool IsPairWindow(PindianFrame frame);
    bool Reward(long programId, PindianCommitment? commitment);
    PindianCommitment Read(ProgramSkillFrame frame);
    void Add(ProgramSkillFrame frame, PaidPindianPrediction prediction);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PindianCommitments(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramWindowCandidateQueries candidates,
    IProgramContentQueries content, IProgramWindowCursors cursors, ICoreMatchOutcomeWinnerAccess outcome,
    CoreGameEngineTableOrderEntries table, CoreGameEnginePindianEntries pairs, CoreGameEnginePindianPoliciesEntries policies,
    CoreGameEngineSimultaneousPindianSelectionsEntries groups, CorePhysicalDrawFacadesEntries draw,
    IProgramChildWindows children) : IPindianCommitments
{
    private const SkillProgramTriggerWindow Window = SkillProgramTriggerWindow.PindianCommitted;
    private const ProgramLifecycleContinuation Return = ProgramLifecycleContinuation.ResumePindianCommitment;

    public bool OpenPair(PindianFrame frame, int opponentCardId, bool opponentTop, int sourceMaterial, int opponentMaterial,
        CardLocation opponentFrom) =>
        frame.Commitment is null && content.HasTriggerWindow(Window) &&
        Open(frame, [frame.SourceSeat, frame.OpponentSeat!.Value], [frame.SourceCardId!.Value, opponentCardId],
            [sourceMaterial, opponentMaterial], opponentTop, opponentFrom == CardLocation.DrawPile);

    public bool OpenGroup(ProgramSkillFrame frame, IEnumerable<int> materials) =>
        frame.PindianCommitment is null && content.HasTriggerWindow(Window) &&
        frame.SimultaneousPindian is { Revealed: false } group &&
        Open(frame, group.Cards.Select(c => c.Seat).ToArray(), group.Cards.Select(c => c.CardId).ToArray(),
            materials.ToArray(), false, false);

    private bool Open(ResolutionFrame parent, int[] seats, int[] selections, int[] cards, bool top, bool reserve)
    {
        var offered = new List<ProgramTriggerCandidate>();
        var facts = new Dictionary<int, SkillProgramTriggerFacts>();
        foreach (var player in participants.Players)
        {
            if (!player.IsAlive || candidates.Shard(player).GetInstanceTriggers(Window).Count == 0) continue;
            var current = candidates.Capture(player);
            var eligible = candidates.Eligible(player, Window, current);
            if (eligible.Count == 0) continue;
            offered.AddRange(eligible);
            facts.Add(player.Seat, current);
        }
        if (offered.Count == 0) return false;
        if (frames.Top?.Id != parent.Id || prompts.Current is not null || seats.Length < 2 ||
            seats.Distinct().Count() != seats.Length || cards.Length != seats.Length || selections.Length != seats.Length ||
            reserve && (!top || selections[1] != cards[1]) ||
            cards.Any(id => id <= 0) || cards.Distinct().Count() != cards.Length)
            throw new InvalidOperationException("A committed contest requires one private card per participant.");
        var ordered = offered.OrderByDescending(c => c.Priority)
            .ThenBy(c => table.RelativeTableOrder(seats[0], c.OwnerSeat))
            .ThenBy(c => c.SkillId, StringComparer.Ordinal).ThenBy(c => c.BindingId, StringComparer.Ordinal)
            .ThenBy(c => c.SkillInstanceId, StringComparer.Ordinal).ThenBy(c => c.OccurrenceIndex).ToArray();
        var window = new ProgramLifecycleTriggerWindowFrame(frames.NextId(), seats[0], Window,
            Array.AsReadOnly(ordered), Return, facts[ordered[0].OwnerSeat])
        {
            ParticipantFacts = new ReadOnlyDictionary<int, SkillProgramTriggerFacts>(facts)
        };
        var reservation = reserve ? policies.ReservePrivatePindianTop(cards[1]) : null;
        Set(parent, new(window.Id, Array.AsReadOnly(seats), Array.AsReadOnly(selections), Array.AsReadOnly(cards),
            top, reservation, [], []));
        frames.Push(window);
        frames.AdvanceTop<ProgramLifecycleTriggerWindowFrame>();
        return true;
    }

    private void Set(ResolutionFrame parent, PindianCommitment commitment) =>
        frames.Replace(parent.Id, parent switch
        {
            PindianFrame pair => pair with { Commitment = commitment },
            ProgramSkillFrame group => group with { PindianCommitment = commitment },
            _ => throw new InvalidOperationException("The commitment lost its native contest.")
        });

    private PindianCommitment? Match(ResolutionFrame? parent, ProgramLifecycleTriggerWindowFrame window)
    {
        if (window.Window != Window || window.Continuation != Return) return null;
        var commitment = parent switch
        {
            PindianFrame { Result: null, PindianStep: PindianStep.ChooseOpponentCard, Commitment: { } c } p
                when p.SourceSeat == c.Seats[0] && p.OpponentSeat == c.Seats[1] && p.SourceCardId == c.Selections[0] &&
                    (c.OpponentReservation is not { } entry || c.OpponentTop && entry.CardId == c.CardIds[1] &&
                        policies.HoldsPindianTop(p, entry)) => c,
            ProgramSkillFrame { PindianCommitment: { } c, SimultaneousPindian: { Revealed: false } group }
                when group.Cards.Select(card => card.Seat).SequenceEqual(c.Seats) &&
                    group.Cards.Select(card => card.CardId).SequenceEqual(c.Selections) => c,
            _ => null
        };
        return commitment?.WindowId == window.Id && window.OwnerSeat == commitment.Seats[0] ? commitment : null;
    }

    public bool IsPairWindow(PindianFrame frame) => frame.Commitment is not null &&
        frames.ChildOf(frame.Id) is ProgramLifecycleTriggerWindowFrame window && Match(frame, window) is not null;

    [ProgramTriggerProof(ProgramTriggerProofPhase.NativeWindow, 924400, Window)]
    internal bool CanRun(ProgramTriggerCandidate candidate, ProgramSkillWindowContext context) =>
        frames.Top is ProgramLifecycleTriggerWindowFrame window && window.Id == context.ParentFrameId &&
        Match(frames.ParentOf(window.Id), window) is not null && context.OwnerSeat == candidate.OwnerSeat &&
        window.CandidateIndex >= 0 && window.CandidateIndex < window.Candidates.Count &&
        window.Candidates[window.CandidateIndex] == candidate && outcome._winner == Winner.None &&
        participants.At(candidate.OwnerSeat).IsAlive;

    public PindianCommitment Read(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is { Window: Window } context &&
            frames.ParentOf(frame.Id) is ProgramLifecycleTriggerWindowFrame window &&
            context.ParentFrameId == window.Id && Match(frames.ParentOf(window.Id), window) is { } c)
            return c;
        throw new InvalidOperationException("A prediction lost the committed participants.");
    }

    public void Add(ProgramSkillFrame frame, PaidPindianPrediction prediction)
    {
        var c = Read(frame);
        if (prediction.Source.OwnerSeat != frame.OwnerSeat || prediction.Source.SkillId != frame.SkillId ||
            prediction.Seats.Count == 0 || prediction.Seats.Count != prediction.DiscardedCards.Count ||
            prediction.Seats.Distinct().Count() != prediction.Seats.Count || prediction.Seats.Except(c.Seats).Any() ||
            prediction.DiscardedCards.Intersect(c.CardIds).Any() || c.Paid.Any(p => p.Source == prediction.Source))
            throw new InvalidOperationException("A prediction must pay once for its exact participant set.");
        Set(frames.ParentOf(c.WindowId)!, c with { Paid = Array.AsReadOnly<PaidPindianPrediction>([.. c.Paid, prediction]) });
    }

    [ProgramWindowReturn(Window)]
    internal void ReturnProgram(ProgramSkillFrame frame, bool completed)
    {
        if (frames.Top is not ProgramLifecycleTriggerWindowFrame window || frame.WindowContext?.ParentFrameId != window.Id ||
            Match(frames.ParentOf(window.Id), window) is null || window.CandidateIndex >= window.Candidates.Count ||
            !RuntimeSkills.RuntimeRules_Core_DamageTargetMountObserver.MountObserverCandidateMatches(frame,
                window.Candidates[window.CandidateIndex]))
            throw new InvalidOperationException("A prediction returned to an unrelated contest.");
        cursors.AdvanceProgramLifecycleCursor(window);
        frames.AdvanceTop<ProgramLifecycleTriggerWindowFrame>();
    }

    [ProgramPipelineHook(ProgramPipelinePhase.LifecycleWindowCompleted, 924400)]
    internal bool ReturnWindow(ProgramLifecycleTriggerWindowFrame window)
    {
        if (window.Continuation != Return) return false;
        if (window.CandidateIndex != window.Candidates.Count || Match(frames.Top, window) is not { } c)
            throw new InvalidOperationException("The committed contest lost its original reveal return.");
        if (frames.Top is PindianFrame pair)
            pairs.RevealPindian(pair, c.Selections[1], c.OpponentTop);
        else
            groups.RevealSimultaneousCommittedGroup((ProgramSkillFrame)frames.Top!);
        return true;
    }

    public bool Reward(long programId, PindianCommitment? commitment)
    {
        if (commitment is not { Paid.Count: > 0, Winners.Count: > 0 } || outcome._winner != Winner.None) return false;
        _ = frames.ActiveProgram(programId);
        var moved = false;
        foreach (var paid in commitment.Paid)
        {
            var owner = participants.At(paid.Source.OwnerSeat);
            var winners = paid.Seats.Intersect(commitment.Winners).Count();
            if (!owner.IsAlive || winners == 0) continue;
            var cards = draw.DrawCards(owner, checked(winners * paid.DrawPerWinner), true,
                new CardMoveReason($"skill-program.{paid.Source.SkillId}.Draw"), paid.Source);
            moved |= cards.Count != 0;
        }
        return moved && children.Begin(programId, PostEventContinuation.Program);
    }
}
