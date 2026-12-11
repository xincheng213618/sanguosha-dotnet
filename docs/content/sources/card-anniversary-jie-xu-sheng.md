# Card 界徐盛·一将成名

采用「一将成名 2011」的十周年界限突破 2020 版，吴势力、男性、4 体力。武将登记为 [`card:anniversary-jie-xu-sheng`](../../../src/Characters/xu-sheng/card-anniversary-jie/Content/card-anniversary-jie-xu-sheng.character.json)，唯一技能为 [`card:anniversary-jie-pojun`](../../../src/Characters/xu-sheng/card-anniversary-jie/Skills/card-anniversary-jie-xu-sheng.rules.json)。[BWIKI 界徐盛，修订 32213](https://wiki.biligame.com/sgs/%E7%95%8C%E5%BE%90%E7%9B%9B) · [萌娘百科徐盛，十周年界限突破 2020](https://moegirl.uk/index.php?title=%E4%B8%89%E5%9B%BD%E6%9D%80%3A%E5%BE%90%E7%9B%9B&variant=zh-sg#%E5%8D%81%E5%91%A8%E5%B9%B4%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42020)

## 破军

按 [BWIKI 破军，修订 65946](https://wiki.biligame.com/sgs/%E7%A0%B4%E5%86%9B) 的「界限」栏结算。徐盛使用【杀】指定目标后，在目标响应前可以发动。多目标时逐人处理。发动时从该目标的手牌和装备区中选至少一张，张数上限为目标当前的体力值。选择手牌时只显示位置。

1. 扣置完成后，徐盛查看本次扣置的装备牌并选择其中一张置入弃牌堆。原先在手牌里的装备牌也在选择范围内。没有装备牌时跳过这一步。
2. 本次扣置的牌中有普通锦囊或延时锦囊，徐盛就摸一张牌。多张锦囊合计只摸一张。两项条件同时满足时先弃装备再摸牌。
3. 当前回合结束时，原持有者将剩余扣置牌收回手中，原先在装备区的牌也回到手中。原持有者在此之前死亡时，沿用扣置区的死亡清理规则。

本版与 [`boundary:pojun`](../../../src/Characters/xu-sheng/boundary/Skills/boundary-xu-sheng.rules.json) 共用 `holdTargetCards` 的选牌、扣置和归还流程。本版没有比较双方手牌数和装备数后增加伤害的效果。萌娘百科「规则集描述」另列一枚「破」，BWIKI 武将页及技能页均无此标记，本版不添加该标记。

沿用本地界徐盛立绘，资源键为 `boundary_xu_sheng`，文件 SHA-256 为 `8558B149D6BB792EDCE3FC6A195077BE182CBD7B6FBA17CF52A2A02EC7D757E9`。[实战回归场景](../../../tests/CardGame.Core.Tests/AnniversaryJieXuShengChecks.cs)
