using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuDrawRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    SkillProgramStepOutcome Draw(ProgramSkillFrame frame, int amount);
    SkillProgramStepOutcome DrawFor(ProgramSkillFrame frame, int target, int amount);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed record PeiXiuDraw(int Recipient, int Amount, int? Second = null);
public sealed partial record ProgramSkillFrame
{
    internal PeiXiuDraw? MapDraw { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuDrawRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, IProgramContentQueries content, ICardZoneQueries zones,
    IProgramOperationDraws draws, CoreNativeRuleQueriesEntries rules, IProgramChildWindows children,
    ICoreMatchOutcomeWinnerAccess outcome, DeferredRuntime<PeiXiuTransferRewards> transfers,
    DeferredRuntime<PeiXiuExchangeRewards> exchanges, IPeiXiuRecastRewards recasts) : IPeiXiuDrawRewards
{
    private const string Beihai = "ol:map-beihai", Runan = "ol:map-runan", Shangyong = "ol:map-shangyong";
    private const string Juting = PeiXiuVitalityRewards.Juting, Jiangxia = "ol:map-jiangxia";
    private const string Select = "map-draw-target";
    private const int Order = 925450;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ChooseMapSkill;

    internal static bool Supports(string skillId) => skillId is Beihai or Runan or Shangyong;
    private static CardMoveReason Reason(ProgramSkillFrame frame) => new($"skill-program.{frame.MapReward!.SkillId}.draw");

    private PromptChoice[] Choices(ProgramSkillFrame frame, string id)
    {
        var action = new Dictionary<string, string> { ["program-action"] = Select };
        return players.Players.Where(p => p.IsAlive && (id == Runan || p.Seat != frame.OwnerSeat))
            .Select(p => new PromptChoice(new($"{Select}.{frame.Id}.{p.Seat}"), p.Name, [], [p.Seat], action))
            .Append(new(new($"{Select}.{frame.Id}.skip"), "不发动", [], [], action)).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (frame.MapReward is not { GrantId: not null } grant || grant.SkillId != skillId ||
            !Supports(skillId) || frame.MapDraw is not null)
            throw new InvalidOperationException("A map draw requires its own awarded skill.");
        var owner = players.At(frame.OwnerSeat);
        if (skillId == Beihai)
        {
            int amount = owner.MaxHp - zones.Count(CardLocation.Hand(owner.Seat));
            return owner.HasHpValue && amount > 0 ? Draw(frame, amount) : SkillProgramStepOutcome.Continue;
        }

        var choices = Choices(frame, skillId);
        if (choices.Length <= 1) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(skillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, skill.Description, [],
            choices.SelectMany(c => c.Targets).ToArray(), owner.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skillId, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.FirstOrDefault(c => c.Targets.Contains(frame.OwnerSeat)) ??
        prompt.Choices.Where(c => c.Targets.Count == 1).OrderByDescending(c =>
            zones.Count(CardLocation.Hand(c.Targets[0]))).First();

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
                MapReward: { SkillId: Runan or Shangyong, GrantId: not null } reward, MapDraw: null } frame ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.SkillPrompt?.SkillId != reward.SkillId ||
            prompt.PlayerSeat != frame.OwnerSeat || supplied.Cards.Count != 0 ||
            Choices(frame, reward.SkillId).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Expected an eligible recipient of the acquired map draw.");
        prompts.Clear();
        if (choice.Targets is [var recipient])
        {
            var request = reward.SkillId == Runan
                ? new PeiXiuDraw(recipient, rules.GetHandLimit(players.At(frame.OwnerSeat)))
                : new PeiXiuDraw(frame.OwnerSeat, 1, recipient);
            if (request.Amount > 0 && Start(frame, request) != SkillProgramStepOutcome.Continue) return;
        }
        frames.AdvanceProgram(frame.Id);
    }

    private static bool OwnerDraw(string id, int amount) => amount > 0 && id switch
    {
        Juting => amount == 3,
        PeiXiuDiscardRewards.Tianshui or PeiXiuExchangeRewards.Yongzhou => amount == 2,
        _ => id == Beihai || PeiXiuExchangeRewards.Supports(id)
    };

    public SkillProgramStepOutcome Draw(ProgramSkillFrame frame, int amount)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame is not { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
                MapReward: { SkillId: { } id, GrantId: not null }, MapDraw: null, PendingMovementContinuation: null } ||
            !OwnerDraw(id, amount))
            throw new InvalidOperationException("The map draw requires a committed reward and its paid amount.");
        if (!players.At(frame.OwnerSeat).IsAlive || outcome._winner != Winner.None)
            return SkillProgramStepOutcome.Continue;
        return Start(frame, new(frame.OwnerSeat, amount));
    }

    private static bool ValidRecipient(ProgramSkillFrame frame, int seat, int amount) =>
        amount == 2 && frame.MapReward?.SkillId switch
        {
            Jiangxia => frame.MapTransfer is { Step: PeiXiuTransferStep.Drawing, Target: { } recipient } &&
                seat == recipient && seat != frame.OwnerSeat,
            PeiXiuContestRewards.Lujiang => PeiXiuContestRewards.Winner(frame) == seat,
            _ => false
        };

    public SkillProgramStepOutcome DrawFor(ProgramSkillFrame frame, int target, int amount)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frame is not { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
                MapReward.GrantId: not null, MapDraw: null, PendingMovementContinuation: null } ||
            !ValidRecipient(frame, target, amount))
            throw new InvalidOperationException("The map draw requires the original recipient and two cards.");
        return players.At(target).IsAlive && outcome._winner == Winner.None
            ? Start(frame, new(target, amount)) : SkillProgramStepOutcome.Continue;
    }

    private SkillProgramStepOutcome Start(ProgramSkillFrame frame, PeiXiuDraw request)
    {
        frames.ReplaceTop(frame = frame with { MapDraw = request });
        return draws.BeginOperationProgramDraw(frame, request.Recipient, request.Amount, Reason(frame));
    }

    [ProgramNativeDrawReturn(Op)]
    internal void Returned(ProgramSkillFrame frame, NativeDrawOutcome draw)
    {
        if (frame.MapRecast is not null)
        {
            recasts.Returned(frame, draw);
            return;
        }
        if (frame.MapDraw is not { } request || frame.MapReward?.SkillId is not { } id ||
            id is not (Runan or Shangyong) &&
                !(request.Recipient == frame.OwnerSeat && OwnerDraw(id, request.Amount)) &&
                !ValidRecipient(frame, request.Recipient, request.Amount) ||
            frame.NativeDraw is not null || frame.PendingMovementContinuation is not null ||
            draw.RecipientSeat != request.Recipient || draw.RequestedCount != request.Amount ||
            NativeDrawProducerRuntime.CompletedOperationDraw(frame, frame.InstructionIndex, Op, Reason(frame)) != draw)
            throw new InvalidOperationException("The acquired map skill lost its native draw.");
        frames.ReplaceTop(frame with { PendingMovementContinuation = new(request.Recipient, 0, null) });
        Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.MapDraw is not null && Resume(frame.Id);

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { MapDraw: { } request } frame || frame.Id != id) return false;
        if (frame.PendingMovementContinuation?.SubjectSeat != request.Recipient)
            throw new InvalidOperationException("The map draw lost the original recipient.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frame = frames.ActiveProgram(id) with { MapDraw = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (frame.MapReward?.SkillId == Jiangxia &&
            transfers.Value.AfterDraw(frame, request.Recipient) != SkillProgramStepOutcome.Continue) return true;
        if (frame.MapReward?.SkillId == PeiXiuExchangeRewards.Yongzhou &&
            exchanges.Value.AfterDraw(frame) != SkillProgramStepOutcome.Continue) return true;
        if (request.Second is { } second && players.At(second).IsAlive && outcome._winner == Winner.None &&
            Start(frame, new(second, 1)) != SkillProgramStepOutcome.Continue) return true;
        frames.AdvanceProgram(id);
        return true;
    }
}
