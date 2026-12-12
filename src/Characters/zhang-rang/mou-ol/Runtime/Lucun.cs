using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;
using TrickOption = CardGame.Core.GameEngine.ProgramOrdinaryTrickUseOption;

namespace CardGame.Core;

internal sealed class UseLucunDescriptor : ProgramOwnerChoiceDescriptor<UseLucunDescriptor>, IRequestedSlashSource
{
    public bool CanProvide(CharacterState actor, int round) => actor.IsAlive &&
        actor.LucunBasicRound != round && !actor.LucunNames.Contains(CardKind.Slash);
    public void Commit(CharacterState actor, int round, CardKind kind) => Record(actor, round, kind, basic: true);

    internal static void Record(CharacterState actor, int round, CardKind kind, bool basic)
    {
        var name = CoreGameEngineAlternativeViewAsCostsRuntime.ProgramBasicCardName(kind);
        if (actor.LucunNames.Contains(name) || (basic ? actor.LucunBasicRound : actor.LucunTrickRound) == round)
            throw new InvalidOperationException("Lucun cannot repeat a name or spend a round allowance twice.");
        actor.LucunNames = [.. actor.LucunNames, name];
        if (basic) actor.LucunBasicRound = round;
        else actor.LucunTrickRound = round;
    }

    public override SkillProgramEffectOp Op => SkillProgramEffectOp.UseLucun;
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.ActualRound, Activated: ProgramTrackedFact.ActualRound);
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.UseSelectedCardsAs,
        static (_, context) => context.PublicControlValue(5));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) => [];
}

public sealed partial class CharacterState
{
    // The reset clears names only. Extra turns within a round keep both category charges.
    internal IReadOnlyList<CardKind> LucunNames { get; set; } = [];
    internal int? LucunBasicRound { get; set; }
    internal int? LucunTrickRound { get; set; }
}

