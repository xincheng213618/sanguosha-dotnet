using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class AssignOwnDiscardEntriesDescriptor : ProgramOwnerChoiceDescriptor<AssignOwnDiscardEntriesDescriptor>,
    IProgramDiscardEntryClaim
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.AssignOwnDiscardEntries;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.DistributeOwnedCards,
        static (_, context) => context.PublicControlValue(2));
    public override ProgramFactRequirements FactRequirements => new(Triggered:
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.DiscardPileReceived)];
}

internal sealed record LirangAssignment(int MovementIndex, int Recipient);

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<LirangAssignment>? LirangGifts { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Lirang(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramBoundCardFacts cards, ICardZoneEntryQueries entries,
    CoreGameEngineProgramDiscardOriginsEntries origins, IProgramBoundCardMovementOperations moves,
    IBoundCardMovementContinuationHost movements, ICoreAiBrainsAiBrainsAccess brains,
    DeferredRuntime<CorePlayerViewProjectionRuntime> views) : IProgramFrameOperation<AssignOwnDiscardEntriesDescriptor>
{
    private const string Skill = "card:lirang", Action = "lirang-give";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.AssignOwnDiscardEntries;

    [ProgramCatalogValidation(928401)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == Op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == Op))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Triggers is not
            [{ Id: "share", Window: SkillProgramTriggerWindow.DiscardPileReceived, Subject: SkillProgramTriggerSubject.Owner,
               Optional: true, UsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always,
               MovementDiscardOnly: true, MovementOccurrence: SkillProgramMovementOccurrence.PerBatch,
               SourceZones: [CardZoneKind.Hand, CardZoneKind.Equipment], DiscardOwnerScope: SkillProgramDiscardOwnerScope.Own,
               MovementReasons.Count: 0, ExcludedMovementReasons.Count: 0, IgnoreOwnSkillMovements: false,
               CardKinds.Count: 0, CardCategories.Count: 0, Suits.Count: 0,
               Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Lirang requires one optional allocation of the owner's hand and equipment discards.");
    }

    // Retain the exact discard entry. A return of the same entity to Discard is a new entry.
    private int[] Available(int owner, CardMovementBatchContext batch) => batch.Movements
        .Select((move, index) => (move, index))
        .Where(item => item.move.To == CardLocation.DiscardPile &&
            (item.move.NativeDiscard?.From ?? origins.GetProgramDiscardSource(item.move)) is
                { Zone: CardZoneKind.Hand or CardZoneKind.Equipment, OwnerSeat: var holder } && holder == owner &&
            entries.CurrentEntry(CardLocation.DiscardPile, item.move.CardId) == item.move.Sequence)
        .Select(item => item.index).ToArray();

    [ProgramPipelineHook(ProgramPipelinePhase.SelectDiscardBatchIndexes, 928401)]
    internal int[]? SelectDiscards(CardMovementBatchContext batch, ProgramTriggerCandidate candidate,
        ProgramInstructionFeatures features) => features.HasOperation(Op) ? Available(candidate.OwnerSeat, batch) : null;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, 928401, Op)]
    internal bool CanGive(ProgramTriggerLegalityContext gate) =>
        gate.WindowContext?.MovementBatch is { } batch && Available(gate.OwnerSeat, batch).Length != 0 &&
        players.Players.Any(p => p.IsAlive && p.Seat != gate.OwnerSeat);

    private CardMovementBatchContext Current(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, TriggerId: "share", InstructionIndex: 1,
                PendingMovementContinuation: null, WindowContext: { Window: SkillProgramTriggerWindow.DiscardPileReceived } context } ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || !players.At(frame.OwnerSeat).IsAlive ||
            frames.ParentOf(frame.Id) is not CardsMovedTriggerWindowFrame window || window.Id != context.ParentFrameId ||
            window.Batch != context.MovementBatch || window.Candidates.ElementAtOrDefault(window.CandidateIndex) is not { } candidate ||
            candidate.SkillId != Skill || candidate.SkillInstanceId != frame.SkillInstanceId || candidate.OwnerSeat != frame.OwnerSeat ||
            candidate.OccurrenceIndex != context.MovementIndex)
            throw new InvalidOperationException("Lirang lost its original discard batch.");
        return window.Batch;
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, CardMovementBatchContext batch)
    {
        var assigned = frame.LirangGifts!;
        int[] available = Available(frame.OwnerSeat, batch);
        var recipients = players.Players.Where(p => p.IsAlive && p.Seat != frame.OwnerSeat).ToArray();
        if (assigned.Select(a => a.MovementIndex).Distinct().Count() != assigned.Count ||
            assigned.Any(a => !available.Contains(a.MovementIndex) || !recipients.Any(p => p.Seat == a.Recipient)))
            throw new InvalidOperationException("Lirang requires distinct current discard entries and living recipients.");
        var options = new List<PromptChoice>();
        PromptChoice Choice(int index, int recipient, string text) =>
            new(new(FormattableString.Invariant($"{Action}.{frame.Id}.{assigned.Count}.{index}.{recipient}")), text,
                index < 0 ? [] : [batch.Movements[index].CardId], recipient < 0 ? [] : [recipient],
                new Dictionary<string, string> { ["program-action"] = Action });
        if (assigned.Count > 0)
            options.Add(Choice(-1, -1, $"分配已选的{assigned.Count}张牌"));
        foreach (var index in available.Except(assigned.Select(a => a.MovementIndex)))
        {
            var card = cards.CardsAt(CardLocation.DiscardPile).Single(c => c.Id == batch.Movements[index].CardId);
            foreach (var player in recipients)
                options.Add(Choice(index, player.Seat, $"将【{card.DisplayName}】交给{player.Name}"));
        }
        return options.ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var batch = Current(frame);
        if (frame.LirangGifts is not null) throw new InvalidOperationException("Lirang is already assigning this batch.");
        if (Available(frame.OwnerSeat, batch).Length == 0) return SkillProgramStepOutcome.Continue;
        Offer(frame with { LirangGifts = [] }, batch);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private void Offer(ProgramSkillFrame frame, CardMovementBatchContext batch)
    {
        frames.ReplaceTop(frame);
        var choices = Options(frame, batch);
        var skill = content.Skill(Skill);
        const string text = "选择要交给其他角色的弃牌及其收牌人。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text,
            choices.SelectMany(c => c.Cards).Distinct().ToArray(), choices.SelectMany(c => c.Targets).Distinct().ToArray(),
            frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, text)
        }, cards.IsHuman(frame.OwnerSeat));
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var view = views.Value.CreateSnapshot(frame.OwnerSeat);
        var brain = brains._aiBrains[frame.OwnerSeat];
        var give = new SkillProgramAiHint(0, 0, 0, 0, 0, 0, true, false);
        return prompt.Choices.OrderByDescending(c => c.Targets is [var seat]
            ? brain.ScoreProgramTarget(view, seat, give) : 0).First();
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { LirangGifts: { } assigned } frame ||
            prompts.Current is not { Kind: DecisionKind.ProgramTrigger, IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Only the original discarder can allocate the cards.");
        var batch = Current(frame);
        if (Options(frame, batch).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Lirang requires an unassigned discard and another living player.");
        prompts.Clear();
        if (choice.Cards is [var id])
        {
            var available = Available(frame.OwnerSeat, batch);
            int index = available.Single(i => batch.Movements[i].CardId == id);
            assigned = Array.AsReadOnly(assigned.Append(new LirangAssignment(index, choice.Targets.Single())).ToArray());
            if (assigned.Count < available.Length)
            {
                Offer(frame with { LirangGifts = assigned }, batch);
                return;
            }
        }

        // Commit all assignments before giving. Each recipient receives one group with a native Give receipt.
        frames.ReplaceTop(frame with { LirangGifts = null });
        foreach (var group in assigned.GroupBy(a => a.Recipient))
        {
            var ids = group.Select(a => batch.Movements[a.MovementIndex].CardId).ToArray();
            var source = cards.CardsAt(CardLocation.DiscardPile);
            var delivery = ids.Select(id => source.Single(card => card.Id == id)).ToArray();
            moves.MoveCards(delivery, CardLocation.DiscardPile, CardLocation.Hand(group.Key),
                new("skill-program.card:lirang.give"), new(frame.Id, frame.OwnerSeat, group.Key, ids, moves.Sequence),
                CardMovementDisclosure.FaceUp);
        }
        if (movements.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }
}
