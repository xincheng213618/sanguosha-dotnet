using System.Globalization;
using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

public sealed partial class CharacterState
{
    internal int? KuangxinPreparationHp { get; set; }
    internal int KuangxinRevealCount { get; set; }
}

public enum KuangxinStage { ChooseLoss, Paying, LossChildren, Drawing, DrawChildren, ChooseCards, Revealed }

public sealed record KuangxinResolution(KuangxinStage Stage, int Before, int Amount = 0, int Required = 0,
    IReadOnlyList<int>? Selected = null);

public sealed partial record ProgramSkillFrame
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public KuangxinResolution? Kuangxin { get; init; }
}

internal sealed class ResolveKuangxinDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveKuangxin;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationInteraction Interaction => ProgramOperationInteraction.Choice;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.PublicCardRevealHistory);
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindows([SkillProgramTriggerWindow.TurnStartBeforeNormalFlow,
            SkillProgramTriggerWindow.PlayPhaseStarting, SkillProgramTriggerWindow.TurnEnding])];

    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IKuangxin>().Begin(frame, targetSeat);

    [ProgramCatalogValidation(924310)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != "ol:kuangxin" && !program.Triggers.Any(t =>
            t.Effects.Any(e => e.Op == SkillProgramEffectOp.ResolveKuangxin))) return;
        if (program.Id != "ol:kuangxin" || program.Triggers.Count != 3 || program.Triggers.Any(t =>
            t.Subject != SkillProgramTriggerSubject.Owner || t.Optional || t.UsageScope is not null ||
            t.IsSkillInvocation != (t.Id != "prepare") ||
            t.Condition.Kind != SkillProgramTriggerConditionKind.Always ||
            t.Effects is not [{ Op: SkillProgramEffectOp.ResolveKuangxin }] || (t.Id, t.Window) is not
                (("prepare", SkillProgramTriggerWindow.TurnStartBeforeNormalFlow) or
                 ("play", SkillProgramTriggerWindow.PlayPhaseStarting) or ("ending", SkillProgramTriggerWindow.TurnEnding))))
            throw new InvalidOperationException($"{path}: Kuangxin requires its three mandatory owner phase windows.");
    }
}

