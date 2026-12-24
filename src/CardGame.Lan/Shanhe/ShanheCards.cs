using CardGame.Content.Standard;
using CardGame.Core;
using CardGame.Core.Campaigns;

namespace CardGame.Lan.Shanhe;

internal static class ShanheCards
{
    internal sealed record Face(CardKind Kind, Suit Suit, int Rank, int DeckCount, bool Reward, bool Shop);

    // Only printed faces and authored pools belong to this guide. No encounter,
    // opponent setup, actual deal, seed or current shop roll is consulted.
    public static Face[] Catalog(ShanheCampaignDefinition definition)
    {
        var stock = new HashSet<string>(StringComparer.Ordinal);
        var rewards = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in definition.Nodes)
        {
            if (node.BossRewards is { } bundle)
                rewards.UnionWith(bundle.Groups.SelectMany(group => group.RewardIds));
            else
                rewards.UnionWith(node.RewardIds ?? []);

            foreach (var choice in node.Choices ?? [])
            {
                if (choice.RewardId is not { } id) continue;
                if (node.Kind != ShanheNodeKind.Shop) rewards.Add(id);
                else if (choice.GoldCost != 9999) stock.Add(id); // Physical cards with a placeholder price never enter stock.
            }
            foreach (var story in (node.StoryEvents ?? []).Concat(node.SupplementalStoryEvents ?? []))
                rewards.UnionWith(story.Choices.Select(choice => choice.RewardId).OfType<string>());
        }

        HashSet<ShanheStartingCard> Faces(HashSet<string> ids) => definition.Rewards
            .Where(reward => ids.Contains(reward.Id))
            .SelectMany(reward => (reward.StartingCards ?? []).Concat(reward.StartingEquipment ?? []))
            .ToHashSet();

        // StandardShanheCampaignCatalog registers the same classic physical deck
        // for every chapter. Apply the expedition's equipment exclusion before counting.
        var content = StandardShanheCampaignCatalog.PlayerRosterRegistry;
        var deck = content.Decks["classic:standard-deck"].PhysicalCards!
            .Select(card => new ShanheStartingCard(content.Cards[card.CardDefinitionId].LegacyKind!.Value, card.Suit, card.Rank))
            .Where(card => !definition.StartingResourcesExpireOnUse || !EquipmentCatalog.IsEquipment(card.Kind))
            .GroupBy(card => card).ToDictionary(group => group.Key, group => group.Count());
        var rewardFaces = Faces(rewards);
        var shopFaces = Faces(stock);
        return deck.Keys.Union(rewardFaces).Union(shopFaces)
            .OrderBy(card => card.Kind).ThenBy(card => card.Suit).ThenBy(card => card.Rank)
            .Select(card => new Face(card.Kind, card.Suit, card.Rank, deck.GetValueOrDefault(card),
                rewardFaces.Contains(card), shopFaces.Contains(card))).ToArray();
    }
}
