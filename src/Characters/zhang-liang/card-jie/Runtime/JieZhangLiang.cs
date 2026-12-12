using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class StoreJudgmentInPublicPileDescriptor : ProgramOperationDescriptorBase,
    ISkillProgramEffectHandler, IInstancePileOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.StoreJudgmentInPublicPile;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.CardUseTargetsFinalized),
            new MoveCardSet("fang", null, SkillProgramCardDestination.OwnerPersistentZone)];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int seat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<StoreJudgmentInPublicPileDescriptor>>().Begin(frame);
}

internal sealed class SpendRankedPileForThunderDescriptor : ProgramOwnerChoiceDescriptor<SpendRankedPileForThunderDescriptor>,
    IInstancePileOperation
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SpendRankedPileForThunder;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Move,
        static (_, context) => context.PublicControlValue(4));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.TurnEnding),
            new RequireOwnedCardSet("deposit", SkillProgramEffectTarget.Owner, 1, [CardZoneKind.Hand]),
            new ReadSingleCardSet("deposit"), new MoveCardSet("deposit", null, SkillProgramCardDestination.OwnerPersistentZone)];
}

internal sealed record FangtongPayment(PublicPersistentPileSource Source, IReadOnlyList<int> Selected,
    int? Target = null, int Amount = 0);

