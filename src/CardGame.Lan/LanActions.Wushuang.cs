using CardGame.Core;

namespace CardGame.Lan;

public static partial class LanActions
{
    internal static IReadOnlyList<LanTactic>? DescribeTactics(GameSnapshot? view) =>
        view?.Wushuang is null ? null : view.Players.SelectMany(player => player.WushuangTacticIds ?? [])
            .Distinct().Select(id => WushuangTactics.ById[id])
            .Select(tactic => new LanTactic(tactic.Id, tactic.Name, tactic.Description, tactic.Quality)).ToArray();

    private static IReadOnlyList<LanAction> DescribeShop(WushuangSnapshot shop)
    {
        var actions = new List<LanAction>();
        foreach (var offer in shop.Offers)
        {
            if (offer.Cost > shop.Tokens || offer.TacticId is { } tactic && shop.TacticIds.Contains(tactic)) continue;
            if (offer.SkillId is null || shop.ExtraSkillIds.Count < shop.ExtraSkillCapacity)
                AddBuy(null);
            if (offer.SkillId is not null)
                foreach (var replacement in shop.ExtraSkillIds.Concat(shop.ReplaceableOriginalSkillIds).Distinct())
                    AddBuy(replacement);

            void AddBuy(string? replacement) => actions.Add(new($"shop:buy:{actions.Count}", offer.Name)
            {
                Kind = "BuyWushuangOffer", OfferId = offer.Id, SkillId = offer.SkillId,
                ReplaceSkillId = replacement, PlayedCardKind = offer.CardKind
            });
        }
        if (shop.Phase == WushuangShopPhase.Shopping)
        {
            if (shop.Tokens >= shop.RerollCost)
                actions.Add(new("shop:reroll", "刷新商品") { Kind = "RerollWushuangShop" });
            actions.Add(new("shop:lock", shop.IsLocked ? "解锁商品" : "锁定商品") { Kind = "ToggleWushuangShopLock" });
            actions.Add(new("shop:finish", "结束购买") { Kind = "FinishWushuangShop" });
        }
        return actions;
    }

    private static GameCommand CreateShopCommand(LanAction action, int seat, long revision) => action switch
    {
        { OfferId: { } id } => new BuyWushuangOfferCommand(seat, id, action.ReplaceSkillId, revision),
        { Id: "shop:reroll" } => new RerollWushuangShopCommand(seat, revision),
        { Id: "shop:lock" } => new ToggleWushuangShopLockCommand(seat, revision),
        { Id: "shop:finish" } => new FinishWushuangShopCommand(seat, revision),
        _ => throw new RoomException("当前不能执行这项商店操作。", 409)
    };
}