public sealed partial record ProgramSkillFrame
{
    internal IReadOnlyList<int>? LucunTargets { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Lucun(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramTurnWindowEntryFacts rounds, IKernelContentRegistryAccess registry,
    IKernelMatchModeRulesAccess mode, CoreGameEngineVirtualBasicOffersEntries basics, IRecordedTrickUses tricks,
    IVirtualRescueUses rescues, CoreMatchLogEntries log) : IProgramFrameOperation<UseLucunDescriptor>
{
    private const string Skill = "mou:lucun", Choose = "lucun-use";
    private const int Order = 924900;
    private const SkillProgramEffectOp Use = SkillProgramEffectOp.UseLucun, Collect = SkillProgramEffectOp.CollectLucun,
        Remove = SkillProgramEffectOp.RemoveLucun;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        static bool Issued(IReadOnlyList<SkillProgramEffect> effects) => effects is
            [{ Op: Use, Target: SkillProgramEffectTarget.Owner }, { Op: Collect, Target: SkillProgramEffectTarget.Owner }];
        if (program.Id != Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Use or Collect or Remove)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Use or Collect or Remove))) return;
        if (program.Id != Skill || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Activations is not [{ Id: "use", MinCards: 0, MaxCards: 0, MinTargets: 0, MaxTargets: 0,
                UsesPerTurn: null, UsesPerPhase: null } play] || !Issued(play.Effects) ||
            program.Triggers is not [
                { Id: "rescue", Window: SkillProgramTriggerWindow.DyingResponse, Subject: SkillProgramTriggerSubject.Owner, Optional: true } rescue,
                { Id: "request-collect", Window: SkillProgramTriggerWindow.CardUseCompleted,
                  OwnerRelation: SkillProgramCardActionOwnerRelation.Actor, Optional: false, IsSkillInvocation: false,
                  Effects: [{ Op: Collect, Target: SkillProgramEffectTarget.Owner }] },
                { Id: "remove", Window: SkillProgramTriggerWindow.AfterTurnEnded, Subject: SkillProgramTriggerSubject.Owner, Optional: false,
                  TurnOwnerScope: SkillProgramTurnOwnerScope.AnyLiving, Effects: [
                    { Op: Remove, Target: SkillProgramEffectTarget.Owner },
                    { Op: SkillProgramEffectOp.Draw, Target: SkillProgramEffectTarget.Owner, Amount: 1,
                      Condition.Kind: SkillProgramConditionKind.Always, AwaitMovementTriggers: true }] }
            ] || !Issued(rescue.Effects) || program.Triggers.Any(t => t is not
                { MarkerCost: null, UsageScope: null, UsageLimit: null,
                  DynamicUsageLimit: null, Condition.Kind: SkillProgramTriggerConditionKind.Always }))
            throw new InvalidOperationException($"{path}: Lucun needs one collection after each use and one removal before the turn-end draw.");
    }

    private sealed record Option(CardKind Kind, int[] Targets, string Text, TrickOption? Trick = null)
    {
        internal int[] Designated => Kind == CardKind.BorrowedSword
            ? Targets.Where((_, i) => i % 2 == 0).Distinct().ToArray() : Targets;

        internal PromptChoice Choice(long frameId) => new(
            new(FormattableString.Invariant($"{Choose}.{frameId}.{Kind}.{Trick?.Id.Value ?? Targets[0].ToString(System.Globalization.CultureInfo.InvariantCulture)}")),
            Text, [], Targets, new Dictionary<string, string> { ["program-action"] = Choose, ["kind"] = Kind.ToString() });
    }

    private IEnumerable<Option> Options(CharacterState owner, int? victim)
    {
        if (!owner.IsAlive || rounds.Winner != Winner.None) yield break;
        var seat = owner.Seat;
        bool Available(CardKind kind) =>
            !owner.LucunNames.Contains(CoreGameEngineAlternativeViewAsCostsRuntime.ProgramBasicCardName(kind)) &&
            mode._modeRules.Cards.IsDeclaredCardNameAllowed(kind) &&
            registry._contentRegistry.Cards.Values.Any(c => c.LegacyKind == kind);

        if (owner.LucunBasicRound != rounds.RoundNumber)
        {
            var legal = victim is { } target
                ? new[] { CardKind.Peach, CardKind.Alcohol }.Where(k => rescues.CanUse(seat, target, k)).Select(k => (k, target))
                : basics.VirtualBasicOptions2(seat, anyRegisteredBasic: true);
            foreach (var (kind, recipient) in legal)
                if (Available(kind))
                    yield return new(kind, [recipient], $"视为对{players.At(recipient).Name}使用【{CardCatalog.Get(kind).DisplayName}】");
        }

        if (victim is not null || owner.LucunTrickRound == rounds.RoundNumber) yield break;
        foreach (var trick in tricks.Options(seat, null))
        {
            if (!Available(trick.EffectiveCardKind)) continue;
            // Draw Two has an implicit self target in the ordinary-trick chooser.
            int[] targets = trick.EffectiveCardKind == CardKind.DrawTwo ? [seat] : trick.TargetSeats.ToArray();
            if (targets.Length != 0) yield return new(trick.EffectiveCardKind, targets, trick.Description, trick);
        }
    }

    [ProgramActivationLegality(ProgramActivationLegalityPhase.AfterCommonStart, Order, Use)]
    internal bool CanPlay(ProgramActivationLegalityContext gate) => Options(gate.Owner, null).Any();

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Use)]
    internal bool CanRescue(ProgramTriggerLegalityContext gate) =>
        gate.Context is { Window: SkillProgramTriggerWindow.DyingResponse, TargetSeat: { } victim } && Options(gate.Owner, victim).Any();

    private bool Current(ProgramSkillFrame frame) =>
        frame is { SkillId: Skill, InstructionIndex: 1, HistoricalTrickResponse: null, VirtualBasicDraft: null,
            LucunTargets: null, SelectedCardIds.Count: 0, SelectedTargetSeats.Count: 0 } &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash &&
        (frame is { ActivationId: "use", TriggerId: null, WindowContext: null } ||
            frame is { TriggerId: "rescue", WindowContext: { Window: SkillProgramTriggerWindow.DyingResponse,
                TargetSeat: { } victim } context } && frames.ParentOf(frame.Id) is DyingFrame dying &&
                dying.Id == context.ParentFrameId && dying.VictimSeat == victim && dying.ResponderSeat == frame.OwnerSeat);

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame)) throw new InvalidOperationException("Lucun needs the current use or rescue entry.");
        var owner = players.At(frame.OwnerSeat);
        var choices = Options(owner, frame.WindowContext?.TargetSeat).Select(o => o.Choice(frame.Id)).ToArray();
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, owner.Seat, "选择本局尚未以【赂存】使用过的牌和目标。", [],
            choices.SelectMany(c => c.Targets).Distinct().ToArray(), owner.Seat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, owner.IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Use)]
    internal PromptChoice Pick(PendingDecision prompt, ProgramSkillFrame frame) =>
        prompt.Choices.OrderBy(c => c.Parameters["kind"] switch
        {
            nameof(CardKind.Peach) => 0,
            nameof(CardKind.DrawTwo) => 1,
            nameof(CardKind.Snatch) => 2,
            nameof(CardKind.FireSlash) or nameof(CardKind.Slash) or nameof(CardKind.Duel) => 3,
            nameof(CardKind.Alcohol) => 4,
            _ => 5
        }).ThenBy(c => players.At(c.Targets[0]).Hp).First();

    [ProgramAnswer(Choose)]
    internal void Answer(PromptChoice selected)
    {
        if (frames.Top is not ProgramSkillFrame frame || !Current(frame) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt || prompt.PlayerSeat != frame.OwnerSeat ||
            Options(players.At(frame.OwnerSeat), frame.WindowContext?.TargetSeat).SingleOrDefault(o => o.Choice(frame.Id).Id == selected.Id) is not { } option ||
            !option.Targets.SequenceEqual(selected.Targets) || selected.Cards.Count != 0 ||
            !option.Choice(frame.Id).Parameters.OrderBy(k => k.Key).SequenceEqual(selected.Parameters.OrderBy(k => k.Key)))
            throw new InvalidOperationException("Lucun requires the current player's unused name, category and legal targets.");
        prompts.Clear();
        var actor = players.At(frame.OwnerSeat);
        UseLucunDescriptor.Record(actor, rounds.RoundNumber, option.Kind, option.Trick is null);
        log.AddLog("SkillTriggered", $"{actor.Name} 发动【赂存】，视为使用【{CardCatalog.Get(option.Kind).DisplayName}】。", actor.Seat);

        frame = frame with { LucunTargets = Array.AsReadOnly(option.Designated) };
        if (option.Trick is { } trick)
        {
            frames.ReplaceTop(frame = frame with { HistoricalTrickResponse = new(option.Kind) });
            tricks.Issue(frame, trick);
        }
        else if (frame.TriggerId is not null)
        {
            frames.ReplaceTop(frame);
            rescues.Issue(frame, option.Kind);
        }
        else
        {
            frames.ReplaceTop(frame = frame with { VirtualBasicDraft = new(frame.InstructionIndex) });
            basics.IssueVirtualBasic(frame, (option.Kind, option.Targets.Single()));
        }
    }

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.SkillId == Skill &&
        (frame.HistoricalTrickResponse?.ChildUseId is not null || frame.VirtualBasicDraft?.ChildFrameId is not null);
}