internal interface IKuangxin : IProgramRuntimeOperations
{
    SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int ownerSeat);
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class KuangxinRuntime(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IMatchParticipantStateAccess participants, IProgramContentQueries content, ICardZoneQueries zones,
    CoreGameEnginePrepPoisonOutcomesEntries losses, CoreGameEngineHpChangeProgramsEntries changes,
    IProgramChildWindows children, IProgramOperationDraws draws, IProgramRuntimeEvents events,
    IProgramCardSnapshotQueries snapshots, IPublicHandRevealWindows reveals, IProgramCardSetBindings bindings,
    IProgramHealthChildQueries health, IProgramHealthChildOperations observers, ICoreMatchOutcomeWinnerAccess outcome) : IKuangxin
{
    private const SkillProgramEffectOp Operation = SkillProgramEffectOp.ResolveKuangxin;
    private const int Order = 924310;
    private const string Skill = "ol:kuangxin", Loss = "kuangxin-loss", Show = "kuangxin-reveal", Hand = "kuangxin-hand";
    private static CardMoveReason DrawReason => new("skill-program.ol:kuangxin.draw");

    private bool IsCurrent(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, InstructionIndex: 1, WindowContext: { } context } &&
        context.OwnerSeat == frame.OwnerSeat && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        (frame.TriggerId, context.Window) is ("prepare", SkillProgramTriggerWindow.TurnStartBeforeNormalFlow)
            or ("play", SkillProgramTriggerWindow.PlayPhaseStarting) or ("ending", SkillProgramTriggerWindow.TurnEnding);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame, int ownerSeat)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.OwnerSeat != ownerSeat || !IsCurrent(frame) || frame.Kuangxin is not null)
            throw new InvalidOperationException("Kuangxin needs its own original phase window.");
        var owner = participants.At(ownerSeat);
        if (!owner.IsAlive || !owner.HasHpValue || owner.Hp <= 0) return SkillProgramStepOutcome.Continue;
        if (frame.TriggerId == "prepare")
            owner.KuangxinPreparationHp = owner.Hp;
        else if (frame.TriggerId == "ending")
        {
            if (owner.KuangxinPreparationHp is not { } saved) return SkillProgramStepOutcome.Continue;
            var before = owner.Hp;
            var after = Math.Min(owner.MaxHp, saved);
            if (after == before) return SkillProgramStepOutcome.Continue;
            // Adjustment has a health-change window but neither a loss nor a recovery payment.
            owner.Hp = after;
            changes.RecordHpChange(frame.Id, ownerSeat, ownerSeat, before, after, HpChangeKind.Setting);
        }
        else
        {
            frames.ReplaceTop(frame with { Kuangxin = new(KuangxinStage.ChooseLoss, owner.Hp) });
            Resume(frame.Id);
            return SkillProgramStepOutcome.AwaitChoice;
        }
        return SkillProgramStepOutcome.Continue;
    }

    private IReadOnlyList<Card> Cards(int seat) => zones.CardsAt(CardLocation.Hand(seat));

    private PromptChoice[] Options(ProgramSkillFrame frame, KuangxinResolution state)
    {
        if (state.Stage == KuangxinStage.ChooseLoss && state.Before == participants.At(frame.OwnerSeat).Hp)
            return Enumerable.Range(1, state.Before).Select(amount => new PromptChoice(
                new(FormattableString.Invariant($"{Loss}.{frame.Id}.{amount}")), $"失去{amount}点体力，摸{amount}张牌",
                [], [], new Dictionary<string, string> { ["program-action"] = Loss,
                    ["amount"] = amount.ToString(CultureInfo.InvariantCulture) })).ToArray();
        if (state.Stage != KuangxinStage.ChooseCards || state.Selected is not { } selected ||
            state.Required <= selected.Count || state.Required > Cards(frame.OwnerSeat).Count)
            throw new InvalidOperationException("Kuangxin requires the outstanding selection.");
        return Cards(frame.OwnerSeat).Where(card => !selected.Contains(card.Id)).Select(card =>
            new PromptChoice(new(FormattableString.Invariant($"{Show}.{frame.Id}.{selected.Count}.{card.Id}")),
                $"展示【{card.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(card.Suit)}{card.RankText}",
                [card.Id], [], new Dictionary<string, string> { ["program-action"] = Show })).ToArray();
    }

    private void Publish(ProgramSkillFrame frame, KuangxinResolution state)
    {
        var choices = Options(frame, state);
        var skill = content.Skill(Skill);
        var text = state.Stage == KuangxinStage.ChooseLoss ? "狂信：选择失去的体力值。"
            : $"狂信：还须选择{state.Required - state.Selected!.Count}张手牌一同展示。";
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text,
            choices.SelectMany(choice => choice.Cards).ToArray(), [], frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, participants.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Operation)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.Kuangxin?.Stage == KuangxinStage.ChooseLoss) return decision.Choices[0];
        var cards = Cards(frame.OwnerSeat);
        return decision.Choices.OrderBy(choice => cards.Single(c => c.Id == choice.Cards[0]).Kind switch
        {
            CardKind.Peach => 3, CardKind.Dodge or CardKind.Nullification => 2, _ => 1
        }).First();
    }

    [ProgramAnswer(Loss, Show)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { TriggerId: "play", Kuangxin: { } state } frame ||
            prompts.Current?.PlayerSeat != frame.OwnerSeat || !IsCurrent(frame) || !participants.At(frame.OwnerSeat).IsAlive ||
            Options(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            supplied.Targets.Count != 0 || !choice.Cards.SequenceEqual(supplied.Cards))
            throw new InvalidOperationException("Kuangxin needs the original quantity or a distinct current hand card.");
        prompts.Clear();
        state = state.Stage == KuangxinStage.ChooseLoss
            ? state with { Stage = KuangxinStage.Paying, Amount = int.Parse(choice.Parameters["amount"], CultureInfo.InvariantCulture) }
            : state with { Selected = Array.AsReadOnly<int>([.. state.Selected!, choice.Cards[0]]) };
        frames.ReplaceTop(frame with { Kuangxin = state });
        Resume(frame.Id);
    }
}
