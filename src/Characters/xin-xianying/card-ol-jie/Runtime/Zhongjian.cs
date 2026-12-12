namespace CardGame.Core;

internal sealed class ResolveOlJieZhongjianDescriptor : ProgramOwnerChoiceDescriptor<ResolveOlJieZhongjianDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.ResolveOlJieZhongjian;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Reveal,
        static (_, context) => context.PublicControlValue(1));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new ReadSelectedTarget(), new CreateChoiceResult("zhongjian", ["none", "draw", "discard"]),
            new CreateChoiceResult("zhongjian-name", ["matched", "different"])];

    [ProgramCatalogValidation(925310)]
    internal static void Validate(string path, SkillProgram program)
    {
        const SkillProgramEffectOp compare = SkillProgramEffectOp.ResolveOlJieZhongjian;
        if (program.Id != OlJieZhongjian.Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op == compare)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op == compare))) return;
        if (program.Id != OlJieZhongjian.Skill || program.Modifiers.Count != 0 || program.ViewAs.Count != 0 ||
            program.Triggers.Count != 0 || program.BooleanStates.Count != 0 ||
            program.Activations is not
            [{ Id: "compare", MinCards: 0, MaxCards: 0, MinTargets: 1, MaxTargets: 1, MarkerCost: null,
               TargetKind: SkillProgramTargetKind.OtherLiving, UsesPerPhase: 1, UsesPerTurn: null, UsesPerGame: null,
               UsageGroup: "compare", CardCountExpression: null,
               Condition: { Kind: SkillProgramConditionKind.HandCountAtLeast, Value: 1 },
               Effects: [
                   { Op: compare, Target: SkillProgramEffectTarget.Owner },
                   { Op: SkillProgramEffectOp.Draw, Amount: 1, Target: SkillProgramEffectTarget.Owner,
                     AwaitMovementTriggers: true, NumberExpression: null, AmountExpression: null, FromBottom: false,
                     TargetReference: null, ResultBind: null, ReplacementSuits.Count: 0,
                     Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "zhongjian", OptionId: "draw" } },
                   { Op: SkillProgramEffectOp.SelectAndMoveOwnedCard, Target: SkillProgramEffectTarget.Owner,
                     ChooserRef.Kind: ProgramParticipantRef.Owner, CardOwnerRef.Kind: ProgramParticipantRef.SelectedTarget,
                     Amount: 1, CountExpression: null, Zones: [CardZoneKind.Hand, CardZoneKind.Equipment],
                     Destination: SkillProgramCardDestination.DiscardPile, SkipIfNoCards: true, AwaitMovementTriggers: true,
                     CardKinds.Count: 0, CardCategories.Count: 0, Suits.Count: 0, ResultBind: null,
                     Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "zhongjian", OptionId: "discard" } },
                   { Op: SkillProgramEffectOp.AddPhaseUse, Amount: 2, Target: SkillProgramEffectTarget.Owner,
                     Condition: { Kind: SkillProgramConditionKind.ChoiceIs, SourceBind: "zhongjian-name", OptionId: "matched" } }
               ] }])
            throw new InvalidOperationException($"{path}: Zhongjian requires a target-first comparison, a Play-only extra use and one same-color benefit.");
    }
}

[ProgramSelectionModule(ProgramSelectionStage.OrdinaryTarget, 925310, SkillProgramEffectOp.ResolveOlJieZhongjian)]
internal sealed class ZhongjianSelection : IProgramSelectionTargetFilter
{
    public bool Allows(ProgramSelectionContext context, int targetSeat, IProgramSelectionQueries queries)
    {
        var targets = queries.Get<IProgramSelectionTargetState>();
        return targets.Hp(targetSeat) > 0 && targets.HandCount(targetSeat) > 0;
    }
}

internal sealed record ZhongjianComparison(IReadOnlyList<CardSnapshot> Shown, CardSnapshot? Own = null);