public sealed partial record ProgramSkillFrame
{
    internal FangtongPayment? Fangtong { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed class JieZhangLiang(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts, IProgramContentQueries content,
    IMatchParticipantStateAccess players, IProgramTargetFacts facts, IProgramBoundCardFacts cards,
    CoreGameEngineNationalSkillsEntries skills, CoreGameEnginePublicPileSourcesEntries piles,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movement,
    IProgramChildWindows children, CoreGameEngineSkillProgramsEntries damage, ICoreMatchOutcomeWinnerAccess outcome)
    : IProgramFrameOperation<StoreJudgmentInPublicPileDescriptor>, IProgramFrameOperation<SpendRankedPileForThunderDescriptor>
{
    private const int Order = 925900;
    private const string Jijun = "card:jie-jijun", Fangtong = "card:jie-fangtong";
    private const string Pick = "fangtong-pick", Strike = "fangtong-strike", Pass = "fangtong-pass";
    private const SkillProgramEffectOp Store = SkillProgramEffectOp.StoreJudgmentInPublicPile,
        Spend = SkillProgramEffectOp.SpendRankedPileForThunder;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id is not (Jijun or Fangtong) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Store or Spend)) &&
            !program.Activations.Any(a => a.Effects.Any(e => e.Op is Store or Spend))) return;
        if (program.Activations.Count != 0 || program.ViewAs.Count != 0 || program.Modifiers.Count != 0 ||
            program.Triggers is not [{ Optional: true, IsSkillInvocation: true, UsageLimit: null, MarkerCost: null } trigger] ||
            !(program.Id == Jijun && trigger is
            {
                Id: "judge", Window: SkillProgramTriggerWindow.CardUseTargetsFinalized,
                OwnerRelation: SkillProgramCardActionOwnerRelation.Target, OnlyDesignatedCardTargets: true,
                CardKinds.Count: 0, CardCategories.Count: 0,
                Condition.Kind: SkillProgramTriggerConditionKind.CardActionActorIsOwner,
                Effects: [{ Op: SkillProgramEffectOp.StartJudgment, Target: SkillProgramEffectTarget.Owner,
                    ResultBind: "fang", Visibility: SkillProgramCardSetVisibility.Public, JudgmentReason: "skill.jie-jijun",
                    SourceRef: null, OutcomeBind: null, Condition.Kind: SkillProgramConditionKind.Always },
                    { Op: Store, Target: SkillProgramEffectTarget.Owner }]
            } || program.Id == Fangtong && trigger is
            {
                Id: "strike", Window: SkillProgramTriggerWindow.TurnEnding, Subject: SkillProgramTriggerSubject.Owner,
                Condition.Kind: SkillProgramTriggerConditionKind.Always,
                Effects: [{ Op: SkillProgramEffectOp.SelectOwnedCards, Target: SkillProgramEffectTarget.Owner,
                    ResultBind: "deposit", MinimumCards: 1, MaximumCards: 1, Zones: [CardZoneKind.Hand] },
                    { Op: Spend, Target: SkillProgramEffectTarget.Owner }]
            }))
            throw new InvalidOperationException($"{path}: Jijun requires the owner's final judgment and Fangtong one hand deposit.");
    }

    // Native equipment, alcohol and Draw Two can be played without explicitly selecting the owner.
    [ProgramTargetWindow(ProgramTargetWindowStage.ImplicitSelfDrawTwo, Order)]
    [ProgramTargetWindow(ProgramTargetWindowStage.NormalizeImplicitDrawTwo, Order)]
    internal bool ImplicitSelf(ProgramTargetCardWindowQuery query) => content.HasTriggerOperation(Store);

    [ProgramTriggerLegality(ProgramTriggerLegalityPhase.BeforeCondition, Order, Spend)]
    internal bool CanDeposit(ProgramTriggerLegalityContext gate) =>
        gate.SkillId == Fangtong && cards.Hand(gate.OwnerSeat).Count > 0;

    private bool Current(ProgramSkillFrame frame, string skill) =>
        frame.SkillId == skill && frame.InstructionIndex == 2 && frames.Top?.Id == frame.Id &&
        content.Skill(frame.SkillId).Program is { } program && program.GameplayHash == frame.GameplayHash &&
        frame.WindowContext is { } context && frames.ParentOf(frame.Id)?.Id == context.ParentFrameId &&
        (skill == Jijun ? frame.TriggerId == "judge" && context.Window == SkillProgramTriggerWindow.CardUseTargetsFinalized &&
            context.SourceSeat == frame.OwnerSeat :
            frame.TriggerId == "strike" && context.Window == SkillProgramTriggerWindow.TurnEnding);

    private Card? Bound(ProgramSkillCardSetBinding binding, CardLocation source)
    {
        if (binding.IsReadOnlySnapshot || binding.CardIds is not [var id] ||
            binding.SourceLocations is not [var from] || from != source || cards.Location(id) != source ||
            binding.SourceEntrySequences is [long seq] && cards.LastMovement(id)?.Sequence != seq) return null;
        return cards.CardsAt(source).SingleOrDefault(c => c.Id == id);
    }

    SkillProgramStepOutcome IProgramFrameOperation<StoreJudgmentInPublicPileDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        if (!Current(frame, Jijun) || frame.CardSetBindings.SingleOrDefault(b => b.Name == "fang") is not { } result)
            throw new InvalidOperationException("Jijun requires its original judgment return.");
        // A judgment claimant can already have taken the result. Never pull it back from a different zone.
        if (!players.At(frame.OwnerSeat).IsAlive || Bound(result, CardLocation.Processing) is not { } card)
            return SkillProgramStepOutcome.Continue;
        var pile = piles.EnsurePublicPileSource(frame, int.MaxValue);
        moves.Move(card, CardLocation.Processing, pile.Location, new("skill-program.card:jie-jijun.store"),
            disclosure: CardMovementDisclosure.FaceUp);
        return movement.AwaitBoundCardMovements(frame.Id, frame.OwnerSeat);
    }

    private PublicPersistentPileSource Pile(ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        var grants = skills.GetOwnedSkillGrants(owner);
        var source = grants.FirstOrDefault(g => g.SkillId == Fangtong && g.SkillInstanceId == frame.SkillInstanceId)?.SourceId;
        var grant = grants.Where(g => g.SkillId == Jijun)
            .OrderByDescending(g => g.SourceId == source)
            .ThenByDescending(g => skills.HasRuntimeSkillInstance(owner, Jijun, g.SkillInstanceId))
            .ThenBy(g => g.SkillInstanceId, StringComparer.Ordinal).FirstOrDefault();
        return grant is null ? piles.EnsurePublicPileSource(frame, int.MaxValue) :
            piles.EnsureForInstance(frame.OwnerSeat, Jijun, grant.SkillInstanceId, int.MaxValue);
    }

    SkillProgramStepOutcome IProgramFrameOperation<SpendRankedPileForThunderDescriptor>.Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var hand = CardLocation.Hand(frame.OwnerSeat);
        if (!Current(frame, Fangtong) || frame.Fangtong != null || frame.PendingMovementContinuation != null ||
            frame.CardSetBindings.SingleOrDefault(b => b.Name == "deposit") is not { } binding ||
            Bound(binding, hand) is not { } card)
            throw new InvalidOperationException("Fangtong requires the original owner's selected hand card.");
        var pile = Pile(frame);
        ProgramStageRuntime.Issue(frames, frame with
        {
            Fangtong = new(pile, []), PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        }, _ => moves.Move(card, hand, pile.Location, new("skill-program.card:jie-fangtong.store"),
            disclosure: CardMovementDisclosure.FaceUp));
        return ContinueAfterMove(frame.Id);
    }

    private static int Amount(int rank) => rank > 36 ? 3 : 1;

    private PromptChoice[] Choices(ProgramSkillFrame frame, FangtongPayment draft)
    {
        var owner = frame.OwnerSeat;
        if (draft.Target is not null || draft.Amount != 0 || draft.Source.OwnerSeat != owner ||
            !piles.PublicPileSources(owner).Contains(draft.Source)) return [];
        var pile = cards.CardsAt(draft.Source.Location).ToDictionary(c => c.Id);
        var selected = draft.Selected.ToHashSet();
        if (pile.Count == 0 || selected.Count != draft.Selected.Count || !selected.IsSubsetOf(pile.Keys)) return [];
        var sum = selected.Sum(id => pile[id].Rank);
        var others = players.Players.Where(p => p.IsAlive && p.Seat != owner).ToArray();
        if (others.Length == 0) return [];
        PromptChoice Option(string action, string label, int? card = null, int? target = null) =>
            new(new($"{action}.{frame.Id}.{selected.Count}.{card ?? target}"), label,
                card is { } id ? [id] : [], target is { } seat ? [seat] : [],
                new Dictionary<string, string> { ["program-action"] = action });
        List<PromptChoice> choices = [];
        foreach (var card in pile.Values.Where(c => !selected.Contains(c.Id)))
            choices.Add(Option(Pick, $"选择【{card.DisplayName}】{card.RankText}（合计{sum + card.Rank}点）", card.Id));
        if (selected.Count > 0)
            foreach (var other in others)
                choices.Add(Option(Strike, $"移去{selected.Count}张“方”（合计{sum}点），对{other.Name}造成{Amount(sum)}点雷电伤害",
                    target: other.Seat));
        choices.Add(Option(Pass, "保留所有“方”"));
        return choices.ToArray();
    }

    private SkillProgramStepOutcome Offer(ProgramSkillFrame frame, FangtongPayment draft)
    {
        var choices = Choices(frame, draft);
        if (choices.Length == 0) return SkillProgramStepOutcome.Continue;
        frames.ReplaceTop(frame with { Fangtong = draft });
        var skill = content.Skill(Fangtong);
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, skill.Description,
            choices.SelectMany(c => c.Cards).ToArray(), choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(Fangtong, skill.Name, skill.Name, skill.Description)
        }, players.At(frame.OwnerSeat).IsHuman);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [ProgramAiChoice(Spend)]
    internal PromptChoice Choose(PendingDecision prompt, ProgramSkillFrame frame)
    {
        var owner = players.At(frame.OwnerSeat);
        bool Enemy(int seat) => seat != owner.Seat && !facts.SamePublicTeam(owner, players.At(seat));
        if (!players.Players.Any(p => p.IsAlive && Enemy(p.Seat)))
            return prompt.Choices.Single(c => c.Parameters["program-action"] == Pass);
        var draft = frame.Fangtong!;
        var pile = cards.CardsAt(draft.Source.Location).ToDictionary(c => c.Id);
        var sum = draft.Selected.Sum(id => pile[id].Rank);
        var high = pile.Values.Sum(c => c.Rank) > 36;
        if (draft.Selected.Count == 0 || sum <= 36 && high)
        {
            return prompt.Choices.Where(c => c.Cards.Count == 1)
                .OrderBy(c => (high ? -1 : 1) * pile[c.Cards[0]].Rank).ThenBy(c => c.Cards[0]).First();
        }
        return prompt.Choices.Where(c => c.Targets is [var other] && Enemy(other))
            .OrderBy(c => players.At(c.Targets[0]).Hp).First();
    }

    [ProgramAnswer(Pick, Strike, Pass)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Fangtong: { } draft, PendingMovementContinuation: null } frame ||
            !Current(frame, Fangtong) || !players.At(frame.OwnerSeat).IsAlive ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Fangtong } prompt ||
            prompt.PlayerSeat != frame.OwnerSeat ||
            Choices(frame, draft).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Fangtong requires the current pile, selection and living recipient.");
        prompts.Clear();
        if (choice.Cards is [var pick])
        {
            if (Offer(frame, draft with { Selected = Array.AsReadOnly<int>([.. draft.Selected, pick]) }) != SkillProgramStepOutcome.AwaitChoice)
                throw new InvalidOperationException("Fangtong lost its selected pile.");
            return;
        }
        if (choice.Targets is not [var target])
        {
            frames.ReplaceTop(frame with { Fangtong = null });
            frames.AdvanceProgram(frame.Id);
            return;
        }
        var pile = cards.CardsAt(draft.Source.Location).ToDictionary(c => c.Id);
        var paid = draft.Selected.Select(id => pile[id]).ToArray();
        ProgramStageRuntime.Issue(frames, frame with
        {
            Fangtong = draft with { Target = target, Amount = Amount(paid.Sum(c => c.Rank)) },
            PendingMovementContinuation = new(frame.OwnerSeat, 0, null)
        }, _ => moves.MoveCards(paid, draft.Source.Location, CardLocation.DiscardPile,
            new("skill-program.card:jie-fangtong.remove"), disclosure: CardMovementDisclosure.FaceUp));
        Resume(frame.Id);
    }

    private SkillProgramStepOutcome ContinueAfterMove(long frameId)
    {
        if (children.Begin(frameId, PostEventContinuation.AwaitedProgramMovement)) return SkillProgramStepOutcome.AwaitChild;
        var frame = frames.ActiveProgram(frameId);
        if (!Current(frame, Fangtong) || frame.Fangtong is not { } draft ||
            frame.PendingMovementContinuation?.SubjectSeat != frame.OwnerSeat)
            throw new InvalidOperationException("Fangtong lost the original placement or removal.");
        frame = frame with { Fangtong = null, PendingMovementContinuation = null };
        frames.ReplaceTop(frame);
        if (outcome._winner != Winner.None || !players.At(frame.OwnerSeat).IsAlive) return SkillProgramStepOutcome.Continue;
        if (draft.Target is not { } seat) return Offer(frame, draft);
        if (seat == frame.OwnerSeat || draft.Amount is not (1 or 3) || draft.Selected.Count == 0)
            throw new InvalidOperationException("Fangtong lost its paid thunder damage.");
        return players.At(seat).IsAlive
            ? damage.BeginProgramSkillDamage(frame, seat, draft.Amount, nature: DamageNature.Thunder)
            : SkillProgramStepOutcome.Continue;
    }

    [ProgramContinuation(ProgramContinuationKind.Resume, Order)]
    internal bool Resume(long frameId)
    {
        if (frames.Top is not ProgramSkillFrame { Fangtong: not null, PendingMovementContinuation: not null } frame ||
            frame.Id != frameId) return false;
        if (ContinueAfterMove(frameId) == SkillProgramStepOutcome.Continue) frames.AdvanceProgram(frameId);
        return true;
    }

    [ProgramContinuation(ProgramContinuationKind.Movement, Order)]
    internal bool Movement(ProgramSkillFrame frame) => frame.Fangtong != null && Resume(frame.Id);

    [ProgramRuntimeHook(ProgramRuntimePhase.AfterSkillLoss, Order)]
    [ProgramRuntimeHook(ProgramRuntimePhase.AfterOwnerDeath, Order)]
    internal bool Drain(ProgramSkillFrame frame) => frame is { Fangtong: not null, PendingMovementContinuation: not null };
}
