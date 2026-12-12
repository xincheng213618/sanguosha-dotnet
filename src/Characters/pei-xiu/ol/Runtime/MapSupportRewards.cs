using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal interface IPeiXiuSupportRewards : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId);
    PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame);
}

internal sealed record PeiXiuBeneficiary(string GrantId, int Seat, int Increase = 0);

public sealed partial class CharacterState
{
    internal PeiXiuBeneficiary? XuzhouRecipient { get; set; }
    internal PeiXiuBeneficiary? XuchangRecipient { get; set; }
    internal int PendingDonghai { get; set; }
    internal (ActualDiscardRecoveryPhaseKey Phase, int Extra)? DonghaiDraw { get; set; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class PeiXiuSupportRewards(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    IProgramSkillGrantQueries grants, IProgramTurnQueries turn, IActualDiscardRecoveryPhaseQueries phases,
    ICardZoneQueries zones,
    CoreGameEngineActionQueriesEntries queries, CoreMatchLogEntries log) : IPeiXiuSupportRewards
{
    private const string Xuzhou = "ol:map-xuzhou", Donghai = "ol:map-donghai", Xuchang = "ol:map-xuchang";
    internal const string Donglai = "ol:map-donglai", Qinzhou = "ol:map-qinzhou", Baxi = "ol:map-baxi";
    private const string Select = "map-support";
    internal static bool Supports(string id) => id is Xuzhou or Donghai or Xuchang or Donglai or Qinzhou or Baxi;

    private int Range(CharacterState player) =>
        CoreGameEngineRuleQueriesRuntime.ConvertRuleValue(queries.EvaluateAttackRange(player));

    private IEnumerable<PromptChoice> Choices(ProgramSkillFrame frame, string id)
    {
        var action = new Dictionary<string, string> { ["program-action"] = Select };
        var range = id == Xuchang ? Range(players.At(frame.OwnerSeat)) : 0;
        foreach (var player in players.Players)
        {
            if (!player.IsAlive || id is not (Donghai or Donglai) && player.Seat == frame.OwnerSeat ||
                id == Baxi && zones.Count(CardLocation.Hand(player.Seat)) == 0 ||
                id == Xuchang && Range(player) >= range) continue;
            yield return new(new($"{Select}.{frame.Id}.{player.Seat}"), player.Name, [], [player.Seat], action);
        }
        if (id != Donghai) yield return new(new($"{Select}.{frame.Id}.skip"), "不发动", [], [], action);
    }

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, string skillId)
    {
        if (frame.MapReward is not { GrantId: not null } reward || reward.SkillId != skillId || !Supports(skillId))
            throw new InvalidOperationException("Map support needs the acquired skill.");
        var choices = Choices(frame, skillId).ToArray();
        if (!choices.Any(c => c.Targets.Count > 0)) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(skillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description, [],
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skillId, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    public PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.FirstOrDefault(c => c.Targets.Contains(frame.OwnerSeat)) ??
        prompt.Choices.FirstOrDefault(c => c.Targets is [var seat] &&
            facts.SamePublicTeam(players.At(frame.OwnerSeat), players.At(seat)) != (frame.MapReward?.SkillId == Qinzhou)) ??
        prompt.Choices.FirstOrDefault(c => c.Targets.Count == 0) ?? prompt.Choices.First();

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1,
                MapReward: { SkillId: { } id, GrantId: { } grant } } frame || !Supports(id) ||
            prompts.Current is not { IsPrivate: true } prompt || prompt.SkillPrompt?.SkillId != id ||
            prompt.PlayerSeat != frame.OwnerSeat || supplied.Cards.Count != 0 ||
            Choices(frame, id).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Targets.SequenceEqual(supplied.Targets) || !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Expected a current beneficiary of the acquired skill.");
        prompts.Clear();
        if (choice.Targets is [var seat])
        {
            var owner = players.At(frame.OwnerSeat);
            var target = players.At(seat);
            switch (id)
            {
                case Donghai: target.PendingDonghai++; break;
                case Donglai: target.PendingDonglai = true; break;
                case Qinzhou: (target.PendingQinzhou ??= []).Add(owner.Seat); break;
                case Baxi:
                    (target.BaxiHand ??= []).UnionWith(zones.CardsAt(CardLocation.Hand(seat)).Select(card => card.Id));
                    break;
                case Xuzhou: owner.XuzhouRecipient = new(grant, seat); break;
                case Xuchang: owner.XuchangRecipient = new(grant, seat, Range(owner) - Range(target)); break;
            }
            log.AddLog("SkillTriggered", $"{owner.Name} 选择了 {target.Name} 作为【{content.SkillName(id)}】的目标。", owner.Seat);
        }
        frames.AdvanceProgram(frame.Id);
    }

    private bool Active(CharacterState owner, string id, PeiXiuBeneficiary recipient) =>
        owner.IsAlive && grants.ActiveGrants(owner.Seat).Any(g => g.SkillId == id && g.GrantId == recipient.GrantId);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925630, SkillProgramEffectOp.Draw)]
    internal bool OffTurnUse(ProgramTriggerLegalityContext gate)
    {
        if (gate.SkillId != Xuzhou) return true;
        var owner = players.At(gate.OwnerSeat);
        return gate.Context is { Window: SkillProgramTriggerWindow.CardUseCompleted, CardUse.ActorSeat: var actor } &&
            actor != turn.TurnOwnerSeat && players.At(actor).IsAlive &&
            owner.XuzhouRecipient is { } target && target.Seat == actor && Active(owner, Xuzhou, target);
    }

    // Issued to the recipient. A skipped phase has no start token, and a
    // subsequent loss of the granting skill cannot recall the extra card.
    [ProgramRuleObserver(ProgramRulePhase.AfterEvent, 925631)]
    internal void AssignDraw(ActualDiscardRecoveryPhaseStartedEvent started)
    {
        if (started.Phase.Kind != ActualDiscardRecoveryPhaseKind.Draw || !content.HasSkill(Donghai)) return;
        var player = players.At(started.Phase.ActorSeat);
        player.DonghaiDraw = player.PendingDonghai == 0 ? null : (started.Phase, player.PendingDonghai);
        player.PendingDonghai = 0;
    }

    [ProgramPipelineHook(ProgramPipelinePhase.AppendNumericRuleContributions, 925632)]
    internal void DrawBonus(int seat, SkillRuleQuery query, List<RuleQueryContribution> contributions)
    {
        if (query == SkillRuleQuery.DrawCount && players.At(seat).DonghaiDraw is { } draw &&
            phases.Current() == draw.Phase)
            contributions.Add(new FiniteRuleQueryContribution($"issued:{Donghai}:{seat}", SkillRuleOperation.Add, draw.Extra));
    }

    [ProgramDistanceRule(ProgramDistanceStage.AttackRangeContributions, 925633)]
    internal void IncreaseRange(CharacterState player, List<RuleQueryContribution> contributions)
    {
        if (!content.HasSkill(Xuchang) || !player.IsAlive) return;
        int seat = player.Seat;
        foreach (var owner in players.Players)
            if (owner.XuchangRecipient is { } target && target.Seat == seat && Active(owner, Xuchang, target))
                contributions.Add(new FiniteRuleQueryContribution($"skill:{Xuchang}:{owner.Seat}:{seat}",
                    SkillRuleOperation.Add, target.Increase));
    }
}
