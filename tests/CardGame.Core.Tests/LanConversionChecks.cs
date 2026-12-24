using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;
using CardGame.Lan;
using static BoundaryLiDianChecks;

internal static class LanConversionChecks
{
    public static void Longhun()
    {
        const string skill = StandardShanheLonghunPackage.SkillId;
        var setup = new ShanheBattleSetup(1, 1, "longhun", "classic:huang-gai", 3, 0, 0, 0, 0,
            [skill], [new(CardKind.Dodge, Suit.Heart, 3), new(CardKind.Dodge, Suit.Heart, 4),
                new(CardKind.Dodge, Suit.Diamond, 5), new(CardKind.Dodge, Suit.Diamond, 6)],
            [], [new("classic:cao-cao")], [], new string('a', 64));
        var game = StandardShanheCampaignCatalog.CreateBattle(setup);
        Accept(game, new StartGameCommand());
        Reach(game, p => p.Kind == DecisionKind.PlayCard);
        var snapshot = game.CreateSnapshot(0);
        var actions = LanActions.Describe(game, 0);
        var plays = actions.Where(a => a.SkillId == skill).ToArray();
        var pair = plays.Single(a => a.MinCards == 2 && a.PlayedCardKind == CardKind.FireSlash);
        var heal = plays.Single(a => a.MinCards == 2 && a.PlayedCardKind == CardKind.Peach);
        Require(heal.SelectedCardsSameSuit && pair.SelectedCardsSameSuit && pair.MaxCards == 2 &&
            pair.CardIds!.Count >= 2 && heal.CardIds!.Count >= 2 && !pair.CardIds.Intersect(heal.CardIds).Any() &&
            plays.Any(a => a.FixedCardIds is [var material] && pair.CardIds.Contains(material) &&
                a.PlayedCardKind == CardKind.FireSlash), "The published Longhun modes lost a source or output.");
        Require(!LanActions.Describe(game, 1).Any(a => a.SkillId == skill) &&
            actions.Any(a => a.SkillId == "classic:kujin" && a.PlayedCardKind is null),
            "A conversion leaked to another seat or an unrelated skill acquired an output.");
        var cards = pair.CardIds!.Take(2).Reverse().ToArray();
        var input = new RoomInput(Guid.NewGuid(), snapshot.Revision, snapshot.PendingDecision!.PromptId.Value,
            pair.Id, cards, [1]);
        try
        {
            LanActions.CreateCommand(game, 0, input with { CardIds = [cards[0], heal.CardIds![0]] });
            throw new InvalidOperationException("A heart cannot pay for the diamond conversion.");
        }
        catch (RoomException) { }
        var command = LanActions.CreateCommand(game, 0, input);
        Require(command is UseProgramSkillCommand { SkillId: skill, TargetSeats: [1] } activation &&
            activation.CardIds.SequenceEqual(cards), "A pair must retain the original skill command and supplied IDs.");
        Accept(game, command);
    }
}
