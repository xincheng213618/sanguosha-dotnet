using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class JianbaiCommittedUseContract : IProgramCommittedUseContract
{
    public string SkillId => Jianbai.Skill;
    public void ValidateTrigger(SkillProgramTrigger trigger)
    {
        if (trigger is not { Id: Jianbai.Keep, Window: SkillProgramTriggerWindow.CardUseCommitted,
            OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
            Optional: false, Effects: [{ Op: SkillProgramEffectOp.ResolveJianbai }] })
            throw new InvalidOperationException("Jianbai requires the actor's committed use, including response uses.");
    }
}

internal sealed class ResolveJianbaiDescriptor : ProgramOwnerChoiceDescriptor<ResolveJianbaiDescriptor>,
    IBoundRecastSource
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveJianbai;
    public override ProgramContextCapability RequiredCapabilities => ProgramContextCapability.CardAction;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(3));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseCommitted)];

    public int MaximumMaterials => int.MaxValue;
    public bool Accepts(ProgramSkillFrame frame, ProgramSkillCardSetBinding source) =>
        frame is { SkillId: Jianbai.Skill, TriggerId: Jianbai.Keep, InstructionIndex: 1, JianbaiRecast: { } paid } &&
        frame.WindowContext?.CardUse?.CardActionId == paid.ActionId && source.Name == Jianbai.Recast &&
        source.CardIds.Count > 0 && source.CardIds.SequenceEqual(paid.Ids) &&
        source.SourceLocations.All(location => location.OwnerSeat == frame.OwnerSeat &&
            location.Zone is CardZoneKind.Hand or CardZoneKind.Equipment);
}

internal sealed record JianbaiRecast(long ActionId, IReadOnlyList<int> Ids);

