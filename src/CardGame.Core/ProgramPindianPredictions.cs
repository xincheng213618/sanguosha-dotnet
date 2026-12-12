using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class PredictPindianWinnersDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.PredictPindianWinners;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (effect, context) => context.Draw(effect));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PindianCommitted)];

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target", "amount", "condition");
        var effect = new SkillProgramEffect(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader),
            DrawProgramOperationDescriptor.Amount(reader, 20), reader.Condition());
        RequireAlways(effect, reader.Path);
        return effect;
    }

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IPindianPredictions>().Begin(frame, effect.Amount);
}

internal interface IPindianPredictions : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int drawPerWinner);
}

internal sealed record PindianPredictionChoice(int InstructionIndex, int DrawPerWinner, IReadOnlyList<int> Participants,
    bool Paying, IReadOnlyList<int> Cards);

public sealed partial record ProgramSkillFrame
{
    internal PindianPredictionChoice? PredictionChoice { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PindianPredictions(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IPindianCommitments commitments, IProgramContentQueries content, IMatchParticipantStateAccess participants,
    ICardZoneQueries zones, RuntimeAccess.IClosedOwnedCardMoveQueriesSource moveQueries,
    INativeLogicalDiscardOperations discards, CoreGameEngineProgramAtomicCardMovesEntries moves,
    IProgramChildWindows children) : IPindianPredictions
{
    private const string Participant = "predict-participant", Confirm = "confirm-prediction", Pay = "pay-prediction";

    private IEnumerable<Card> Costs(int owner, PindianCommitment contest)
    {
        var legality = moveQueries.Get();
        foreach (var from in new[] { CardLocation.Hand(owner), CardLocation.Equipment(owner) })
        foreach (var card in zones.CardsAt(from))
            if (!contest.CardIds.Contains(card.Id) &&
                !legality.IsSelfHandCategoryDiscardForbidden(owner, card, from, OwnedCardMoveIntent.Discard))
                yield return card;
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 924401, SkillProgramEffectOp.PredictPindianWinners)]
    internal bool HasPayment(ProgramTriggerLegalityContext gate)
    {
        if (gate.Context is not { Window: SkillProgramTriggerWindow.PindianCommitted } context) return false;
        var contest = frames.ParentOf(context.ParentFrameId) switch
        {
            PindianFrame pair => pair.Commitment,
            ProgramSkillFrame group => group.PindianCommitment,
            _ => null
        };
        return contest?.WindowId == context.ParentFrameId && Costs(gate.OwnerSeat, contest).Any();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int drawPerWinner)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame.PredictionChoice is not null || prompts.Current is not null || drawPerWinner is < 1 or > 20 ||
            !Costs(frame.OwnerSeat, commitments.Read(frame)).Any())
            throw new InvalidOperationException("A prediction requires an active contest and an available payment.");
        Publish(frame, new(frame.InstructionIndex, drawPerWinner, [], false, []));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, PindianPredictionChoice state)
    {
        var c = commitments.Read(frame);
        var costs = Costs(frame.OwnerSeat, c).ToArray();
        var prefix = FormattableString.Invariant($"prediction.{frame.Id}.{state.Participants.Count}.{state.Cards.Count}");
        var options = new List<PromptChoice>();
        if (!state.Paying)
        {
            if (state.Participants.Count < costs.Length)
                foreach (var seat in c.Seats.Except(state.Participants))
                    options.Add(new(new($"{prefix}.seat.{seat}"), $"选择{participants.At(seat).Name}", [], [seat],
                        new Dictionary<string, string> { ["program-action"] = Participant }));
            if (state.Participants.Count > 0)
                options.Add(new(new($"{prefix}.confirm"), $"确认选择{state.Participants.Count}人", [], [],
                    new Dictionary<string, string> { ["program-action"] = Confirm }));
        }
        else
        {
            foreach (var card in costs.Where(card => !state.Cards.Contains(card.Id)))
                options.Add(new(new($"{prefix}.cost.{card.Id}"),
                    $"弃置【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                    [card.Id], [], new Dictionary<string, string> { ["program-action"] = Pay }));
        }
        if (options.Count == 0 || state.Participants.Count > costs.Length)
            throw new InvalidOperationException("The prediction lost a payment or participant.");
        return options.ToArray();
    }

    private void Publish(ProgramSkillFrame frame, PindianPredictionChoice state)
    {
        var skill = content.Skill(frame.SkillId);
        var options = Options(frame, state);
        frames.ReplaceTop(frame with { PredictionChoice = state });
        var names = string.Join("、", state.Participants.Select(seat => participants.At(seat).Name));
        var message = state.Paying
            ? $"已选{names}，选择弃置第{state.Cards.Count + 1}/{state.Participants.Count}张牌。"
            : $"选择预计能拼赢的角色，每人须弃一张牌。{(names.Length == 0 ? "" : $"已选{names}。")}";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message,
            options.SelectMany(o => o.Cards).ToArray(), options.SelectMany(o => o.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(frame.SkillId, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(SkillProgramEffectOp.PredictPindianWinners)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        // Only public seats and the chooser's discard options enter this decision.
        if (frame.PredictionChoice is not { Paying: true })
            return decision.Choices.FirstOrDefault(o => o.Targets.Count > 0) ?? decision.Choices.Single();
        var owner = participants.At(frame.OwnerSeat);
        var costs = Costs(owner.Seat, commitments.Read(frame)).ToDictionary(c => c.Id);
        return decision.Choices.OrderBy(o => CoreNativeAiDecisionsRuntime.GetKeepValue(costs[o.Cards.Single()], owner)).First();
    }

    [ProgramAnswer(Participant, Confirm, Pay)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame { PredictionChoice: { } state } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || !participants.At(frame.OwnerSeat).IsAlive ||
            state.InstructionIndex != frame.InstructionIndex || state.Cards.Count > state.Participants.Count ||
            ProgramInstructionResolver.Default.Resolve(frame, content.Skill(frame.SkillId).Program!)
                .GetPausedInstruction(frame.InstructionIndex).Effect is not { Op: SkillProgramEffectOp.PredictPindianWinners } effect ||
            state.DrawPerWinner != effect.Amount ||
            !Options(frame, state).Any(o => o.Id == choice.Id && o.Cards.SequenceEqual(choice.Cards) &&
                o.Targets.SequenceEqual(choice.Targets) && o.Parameters["program-action"] == choice.Parameters["program-action"]))
            throw new InvalidOperationException("A prediction answer lost the private payment or native contest.");
        prompts.Clear();
        switch (choice.Parameters["program-action"])
        {
            case Participant:
                Publish(frame, state with { Participants = Array.AsReadOnly<int>([.. state.Participants, choice.Targets.Single()]) });
                return;
            case Confirm:
                Publish(frame, state with { Paying = true });
                return;
        }

        var selected = Array.AsReadOnly<int>([.. state.Cards, choice.Cards.Single()]);
        if (selected.Count < state.Participants.Count)
        {
            Publish(frame, state with { Cards = selected });
            return;
        }
        if (selected.Count != state.Participants.Count ||
            selected.Intersect(Costs(frame.OwnerSeat, commitments.Read(frame)).Select(card => card.Id)).Count() != selected.Count)
            throw new InvalidOperationException("Each predicted participant requires a distinct current discard.");
        frames.ReplaceTop(frame = frame with { PredictionChoice = null });
        var reason = new CardMoveReason($"skill-program.{frame.SkillId}.Discard");
        var source = new CardConversionSource(frame.SkillId, frame.TriggerId!, frame.OwnerSeat, frame.SkillInstanceId);
        discards.MoveProgram(frame, frame.OwnerSeat, selected, reason, (_, payment) =>
        {
            if (payment.Count == selected.Count && payment.All(m => selected.Contains(m.CardId) &&
                m.From.OwnerSeat == frame.OwnerSeat && (m.To == CardLocation.DiscardPile || m.To == CardLocation.OutsideGame ||
                    moves.IsRedirectedPaidDiscardMovement(m, m.From, reason))))
                commitments.Add(frame, new(source, state.Participants, selected, state.DrawPerWinner));
        });
        if (!children.Begin(frame.Id, PostEventContinuation.Program))
            frames.AdvanceProgram(frame.Id);
    }
}
