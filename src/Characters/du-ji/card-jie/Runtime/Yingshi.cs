using CardGame.Core.EngineOwners;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

internal sealed class RevealMatchesAndRequestSlashDescriptor : ProgramOwnerChoiceDescriptor<RevealMatchesAndRequestSlashDescriptor>
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.RevealMatchesAndRequestSlash;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.Reveal,
        static (_, context) => context.PublicControlValue(2));
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting), new RequireOwnTurnBoundary()];
}

internal sealed class SettleRequestedSlashRewardDescriptor : ProgramOperationDescriptorBase, ISkillProgramEffectHandler
{
    public override SkillProgramEffectOp Op => SkillProgramEffectOp.SettleRequestedSlashReward;
    public override ISkillProgramEffectHandler Handler => this;
    public override ProgramOperationAiPolicy AiPolicy { get; } = new(ProgramOperationAiSemantic.GainCards,
        static (_, context) => context.PublicControlValue(1));
    public override SkillProgramEffect Parse(ProgramOperationNodeReader reader) => ParseOwnerAlways(reader);
    public override IReadOnlyList<ProgramResourceOperation> Resources(SkillProgramEffect effect) =>
        [new RequireTriggerWindow(SkillProgramTriggerWindow.PlayPhaseStarting), new RequireOwnTurnBoundary()];
    public SkillProgramStepOutcome Execute(SkillProgramEffect effect, ProgramSkillFrame frame, int targetSeat,
        ISkillProgramEffectHost host) => host.GetCapability<IProgramFrameOperation<SettleRequestedSlashRewardDescriptor>>().Begin(frame);
}

internal sealed record YingshiCard(CardSnapshot Face, long Entry);
internal sealed record YingshiOffer(YingshiCard Shown, int? Target = null, IReadOnlyList<YingshiCard>? Matches = null,
    int? Actor = null, bool Damaged = false, long? FinishedUse = null, long? ShownDiscard = null);

public sealed partial record ProgramSkillFrame
{
    internal YingshiOffer? Yingshi { get; init; }
}

