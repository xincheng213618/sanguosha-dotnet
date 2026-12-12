using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using System.Globalization;

namespace CardGame.Core;

internal sealed record JixuVote(int Seat, bool Yes);
internal sealed record JixuRound(ActualDiscardRecoveryPhaseKey Phase, bool HasSlash, IReadOnlyList<JixuVote> Votes,
    IReadOnlyList<int>? DiscardSeats = null, IReadOnlyList<int>? ChosenCards = null);

public sealed partial record ProgramSkillFrame
{
    internal JixuRound? JixuRound { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class Jixu(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ISelectionParticipantQueries seats,
    IActualDiscardRecoveryPhaseQueries phases, ICardZoneQueries zones, CoreMatchLogEntries log,
    CoreGameEngineProgramCardPaymentsEntries payments, INativeLogicalDiscardOperations discards,
    IBoundCardMovementContinuationHost movements, CoreGameEngineDesignatedExtraTargetsEntries extra,
    CoreGameEngineProgramCardUseRolesEntries roles, CoreGameEngineCurrentUseTargetCandidateRefreshEntries refresh,
    IProgramRuntimeEvents events, CoreGameEngineCardActionsEntries actions, IProgramTriggerQueries triggers)
    : IProgramFrameOperation<GuessSlashInHandDescriptor>, IProgramFrameOperation<AppendMistakenSlashTargetsDescriptor>
{
    private const string Vote = "jixu-vote", Discard = "jixu-discard";

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Original or Boundary, ActivationId: "guess", TriggerId: null, InstructionIndex: 1,
            PendingMovementContinuation: null, SelectedCardIds.Count: 0 } &&
        frames.Top?.Id == frame.Id && content.Skill(frame.SkillId).Program!.GameplayHash == frame.GameplayHash &&
        players.At(frame.OwnerSeat).IsAlive && ProgramExpressionCapturedNumbers.Read(frame, "wrong") is null;

    SkillProgramStepOutcome IProgramFrameOperation<GuessSlashInHandDescriptor>.Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame) || frame.JixuRound is not null ||
            phases.Current() is not { Kind: ActualDiscardRecoveryPhaseKind.Play } phase || phase.ActorSeat != frame.OwnerSeat ||
            !JixuParticipants.Legal(frame.SkillId, frame.OwnerSeat, frame.SelectedTargetSeats, seats))
            throw new InvalidOperationException("Jixu requires its own Play and the accepted group of other players.");
        bool slash = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat))
            .Any(card => CoreNativeCardClassificationsRuntime.IsSlashCard(card.Kind));
        Offer(frame, new(phase, slash, []));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private IReadOnlyList<PromptChoice> Materials(ProgramSkillFrame frame, int holder) =>
        payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, holder,
            [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Discard);

    private PromptChoice[] Options(ProgramSkillFrame frame, JixuRound round, out int chooser, out int subject)
    {
        if (round.DiscardSeats is { } holders)
        {
            chooser = frame.OwnerSeat;
            int holder = holders[round.ChosenCards!.Count];
            subject = holder;
            return Materials(frame, holder).Select(c => c with
            {
                Id = new($"{Discard}.{holder}.{c.Id.Value}"),
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Discard }
            }).ToArray();
        }
        int seat = frame.SelectedTargetSeats[round.Votes.Count];
        chooser = seat;
        subject = frame.OwnerSeat;
        PromptChoice Ballot(string id, string label) => new(new($"{Vote}.{frame.Id}.{seat}.{id}"), label, [], [],
            new Dictionary<string, string> { ["program-action"] = Vote, ["guess"] = id });
        return [Ballot("yes", "有【杀】"), Ballot("no", "没有【杀】")];
    }

    private void Offer(ProgramSkillFrame frame, JixuRound round)
    {
        var options = Options(frame, round, out int chooser, out int subject);
        var text = round.DiscardSeats is null ? $"猜测{players.At(subject).Name}的手牌中是否有【杀】。所有人选完后一起公布。"
            : $"选择{players.At(subject).Name}的一张牌弃置。";
        var skill = content.Skill(frame.SkillId);
        frames.ReplaceTop(frame with { JixuRound = round });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser, text, options.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), TargetSeat = subject, IsPrivate = true, Choices = Array.AsReadOnly(options),
            SkillPrompt = new(skill.Id, skill.Name, skill.Name, text)
        }, players.At(chooser).IsHuman);
    }

    [ProgramAiChoice(Guess)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (frame.JixuRound?.DiscardSeats is not null)
            return prompt.Choices.FirstOrDefault(c => c.Parameters["source-zone"] == nameof(CardZoneKind.Equipment)) ?? prompt.Choices[0];
        // No private hand contents or earlier votes are visible to this voter.
        int count = seats.HandCount(frame.OwnerSeat);
        return prompt.Choices.Single(c => c.Parameters["guess"] == (count >= 3 ? "yes" : "no"));
    }

    [ProgramAnswer(Vote, Discard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { JixuRound: { } round } frame || !Current(frame) ||
            phases.Current() != round.Phase || prompts.Current is not { IsPrivate: true } pending ||
            pending.SkillPrompt?.SkillId != frame.SkillId ||
            Options(frame, round, out int chooser, out int subject).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            pending.PlayerSeat != chooser || pending.TargetSeat != subject || !seats.IsAlive(chooser) || !seats.IsAlive(subject) ||
            !CoreGameEngineAssistedPhysicalCardsRuntime.AssistedChoicesEqual([choice], [supplied]))
            throw new InvalidOperationException("Jixu lost its private chooser or the original selection.");
        prompts.Clear();

        if (round.DiscardSeats is { } holders)
        {
            var chosen = Array.AsReadOnly(round.ChosenCards!.Append(CardId(subject, choice)).ToArray());
            if (chosen.Count < holders.Count) Offer(frame, round with { ChosenCards = chosen });
            else Finish(frame, round, chosen);
            return;
        }

        var votes = Array.AsReadOnly(round.Votes.Append(new JixuVote(chooser, choice.Parameters["guess"] == "yes")).ToArray());
        round = round with { Votes = votes };
        if (votes.Count < frame.SelectedTargetSeats.Count)
        {
            Offer(frame, round);
            return;
        }

        var wrong = votes.Where(v => v.Yes != round.HasSlash).Select(v => v.Seat).ToArray();
        var summary = votes.Select(v => $"{players.At(v.Seat).Name}猜{(v.Yes ? "有" : "没有")}（{(v.Yes == round.HasSlash ? "正确" : "错误")}）");
        log.AddLog("SkillTriggered", $"【击虚】{players.At(frame.OwnerSeat).Name}手牌中{(round.HasSlash ? "有" : "没有")}【杀】。{string.Join("、", summary)}。", frame.OwnerSeat);
        if (wrong.Length > 0)
        {
            if (round.HasSlash)
                Grant(frame, round.Phase, Array.AsReadOnly(wrong));
            else
            {
                var payers = wrong.Where(seat => Materials(frame, seat).Count != 0).ToArray();
                if (payers.Length != 0)
                {
                    Offer(frame, round with { DiscardSeats = Array.AsReadOnly(payers), ChosenCards = [] });
                    return;
                }
            }
        }
        Finish(frame, round, []);
    }

    private int CardId(int holder, PromptChoice choice)
    {
        var zone = new CardLocation(Enum.Parse<CardZoneKind>(choice.Parameters["source-zone"]), holder);
        return zones.CardsAt(zone)[int.Parse(choice.Parameters["slot-index"], CultureInfo.InvariantCulture)].Id;
    }

    private void Finish(ProgramSkillFrame frame, JixuRound round, IReadOnlyList<int> selected)
    {
        if (!round.Votes.Select(v => v.Seat).SequenceEqual(frame.SelectedTargetSeats) ||
            selected.Count != (round.DiscardSeats?.Count ?? 0) || selected.Distinct().Count() != selected.Count ||
            selected.Where((card, i) => !Materials(frame, round.DiscardSeats![i])
                .Any(c => CardId(round.DiscardSeats[i], c) == card)).Any())
            throw new InvalidOperationException("Jixu requires all votes and one legal payment from each eligible mistaken player.");
        // Count wrong guesses, including anyone with no discardable card. The
        // shared draw and end-Play instructions read only this frozen result.
        int wrong = round.Votes.Count(v => v.Yes != round.HasSlash);
        frames.ReplaceTop(frame = ProgramExpressionCapturedNumbers.Bind(frame with { JixuRound = null }, "wrong", wrong));
        if (selected.Count != 0)
        {
            discards.MoveProgram(frame, frame.OwnerSeat, selected, ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(frame.SkillId));
            if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.AwaitChild) return;
        }
        frames.AdvanceProgram(frame.Id);
    }
}
