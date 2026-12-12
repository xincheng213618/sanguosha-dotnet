using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuVitalityRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed record PeiXiuVitality(int? Target, IReadOnlyList<int> Cards, bool Issued = false);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuVitality? MapVitality { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuVitalityRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    IKernelCreateProgramSkillHostOperations host, IProgramChildWindows children, IPeiXiuDrawRewards draws,
    CoreGameEngineProgramCardPaymentsEntries payments, IOwnedCardMoveQueries moves, ICardZoneQueries zones,
    INativeLogicalDiscardOperations discards) : IPeiXiuVitalityRewards
{
    internal const string Juting = "ol:map-juting";
    private const string Ailao = "ol:map-ailao", Fanyang = "ol:map-fanyang";
    private const string Select = "map-vitality-target", Pick = "map-ailao-card", Loss = "map-ailao-loss";
    private const int Order = 925600;

    internal static bool Supports(string id) => id is Juting or Ailao or Fanyang;

    private bool Current(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            MapReward: { GrantId.Length: > 0 } grant, MapDraw: null,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } context } &&
        Supports(id) && grant.SkillId == id && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Current(frame, skillId) || frames.Top?.Id != frame.Id || !players.At(frame.OwnerSeat).IsAlive ||
            frame.MapVitality is not null || frame.PendingMovementContinuation is not null)
            throw new InvalidOperationException("A map vitality effect requires its original new grant.");
        return Offer(frame, skillId, new(null, []));
    }

    private PromptChoice[] Options(ProgramSkillFrame frame, string id, PeiXiuVitality state)
    {
        if (state.Target is { } target)
            return id == Ailao && players.At(target).IsAlive ? PaymentOptions(frame, target, state.Cards) : [];
        if (state.Cards.Count != 0) return [];
        var owner = frame.OwnerSeat;
        List<PromptChoice> choices = [];
        foreach (var player in players.Players)
        {
            if (!player.IsAlive || id == Juting && player.Seat != owner ||
                id == Fanyang && (player.Seat == owner || !facts.IsWithinAttackRange(owner, player.Seat))) continue;
            choices.Add(new(new($"{Select}.{frame.Id}.{player.Seat}"),
                id == Juting ? "失去1点体力，然后摸三张牌" : player.Name, [], [player.Seat],
                new Dictionary<string, string> { ["program-action"] = Select }));
        }
        if (choices.Count == 0) return [];
        choices.Add(new(new($"{Select}.{frame.Id}.pass"), "不发动", [], [],
            new Dictionary<string, string> { ["program-action"] = Select }));
        return choices.ToArray();
    }

    private PromptChoice[] PaymentOptions(ProgramSkillFrame frame, int seat, IReadOnlyList<int> selected)
    {
        var legal = payments.BuildOwnedCardPaymentChoices(frame.Id, seat, seat,
            [CardZoneKind.Hand, CardZoneKind.Equipment], OwnedCardMoveIntent.Discard, canSelect: (zone, card) =>
                !moves.IsSelfHandCategoryDiscardForbidden(seat, card, new(zone, seat), OwnedCardMoveIntent.Discard));
        if (selected.Count > 1 || selected.Except(legal.SelectMany(c => c.Cards)).Any()) return [];
        List<PromptChoice> choices = [];
        if (legal.Count >= 2)
            foreach (var card in legal.Where(c => !selected.Contains(c.Cards.Single())))
                choices.Add(card with
                {
                    Id = new($"{Pick}.{selected.Count}.{card.Id.Value}"),
                    Parameters = new Dictionary<string, string>(card.Parameters) { ["program-action"] = Pick }
                });
        choices.Add(new(new($"{Loss}.{frame.Id}.{seat}.{selected.Count}"), "失去1点体力", [], [],
            new Dictionary<string, string> { ["program-action"] = Loss }));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, string id, PeiXiuVitality state)
    {
        var choices = Options(frame, id, state);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(id);
        var seat = state.Target ?? frame.OwnerSeat;
        var text = state.Target is null ? skill.Description : choices.Length == 1 ? "无法弃置两张牌，失去1点体力。"
            : state.Cards.Count == 0 ? "弃置两张牌，或失去1点体力。" : "选择第二张牌一并弃置，或改为失去1点体力。";
        frames.ReplaceTop(frame with { MapVitality = state });
        prompts.Set(new(DecisionKind.ProgramTrigger, seat, text, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(id, skill.Name, skill.Name, skill.Description)
        }, players.At(seat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var actor = players.At(prompt.PlayerSeat);
        if (frame.MapVitality?.Target is { } seat)
        {
            var owned = zones.CardsAt(CardLocation.Hand(seat)).Concat(zones.CardsAt(CardLocation.Equipment(seat)))
                .ToDictionary(c => c.Id);
            var cheapest = prompt.Choices.Where(c => c.Cards.Count == 1)
                .OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(owned[c.Cards[0]], actor)).FirstOrDefault();
            if (cheapest != null && (actor.Hp <= 1 || owned[cheapest.Cards[0]].Kind != CardKind.Peach)) return cheapest;
            return prompt.Choices.Single(c => c.Parameters["program-action"] == Loss);
        }
        var skip = prompt.Choices.Single(c => c.Targets.Count == 0);
        if (frame.MapReward?.SkillId == Juting)
            return actor.Hp > 1 ? prompt.Choices.Single(c => c.Targets.Count == 1) : skip;
        return prompt.Choices.Where(c => c.Targets is [var target] && target != actor.Seat &&
            !facts.SamePublicTeam(actor, players.At(target))).OrderBy(c => players.At(c.Targets[0]).Hp)
            .FirstOrDefault() ?? skip;
    }

    [ProgramAnswer(Select, Pick, Loss)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapVitality: { Issued: false } state,
                MapReward.SkillId: { } id, PendingMovementContinuation: null } frame ||
            !Current(frame, id) || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { IsPrivate: true } pending || pending.SkillPrompt?.SkillId != id ||
            pending.PlayerSeat != (state.Target ?? frame.OwnerSeat) ||
            Options(frame, id, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Cards.SequenceEqual(supplied.Cards) ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The map choice requires its original eligible target and cards.");
        prompts.Clear();
        if (state.Target is null && choice.Targets.Count == 0)
        {
            frames.ReplaceTop(frame with { MapVitality = null });
            frames.AdvanceProgram(frame.Id);
            return;
        }

        var target = state.Target ?? choice.Targets.Single();
        var cards = choice.Cards.Count == 0 ? Array.Empty<int>() : state.Cards.Concat(choice.Cards).ToArray();
        if (id == Ailao && (state.Target is null || cards.Length == 1))
        {
            if (Offer(frame, id, new(target, Array.AsReadOnly(cards))) != SkillProgramStepOutcome.AwaitChoice)
                throw new InvalidOperationException("Ailao lost the payer's choice.");
            return;
        }

        frame = frame with { MapVitality = new(target, Array.AsReadOnly(cards), Issued: true) };
        if (cards.Length == 2)
        {
            ProgramStageRuntime.Issue(frames, frame with
            {
                PendingMovementContinuation = new(target, zones.Count(CardLocation.Hand(target)), null)
            }, active => discards.MoveProgram(active, target, cards, ProgramPaidCardRuntime.SelectedOwnedCardMoveReason(id)));
            Resume(frame.Id);
            return;
        }

        frames.ReplaceTop(frame);
        var program = host.CreateProgramSkillHost();
        // Identity appearance and dying return to Maozhu's issuing program frame.
        var result = id == Fanyang ? program.Damage(frame, target, 1) : program.LoseHp(frame.Id, frame.SkillId, target, 1);
        if (result == SkillProgramStepOutcome.Continue) Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { MapVitality: { Issued: true, Target: { } target } state,
                MapReward.SkillId: { } id } frame || frame.Id != frameId) return false;
        var paid = state.Cards.Count == 2;
        if (!Current(frame, id) || paid && (id != Ailao || frame.PendingMovementContinuation?.SubjectSeat != target) ||
            !paid && (state.Cards.Count != 0 || frame.PendingMovementContinuation is not null) ||
            id == Juting && target != frame.OwnerSeat || id == Fanyang && target == frame.OwnerSeat)
            throw new InvalidOperationException("The map reward lost its accepted payment or target.");
        if (frame.AttackAttempt is not null ||
            children.Begin(frameId, paid ? PostEventContinuation.AwaitedProgramMovement : PostEventContinuation.Program)) return true;
        frame = frames.ActiveProgram(frameId) with { MapVitality = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        // A native dying window, including rescue, finishes before the surviving holder draws.
        if (id == Juting && draws.Draw(frame, 3) != SkillProgramStepOutcome.Continue) return true;
        frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapVitality?.Issued == true && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapVitality?.Issued == true;
}
