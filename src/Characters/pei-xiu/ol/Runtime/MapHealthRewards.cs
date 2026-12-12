using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuHealthRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuHealthRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    CoreGameEngineProgramCardPoliciesEntries policies, IKernelCreateProgramSkillHostOperations host, DeferredRuntime<ProgramHealthStateRuntime> health)
    : IPeiXiuHealthRewards
{
    private const string Youzhou = "ol:map-youzhou", Shouchun = "ol:map-shouchun",
        Yuzhou = "ol:map-yuzhou", Yangzhou = "ol:map-yangzhou", Fengyi = "ol:map-fengyi", Action = "maozhu-health";

    internal static bool Supports(string skillId) => skillId is Youzhou or Shouchun or Yangzhou or Yuzhou or Fengyi;

    private bool Current(ProgramSkillFrame frame, string skillId) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
            WindowContext: { Window: SkillProgramTriggerWindow.AfterTurnEnded } context,
            MapReward: { SkillId: { } selected, GrantId: { Length: > 0 } } } && skillId == selected &&
        frames.Top?.Id == frame.Id && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        players.At(frame.OwnerSeat).IsAlive;

    private PromptChoice[] Choices(ProgramSkillFrame frame, string skillId)
    {
        var owner = players.At(frame.OwnerSeat);
        if (skillId == Yuzhou && (!owner.HasHpValue || owner.IsChained ||
            policies.HasCardPolicy(owner, SkillProgramCardPolicyKind.PreventEnteringChain))) return [];
        var choices = new List<PromptChoice>();
        foreach (var player in players.Players)
        {
            if (!player.IsAlive || !player.HasHpValue) continue;
            var self = player.Seat == frame.OwnerSeat;
            if (skillId == Yuzhou && player.Hp >= owner.Hp) continue;
            if (skillId != Shouchun && (self != (skillId == Fengyi) || !facts.IsRuleWounded(player))) continue;
            var effect = skillId == Shouchun ? "增加1点体力上限" : "回复1点体力";
            choices.Add(new(new($"{Action}.{frame.Id}.{player.Seat}"), $"令{player.Name}{effect}",
                [], [player.Seat], new Dictionary<string, string> { ["program-action"] = Action }));
        }
        if (choices.Count == 0) return [];
        choices.Add(new(new($"{Action}.{frame.Id}.pass"), "不发动",
            [], [], new Dictionary<string, string> { ["program-action"] = Action }));
        return choices.ToArray();
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (!Supports(skillId) || !Current(frame, skillId))
            throw new InvalidOperationException("A map health reward requires its original grant.");
        if (skillId == Youzhou)
        {
            health.Value.ApplyMaximumHp(frame.Id, players.At(frame.OwnerSeat), 1, skillId);
            return SkillProgramStepOutcome.Continue;
        }

        var choices = Choices(frame, skillId);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(skillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description,
            [], choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        return prompt.Choices.FirstOrDefault(c => c.Targets.SequenceEqual([owner.Seat]))
            ?? prompt.Choices.Where(c => c.Targets is [var seat] && facts.SamePublicTeam(owner, players.At(seat)))
                .OrderBy(c => players.At(c.Targets.Single()).Hp).FirstOrDefault()
            ?? prompt.Choices.Single(c => c.Targets.Count == 0);
    }

    [ProgramAnswer(Action)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: { } skillId } prompt ||
            skillId is not (Shouchun or Yangzhou or Yuzhou or Fengyi) || !Current(frame, skillId) ||
            prompt.PlayerSeat != frame.OwnerSeat ||
            Choices(frame, skillId).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Cards.Count != 0 || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("The selected map reward requires its original eligible recipient.");
        prompts.Clear();
        if (choice.Targets is [var target])
        {
            // Shouchun belongs to the grant holder even when another player gains the maximum.
            if (skillId == Shouchun) health.Value.ApplyMaximumHp(frame.Id, players.At(target), 1, skillId);
            else
            {
                var program = host.CreateProgramSkillHost();
                if (skillId == Yuzhou) program.SetChainedState(frame, true);
                program.Recover(frame.Id, frame.OwnerSeat, target, 1, null, null);
            }
        }
        // No second effect follows. The issuer's normal post-instruction windows
        // drain the HP change or recovery replacement before the binding closes.
        frames.AdvanceProgram(frame.Id);
    }
}
