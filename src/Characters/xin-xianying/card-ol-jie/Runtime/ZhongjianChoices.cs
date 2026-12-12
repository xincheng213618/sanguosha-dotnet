using static CardGame.Core.EngineOwners.CoreNativeCardClassificationsRuntime;
using static CardGame.Core.RuntimeSkills.RuntimeRules_Core_AlternativeViewAsCosts;

namespace CardGame.Core;

internal sealed partial class OlJieZhongjian
{
    private const string Show = "ol-jie-zhongjian-show", Draw = "ol-jie-zhongjian-draw",
        Discard = "ol-jie-zhongjian-discard";

    private static bool SameName(IReadOnlyList<CardSnapshot> shown, CardSnapshot own) =>
        shown.Any(card => ProgramBasicCardName(card.Kind) == ProgramBasicCardName(own.Kind));

    private static bool SameColor(IReadOnlyList<CardSnapshot> shown, CardSnapshot own) =>
        own.Suit != Suit.None && shown.Any(card => card.Suit != Suit.None && IsRedSuit(card.Suit) == IsRedSuit(own.Suit));

    private static string FaceText(CardSnapshot face) =>
        $"【{face.DisplayName}】{GetSuitDisplayName(face.Suit)}{face.RankText}";

    private bool CanDiscard(int actor, int target) => players.IsAlive(target) &&
        (cards.Hand(target).Any(card => !cards.ForeignDiscardPrevented(actor, card, CardLocation.Hand(target),
            OwnedCardMoveIntent.Discard)) ||
         cards.Equipment(target).Any(card => !cards.ForeignDiscardPrevented(actor, card, CardLocation.Equipment(target),
            OwnedCardMoveIntent.Discard)));

    private IEnumerable<PromptChoice> Options(ProgramSkillFrame frame)
    {
        var target = Target(frame);
        PromptChoice Choice(string branch, string label, int? cardId = null) =>
            new(new(FormattableString.Invariant($"{branch}.{frame.Id}.{cardId}")), label,
                cardId is { } id ? [id] : [], [], new Dictionary<string, string> { ["program-action"] = branch });
        if (frame.Zhongjian is not { Shown.Count: > 0 } state || !players.IsAlive(frame.OwnerSeat)) yield break;
        if (state.Own is null)
        {
            foreach (var card in cards.Hand(frame.OwnerSeat))
                yield return Choice(Show, FaceText(Face(frame.OwnerSeat, card)), card.Id);
        }
        else if (SameColor(state.Shown, state.Own))
        {
            yield return Choice(Draw, "摸一张牌");
            if (CanDiscard(frame.OwnerSeat, target))
                yield return Choice(Discard, $"弃置{cards.Name(target)}的一张牌");
        }
    }

    private void Publish(ProgramSkillFrame frame, string text)
    {
        var skill = content.Skill(Skill);
        var choices = Options(frame).ToArray();
        if (choices.Length == 0)
            throw new InvalidOperationException("Zhongjian has no legal action at the current stage.");
        prompts.Set(new(DecisionKind.ProgramTrigger, frame.OwnerSeat, text,
            choices.SelectMany(c => c.Cards).ToArray(), [], frame.OwnerSeat)
        {
            IsPrivate = true, PromptId = prompts.NextId(), Choices = choices, TargetSeat = frame.SelectedTargetSeats.Single(),
            SkillPrompt = new(Skill, skill.Name, skill.Name, skill.Description)
        }, cards.IsHuman(frame.OwnerSeat));
    }

    [ProgramAiChoice(SkillProgramEffectOp.ResolveOlJieZhongjian)]
    internal PromptChoice Choose(PendingDecision decision, ProgramSkillFrame frame)
    {
        if (frame.Zhongjian is not { Shown: var shown, Own: null })
            return decision.Choices.Single(c => c.Parameters["program-action"] == Draw);

        var hand = cards.Hand(frame.OwnerSeat).ToDictionary(c => c.Id, c => Face(frame.OwnerSeat, c));
        return decision.Choices.OrderByDescending(choice => SameColor(shown, hand[choice.Cards.Single()]))
            .ThenByDescending(choice => SameName(shown, hand[choice.Cards.Single()])).First();
    }

    [ProgramAnswer(Show, Draw, Discard)]
    internal void Answer(PromptChoice supplied)
    {
        if (frames.Top is not ProgramSkillFrame { Zhongjian: { } state } frame ||
            prompts.Current is not { IsPrivate: true, SkillPrompt.SkillId: Skill } pending ||
            pending.PlayerSeat != frame.OwnerSeat || pending.TargetSeat != Target(frame) ||
            Options(frame).SingleOrDefault(c => c.Id == supplied.Id) is not { } choice ||
            !choice.Cards.SequenceEqual(supplied.Cards) || supplied.Targets.Count != 0 ||
            supplied.Parameters.Count != 1 ||
            supplied.Parameters.GetValueOrDefault("program-action") != choice.Parameters["program-action"])
            throw new InvalidOperationException("Zhongjian requires the original private selection.");
        prompts.Clear();
        if (choice.Cards is not [var cardId])
        {
            Finish(frame, choice.Parameters["program-action"] == Draw ? "draw" : "discard");
            return;
        }

        var own = Face(frame.OwnerSeat, cards.Hand(frame.OwnerSeat).Single(c => c.Id == cardId));
        frames.ReplaceTop(frame with { Zhongjian = state with { Own = own } });
        events.AdvanceFact(new ProgramCardsRevealedEvent(frame.Id, Skill, frame.ActivationId,
            frame.OwnerSeat, OwnerShow, Array.AsReadOnly<CardSnapshot>([own])));
        if (!reveals.Begin(frame.Id, OwnerShow))
            Reward(frames.ActiveProgram(frame.Id));
    }
}
