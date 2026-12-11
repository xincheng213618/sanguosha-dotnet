using System.Globalization;

namespace CardGame.Core;

internal interface IRoundSuitUseProhibitions : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Choose(ProgramSkillFrame frame);
}

internal sealed class ChooseRoundSuitUseProhibitionDescriptor : ProgramOperationDescriptorBase
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseRoundSuitUseProhibition;
    public override ISkillProgramEffectHandler Handler { get; } = new ChooseRoundSuitUseProhibitionHandler();
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } =
        new(ProgramOperationAiSemantic.ChooseOption, static (_, _) => { });

    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader)
    {
        reader.AllowOnly("op", "target");
        return new(Op, FilterBoundCardsProgramOperationDescriptor.Owner(reader), 0,
            new(SkillProgramConditionKind.Always, 0, []));
    }

    public override IReadOnlyList<SkillStateBoundarySpec> LifetimeBoundaries(SkillProgramEffect effect) =>
        CardActionProhibitionOptions.RoundUseSuitUntil;

    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.RoundStarting)];
}

internal sealed class ChooseRoundSuitUseProhibitionHandler : ISkillProgramEffectHandler
{
    public SkillProgramEffectOp Op => SkillProgramEffectOp.ChooseRoundSuitUseProhibition;

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IRoundSuitUseProhibitions>().Choose(frame);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class RoundSuitUseProhibitionsRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramBindingFacts bindings, IAppliedCardActionRestrictions restrictions, ICardZoneQueries zones,
    IMatchParticipantStateAccess participants, RuntimeEntries.CoreNativeCardAppearanceEntries appearance)
    : IRoundSuitUseProhibitions
{
    private readonly (Suit Suit, string Label)[] _suits =
        [(Suit.Spade, "黑桃"), (Suit.Heart, "红桃"), (Suit.Club, "梅花"), (Suit.Diamond, "方片")];

    public SkillProgramStepOutcome Choose(ProgramSkillFrame frame)
    {
        ValidateRoundWindow(frame);
        var choices = Enumerable.Range(0, 1 << _suits.Length).Select(mask =>
        {
            var option = OptionId(mask);
            var label = mask == 0 ? "不选花色" : string.Join("、", Selected(mask).Select(item => item.Label));
            return new PromptChoice(ChoiceIdFor(frame, option), label, [], [],
                new Dictionary<string, string>
                {
                    ["program-action"] = "choose-round-use-suits",
                    ["option-id"] = option,
                    ["suit-mask"] = mask.ToString(CultureInfo.InvariantCulture)
                });
        }).ToArray();
        var skill = bindings.Skill(frame.SkillId);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, "选择本轮禁用的花色。", [], [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(),
            IsPrivate = true,
            SkillPrompt = new(frame.SkillId, skill.Name, "选择本轮禁用的花色", skill.Description),
            Choices = Array.AsReadOnly(choices)
        }, bindings.IsHuman(frame.OwnerSeat));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAnswer("choose-round-use-suits")]
    internal void AcceptSelection(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame frame || prompts.Current?.PlayerSeat != frame.OwnerSeat)
            throw new InvalidOperationException("The round suit selection has lost its owner.");
        ValidateRoundWindow(frame);
        if (!int.TryParse(selected.Parameters.GetValueOrDefault("suit-mask"), NumberStyles.None, CultureInfo.InvariantCulture, out var mask) ||
            mask < 0 || mask >= (1 << _suits.Length) || selected.Id != ChoiceIdFor(frame, OptionId(mask)))
            throw new InvalidOperationException("The round suit selection is invalid.");

        prompts.Clear();
        restrictions.GrantOwnRoundUseSuits(frame, Selected(mask).Select(item => item.Suit).ToArray());
        frames.AdvanceProgram(frame.Id);
    }

    [ProgramAiChoice(SkillProgramEffectOp.ChooseRoundSuitUseProhibition)]
    internal PromptChoice ChooseForAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        var owner = participants.At(frame.OwnerSeat);
        var handSuits = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat))
            .Select(card => appearance.EffectiveSuit(owner, card)).ToArray();
        var leastHeld = Enumerable.Range(0, _suits.Length)
            .OrderBy(index => handSuits.Count(suit => suit == _suits[index].Suit)).First();
        var preferred = OptionId(1 << leastHeld);
        return decision.Choices.Single(choice => choice.Parameters.GetValueOrDefault("option-id") == preferred);
    }

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeGainQualification, 7102)]
    internal bool HasRoundSuitsToAward(ProgramTriggerCandidate candidate, SkillProgramTrigger trigger,
        ProgramSkillWindowContext context) =>
        trigger.Effects is not [{ NumberExpression: SkillProgramNumberExpression.OwnRoundProhibitedSuitCount }] ||
        restrictions.CountOwnRoundUseSuits(candidate.OwnerSeat, candidate.SkillId, candidate.SkillInstanceId) > 0;

    private void ValidateRoundWindow(ProgramSkillFrame frame)
    {
        if (frame.WindowContext is not { Window: SkillProgramTriggerWindow.RoundStarting, ParentFrameId: var windowId } ||
            frames.ParentOf(frame.Id) is not ProgramLifecycleTriggerWindowFrame
                { Continuation: ProgramLifecycleContinuation.BeiMiHuPreludeRound } window ||
            window.Id != windowId || frames.ParentOf(window.Id) is not BeiMiHuTurnPreludeFrame { RoundAdvanced: true })
            throw new InvalidOperationException("The suit selection requires its actual round opening.");
    }

    private IEnumerable<(Suit Suit, string Label)> Selected(int mask) =>
        _suits.Where((_, index) => (mask & (1 << index)) != 0);

    private static string OptionId(int mask) => "suits-" + mask.ToString(CultureInfo.InvariantCulture);

    private static ChoiceId ChoiceIdFor(ProgramSkillFrame frame, string option) => new($"round-use-suits.{frame.Id}.{option}");
}
