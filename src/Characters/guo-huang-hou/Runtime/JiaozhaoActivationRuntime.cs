using System.Globalization;
using System.Text.Json.Serialization;
using CardGame.Core.EngineOwners;
using CardGame.Core.EngineStates.Contracts;
using CardGame.Core.RuntimeEntries;

namespace CardGame.Core;

[JsonDerivedType(typeof(MobileJiaozhaoSelectionFrame), "card-mobile-jie-jiaozhao-selection")]
public abstract partial record ResolutionFrame;

public sealed record MobileJiaozhaoSelectionFrame(long Id, CardConversionSource Source, int HolderSeat,
    int PlayPhaseInstanceId, IReadOnlyList<int> HandCardIds, int? RevealedCardId = null,
    ResolutionFrameStep Step = ResolutionFrameStep.AwaitingResponse)
    : ResolutionFrame(Id, ResolutionFrameKind.MobileJiaozhaoSelection, Step)
{
    private readonly IReadOnlyList<int> _handCardIds = Array.AsReadOnly(HandCardIds.ToArray());
    public IReadOnlyList<int> HandCardIds { get => _handCardIds; init => _handCardIds = Array.AsReadOnly(value.ToArray()); }
    public long? RevealedHandEntry { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AnniversaryStage { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DeclarerSeat { get; init; }
}

[ProgramRuntimeModule]
internal sealed partial class JiaozhaoActivationRuntime(
    IProgramContentQueries content, IKernelMatchModeRulesAccess mode, IKernelContentRegistryAccess registry,
    IProgramEventHistoryQueries journal,
    ICoreGameEngineConfiguredConversionsConfiguredConversionTiersAccess conversionTiers,
    IProgramTurnQueries turn, IProgramPhaseQueries phase, ICoreGameEngineCardUseDebitsCardUseDebitPhaseInstanceIdAccess phaseId,
    ICoreMatchOutcomeWinnerAccess outcome, IMatchParticipantStateAccess participants, ICardZoneQueries zones,
    ICurrentHandEntryQueries handEntries,
    CoreNativeRuleQueriesEntries rules,
    CoreGameEngineNationalSkillsEntries skills, IProgramRuntimeFrames frames, IProgramRuntimePrompts prompts,
    IProgramRuntimeEvents events, IProgramCardSnapshotQueries snapshots, IPublicHandRevealWindows reveals,
    CoreNativePromptBoundaryEntries promptBoundary, IKernelAcceptAndRejectOperations commands,
    IKernelRuleProgressionOperations progression, ICoreMatchDefinitionOptionsAccess options,
    IKernelAdvanceToHumanBoundaryOperations boundary)
{
    private const string MobileSkill = "card:mobile-jie-jiaozhao";
    private const string AnniversarySkill = "card:anniversary-jie-jiaozhao";
    private const string AnniversaryTier = "anniversary-jie-jiaozhao-tier";
    private const string Binding = "reveal-and-declare";
    private const string AnswerKey = "card-mobile-jie-jiaozhao-selection";
    private const string RevealReturn = "card-mobile-jie-jiaozhao-revealed";
    private const int Order = 82100;

    [ProgramActionSource(ProgramActionSourcePhase.Cardless, Order)]
    internal IEnumerable<LegalAction> Actions(CharacterState actor)
    {
        if (Source(actor, MobileSkill) is { } mobile)
        {
            var seats = participants.Players.Where(player => Eligible(mobile, player.Seat)).Select(player => player.Seat).ToArray();
            if (seats.Length > 0 && AllowedNames(MobileSkill).Count > 0)
                yield return new(LegalActionKind.UseProgramSkill, null, null, "矫诏：展示一张手牌并声明牌名",
                    MinTargetCount: 1, MaxTargetCount: 1)
                {
                    ProgramSkillId = MobileSkill,
                    ProgramActivationId = Binding,
                    SelectableTargetSeats = Array.AsReadOnly(seats)
                };
        }

        if (Source(actor, AnniversarySkill) is not { } anniversary)
            yield break;
        var hand = zones.CardsAt(CardLocation.Hand(actor.Seat));
        var stage = Stage(actor.Seat);
        if (hand.Count == 0 || stage == 0 && NearestOthers(actor.Seat).Count == 0 ||
            !CanStartAnniversary(anniversary, phaseId._cardUseDebitPhaseInstanceId, stage))
            yield break;
        yield return new(LegalActionKind.UseProgramSkill, null, null, "矫诏：展示自己的一张手牌，声明牌名",
            MinCardCount: 1, MaxCardCount: 1)
        {
            ProgramSkillId = AnniversarySkill,
            ProgramActivationId = Binding,
            SelectableCardIds = Array.AsReadOnly(hand.Select(card => card.Id).ToArray())
        };
    }

    [ProgramActionHandler(ProgramActionHandlerKind.Submit, Order)]
    internal bool Submit(UseProgramSkillCommand command, out CommandResult result)
    {
        result = default!;
        if (!IsJiaozhao(command.SkillId, command.ActivationId))
            return false;
        if (promptBoundary.ValidateHumanPrompt(command.ActorSeat, DecisionKind.PlayCard, command.PromptId,
                CommandErrorCode.IllegalAction) is { } error)
        {
            result = commands.Reject(error.Code, error.Message);
            return true;
        }
        var action = Actions(participants.At(command.ActorSeat)).SingleOrDefault(action => action.ProgramSkillId == command.SkillId);
        if (action is null || command.SkillOwnerSeat is not null ||
            !MatchesSelection(action, command.CardIds, command.TargetSeats))
        {
            result = commands.Reject(CommandErrorCode.IllegalAction, command.SkillId == AnniversarySkill
                ? "矫诏需要选择自己的一张可展示手牌。"
                : "矫诏需要选择一名距离一以内且有手牌的可用角色。");
            return true;
        }
        result = commands.Accept(() =>
        {
            prompts.Clear();
            Execute(participants.At(command.ActorSeat), action, command.CardIds, command.TargetSeats);
            progression.AdvanceRulesAndPublishState();
            if (options._options.AdvanceAfterHumanCommands)
                boundary.AdvanceToHumanBoundary();
        });
        return true;
    }

    [ProgramActionHandler(ProgramActionHandlerKind.Execute, Order)]
    internal bool Execute(CharacterState actor, LegalAction action, IReadOnlyList<int> cards, IReadOnlyList<int> targets)
    {
        if (!IsJiaozhao(action.ProgramSkillId, action.ProgramActivationId))
            return false;
        if (Source(actor, action.ProgramSkillId!) is not { } source || !MatchesSelection(action, cards, targets))
            throw new InvalidOperationException("矫诏失去了本出牌阶段的合法选择。");

        if (source.SkillId == AnniversarySkill)
        {
            var handCard = zones.CardsAt(CardLocation.Hand(actor.Seat)).SingleOrDefault(card => card.Id == cards[0]);
            var stage = Stage(actor.Seat);
            if (handCard is null || stage == 0 && NearestOthers(actor.Seat).Count == 0)
                throw new InvalidOperationException("矫诏失去了本出牌阶段的手牌或牌名。");
            BeginAnniversary(source, phaseId._cardUseDebitPhaseInstanceId, stage);
            var anniversaryFrame = new MobileJiaozhaoSelectionFrame(frames.NextId(), source, actor.Seat,
                phaseId._cardUseDebitPhaseInstanceId, [handCard.Id])
            {
                AnniversaryStage = stage,
                DeclarerSeat = stage == 0 ? null : actor.Seat
            };
            frames.Push(anniversaryFrame);
            Reveal(anniversaryFrame, handCard);
            return true;
        }

        if (!Eligible(source, targets[0]) || AllowedNames(MobileSkill).Count == 0)
            throw new InvalidOperationException("矫诏失去了本出牌阶段的合法目标。");
        var holder = targets[0];
        var frame = new MobileJiaozhaoSelectionFrame(frames.NextId(), source, holder, phaseId._cardUseDebitPhaseInstanceId,
            zones.CardsAt(CardLocation.Hand(holder)).Select(card => card.Id).ToArray());
        frames.Push(frame);
        Continue(frame);
        return true;
    }

    [ProgramAnswer(AnswerKey)]
    internal void Answer(PromptChoice choice)
    {
        if (frames.Top is not MobileJiaozhaoSelectionFrame frame || prompts.Current?.PlayerSeat != PromptSeat(frame) ||
            Choices(frame).SingleOrDefault(candidate => candidate.Id == choice.Id) is not { } accepted ||
            !accepted.Cards.SequenceEqual(choice.Cards) || !accepted.Targets.SequenceEqual(choice.Targets))
            throw new InvalidOperationException("矫诏没有对应的手牌位置或牌名可选。");
        prompts.Clear();
        Resolve(frame, accepted);
    }

    [NativeFrameRoute(typeof(MobileJiaozhaoSelectionFrame), 0)]
    internal void Continue(MobileJiaozhaoSelectionFrame frame)
    {
        if (!IsCurrent(frame) || frame.RevealedCardId is { } id && zones.GetLocation(id) != CardLocation.Hand(frame.HolderSeat))
        {
            frames.Pop(frame.Id, frame.Kind);
            return;
        }
        var choices = Choices(frame);
        if (choices.Count == 0)
        {
            frames.Pop(frame.Id, frame.Kind);
            return;
        }
        var chooser = participants.At(PromptSeat(frame));
        if (!chooser.IsHuman)
        {
            var preferredKind = chooser.Seat == frame.Source.OwnerSeat ? CardKind.Duel : CardKind.Dodge;
            var preferred = choices.FirstOrDefault(choice => choice.Parameters.GetValueOrDefault("kind") == preferredKind.ToString());
            Resolve(frame, preferred ?? choices[0]);
            return;
        }
        var selectingHand = frame.RevealedCardId is null;
        var instruction = selectingHand ? "选择要展示的手牌。" :
            NeedsDeclarer(frame) ? "选择一名距离最近的其他角色声明牌名。" : "声明一个基本牌或普通锦囊牌牌名。";
        frames.ReplaceTop(frame with { Step = ResolutionFrameStep.AwaitingResponse });
        prompts.Set(new(DecisionKind.ProgramTrigger, chooser.Seat, instruction, choices.SelectMany(choice => choice.Cards).ToArray(),
            NeedsDeclarer(frame) ? choices.SelectMany(choice => choice.Targets).ToArray() : [frame.HolderSeat], frame.Source.OwnerSeat)
        {
            PromptId = prompts.NextId(), IsPrivate = selectingHand, Choices = choices,
            SkillPrompt = new(frame.Source.SkillId, "矫诏", "矫诏", instruction)
        }, isHuman: true);
    }

    [PublicHandRevealReturn(RevealReturn)]
    internal void ContinueAfterReveal(MobileJiaozhaoSelectionFrame frame) => Continue(frame);

    private void Resolve(MobileJiaozhaoSelectionFrame frame, PromptChoice choice)
    {
        if (!IsCurrent(frame))
            throw new InvalidOperationException("矫诏失去了原本出牌阶段的授权。");
        var handLocation = CardLocation.Hand(frame.HolderSeat);
        if (frame.RevealedCardId is { } existing)
        {
            if (frame.RevealedHandEntry is not { } entry || handEntries.CurrentHandEntry(frame.HolderSeat, existing) != entry)
                throw new InvalidOperationException("矫诏需要仍在持有者手中的原手牌和可声明牌名。");
            if (NeedsDeclarer(frame))
            {
                var declarer = choice.Targets.Single();
                if (!NearestOthers(frame.Source.OwnerSeat).Contains(declarer))
                    throw new InvalidOperationException("矫诏需要由距离最近的其他角色声明牌名。");
                frames.ReplaceTop(frame = frame with { DeclarerSeat = declarer });
                Continue(frame);
                return;
            }
            if (!Enum.TryParse<CardKind>(choice.Parameters.GetValueOrDefault("kind"), out var kind) || !Names(frame).Contains(kind))
                throw new InvalidOperationException("矫诏需要可声明的牌名。");
            if (frame.AnniversaryStage is { } stage)
                IssueAnniversary(frame.Source, PromptSeat(frame), existing, entry, kind, frame.PlayPhaseInstanceId, stage);
            else
                IssueMobile(frame.Source, frame.HolderSeat, existing, entry, kind, frame.PlayPhaseInstanceId);
            frames.Pop(frame.Id, frame.Kind);
            return;
        }

        var hand = zones.CardsAt(handLocation);
        if (!Eligible(frame.Source, frame.HolderSeat) || !hand.Select(card => card.Id).SequenceEqual(frame.HandCardIds) ||
            !int.TryParse(choice.Parameters.GetValueOrDefault("slot"), out var slot) || (uint)slot >= (uint)hand.Count)
            throw new InvalidOperationException("矫诏展示前的手牌位置已经改变。");
        Reveal(frame, hand[slot]);
    }

    private void Reveal(MobileJiaozhaoSelectionFrame frame, Card card)
    {
        var handEntry = handEntries.CurrentHandEntry(frame.HolderSeat, card.Id) ??
            throw new InvalidOperationException("矫诏展示前失去了原手牌入区记录。");
        frames.ReplaceTop(frame = frame with
        {
            RevealedCardId = card.Id, RevealedHandEntry = handEntry, Step = ResolutionFrameStep.ResolvingEffect
        });
        events.AdvanceFact(new CardsRevealedEvent(frame.Id, [snapshots.Snapshot(card)]));
        if (!reveals.Begin(frame.Id, RevealReturn))
            Continue(frame);
    }

    private IReadOnlyList<PromptChoice> Choices(MobileJiaozhaoSelectionFrame frame)
    {
        PromptChoice Select(string key, string label, IReadOnlyList<int> cards, int seat, string field, string value) =>
            new(new ChoiceId($"{AnswerKey}.{frame.Id}.{key}"), label, cards, [seat],
                new Dictionary<string, string> { ["program-action"] = AnswerKey, [field] = value });
        if (frame.RevealedCardId is { } revealed)
        {
            if (frame.RevealedHandEntry is not { } entry || handEntries.CurrentHandEntry(frame.HolderSeat, revealed) != entry)
                return [];
            var names = Names(frame);
            if (names.Count == 0)
                return [];
            if (NeedsDeclarer(frame))
                return NearestOthers(frame.Source.OwnerSeat).Select(seat => Select($"declarer-{seat}",
                    $"由{participants.At(seat).Name}声明牌名", [], seat, "declarer-seat", seat.ToString(CultureInfo.InvariantCulture))).ToArray();
            return names.Select(kind => Select($"name-{kind}", $"声明【{CardCatalog.Get(kind).DisplayName}】",
                [], frame.HolderSeat, "kind", kind.ToString())).ToArray();
        }
        var hand = zones.CardsAt(CardLocation.Hand(frame.HolderSeat));
        if (!hand.Select(card => card.Id).SequenceEqual(frame.HandCardIds))
            return [];
        var own = frame.HolderSeat == frame.Source.OwnerSeat;
        return hand.Select((card, index) => Select($"slot-{index}", own ? $"展示【{card.DisplayName}】" : $"展示第 {index + 1} 张手牌",
            own ? [card.Id] : [], frame.HolderSeat, "slot", index.ToString(CultureInfo.InvariantCulture))).ToArray();
    }

    private IReadOnlyList<CardKind> AllowedNames(string skill) =>
        JiaozhaoCardNames.Allowed(content.Skill(skill).Program!, registry._contentRegistry, mode._modeRules);

    private IReadOnlyList<CardKind> Names(MobileJiaozhaoSelectionFrame frame) => frame.AnniversaryStage is { } stage
        ? AnniversaryNames(frame.Source, frame.PlayPhaseInstanceId, stage)
        : AllowedNames(MobileSkill);

    private int Stage(int owner) => conversionTiers._configuredConversionTiers.GetValueOrDefault((owner, AnniversaryTier));

    private IReadOnlyList<int> NearestOthers(int owner)
    {
        var distances = participants.Players.Where(player => player.IsAlive && player.Seat != owner)
            .Select(player => (player.Seat, Distance: rules.GetCombatDistance(owner, player.Seat))).ToArray();
        if (distances.Length == 0)
            return [];
        var nearest = distances.Min(target => target.Distance);
        return distances.Where(target => target.Distance == nearest).Select(target => target.Seat).ToArray();
    }

    private static bool NeedsDeclarer(MobileJiaozhaoSelectionFrame frame) =>
        frame.AnniversaryStage == 0 && frame.DeclarerSeat is null;

    private static int PromptSeat(MobileJiaozhaoSelectionFrame frame) => frame.DeclarerSeat ?? frame.Source.OwnerSeat;

    private bool Eligible(CardConversionSource source, int holder) =>
        (uint)holder < (uint)participants.Players.Count && participants.At(holder).IsAlive &&
        (holder == source.OwnerSeat || rules.GetCombatDistance(source.OwnerSeat, holder) <= 1) &&
        zones.CardsAt(CardLocation.Hand(holder)).Count > 0 &&
        !HasDeclaredInPhase(source, holder, phaseId._cardUseDebitPhaseInstanceId);

    private bool IsCurrent(MobileJiaozhaoSelectionFrame frame) =>
        frames.Top?.Id == frame.Id && frame.PlayPhaseInstanceId == phaseId._cardUseDebitPhaseInstanceId &&
        Source(participants.At(frame.Source.OwnerSeat), frame.Source.SkillId) == frame.Source && participants.At(frame.HolderSeat).IsAlive &&
        (frame.AnniversaryStage is not null
            ? participants.At(PromptSeat(frame)).IsAlive
            : !HasDeclaredInPhase(frame.Source, frame.HolderSeat, frame.PlayPhaseInstanceId));

    private CardConversionSource? Source(CharacterState actor, string skill) =>
        actor.IsAlive && outcome._winner == Winner.None && phase.Phase == TurnPhase.Play && turn.CurrentSeat == actor.Seat &&
        phaseId._cardUseDebitPhaseInstanceId > 0 && skills.HasRuntimeSkill(actor, skill)
            ? new(skill, Binding, actor.Seat, skills.GetRuntimeSkillInstanceId(actor, skill))
            : null;

    private static bool IsJiaozhao(string? skill, string? binding) =>
        (skill is MobileSkill or AnniversarySkill) && binding == Binding;

    private static bool MatchesSelection(LegalAction action, IReadOnlyList<int> cards, IReadOnlyList<int> targets) =>
        action.ProgramSkillId == AnniversarySkill
            ? cards.Count == 1 && targets.Count == 0 && action.SelectableCardIds.Contains(cards[0])
            : cards.Count == 0 && targets.Count == 1 && action.SelectableTargetSeats.Contains(targets[0]);
}
