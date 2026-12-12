using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuExchangeRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed record PeiXiuExchange(IReadOnlyList<int> Cards, bool Issued = false);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuExchange? MapExchange { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuExchangeRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, ICardZoneQueries zones,
    CoreGameEngineProgramCardPaymentsEntries payments, IOwnedCardMoveQueries moves,
    INativeLogicalDiscardOperations discards, IProgramChildWindows children, IPeiXiuDrawRewards draws,
    ICoreMatchOutcomeWinnerAccess outcome) : IPeiXiuExchangeRewards
{
    private const string Bohai = "ol:map-bohai", Hefei = "ol:map-hefei", Qingzhou = "ol:map-qingzhou";
    private const string Pick = "map-exchange-card", Confirm = "map-exchange-pay", Cancel = "map-exchange-pass";
    private const int Order = 925490;

    internal static bool Supports(string id) => id is Bohai or Hefei or Qingzhou;

    private bool Current(ProgramSkillFrame frame, string skillId) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            MapReward: { GrantId.Length: > 0 } grant, MapDraw: null,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        grant.SkillId == skillId && Supports(skillId) && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frames.Top?.Id != frame.Id || !players.At(frame.OwnerSeat).IsAlive ||
            frame.MapExchange is not null || frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("A map exchange requires its own new grant.");
        // Qingzhou offers the entire current hand as a single cost, never a subset.
        IReadOnlyList<int> initial = skillId == Qingzhou
            ? Array.AsReadOnly(zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Select(c => c.Id).ToArray()) : [];
        return Offer(frame, skillId, initial);
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, string id, IReadOnlyList<int> selected)
    {
        var seat = frame.OwnerSeat;
        var limit = id == Bohai ? 1 : id == Hefei ? 2 : zones.Count(CardLocation.Hand(seat));
        var legal = payments.BuildOwnedCardPaymentChoices(frame.Id, seat, seat,
            id == Qingzhou ? [CardZoneKind.Hand] : [CardZoneKind.Hand, CardZoneKind.Equipment],
            OwnedCardMoveIntent.Discard, canSelect: (zone, card) =>
                (id != Bohai || EquipmentCatalog.IsEquipment(card.Kind) && EquipmentCatalog.Get(card.Kind).Slot == EquipmentSlot.Weapon) &&
                !moves.IsSelfHandCategoryDiscardForbidden(seat, card, new(zone, seat), OwnedCardMoveIntent.Discard));
        if (legal.Count == 0 || selected.Count > limit || selected.Distinct().Count() != selected.Count ||
            selected.Except(legal.SelectMany(c => c.Cards)).Any() || id == Qingzhou && selected.Count != limit) return [];
        PromptChoice Option(string action, string text) => new(new($"{action}.{frame.Id}.{selected.Count}"), text,
            [], [], new Dictionary<string, string> { ["program-action"] = action });
        List<PromptChoice> choices = [];
        if (selected.Count < limit)
            foreach (var card in legal.Where(c => !selected.Contains(c.Cards.Single())))
                choices.Add(card with
                {
                    Id = new($"{Pick}.{selected.Count}.{card.Id.Value}"),
                    Parameters = new Dictionary<string, string>(card.Parameters) { ["program-action"] = Pick }
                });
        if (selected.Count > 0)
            choices.Add(Option(Confirm, $"弃置{selected.Count}张牌，摸{(id == Bohai ? 2 : selected.Count)}张牌"));
        choices.Add(Option(Cancel, "不发动"));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, IReadOnlyList<int> selected)
    {
        var choices = Options(frame, id, selected);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        frames.ReplaceTop(frame with { MapExchange = new(selected) });
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description,
            choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var hand = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat));
        if (frame.MapReward?.SkillId == Qingzhou && hand.Any(c => c.Kind == CardKind.Peach))
            return prompt.Choices.Single(c => c.Parameters["program-action"] == Cancel);
        if (prompt.Choices.FirstOrDefault(c => c.Parameters["program-action"] == Confirm) is { } done) return done;
        var owned = hand.Concat(zones.CardsAt(CardLocation.Equipment(frame.OwnerSeat))).ToDictionary(c => c.Id);
        var card = prompt.Choices.Where(c => c.Cards.Count == 1)
            .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[c.Cards[0]], players.At(frame.OwnerSeat))).First();
        return owned[card.Cards[0]].Kind == CardKind.Peach
            ? prompt.Choices.Single(c => c.Parameters["program-action"] == Cancel) : card;
    }

    [ProgramAnswer(Pick, Confirm, Cancel)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapExchange: { Issued: false, Cards: var selected },
                MapReward.SkillId: { } id, PendingMovementContinuation: null } frame ||
            !Current(frame, id) || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { IsPrivate: true } pending || pending.PlayerSeat != frame.OwnerSeat ||
            pending.SkillPrompt?.SkillId != id || supplied.Targets.Count != 0 ||
            Options(frame, id, selected).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The map exchange requires the original eligible discard selection.");
        prompts.Clear();
        switch (choice.Parameters["program-action"])
        {
            case Cancel:
                frames.ReplaceTop(frame with { MapExchange = null });
                frames.AdvanceProgram(frame.Id);
                break;
            case Pick:
                if (Offer(frame, id, Array.AsReadOnly<int>([.. selected, choice.Cards.Single()])) != SkillProgramStepOutcome.AwaitChoice)
                    throw new InvalidOperationException("The selected map payment is no longer available.");
                break;
            case Confirm:
                ProgramStageRuntime.Issue(frames, frame with
                {
                    MapExchange = new(selected, Issued: true),
                    PendingMovementContinuation = new(frame.OwnerSeat, zones.Count(CardLocation.Hand(frame.OwnerSeat)), null)
                }, active => discards.MoveProgram(active, frame.OwnerSeat, selected,
                    ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(id)));
                Resume(frame.Id);
                break;
        }
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { MapExchange: { Issued: true, Cards: { } paid },
                MapReward.SkillId: { } id } frame || frame.Id != frameId) return false;
        if (!Current(frame, id) || frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat || paid.Count == 0)
            throw new InvalidOperationException("The map exchange lost its accepted payment.");
        if (children.Begin(frameId, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(frameId) with { MapExchange = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (players.At(frame.OwnerSeat).IsAlive && outcome._winner == Winner.None &&
            draws.Draw(frame, id == Bohai ? 2 : paid.Count) != SkillProgramStepOutcome.Continue) return true;
        frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapExchange?.Issued == true && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapExchange?.Issued == true;
}