public sealed partial record ProgramSkillFrame
{
    internal JianbaiRecast? JianbaiRecast { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Jianbai(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, ICardZoneQueries zones, IActualTurnRetainedCards retained,
    IProgramCardSetBindings sets, IBoundCardsRecastHost recast, CoreNativeCardAppearanceEntries appearance) : IProgramFrameOperation<ResolveJianbaiDescriptor>
{
    internal const string Skill = "clan:jianbai", Keep = "keep", Give = "give", Recast = "jianbai-recast";
    private const string ChooseSuit = "jianbai-suit";
    private const int Order = 924810;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveJianbai;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp gift = SkillProgramEffectOp.ResolveJianbaiGive;
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Op or gift)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Op or gift))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not [
                { Id: Keep, Window: SkillProgramTriggerWindow.CardUseCommitted, IsSkillInvocation: true,
                  OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, IncludeResponseUses: true,
                  CardCategories.Count: 0, CardKinds.Count: 0, RequireNoCardConversion: null,
                  Effects: [{ Op: Op, Target: SkillProgramEffectTarget.Owner }] },
                { Id: Give, Window: SkillProgramTriggerWindow.AfterTurnEnded, IsSkillInvocation: false,
                  Subject: SkillProgramTriggerSubject.Owner, TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving,
                  Effects: [{ Op: gift, Target: SkillProgramEffectTarget.Owner }] }
            ] || program.Triggers.Any(t => t.Optional || t.UsageLimit is not null || t.UsageScope is not null ||
                t.DynamicUsageLimit is not null || t.MarkerCost is not null || t.Condition.Kind != SkillProgramTriggerConditionKind.Always))
            throw new InvalidOperationException($"{path}: Jianbai requires committed uses and a single actual turn-end settlement.");
    }

    private IReadOnlyList<Card> Remaining(int seat, ProgramSkillWindowContext? context)
    {
        if (context is not { Window: SkillProgramTriggerWindow.CardUseCommitted, CardUse: { } use } ||
            frames.Find(context.ParentFrameId) is not ProgramCardTriggerWindowFrame window ||
            window.Action.ActionId != use.CardActionId || window.Action.ActorSeat != seat || use.ActorSeat != seat ||
            window.Action.EffectiveKind != use.EffectiveKind ||
            window.Action.Type == CardActionType.Response && window.CompletedResponseReturn is not { IsCommitted: true } ||
            !retained.CanRetain(seat, Skill, CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(use.EffectiveKind)))
            return [];
        // A response may still hold its physical cost when the commitment window opens.
        return zones.CardsAt(CardLocation.Hand(seat)).Concat(zones.CardsAt(CardLocation.Equipment(seat)))
            .Where(c => !window.Action.PhysicalCards.Any(cost => cost.CardId == c.Id))
            .Select(card =>
            {
                var suit = appearance.EffectiveSuit(players.At(seat), card);
                return suit == card.Suit ? card : card with { Suit = suit };
            }).ToArray();
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Op)]
    internal bool Eligible(ProgramTriggerLegalityContext gate) =>
        Remaining(gate.OwnerSeat, gate.Context).Any(card => card.Suit != Suit.None);

    private static PromptChoice[] Options(long id, IReadOnlyList<Card> remaining) =>
        remaining.Where(card => card.Suit != Suit.None).GroupBy(c => c.Suit).OrderBy(g => g.Key)
            .Select(group => new PromptChoice(new($"{ChooseSuit}.{id}.{group.Key}"),
                $"保留{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(group.Key)}（{group.Count()}张），重铸其余{remaining.Count - group.Count()}张",
                [], [], new Dictionary<string, string> { ["program-action"] = ChooseSuit, ["suit"] = group.Key.ToString() }))
            .ToArray();

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (frame is not { SkillId: Skill, TriggerId: Keep, InstructionIndex: 1, JianbaiRecast: null })
            throw new InvalidOperationException("Jianbai must start on the original committed use.");
        var remaining = Remaining(frame.OwnerSeat, frame.WindowContext);
        var choices = Options(frame.Id, remaining);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        if (choices is [var only]) return Retain(frame, remaining, only);
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "保留一种花色的所有牌，重铸其余手牌和装备。",
            [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var remaining = Remaining(frame.OwnerSeat, frame.WindowContext);
        return prompt.Choices.OrderByDescending(c => remaining.Where(card => card.Suit.ToString() == c.Parameters["suit"])
            .Sum(card => CoreNativeAiDecisionsRuntime.GetKeepValue(card, players.At(frame.OwnerSeat)))).First();
    }

    [ProgramAnswer(ChooseSuit)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { SkillId: Skill, TriggerId: Keep, InstructionIndex: 1, JianbaiRecast: null } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || supplied.Cards.Count != 0 || supplied.Targets.Count != 0)
            throw new InvalidOperationException("Jianbai requires the owner's private suit choice.");
        var remaining = Remaining(frame.OwnerSeat, frame.WindowContext);
        var options = Options(frame.Id, remaining);
        if (options.SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Parameters.OrderBy(p => p.Key).SequenceEqual(supplied.Parameters.OrderBy(p => p.Key)))
            throw new InvalidOperationException("The chosen suit must be present in the owner's current cards.");
        prompts.Clear();
        if (Retain(frame, remaining, choice) == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(frame.Id);
    }

    private SkillProgramStepOutcome Retain(ProgramSkillFrame frame, IReadOnlyList<Card> remaining, PromptChoice choice)
    {
        var use = frame.WindowContext!.CardUse!;
        var suit = Enum.Parse<Suit>(choice.Parameters["suit"]);
        var kept = remaining.Where(c => c.Suit == suit).Select(c => c.Id).ToArray();
        var paid = remaining.Where(c => c.Suit != suit).Select(c => c.Id).ToArray();
        retained.Retain(frame, CoreGameEngineProgramCardPaymentsRuntime.GetProgramCardCategory(use.EffectiveKind), kept);
        if (paid.Length == 0) return SkillProgramStepOutcome.Continue;

        frames.ReplaceTop(frame with { JianbaiRecast = new(use.CardActionId, Array.AsReadOnly(paid)) });
        sets.SetProgramCardSet(frame.Id, Recast, paid, SkillProgramCardSetVisibility.Public,
            paid.Select(zones.GetLocation).ToArray(), selectionActorSeat: frame.OwnerSeat);
        return recast.RecastBoundCards(frames.ActiveProgram(frame.Id), Recast);
    }
}