[ProgramRuntimeModule, ProgramCapability]
internal sealed partial class JieYingshi(IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramContentQueries content, IMatchParticipantStateAccess players, IProgramTargetFacts facts,
    ICardZoneQueries zones, ICardZoneEntryQueries entries, IProgramCardSnapshotQueries snapshots,
    IProgramBoundCardFacts cards, IPublicHandRevealWindows reveals, IProgramRuntimeEvents events,
    INativeProgramSlashRequests requests, CoreGameEngineFixedSlashAndDeclaredDeckProgramsEntries slashes,
    IProgramBoundCardMovementOperations moves, IBoundCardMovementContinuationHost movements)
    : IProgramFrameOperation<RevealMatchesAndRequestSlashDescriptor>, IProgramFrameOperation<SettleRequestedSlashRewardDescriptor>
{
    private const string Skill = "card:jie-yingshi", Select = "yingshi-select", Show = "yingshi-show";
    private const SkillProgramEffectOp Request = SkillProgramEffectOp.RevealMatchesAndRequestSlash;
    private const SkillProgramEffectOp Reward = SkillProgramEffectOp.SettleRequestedSlashReward;
    private const int Order = 925951;

    [ProgramCatalogValidation(Order)]
    internal static void Validate(string path, SkillProgram program)
    {
        if (program.Id != Skill && !program.Activations.Any(a => a.Effects.Any(e => e.Op is Request or Reward)) &&
            !program.Triggers.Any(t => t.Effects.Any(e => e.Op is Request or Reward))) return;
        if (program.Id != Skill || program.Activations.Count != 0 || program.Modifiers.Count != 0 ||
            program.ViewAs.Count != 0 || program.Triggers is not
            [{ Id: "yingshi", Window: SkillProgramTriggerWindow.PlayPhaseStarting, Subject: SkillProgramTriggerSubject.Owner,
               TurnOwnerScope: SkillProgramTurnOwnerScope.Own, Optional: true, IsSkillInvocation: true, UsageLimit: null,
               MarkerCost: null, Condition.Kind: SkillProgramTriggerConditionKind.Expression,
               Effects: [{ Op: Request, Target: SkillProgramEffectTarget.Owner },
                         { Op: Reward, Target: SkillProgramEffectTarget.Owner }] }])
            throw new InvalidOperationException($"{path}: Yingshi needs one own Play reveal, request and return.");
    }

    private bool Current(ProgramSkillFrame frame, int instruction) =>
        frames.Top?.Id == frame.Id && frame.SkillId == Skill && frame.TriggerId == "yingshi" &&
        frame.InstructionIndex == instruction && frame.WindowContext?.Window == SkillProgramTriggerWindow.PlayPhaseStarting &&
        frame.GameplayHash == content.Skill(Skill).Program!.GameplayHash;

    [ProgramViewContributor(ProgramViewContribution.ProgramPublicCards, Order)]
    internal IEnumerable<CardSnapshot> Revealed()
    {
        foreach (var frame in frames.OfType<ProgramSkillFrame>())
        {
            if (frame is not { SkillId: Skill, Yingshi: { Target: not null } offer }) continue;
            yield return offer.Shown.Face;
            foreach (var card in offer.Matches ?? []) yield return card.Face;
        }
    }

    SkillProgramStepOutcome IProgramFrameOperation<RevealMatchesAndRequestSlashDescriptor>.Begin(ProgramSkillFrame frame)
    {
        if (!Current(frame, 1) || frame.Yingshi is not null || frame.SlashRequest is not null)
            throw new InvalidOperationException("Yingshi requires its original unissued Play window.");
        if (!players.At(frame.OwnerSeat).IsAlive || zones.Count(CardLocation.Hand(frame.OwnerSeat)) == 0 ||
            !players.Players.Any(p => p.IsAlive && p.Seat != frame.OwnerSeat)) return SkillProgramStepOutcome.Continue;
        Offer(frame);
        return SkillProgramStepOutcome.AwaitChoice;
    }

    private PromptChoice[] Choices(ProgramSkillFrame frame)
    {
        var args = new Dictionary<string, string> { ["program-action"] = Select };
        var prefix = $"{Select}.{frame.Id}";
        if (frame.Yingshi is not { } offer)
            return zones.CardsAt(CardLocation.Hand(frame.OwnerSeat)).Select(c =>
                new PromptChoice(new($"{prefix}.show.{c.Id}"), FaceText(snapshots.Snapshot(c)), [c.Id], [], args)).ToArray();
        if (offer.Actor is not null || offer.Target is not null && offer.Matches is null) return [];
        return players.Players.Where(p => p.IsAlive && p.Seat != (offer.Target ?? frame.OwnerSeat))
            .Select(p => new PromptChoice(new($"{prefix}.{(offer.Target is null ? "target" : "actor")}.{p.Seat}"),
                p.Name, [], [p.Seat], args)).ToArray();
    }

    private static string FaceText(CardSnapshot face) =>
        $"【{face.DisplayName}】{CoreNativeCardClassificationsRuntime.GetSuitDisplayName(face.Suit)}{face.RankText}";

    private void Offer(ProgramSkillFrame frame)
    {
        var choices = Choices(frame);
        var skill = content.Skill(Skill);
        var text = frame.Yingshi switch
        {
            null => "选择一张手牌展示。",
            { Target: null } => "选择一名其他角色作为【杀】的目标。",
            { Target: { } target, Matches: { } matches } =>
                $"亮出{matches.Count}张牌。选择一名角色，可对{players.At(target).Name}使用【杀】。",
            _ => throw new InvalidOperationException("Yingshi has not completed its reveal.")
        };
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text, choices.SelectMany(c => c.Cards).ToArray(),
            choices.SelectMany(c => c.Targets).ToArray(), frame.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = true, Choices = choices,
            SkillPrompt = new(skill.Id, skill.Name, skill.Name, text)
        }, players.At(frame.OwnerSeat).IsHuman);
    }

    [ProgramAiChoice(Request)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.FixedTargetSlash is not null) return slashes.SelectAiFixedSlashAndDeclaredDeck(decision, frame);
        var owner = players.At(frame.OwnerSeat);
        if (frame.Yingshi is null)
        {
            var hand = zones.CardsAt(CardLocation.Hand(owner.Seat)).ToDictionary(c => c.Id);
            return decision.Choices.OrderBy(c => CoreNativeAiDecisionsRuntime.GetKeepValue(hand[c.Cards.Single()], owner)).First();
        }
        bool inviting = frame.Yingshi.Target is not null;
        return decision.Choices.OrderByDescending(c => facts.SamePublicTeam(owner, players.At(c.Targets.Single())) == inviting)
            .ThenByDescending(c => inviting ? zones.Count(CardLocation.Hand(c.Targets.Single())) : -players.At(c.Targets.Single()).Hp).First();
    }

    [ProgramAnswer(Select)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame frame || !Current(frame, 1) || frame.SlashRequest is not null ||
            prompts.Current is not { IsPrivate: true } pending || pending.PlayerSeat != frame.OwnerSeat ||
            pending.SkillPrompt?.SkillId != Skill || !players.At(frame.OwnerSeat).IsAlive ||
            Choices(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || !choice.Targets.SequenceEqual(supplied.Targets) ||
            !choice.Parameters.SequenceEqual(supplied.Parameters))
            throw new InvalidOperationException("Yingshi lost the original card, target or invited actor.");
        prompts.Clear();
        if (frame.Yingshi is not { } offer)
        {
            var hand = CardLocation.Hand(frame.OwnerSeat);
            var card = zones.CardsAt(hand).Single(c => c.Id == choice.Cards.Single());
            var face = snapshots.Snapshot(card) with { Suit = cards.EffectiveSuit(frame.OwnerSeat, card) };
            frames.ReplaceTop(frame = frame with { Yingshi = new(new(face, entries.CurrentEntry(hand, card.Id)!.Value)) });
            Offer(frame);
            return;
        }
        var seat = choice.Targets.Single();
        if (offer.Target is not { } target)
        {
            if (entries.CurrentEntry(CardLocation.Hand(frame.OwnerSeat), offer.Shown.Face.Id) != offer.Shown.Entry)
                throw new InvalidOperationException("The hand card to reveal changed.");
            frames.ReplaceTop(frame = frame with { Yingshi = offer with { Target = seat } });
            events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, frame.TriggerId!, frame.OwnerSeat, Show, [offer.Shown.Face]));
            if (!reveals.Begin(frame.Id, Show)) RevealMatches(frames.ActiveProgram(frame.Id));
            return;
        }
        if (!players.At(target).IsAlive || seat == target)
            throw new InvalidOperationException("Yingshi requires two distinct living participants.");
        frames.ReplaceTop(frame = frame with { Yingshi = offer with { Actor = seat }, FixedTargetSlash = new(target, true) });
        requests.Issue(frame, seat, new(ProgramSlashRequestTargetSource.FrozenCandidates, [target],
            CoreGameEngineFixedSlashAndDeclaredDeckProgramsRuntime.FixedTargetFactionResultBind,
            IgnoreDistance: true, UsesChoiceResult: true, ReturnProtocol: ProgramSlashRequestReturnProtocol.FixedTarget,
            FailureReturnPolicy: ProgramSlashRequestFailureReturnPolicy.ResumeOriginalInstruction));
        frame = frames.ActiveProgram(frame.Id);
        slashes.PublishFixedSlashAndDeclaredDeckPrompt(frame, slashes.FixedTargetSlashChoices(frame),
            $"你可以对{players.At(target).Name}使用【杀】，结算后获得{FaceText(offer.Shown.Face)}。", [target]);
    }

    [PublicHandRevealReturn(Show)]
    internal void RevealMatches(ProgramSkillFrame frame)
    {
        if (!Current(frame, 1) || frame.Yingshi is not { Target: { } target, Matches: null, Actor: null } offer)
            throw new InvalidOperationException("Yingshi must show its original hand card before revealing matches.");
        if (!players.At(frame.OwnerSeat).IsAlive || !players.At(target).IsAlive)
        {
            frames.AdvanceProgram(frame.Id);
            return;
        }
        // Reveal in place. A later draw or reshuffle invalidates the original entry.
        var face = offer.Shown.Face;
        var matches = zones.CardsAt(CardLocation.DrawPile).Reverse()
            .Where(c => c.Suit == face.Suit && c.Rank == face.Rank)
            .Select(c => new YingshiCard(snapshots.Snapshot(c), entries.CurrentEntry(CardLocation.DrawPile, c.Id)!.Value)).ToArray();
        frames.ReplaceTop(frame = frame with { Yingshi = offer with { Matches = matches } });
        if (matches.Length != 0)
            events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, frame.TriggerId!, frame.OwnerSeat,
                "yingshi-matches", matches.Select(c => c.Face).ToArray()));
        Offer(frames.ActiveProgram(frame.Id));
    }
}
