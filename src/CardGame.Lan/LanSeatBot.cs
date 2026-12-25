using CardGame.Core;

namespace CardGame.Lan;

/// <summary>
/// A seat handed over after the match started remains an external command seat in Core.
/// Play from its private snapshot and published choices, preserving the original setup
/// and the same replayable command boundary that a connected player would use.
/// </summary>
internal sealed class LanSeatBot(int seat, int seed)
{
    private readonly SimpleAiBrain _brain = new(seat, unchecked(seed * 397) ^ (seat + 1), AiDecisionPolicy.CurrentVersion);
    private int _sequence;
    private long _shopWindow;
    private int _shopActions;

    // Resolve just this one prompt. A connected human retains the seat and
    // their resources unless the published choice requires a payment.
    public static GameCommand TimeoutCommand(GameEngine game, GameSnapshot view)
    {
        var prompt = view.PendingDecision!;
        var actor = view.HumanSeat;
        if (prompt.Kind == DecisionKind.PlayCard)
        {
            var actions = game.GetLegalActions(actor);
            if (actions.FirstOrDefault(a => a.Kind == LegalActionKind.EndPlay) is { } end)
                return LanActions.CreatePlayCommand(view, end, [], []);
            return new LanSeatBot(actor, game.Seed).Decide(view, actions);
        }
        var pass = prompt.ParticipantFrameId is not null ? prompt.Choices.Single(c => c.Cards.Count == 0)
            : prompt.Choices.FirstOrDefault(LanActions.IsDecline);
        if (pass is not null) return new AnswerPromptCommand(actor, prompt.PromptId, pass.Id, view.Revision);
        return new LanSeatBot(actor, game.Seed).Decide(view, []);
    }

    public GameCommand DecideShop(GameSnapshot view, WushuangSnapshot shop, ContentRegistry content)
    {
        if (shop.Seat != seat || view.HumanSeat != seat || view.PendingDecision?.PlayerSeat != seat || !shop.CanShop)
            throw new InvalidOperationException("A replacement player received another seat's shop.");
        if (_shopWindow != shop.WindowId)
        {
            _shopWindow = shop.WindowId;
            _shopActions = 0;
        }
        // Follow the same bounded buying policy as a built-in AI. The original seat
        // remains external, so each purchase still crosses the ordinary command boundary.
        if (shop.Phase == WushuangShopPhase.Shopping && _shopActions++ >= WushuangMode.MaximumAiShopActions)
            return new FinishWushuangShopCommand(seat, view.Revision);
        var choice = _brain.ChooseWushuangShop(view, shop, content);
        if (shop.Phase == WushuangShopPhase.OpeningTactic && choice.Action != WushuangShopAction.Buy)
            return new BuyWushuangOfferCommand(seat, shop.Offers.First().Id, null, view.Revision);
        return choice.Action switch
        {
            WushuangShopAction.Buy => new BuyWushuangOfferCommand(seat, choice.OfferId!, choice.ReplaceSkillId, view.Revision),
            WushuangShopAction.Reroll => new RerollWushuangShopCommand(seat, view.Revision),
            WushuangShopAction.Lock => new ToggleWushuangShopLockCommand(seat, view.Revision),
            _ => new FinishWushuangShopCommand(seat, view.Revision)
        };
    }

    public GameCommand Decide(GameSnapshot view, IReadOnlyList<LegalAction> actions)
    {
        var prompt = view.PendingDecision!;
        if (prompt.PlayerSeat != seat || view.HumanSeat != seat)
            throw new InvalidOperationException("A replacement player received another seat's decision.");
        _sequence++;
        switch (prompt.Kind)
        {
            case DecisionKind.SelectGeneral:
                return new SelectGeneralCommand(seat, prompt.ValidContentIds[0], view.Revision, prompt.PromptId);
            case DecisionKind.PlayCard:
                var action = _brain.ChoosePlay(view, actions, _sequence).Action;
                var cards = _brain.ChooseActiveSkillCards(view, action);
                var targets = _brain.ChooseActiveSkillTargets(view, action, cards);
                if (action is { Kind: LegalActionKind.Recast, CardId: { } recast })
                    _brain.ObserveRecast(view.TurnNumber, recast);
                return LanActions.CreatePlayCommand(view, action, cards, targets);
            case DecisionKind.DiscardCards:
                var hand = view.Players.Single(p => p.Seat == seat).Hand.ToDictionary(c => c.Id);
                var discard = prompt.ValidCardIds.OrderBy(id => hand.TryGetValue(id, out var card)
                    ? CardCatalog.Get(card.Kind).HandKeepValue : 0).Take(prompt.RequiredCardCount).ToArray();
                return new DiscardCardsCommand(seat, discard, prompt.PromptId, view.Revision);
            default:
                var choice = ChooseResponse(view, prompt);
                return new AnswerPromptCommand(seat, prompt.PromptId, choice.Id, view.Revision);
        }
    }

    private PromptChoice ChooseResponse(GameSnapshot view, PendingDecision prompt)
    {
        var choices = prompt.Choices;
        PromptChoice? Response(string kind) => choices.FirstOrDefault(c => c.Parameters.GetValueOrDefault("response") == kind);
        if (prompt.Kind == DecisionKind.RescueDying && prompt.TargetSeat is { } victim)
        {
            var self = view.Players.Single(p => p.Seat == seat);
            var ownCards = self.Hand.Concat(self.Equipment).Concat(self.WoodenOxGrain ?? []).ToArray();
            Card[] Available(string kind) => ownCards.Where(c => choices.Any(choice =>
                choice.Parameters.GetValueOrDefault("response") == kind && choice.Cards is [var id] && id == c.Id))
                .Select(c => new Card(c.Id, c.Kind, c.Suit, c.Rank)).ToArray();
            var rescue = _brain.ChooseDyingResponseWithAlcohol(view, victim, Available("peach"), Available("alcohol"), _sequence);
            var selected = rescue.UsePeach ? rescue.PeachCardId : rescue.UseAlcohol ? rescue.AlcoholCardId : null;
            if (selected is not null && choices.FirstOrDefault(c => c.Cards is [var id] && id == selected) is { } save)
                return save;
            if (victim == seat && Response("program-trigger") is { } skill) return skill;
        }
        if (prompt.Kind == DecisionKind.SelectHarvestCard)
        {
            var options = view.PublicRevealedCards.Where(card => choices.Any(c => c.Cards.Contains(card.Id))).ToArray();
            if (options.Length > 0)
            {
                var id = _brain.ChooseHarvestCard(view, options, _sequence).CardId;
                return choices.First(c => c.Cards.Contains(id));
            }
        }
        if (prompt.Kind is DecisionKind.RespondDodge or DecisionKind.RespondSlash)
            return Response("bagua") ?? choices.FirstOrDefault(c => !LanActions.IsDecline(c)) ?? choices[0];
        if (prompt.Kind == DecisionKind.FireAttackDiscard && Response("fire-attack-discard") is { } fire)
            return fire;
        // Prefer a published decline to spending resources on an optional trigger without
        // a public valuation. Required selections always preserve an exact choice tuple.
        return choices.FirstOrDefault(LanActions.IsDecline) ??
            choices.FirstOrDefault(c => c.Parameters.GetValueOrDefault("branch") is not "unpick") ?? choices[0];
    }
}
