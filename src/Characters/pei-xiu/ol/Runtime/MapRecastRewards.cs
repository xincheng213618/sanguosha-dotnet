using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuRecastRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
    void Returned(ProgramSkillFrame frame, NativeDrawOutcome draw);
}

internal enum PeiXiuRecastStep { Select, Paid, Drawing, Drawn, OwnerRecovered }
internal sealed record PeiXiuRecast(IReadOnlyList<NativeRecastMaterial> Materials,
    PeiXiuRecastStep Step = PeiXiuRecastStep.Select, int? Partner = null);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuRecast? MapRecast { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuRecastRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    CoreGameEngineProgramCardPaymentsEntries payments, CoreGameEngineProgramAtomicCardMovesEntries moves,
    DeferredRuntime<CoreGameEngineBoundCardsRecastsRuntime> receipts, CoreGameEngineNativeRecastInvocationsEntries recasts,
    IProgramRuntimeEvents events, IProgramChildWindows children, IProgramOperationDraws draws,
    IKernelCreateProgramSkillHostOperations host, ICoreMatchOutcomeWinnerAccess outcome, IProgramTargetFacts facts)
    : IPeiXiuRecastRewards
{
    private const string Hongnong = "ol:map-hongnong", Nanyang = "ol:map-nanyang";
    private const string Pick = "map-recast-card", Pay = "map-recast-pay", Pass = "map-recast-pass";
    private const int Order = 925650;

    internal static bool Supports(string id) => id is Hongnong or Nanyang;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1, MapDraw: null,
            MapReward: { GrantId.Length: > 0 } grant,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        frames.Top?.Id == frame.Id && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        grant.SkillId == id && Supports(id) && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frame.MapRecast is not null || frame.PendingMovementContinuation is not null ||
            !players.At(frame.OwnerSeat).IsAlive)
            throw new InvalidOperationException("A map recast requires its original new grant.");
        return Offer(frame, skillId, new([]));
    }

    private NativeRecastMaterial Material(int id)
    {
        var from = zones.GetLocation(id);
        var card = zones.CardsAt(from).Single(c => c.Id == id);
        return new(id, card.Kind, from, card.IsGeneralWeapon);
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, string id, PeiXiuRecast draft)
    {
        var seat = frame.OwnerSeat;
        // Recasting does not spend a discard. A discard prohibition cannot shield a recast material.
        var legal = payments.BuildOwnedCardPaymentChoices(frame.Id, seat, seat,
            id == Hongnong ? [CardZoneKind.Hand, CardZoneKind.Equipment] : [CardZoneKind.Hand],
            OwnedCardMoveIntent.Cleanup, cardCategories: [id == Hongnong
                ? SkillProgramCardCategory.Equipment : SkillProgramCardCategory.Trick]);
        var selected = draft.Materials.Select(m => m.CardId).ToHashSet();
        if (legal.Count == 0 || selected.Count != draft.Materials.Count ||
            !selected.IsSubsetOf(legal.SelectMany(c => c.Cards)) ||
            draft.Materials.Any(m => Material(m.CardId) != m) || id == Nanyang && selected.Count > 1)
            return [];
        var partners = players.Players.Where(p => p.IsAlive && p.Seat != seat).ToArray();
        if (id == Nanyang && partners.Length == 0) return [];
        PromptChoice Option(string action, string label, int? partner = null) =>
            new(new($"{action}.{frame.Id}.{selected.Count}.{partner}"), label, [], partner is { } other ? [other] : [],
                new Dictionary<string, string> { ["program-action"] = action });
        List<PromptChoice> choices = [];
        if (id == Hongnong || selected.Count == 0)
            foreach (var card in legal.Where(c => !selected.Contains(c.Cards.Single())))
                choices.Add(card with
                {
                    Id = new($"{Pick}.{selected.Count}.{card.Id.Value}"),
                    Parameters = new Dictionary<string, string>(card.Parameters) { ["program-action"] = Pick }
                });
        if (selected.Count > 0)
        {
            if (id == Hongnong) choices.Add(Option(Pay, $"重铸{selected.Count}张装备牌并回复1点体力"));
            else foreach (var other in partners) choices.Add(Option(Pay, $"重铸并与{other.Name}各回复1点体力", other.Seat));
        }
        choices.Add(Option(Pass, "不发动"));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, PeiXiuRecast draft)
    {
        var choices = Choices(frame, id, draft);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        frames.ReplaceTop(frame with { MapRecast = draft });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description,
            choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        if (prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Pay) is { } confirm)
        {
            if (confirm.Targets.Count == 0) return confirm;
            return prompt.Choices.Where(c => c.Targets.Count == 1).OrderByDescending(c =>
            {
                var target = players.At(c.Targets[0]);
                if (!facts.IsRuleWounded(target)) return 0;
                return facts.SamePublicTeam(owner, target) ? 1 : -1;
            }).First();
        }
        if (!facts.IsRuleWounded(owner) && frame.MapReward?.SkillId == Hongnong)
            return prompt.Choices.Single(c => c.Parameters["program-action"] == Pass);
        var owned = zones.CardsAt(CardLocation.Hand(owner.Seat)).Concat(zones.CardsAt(CardLocation.Equipment(owner.Seat)))
            .ToDictionary(c => c.Id);
        return prompt.Choices.Where(c => c.Cards.Count == 1)
            .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[c.Cards[0]], owner)).First();
    }

    [ProgramAnswer(Pick, Pay, Pass)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapRecast: { Step: PeiXiuRecastStep.Select, Partner: null } draft,
                MapReward.SkillId: { } id, PendingMovementContinuation: null } frame ||
            !Current(frame, id) || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { IsPrivate: true } pending || pending.PlayerSeat != frame.OwnerSeat ||
            pending.SkillPrompt?.SkillId != id ||
            Choices(frame, id, draft).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The map recast requires its original material and recipient selection.");
        prompts.Clear();
        if (choice.Parameters["program-action"] == Pass)
        {
            frames.ReplaceTop(frame with { MapRecast = null });
            frames.AdvanceProgram(frame.Id);
            return;
        }
        if (choice.Cards is [var card])
        {
            var next = new PeiXiuRecast(Array.AsReadOnly<NativeRecastMaterial>([.. draft.Materials, Material(card)]));
            if (Offer(frame, id, next) != SkillProgramStepOutcome.AwaitChoice)
                throw new InvalidOperationException("The selected recast materials are no longer available.");
            return;
        }
        var ids = draft.Materials.Select(m => m.CardId).ToArray();
        var paid = draft with { Step = PeiXiuRecastStep.Paid, Partner = choice.Targets is [var other] ? other : null };
        frame = recasts.BeginFrameNativeRecastInvocation(frame, frame.OwnerSeat, ids);
        ProgramStageRuntime.Issue(frames, frame with
        {
            MapRecast = paid, PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        }, active => moves.MoveProgramCardsFromMultipleSources(ids, CardLocation.DiscardPile, CardMoveReasons.RecastDiscard,
            (_, records) =>
            {
                if (records.Count != ids.Length ||
                    !records.Zip(paid.Materials).All(p => receipts.Value.IsBoundCardsRecastPayment(p.First, p.Second)))
                    throw new InvalidOperationException("A map recast must pay exactly the selected material group.");
            }, disclosure: CardMovementDisclosure.FaceUp, producerFrameId: active.Id));
        Resume(frame.Id);
    }

    public void Returned(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (frame.MapRecast is not { Step: PeiXiuRecastStep.Drawing } paid ||
            frame.MapReward?.SkillId is not { } id || !Current(frame, id) ||
            frame.NativeDraw is not null || frame.PendingMovementContinuation is not null ||
            draw.RecipientSeat != frame.OwnerSeat || draw.RequestedCount != paid.Materials.Count ||
            draw.ActualDrawIds.Count > paid.Materials.Count ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex,
                SkillProgramEffectOp.ChooseMapSkill, CardMoveReasons.RecastDraw) != draw)
            throw new InvalidOperationException("The map recast lost its original native draw.");
        CompleteDraw(frame, paid, draw.ActualDrawIds.Count);
        Resume(frame.Id);
    }

    private void CompleteDraw(ProgramSkillFrame frame, PeiXiuRecast paid, int actual)
    {
        frames.ReplaceTop(frame with
        {
            MapRecast = paid with { Step = PeiXiuRecastStep.Drawn },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        });
        for (int i = 0; i < paid.Materials.Count; i++)
        {
            var material = paid.Materials[i];
            events.AdvanceFact(new CardRecastEvent(frame.OwnerSeat, material.CardId, material.PrintedKind, i < actual ? 1 : 0));
        }
        recasts.CompleteFrameNativeRecastInvocation(frames.ActiveProgram(frame.Id), actual);
    }

    private void Recover(ProgramSkillFrame frame, int seat)
    {
        if (outcome._winner == Winner.None && players.At(seat) is { IsAlive: true, HasHpValue: true } player &&
            facts.IsRuleWounded(player))
            host.CreateProgramSkillHost().Recover(frame.Id, frame.OwnerSeat, seat, 1, null, null);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        while (frames.Top is ProgramSkillFrame { MapRecast: { Step: not PeiXiuRecastStep.Select } paid,
                MapReward.SkillId: { } id } frame && frame.Id == frameId)
        {
            if (!Current(frame, id) || paid.Materials.Count == 0 || id == Hongnong && paid.Partner != null ||
                id == Nanyang && (paid.Materials.Count != 1 || paid.Partner is not { } partner || partner == frame.OwnerSeat) ||
                paid.Step == PeiXiuRecastStep.Drawing || frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat)
                throw new InvalidOperationException("The map recast lost its accepted group or recovery recipient.");
            if (children.Begin(frameId, PostEventContinuation.AwaitedProgramMovement)) return true;
            frame = frames.ActiveProgram(frameId);
            if (paid.Step == PeiXiuRecastStep.Paid)
            {
                if (!players.At(frame.OwnerSeat).IsAlive || outcome._winner != Winner.None)
                {
                    CompleteDraw(frame, paid, 0);
                    continue;
                }
                frame = frame with { MapRecast = paid with { Step = PeiXiuRecastStep.Drawing }, PendingMovementContinuation = null };
                frames.ReplaceTop(frame);
                draws.BeginOperationProgramDraw(frame, frame.OwnerSeat, paid.Materials.Count, CardMoveReasons.RecastDraw);
                return true;
            }
            if (paid.Step == PeiXiuRecastStep.Drawn)
            {
                frames.ReplaceTop(frame with { MapRecast = paid with { Step = PeiXiuRecastStep.OwnerRecovered } });
                Recover(frame, frame.OwnerSeat);
                continue;
            }
            frames.ReplaceTop(frame with { MapRecast = null, PendingMovementContinuation = null });
            if (paid.Partner is { } other) Recover(frame, other);
            frames.AdvanceProgram(frameId);
            return true;
        }
        return false;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapRecast is not null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapRecast is { Step: not PeiXiuRecastStep.Select };
}
