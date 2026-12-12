using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed partial class ChooseMapSkillDescriptor : ProgramOwnerChoiceDescriptor<ChooseMapSkillDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseMapSkill;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeGive |
        ProgramTrackedFact.NativeLogicalDiscard | ProgramTrackedFact.NativeProgramDiscardSource |
        ProgramTrackedFact.ActualDiscardRecoveryPhase | ProgramTrackedFact.NativeActionAppearance |
        ProgramTrackedFact.ActualCardUseHistory);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterTurnEnded)];
}

internal sealed record PeiXiuMapReward(int Turn, IReadOnlyList<string> Candidates, string? SkillId = null, string? GrantId = null);

public sealed partial record ProgramSkillFrame
{
    internal PeiXiuMapReward? MapReward { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class MapSkillGrant(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess players, IProgramContentQueries content, IMatchRandomSource random,
    IProgramSkillGrantQueries grants, IProgramRuleLifetimes lifetimes, CoreGameEngineProgramSkillChangesEntries changes,
    CoreMatchLogEntries log, IPeiXiuCardRewards cards, IPeiXiuHealthRewards health, IPeiXiuHandRewards hands,
    IPeiXiuDrawRewards draws, IPeiXiuExchangeRewards exchanges, IPeiXiuVitalityRewards vitality,
    IPeiXiuTransferRewards transfers, IPeiXiuSupportRewards support, CoreGameEngineProgramTopReorderEntries reorder,
    IPeiXiuRecastRewards recasts, IPeiXiuDiscardRewards discards, IPeiXiuUseRewards uses,
    IPeiXiuPlacementRewards placements, IPeiXiuContestRewards contests, IPeiXiuTreasureRewards treasures)
    : IProgramFrameOperation<ChooseMapSkillDescriptor>
{
    private const string Select = "maozhu-map";
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ChooseMapSkill;
    private static SkillStateBoundarySpec[] Expiry =>
        [new(SkillStateBoundaryEvent.TurnEnded, SkillStateSubject.Owner, SkillStateBoundaryTiming.After, SkipIssued: true)];

    // A finished map contributes all four cities. On the last map the mask indexes
    // the atlas order, even when a single slide crossed several cities in reverse.
    internal static IEnumerable<string> Visited(PeiXiuJourney journey)
    {
        foreach (var map in journey.Completed)
        {
            yield return map.SkillId;
            foreach (var city in map.Cities) yield return city.SkillId;
        }
        yield return journey.Map.SkillId;
        for (int i = 0; i < journey.Map.Cities.Count; i++)
            if ((journey.Visited & (1 << i)) != 0) yield return journey.Map.Cities[i].SkillId;
    }

    private string[] Candidates(int seat, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.AfterTurnEnded, HistoryPoint: { } end } ||
            context.OwnerSeat != seat || context.SourceSeat != seat || end.TurnOwnerSeat != seat ||
            players.At(seat) is not { IsAlive: true, PeiXiuJourney: { } journey } || journey.Turn != end.ActualTurn)
            return [];
        return Visited(journey).Distinct(StringComparer.Ordinal).Where(content.HasSkill).ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, 925440, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) => Candidates(gate.OwnerSeat, gate.Context).Length > 0;

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Maozhu.Skill, TriggerId: "reward", InstructionIndex: 1, WindowContext: { } context } &&
        frame.GameplayHash == content.Skill(Maozhu.Skill).Program!.GameplayHash &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId && frames.Top?.Id == frame.Id;

    private PromptChoice[] Choices(ProgramSkillFrame frame, PeiXiuMapReward offer) =>
        offer.Candidates.Select(id =>
        {
            var skill = content.Skill(id);
            return new PromptChoice(new($"{Select}.{frame.Id}.{id}"), $"【{skill.Name}】{skill.Description}",
                [], [], new Dictionary<string, string> { ["program-action"] = Select, ["map-skill"] = id });
        }).ToArray();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var pool = Candidates(frame.OwnerSeat, frame.WindowContext);
        if (!Current(frame) || frame.MapReward is not null || pool.Length == 0)
            throw new InvalidOperationException("Maozhu requires a journey from the owner's just-ended turn.");

        var offer = new PeiXiuMapReward(frame.WindowContext!.HistoryPoint!.ActualTurn,
            Array.AsReadOnly(pool.Length <= 3 ? pool : random.Sample(pool, 3)));
        frames.ReplaceTop(frame with { MapReward = offer });
        var skill = content.Skill(Maozhu.Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat,
            "选择一个州城技能，获得至你的下个回合结束。", [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = Choices(frame, offer),
            SkillPrompt = new(Maozhu.Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        if (frame.MapReward?.SkillId is not { } selected)
            return prompt.Choices.OrderByDescending(c => Priority(c.Parameters["map-skill"], players.At(frame.OwnerSeat))).First();
        if (PeiXiuHealthRewards.Supports(selected)) return health.Choose(prompt, frame);
        if (PeiXiuHandRewards.Supports(selected)) return hands.Choose(prompt, frame);
        if (PeiXiuExchangeRewards.Supports(selected)) return exchanges.Choose(prompt, frame);
        if (PeiXiuDrawRewards.Supports(selected)) return draws.Choose(prompt, frame);
        if (PeiXiuTransferRewards.Supports(selected)) return transfers.Choose(prompt, frame);
        if (PeiXiuVitalityRewards.Supports(selected)) return vitality.Choose(prompt, frame);
        if (PeiXiuSupportRewards.Supports(selected)) return support.Choose(prompt, frame);
        if (PeiXiuRecastRewards.Supports(selected)) return recasts.Choose(prompt, frame);
        if (PeiXiuDiscardRewards.Supports(selected)) return discards.Choose(prompt, frame);
        if (PeiXiuUseRewards.Supports(selected)) return uses.Choose(prompt, frame);
        if (PeiXiuPlacementRewards.Supports(selected)) return placements.Choose(prompt, frame);
        if (PeiXiuContestRewards.Supports(selected)) return contests.Choose(prompt, frame);
        throw new InvalidOperationException("Unexpected decision after granting a map skill.");
    }

    private static int Priority(string id, CharacterState owner) => id switch
    {
        "ol:map-wenxian" => 6,
        "ol:map-youzhou" or "ol:map-shouchun" or "ol:map-taishan" => 4,
        "ol:map-fengyi" when owner.Hp < owner.MaxHp => 4,
        "ol:map-beiping" or "ol:map-changshan" or "ol:map-juyan" or "ol:map-yanmen" or "ol:map-lean" => 3,
        "ol:map-fengyi" => 0,
        _ => 2
    };

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { MapReward: { SkillId: null, GrantId: null } offer } frame ||
            !Current(frame) || offer.Turn != frame.WindowContext?.HistoryPoint?.ActualTurn ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Maozhu.Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || supplied.Cards.Count != 0 || supplied.Targets.Count != 0 ||
            Choices(frame, offer).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("Maozhu needs a skill from the original private offer.");

        var seat = frame.OwnerSeat;
        var pool = Candidates(seat, frame.WindowContext);
        if (offer.Candidates.Count != Math.Min(3, pool.Length) ||
            offer.Candidates.Distinct().Count() != offer.Candidates.Count || offer.Candidates.Except(pool).Any())
            throw new InvalidOperationException("Maozhu lost the original province or visited cities.");
        var id = choice.Parameters["map-skill"];
        var lifetime = lifetimes.CreateApplicationLifetime(seat, seat, Expiry, new(seat, seat, IssuedTurnNumber: offer.Turn))
            ?? throw new InvalidOperationException("Maozhu needs the owner's next turn end.");
        var source = $"maozhu:{frame.Id}:{frame.SkillInstanceId}";
        var grantId = $"{source}:{id}";
        var existing = grants.ActiveGrants(seat).FirstOrDefault(g => g.SkillId == id);
        prompts.Clear();
        frames.ReplaceTop(frame = frame with { MapReward = offer with { SkillId = id, GrantId = grantId } });
        changes.CommitProgramExplicitSkillSource(frame,
            new(grantId, id, existing?.SkillInstanceId ?? grantId, source) { Lifetime = lifetime });
        log.AddLog("SkillTriggered", $"{players.At(seat).Name} 发动【茂著】，获得【{content.SkillName(id)}】至下个回合结束。", seat);

        // A second source of an existing skill is not another acquisition.
        frame = frames.ActiveProgram(frame.Id);
        if (existing is not null || ResolveAcquisition(frame, id) == SkillProgramStepOutcome.Continue)
            frames.AdvanceProgram(frame.Id);
    }

    private SkillProgramStepOutcome ResolveAcquisition(ProgramSkillFrame frame, string id)
    {
        if (id == "ol:map-langya") return reorder.BeginProgramTopReorder(frame, 5, null, requireCurrentSeat: false);
        if (PeiXiuVitalityRewards.Supports(id)) return vitality.Begin(frame, id);
        if (PeiXiuTransferRewards.Supports(id)) return transfers.Begin(frame, id);
        if (PeiXiuSupportRewards.Supports(id)) return support.Begin(frame, id);
        if (PeiXiuRecastRewards.Supports(id)) return recasts.Begin(frame, id);
        if (PeiXiuDiscardRewards.Supports(id)) return discards.Begin(frame, id);
        if (PeiXiuUseRewards.Supports(id)) return uses.Begin(frame, id);
        if (PeiXiuPlacementRewards.Supports(id)) return placements.Begin(frame, id);
        if (PeiXiuContestRewards.Supports(id)) return contests.Begin(frame, id);
        if (PeiXiuTreasureRewards.Supports(id)) return treasures.Begin(frame, id);
        if (PeiXiuCardRewards.Supports(id)) return cards.Obtain(frame, id);
        if (PeiXiuHealthRewards.Supports(id)) return health.Begin(frame, id);
        if (PeiXiuHandRewards.Supports(id)) return hands.Begin(frame, id);
        if (PeiXiuExchangeRewards.Supports(id)) return exchanges.Begin(frame, id);
        if (PeiXiuDrawRewards.Supports(id)) return draws.Begin(frame, id);
        return SkillProgramStepOutcome.Continue;
    }
}
