using System.Globalization;
using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class ResolveKaigongDescriptor : ProgramOwnerChoiceDescriptor<ResolveKaigongDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveKaigong;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(6));
    public override ProgramFactRequirements FactRequirements => new(Triggered: ProgramTrackedFact.NativeActionAppearance);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.AfterDamageApplied)];

    [ProgramCatalogValidation(924560)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp op = SkillProgramEffectOp.ResolveKaigong;
        if (program.Id != Kaigong.Skill && !program.Triggers.Any(t => t.Effects.Any(e => e.Op == op)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op == op))) return;
        if (program.Id != Kaigong.Skill || program.Activations.Count != 0 || program.ViewAs.Count != 0 ||
            program.Modifiers.Count != 0 || program.Triggers is not [
                { Id: "dealing", Subject: SkillProgramTriggerSubject.DamageSource },
                { Id: "taking", Subject: SkillProgramTriggerSubject.Owner }] ||
            program.Triggers.Any(t => t is not { Window: SkillProgramTriggerWindow.AfterDamageApplied,
                DamageOccurrence: SkillProgramDamageOccurrence.PerDamage, Optional: true, IsSkillInvocation: true,
                NamedUsageGroup: "exchange", UsageScope: SkillUsageScope.Turn, UsageLimit: 1, MarkerCost: null,
                Condition.Kind: SkillProgramTriggerConditionKind.OtherDamageParticipantAlive,
                Effects: [{ Op: op, Target: SkillProgramEffectTarget.Owner }] }))
            throw new InvalidOperationException($"{path}: Kaigong shares one turn limit across both damage directions.");
    }
}

internal enum KaigongStage { Holder, Select, Reveal, Exchange }
internal sealed record KaigongChoice(int Other, IReadOnlyList<MaterialUseEntry> Selected,
    KaigongStage Stage = KaigongStage.Holder, int Holder = -1, HandBottomExchange? Exchange = null);

public sealed partial record ProgramSkillFrame
{
    internal KaigongChoice? Kaigong { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class Kaigong(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramRuntimeEvents events, IMatchParticipantStateAccess players,
    ICardZoneQueries zones, ICardZoneEntryQueries entries, IProgramCardSnapshotQueries snapshots,
    CoreGameEngineProgramCardPaymentsEntries payments, IPublicHandRevealWindows reveals,
    IHandBottomExchanges exchanges, IProgramChildWindows children, IMaterialUseOffer use,
    IMobileJiAlliance alliance) : IProgramFrameOperation<ResolveKaigongDescriptor>
{
    internal const string Skill = "mobile:kaigong";
    private const string Holder = "kaigong-holder", Select = "kaigong-card", Done = "kaigong-done";
    private const int Order = 924560;
    private const SkillProgramEffectOp Op = SkillProgramEffectOp.ResolveKaigong;

    private static int? Opponent(int owner, ProgramSkillWindowContext context)
    {
        if (context.SourceSeat is not { } source || context.TargetSeat is not { } target || source == target) return null;
        return owner == source ? target : owner == target ? source : null;
    }

    private bool HasHand(int seat) => players.At(seat).IsAlive && zones.Count(CardLocation.Hand(seat)) > 0;

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.AfterCondition, Order, Op)]
    internal bool Available(ProgramTriggerLegalityContext gate) =>
        Opponent(gate.OwnerSeat, gate.Context) is { } other && players.At(other).IsAlive &&
        (HasHand(gate.OwnerSeat) || HasHand(other)) && zones.Count(CardLocation.DrawPile) != 0;

    private bool Current(ProgramSkillFrame frame, int other) =>
        frame is { SkillId: Skill, InstructionIndex: 1, WindowContext:
            { Window: SkillProgramTriggerWindow.AfterDamageApplied } context } &&
        context.OwnerSeat == frame.OwnerSeat && Opponent(frame.OwnerSeat, context) == other &&
        frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        content.Skill(Skill).Program?.GameplayHash == frame.GameplayHash;

