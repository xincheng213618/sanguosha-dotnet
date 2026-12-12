using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuContestRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed partial class ChooseMapSkillDescriptor : IForcedRepeatedJudgmentSource
{
    public string? ForcedRepeatSkill(ProgramSkillFrame frame, ProgramRepeatedJudgment state) =>
        PeiXiuContestRewards.IsJuancheng(frame, state) ? PeiXiuContestRewards.Juancheng : null;
}

internal sealed record PeiXiuContest(int? Opponent = null, bool Drawing = false);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuContest? MapContest { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuContestRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, IProgramContentQueries content, IProgramTargetFacts facts,
    IProgramPindianPolicyQueries policies, IProgramPindianProducer contests, IProgramChildWindows children,
    CoreGameEngineProgramRepeatedJudgmentEntries judgments, IPeiXiuDrawRewards draws,
    ICoreMatchOutcomeWinnerAccess outcome) : IPeiXiuContestRewards
{
    internal const string Juancheng = "ol:map-juancheng", Lujiang = "ol:map-lujiang";
    private const string Select = "map-pindian-target", Reason = "鄄城", JudgmentBind = "map-juancheng";
    private const int Order = 925670;

    internal static bool Supports(string id) => id is Juancheng or Lujiang;

    private static bool Issued(ProgramSkillFrame frame, string id) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            MapReward: { GrantId.Length: > 0 } grant,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } } &&
        grant.SkillId == id && grant.Turn == end.ActualTurn && end.TurnOwnerSeat == frame.OwnerSeat;

    internal static bool IsJuancheng(ProgramSkillFrame frame, ProgramRepeatedJudgment state) =>
        Issued(frame, Juancheng) && state is { Reason: Reason, ResultBind: JudgmentBind,
            SuccessSuits: [Suit.Spade, Suit.Club] };

    private static string Bind(ProgramSkillFrame frame) => $"map-lujiang.{frame.Id}";

    private PromptChoice[] Options(ProgramSkillFrame frame)
    {
        var action = new Dictionary<string, string> { ["program-action"] = Select };
        return policies.PindianOpponents(frame.OwnerSeat)
            .Select(seat => new PromptChoice(new($"{Select}.{frame.Id}.{seat}"), players.At(seat).Name, [], [seat], action))
            .Append(new(new($"{Select}.{frame.Id}.skip"), "不发动", [], [], action)).ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (!Supports(skillId) || !Issued(frame, skillId) || frames.Top?.Id != frame.Id ||
            frames.ParentOf(frame.Id)?.Id != frame.WindowContext!.ParentFrameId ||
            frame.MapContest != null || frame.RepeatedJudgment != null)
            throw new InvalidOperationException("The judgment or contest requires its own granted city skill.");
        var owner = players.At(frame.OwnerSeat);
        if (!owner.IsAlive || outcome._winner != CardGame.Core.Winner.None) return SkillProgramStepOutcome.Continue;
        if (skillId == Juancheng)
            return judgments.BeginProgramRepeatedJudgment(frame, Reason, JudgmentBind, [Suit.Spade, Suit.Club]);

        var options = Options(frame);
        if (options.Length <= 1) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Lujiang);
        frames.ReplaceTop(frame with { MapContest = new() });
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, skill.Description, [],
            options.SelectMany(c => c.Targets).ToArray(), owner.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = options,
            SkillPrompt = new(Lujiang, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.FirstOrDefault(c => c.Targets is [var seat] &&
            !facts.SamePublicTeam(players.At(frame.OwnerSeat), players.At(seat))) ??
        prompt.Choices.Single(c => c.Targets.Count == 0);

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapContest: { Opponent: null, Drawing: false } } frame ||
            !Issued(frame, Lujiang) || prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Lujiang } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || supplied.Cards.Count != 0 ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Lujiang needs a current legal opponent or a decline.");
        prompts.Clear();
        if (choice.Targets is not [var opponent])
        {
            frames.ReplaceTop(frame with { MapContest = null });
            frames.AdvanceProgram(frame.Id);
            return;
        }
        frames.ReplaceTop(frame with { MapContest = new(opponent) });
        contests.Begin(frame.Id, prompt.SkillPrompt!, frame.OwnerSeat, opponent, Bind(frame),
            SkillProgramCardSetVisibility.Public);
    }

    // The native comparison already includes rank changes. A tie has no winner.
    internal static int? Winner(ProgramSkillFrame frame)
    {
        if (!Issued(frame, Lujiang) || frame.MapContest is not { Opponent: { } opponent }) return null;
        var result = frame.PindianResultBindings.Single(r => r.Name == Bind(frame));
        if (result.SourceSeat != frame.OwnerSeat || result.OpponentSeat != opponent ||
            result.NativePindianFrameId is not { } child || child <= frame.Id ||
            result.Visibility != SkillProgramCardSetVisibility.Public)
            throw new InvalidOperationException("Lujiang lost its native comparison.");
        return result.SourceWon ? frame.OwnerSeat : result.SourceRank < result.OpponentRank ? opponent : null;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { MapContest: { Opponent: not null, Drawing: false } state } frame ||
            frame.Id != id) return false;
        if (children.Begin(id, PostEventContinuation.Program)) return true;
        frame = frames.ActiveProgram(id);
        if (Winner(frame) is { } winner)
        {
            frames.ReplaceTop(frame = frame with { MapContest = state with { Drawing = true } });
            if (draws.DrawFor(frame, winner, 2) != SkillProgramStepOutcome.Continue) return true;
        }
        frames.ReplaceTop(frame with { MapContest = null });
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.MapContest is { Opponent: not null };
}
