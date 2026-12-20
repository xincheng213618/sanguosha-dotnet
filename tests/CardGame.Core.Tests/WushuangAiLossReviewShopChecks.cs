using System.Text.Json;
using CardGame.Core;

internal static partial class WushuangAiShopChecks
{
    public static void LossReviewJudgmentTracksBeneficiarySingleOutcomeAndPayment()
    {
        const int current = AiDecisionPolicy.WushuangLossReviewVersion, historical = AiDecisionPolicy.WushuangStrategyVersion;
        var hand = Enumerable.Range(1, 4).Select(id => Card(id, CardKind.Slash)).ToArray();
        var view = View(hand, hp: 2);
        var beige = Registry.Value.Skills["wushuang:skill-3140"].Program!;
        var offer = BuildSkillOffer("paid-judgment", beige.Id, 2);
        WushuangShopDecision Choose(int version, GameSnapshot ownerView, WushuangSnapshot shop) =>
            new SimpleAiBrain(0, 71, version).ChooseWushuangShop(ownerView, shop, Registry.Value);
        var old = Choose(historical, view, Shop(2, offer));
        var reviewed = Choose(current, view, Shop(2, offer));
        Need(old.Action == WushuangShopAction.Buy && reviewed.Action != WushuangShopAction.Buy,
            "The revised policy must keep its tokens when the paid judgment offers too little benefit.");

        var replacement = BuildSkillOffer("replace-with-draw-two", "wushuang:tactic-2060", 1);
        var fullView = OwnSkills(view, beige.Id, "classic:yingzi");
        var fullShop = Shop(2, replacement) with { ExtraSkillIds = [beige.Id, "classic:yingzi"] };
        Need(Choose(historical, fullView, fullShop).ReplaceSkillId == "classic:yingzi" &&
            Choose(current, fullView, fullShop).ReplaceSkillId == beige.Id,
            "Replacement charges the retained skill using the same policy as acquisition: the reviewed build keeps reliable Yingzi and replaces the lower marginal paid judgment.");
            }
}
