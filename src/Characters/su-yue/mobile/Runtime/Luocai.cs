using System.Text;
using CardGame.Core.EngineOwners;

namespace CardGame.Core;

internal sealed class ResolveLuocaiDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    internal const string Shown = "luocai-shown";
    internal const string Taken = "luocai-taken";

    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveLuocai;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualRound);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new CreateCardSet(Shown, 5, true), new DeriveCardSet(Shown, Taken, [], 3)];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host)
    {
        var runtime = host.GetCapability<ILuocai>();
        var materials = runtime.Materials(frame, targetSeat);
        host.RevealTopCards(frame.Id, frame.OwnerSeat, materials.Count >= 5 ? 5 : 3, null, Shown,
            SkillProgramCardSetVisibility.Public);
        return runtime.SelectMatches(frame.Id, materials);
    }
}

internal interface ILuocai : IProgramRuntimeOperations
{
    IReadOnlyList<Card> Materials(ProgramSkillFrame frame, int owner);
    SkillProgramStepOutcome SelectMatches(long id, IReadOnlyList<Card> materials);
}

public sealed partial record DamageFrame
{
    internal bool LuocaiFirstDamage { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class LuocaiRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    IProgramCardSetBindings bindings, IProgramTriggerUsageQuery usage) : ILuocai
{
    private const int Order = 924286;
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveLuocai;
    private const string Skill = "mobile:luocai";
    private const string Trigger = "first-damage";
    private const string Choose = "luocai-choose";

    // A seat can take its first damage before receiving the skill or the ninth card.
    // Stamp that exact damage so a nested application cannot reopen the window.
    [ProgramRuleObserver(ProgramRulePhase.BeforeEvent, Order)]
    internal void RecordDamage(DamageAppliedEvent applied)
    {
        if (applied.Amount <= 0 || !content.HasTriggerOperation(Operation) ||
            frames.Top is not DamageFrame damage || damage.TargetSeat != applied.TargetSeat ||
            damage.Amount != applied.Amount) return;
        if (usage.TryConsumeUsage(applied.TargetSeat, Skill, "damage-received", SkillUsageScope.Round, 1))
            frames.ReplaceTop(damage with { LuocaiFirstDamage = true });
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, Operation)]
    internal bool CanStart(ProgramActivationLegalityContext gate) =>
        gate.SkillId == Skill && gate.Activation.Id == "luocai" && SuYueRules.Cards(zones, gate.OwnerSeat).Count > 0;

    private bool FirstDamage(int owner, ProgramSkillWindowContext? context) =>
        context is { Window: SkillProgramTriggerWindow.AfterDamageApplied, DamageFrameId: { } id, Amount: > 0 } &&
        context.TargetSeat == owner && frames.Find(id) is DamageFrame { LuocaiFirstDamage: true } damage &&
        damage.TargetSeat == owner && damage.Amount == context.Amount;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Operation)]
    internal bool CanOffer(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Skill && gate.Trigger.Id == Trigger && FirstDamage(gate.OwnerSeat, gate.WindowContext) &&
        SuYueRules.Cards(zones, gate.OwnerSeat).Count >= 9;

    public IReadOnlyList<Card> Materials(ProgramSkillFrame supplied, int owner)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var materials = SuYueRules.Cards(zones, owner);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != owner || frame.SkillId != Skill ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash || frame.InstructionIndex != 1 ||
            frame.SelectedCardIds.Count != 0 || frame.SelectedTargetSeats.Count != 0 ||
            (frame.TriggerId is null ? frame.ActivationId != "luocai" || materials.Count == 0
                : frame.TriggerId != Trigger || materials.Count < 9 || !FirstDamage(owner, frame.WindowContext)))
            throw new InvalidOperationException("Luocai requires its original activation or first damage window.");
        return materials;
    }

    private Card[] MatchingCards(ProgramSkillFrame frame, IReadOnlyList<Card> materials)
    {
        var shown = ProgramBoundCardRuntime.GetProgramCardSet(frame, ResolveLuocaiDescriptor.Shown);
        if (shown.Visibility != SkillProgramCardSetVisibility.Public ||
            shown.CardIds.Count > (materials.Count >= 5 ? 5 : 3) ||
            shown.SourceLocations.Any(location => location != CardLocation.Processing))
            throw new InvalidOperationException("Luocai requires the original public reveal.");
        var ranks = materials.Where(card => card.Rank > 0).Select(card => card.Rank).ToHashSet();
        var letters = materials.SelectMany(card => card.DisplayName.EnumerateRunes())
            .Where(Rune.IsLetter).ToHashSet();
        var processing = zones.CardsAt(CardLocation.Processing);
        return shown.CardIds.Select(id => processing.Single(card => card.Id == id))
            .Where(card => ranks.Contains(card.Rank) || card.DisplayName.EnumerateRunes().Any(letters.Contains)).ToArray();
    }

    private void Take(long id, IReadOnlyList<int> cards) =>
        bindings.SetProgramCardSet(id, ResolveLuocaiDescriptor.Taken, cards, SkillProgramCardSetVisibility.Public);

    private static PromptChoice Choice(long id, Card card) =>
        new(new(FormattableString.Invariant($"{Choose}.{id}.{card.Id}")),
            $"获得【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
            [card.Id], [], new Dictionary<string, string> { ["program-action"] = Choose });

    public SkillProgramStepOutcome SelectMatches(long id, IReadOnlyList<Card> materials)
    {
        var frame = frames.ActiveProgram(id);
        var matches = MatchingCards(frame, materials);
        var ids = matches.Select(card => card.Id).ToArray();
        if (materials.Count < 5 || matches.Length <= 1)
        {
            Take(id, ids);
            return SkillProgramStepOutcome.Continue;
        }

        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "罗材：选择一张符合条件的牌获得。", ids, [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description),
            Choices = matches.Select(card => Choice(id, card)).ToArray()
        }, participants.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame) => decision.Choices[0];

    [ProgramAnswer(Choose)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat ||
            !participants.At(frame.OwnerSeat).IsAlive || choice.Cards is not [var selected] || choice.Targets.Count != 0)
            throw new InvalidOperationException("Luocai requires one card from its owner's reveal.");
        var materials = Materials(frame, frame.OwnerSeat);
        var matches = MatchingCards(frame, materials);
        if (materials.Count < 5 || matches.Length < 2 ||
            !matches.Any(card => card.Id == selected && Choice(frame.Id, card).Id == choice.Id))
            throw new InvalidOperationException("The chosen card is not among the matching Luocai cards.");
        prompts.Clear();
        Take(frame.Id, [selected]);
        frames.AdvanceProgram(frame.Id);
    }
}