    public SkillProgramStepOutcome Begin(ProgramSkillFrame frame)
    {
        frame = frames.ActiveProgram(frame.Id);
        if (frames.Top?.Id != frame.Id || frame.Kaigong is not null || frame.WindowContext is not { } context ||
            Opponent(frame.OwnerSeat, context) is not { } other || !Current(frame, other))
            throw new InvalidOperationException("Kaigong requires its original damage window.");
        frames.ReplaceTop(frame = frame with { Kaigong = new(other, []) });
        Publish(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame, KaigongChoice state)
    {
        if (state.Stage == KaigongStage.Holder)
            return new[] { frame.OwnerSeat, state.Other }.Where(HasHand).Select(seat =>
                new PromptChoice(new(FormattableString.Invariant($"{Holder}.{frame.Id}.{seat}")),
                    $"选择{players.At(seat).Name}的手牌", [], [seat],
                    new Dictionary<string, string> { ["program-action"] = Holder })).ToArray();
        if (state.Stage != KaigongStage.Select) return [];
        var choices = payments.BuildOwnedCardPaymentChoices(frame.Id, frame.OwnerSeat, state.Holder,
            [CardZoneKind.Hand], OwnedCardMoveIntent.Transfer,
            canSelect: (_, card) => state.Selected.All(m => m.CardId != card.Id),
            destination: SkillProgramCardDestination.DrawPileBottom).Select(c => c with
            {
                Id = new(FormattableString.Invariant($"{Select}.{state.Selected.Count}.{c.Id.Value}")),
                Parameters = new Dictionary<string, string>(c.Parameters) { ["program-action"] = Select }
            }).ToList();
        if (state.Selected.Count == 1) choices.Add(new(new(FormattableString.Invariant($"{Done}.{frame.Id}")),
            "只交换一张", [], [], new Dictionary<string, string> { ["program-action"] = Done }));
        return choices.ToArray();
    }

    private void Publish(ProgramSkillFrame frame)
    {
        var state = frame.Kaigong!;
        var choices = Choices(frame, state);
        if (choices.Length == 0) throw new InvalidOperationException("Kaigong has no available hand material.");
        var message = state.Stage == KaigongStage.Holder ? "慨公：选择一名伤害参与者。" :
            $"慨公：选择{players.At(state.Holder).Name}的至多两张手牌与牌堆底交换（已选{state.Selected.Count}张）。";
        var skill = content.Skill(Skill);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, message, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).Distinct().ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Op)]
    internal PromptChoice ChooseAi(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.MaterialUseOffer is not null) return use.ChooseAi(decision, frame);
        if (frame.Kaigong?.Stage == KaigongStage.Holder)
            return decision.Choices.FirstOrDefault(c => c.Targets.Contains(frame.OwnerSeat)) ?? decision.Choices[0];
        // Unknown slots and the deck bottom are never examined on the chooser's behalf.
        var options = decision.Choices.Where(c => c.Parameters["program-action"] == Select).ToArray();
        if (frame.Kaigong?.Holder != frame.OwnerSeat) return options[0];
        var cards = zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).ToDictionary(c => c.Id);
        return options.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(cards[c.Cards.Single()],
            players.At(frame.OwnerSeat))).First();
    }

    [ProgramAnswer(Holder, Select, Done)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Kaigong: { } state } frame || !Current(frame, state.Other) ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat || Choices(frame, state).SingleOrDefault(c => c.Id == supplied.Id) is not { } option ||
            !option.Cards.SequenceEqual(supplied.Cards) || !option.Targets.SequenceEqual(supplied.Targets) ||
            option.Parameters["program-action"] != supplied.Parameters.GetValueOrDefault("program-action"))
            throw new InvalidOperationException("Kaigong requires the current private holder or card slot.");
        prompts.Clear();
        if (state.Stage == KaigongStage.Holder)
        {
            frames.ReplaceTop(frame = frame with
            {
                Kaigong = state with { Holder = option.Targets.Single(), Stage = KaigongStage.Select }
            });
            Publish(frame);
            return;
        }
        var hand = CardLocation.Hand(state.Holder);
        if (option.Parameters["program-action"] == Select)
        {
            var id = option.Cards is [var visible] ? visible :
                zones.CardsAt(hand)[int.Parse(option.Parameters["slot-index"], CultureInfo.InvariantCulture)].Id;
            if (entries.CurrentEntry(hand, id) is not { } entry || state.Selected.Any(m => m.CardId == id))
                throw new InvalidOperationException("The selected hand entry is unavailable.");
            state = state with { Selected = Array.AsReadOnly<MaterialUseEntry>([.. state.Selected, new(id, hand, entry)]) };
            if (state.Selected.Count == 1 && zones.Count(hand) > 1 && zones.Count(CardLocation.DrawPile) > 1)
            {
                frames.ReplaceTop(frame = frame with { Kaigong = state });
                Publish(frame);
                return;
            }
        }

        var shown = state.Selected.Select(m => snapshots.Snapshot(zones.CardsAt(hand).Single(c => c.Id == m.CardId))).ToArray();
        frames.ReplaceTop(frame with { Kaigong = state with { Stage = KaigongStage.Reveal } });
        events.AdvanceFact(new CardsRevealedEvent(frame.Id, Array.AsReadOnly(shown)));
        if (!reveals.Begin(frame.Id, PublicHandRevealReturnKind.Program)) Resume(frame.Id);
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long id)
    {
        if (frames.Top is not ProgramSkillFrame { Kaigong: { } state } frame || frame.Id != id) return false;
        if (!Current(frame, state.Other))
            throw new InvalidOperationException("Kaigong lost its original damage participants.");
        if (state.Stage == KaigongStage.Reveal)
        {
            if (!players.At(frame.OwnerSeat).IsAlive || !players.At(state.Holder).IsAlive ||
                state.Selected.Any(m => entries.CurrentEntry(m.Source, m.CardId) != m.Entry) ||
                zones.Count(CardLocation.DrawPile) < state.Selected.Count)
            {
                frames.ReplaceTop(frame with { Kaigong = null });
                frames.AdvanceProgram(id);
                return true;
            }
            var paid = frame with
            {
                Kaigong = state with { Stage = KaigongStage.Exchange },
                PendingMovementContinuation = new(state.Holder, 0, null)
            };
            ProgramStageRuntime.Issue(frames, paid, active => exchanges.Exchange(active, state.Holder, state.Selected,
                new("skill-program.mobile:kaigong.exchange"), result =>
                {
                    var current = frames.ActiveProgram(id);
                    frames.Replace(id, current with { Kaigong = current.Kaigong! with { Exchange = result } });
                }));
            frame = frames.ActiveProgram(id);
            state = frame.Kaigong!;
        }
        if (state.Stage != KaigongStage.Exchange || state.Exchange is not { } exchange ||
            frame.PendingMovementContinuation?.SubjectSeat != state.Holder)
            throw new InvalidOperationException("An unpaid exchange cannot issue a card use.");
        if (children.Begin(id, PostEventContinuation.AwaitedProgramMovement)) return true;
        frames.ReplaceTop(frame = frames.ActiveProgram(id) with { Kaigong = null, PendingMovementContinuation = null });
        if (exchange.SuitCount >= 3 && players.At(frame.OwnerSeat).IsAlive &&
            use.Offer(frame, exchange.Entries, alliance.Active(frame.OwnerSeat, MobileJiGeneral.ZhangLiao)) !=
                SkillProgramStepOutcome.Continue) return true;
        frames.AdvanceProgram(id);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Returned(ProgramSkillFrame frame) =>
        frame.Kaigong?.Stage == KaigongStage.Exchange && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    internal bool Keep(ProgramSkillFrame frame) => frame.Kaigong is not null;

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame.Kaigong?.Stage == KaigongStage.Exchange;
}
