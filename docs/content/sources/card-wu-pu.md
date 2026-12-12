# 吴普（经典）

按 [BWIKI 吴普](https://wiki.biligame.com/sgs/index.php?title=吴普&oldid=77590) 的经典栏收录，荟萃·悬壶济世，群，男，4 体力。沿用 SP 图鉴分组和缺图显示。

- [锻体](https://wiki.biligame.com/sgs/index.php?title=锻体&oldid=62976) 统计本人实际完成的使用与打出，跨回合累计。涉及多个目标或多张实体牌时仍按一次行动计算。响应使用的【闪】等只在响应完成时计算一次。每满五次先回复 1 点体力，再增加 1 点体力上限。加上限的次数按整局累计，至多五次。此后每满五次仍会回复体力。
- [识草](https://wiki.biligame.com/sgs/index.php?title=识草&oldid=62977) 先声明基本牌、锦囊牌或装备牌，再选择从哪一端摸牌。普通锦囊与延时锦囊都算锦囊。以本次实际摸得的牌为准，替代摸牌而未实际摸到牌时无从比较。声明相符可继续发动。声明不符则按另一端的摸牌顺序私下观看至多两张牌，保持原顺序，不移动实体。观看后至本回合清理时，识草失效。
- [人物清单](../../../src/Characters/wu-pu/card/Content/card-wu-pu.character.json) · [技能规则](../../../src/Characters/wu-pu/card/Skills/card-wu-pu.rules.json) · [锻体计数](../../../src/Characters/wu-pu/card/Runtime/Duanti.cs) · [识草观看](../../../src/Characters/wu-pu/card/Runtime/Shicao.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardWuPuChecks.cs)