public sealed partial record ProgramSkillFrame
{
    internal ZhongjianComparison? Zhongjian { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class OlJieZhongjian(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IProgramBoundCardFacts cards, ISelectionParticipantQueries players,
    IMatchRandomSource random, IProgramCardSnapshotQueries snapshots, IPublicHandRevealWindows reveals,
    IProgramRuntimeEvents events) : IProgramFrameOperation<ResolveOlJieZhongjianDescriptor>
{
    internal const string Skill = "card:ol-jie-zhongjian";
    private const string TargetShow = "zhongjian-target", OwnerShow = "zhongjian-owner";

    [ProgramViewContributor(ProgramViewContribution.ProgramPublicCards, 925310)]
    internal IEnumerable<CardSnapshot> ComparedCards()
    {
        foreach (var frame in frames.OfType<ProgramSkillFrame>())
        {
            if (frame is not { SkillId: Skill, Zhongjian: { } state }) continue;
            foreach (var card in state.Shown) yield return card;
            if (state.Own is { } own) yield return own;
        }
    }

    private int Target(ProgramSkillFrame frame)
    {
        if (frames.Top?.Id != frame.Id || frame is not { SkillId: Skill, ActivationId: "compare", TriggerId: null,
                InstructionIndex: 1, SelectedCardIds.Count: 0, SelectedTargetSeats: [var target] } ||
            target == frame.OwnerSeat || !players.IsValidSeat(target) ||
            frame.GameplayHash != content.Skill(Skill).Program!.GameplayHash ||
            frame.ChoiceBindings.Count != 0)
            throw new InvalidOperationException("Zhongjian lost its original target or activation.");
        return target;
    }

    private CardSnapshot Face(int seat, Card card) =>
        snapshots.Snapshot(card) with { Suit = cards.EffectiveSuit(seat, card) };

    public SkillProgramStepOutcome Begin(ProgramSkillFrame supplied)
    {
        var frame = frames.ActiveProgram(supplied.Id);
        var target = Target(frame);
        var hand = cards.Hand(target).ToArray();
        int count = Math.Min(hand.Length, players.Hp(target));
        if (frame.Zhongjian is not null || !players.IsAlive(target) || count <= 0 ||
            !players.IsAlive(frame.OwnerSeat) || cards.Hand(frame.OwnerSeat).Count == 0)
            throw new InvalidOperationException("Zhongjian requires two living characters with cards in hand.");

        // Sample without replacement. An all-hand reveal needs no random draws.
        if (count < hand.Length) random.Shuffle(hand);
        var shown = Array.AsReadOnly(hand.Take(count).Select(card => Face(target, card)).ToArray());
        frames.ReplaceTop(frame with { Zhongjian = new(shown) });
        events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, frame.ActivationId,
            frame.OwnerSeat, TargetShow, shown));
        if (reveals.Begin(frame.Id, TargetShow)) return SkillProgramStepOutcome.AwaitChild;
        OfferSource(frames.ActiveProgram(frame.Id));
        return SkillProgramStepOutcome.AwaitChoice;
    }

    [PublicHandRevealReturn(TargetShow)]
    internal void OfferSource(ProgramSkillFrame frame)
    {
        Target(frame);
        if (frame.Zhongjian is not { Shown.Count: > 0, Own: null } state)
            throw new InvalidOperationException("Zhongjian must reveal the other hand first.");
        if (!players.IsAlive(frame.OwnerSeat) || cards.Hand(frame.OwnerSeat).Count == 0)
        {
            Finish(frame, "none");
            return;
        }
        var shown = string.Join("、", state.Shown.Select(FaceText));
        Publish(frame, $"对方展示了{shown}。请选择自己的一张手牌展示。");
    }

    // Both sets of faces are frozen at their respective public reveals.
    // Moving a card during a reveal child cannot rewrite the comparison.
    [PublicHandRevealReturn(OwnerShow)]
    internal void Reward(ProgramSkillFrame frame)
    {
        Target(frame);
        if (frame.Zhongjian is not { Own: { } own, Shown.Count: > 0 } state)
            throw new InvalidOperationException("Zhongjian requires both reveals.");
        if (!players.IsAlive(frame.OwnerSeat))
        {
            Finish(frame, "none");
            return;
        }
        if (SameColor(state.Shown, own))
            Publish(frame, "展示牌中有与你展示的牌颜色相同的牌，请选择一项。");
        else Finish(frame, "none");
    }

    private void Finish(ProgramSkillFrame frame, string result)
    {
        var match = frame.Zhongjian is { Own: { } own } state && SameName(state.Shown, own);
        frames.ReplaceTop(frame with
        {
            Zhongjian = null,
            ChoiceBindings = Array.AsReadOnly<ProgramChoiceResultBinding>(
                [new("zhongjian", result, frame.OwnerSeat),
                 new("zhongjian-name", match ? "matched" : "different", frame.OwnerSeat)])
        });
        frames.AdvanceProgram(frame.Id);
    }
}
