# 界曹叡

按 [BWIKI 界曹叡](https://wiki.biligame.com/sgs/index.php?title=界曹叡&oldid=59553) 的一将成名 2015 界限突破版本和 [明鉴](https://wiki.biligame.com/sgs/明鉴) 的界限栏登记 [`card:anniversary-jie-cao-rui`](../../../src/Characters/cao-rui/card-anniversary-jie/Content/card-anniversary-jie-cao-rui.character.json)。魏势力，男，3 体力。图鉴沿用经典曹叡立绘。

- 【恢拓】和主公限定技【兴衰】沿用[经典曹叡](../../../src/Characters/cao-rui/classic/Skills/classic-cao-rui.rules.json)。测试服原版中受赠者击杀后重置【兴衰】的条款只出现在历史记录，本版不启用。
- 【明鉴】共用经典版的交牌和下回合额度。出牌阶段限一次，曹叡把全部手牌交给一名其他角色。受赠者下个回合手牌上限和出牌阶段使用【杀】的次数上限各加一。
- 受赠者在该回合首次造成伤害后，曹叡可以发动一次【恢拓】。曹叡选择判定角色，红色回复一点体力，黑色摸牌数等于本次实际伤害值。两点伤害只提供一次机会，放弃后不顺延。若受伤者恰好是曹叡，受伤和【明鉴】各提供一次机会。

[额外发动时机](../../../src/Characters/cao-rui/card-anniversary-jie/Runtime/AnniversaryJieMingjian.cs) · [实战回归](../../../tests/CardGame.Core.Tests/AnniversaryJieCaoRuiChecks.cs)
