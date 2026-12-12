# 界孙登

[BWIKI 界孙登](https://wiki.biligame.com/sgs/index.php?title=界孙登&oldid=45806)的「界限突破版本」栏将其列入星火燎原·天府。吴势力，男，4 体力。[界孙登](../../../src/Characters/sun-deng/card-anniversary-jie/Content/card-anniversary-jie-sun-deng.character.json)（`card:anniversary-jie-sun-deng`）归入图鉴「界限突破」组，[经典孙登](../../../src/Characters/sun-deng/classic/Content/classic-sun-deng.character.json)（`classic:sun-deng`）仍在「一将成名」组。两版均可在经典八人身份模式中选用。

## 匡弼

[BWIKI 匡弼](https://wiki.biligame.com/sgs/index.php?title=匡弼&oldid=54321)的「界限」栏对应 `card:anniversary-jie-kuangbi`。出牌阶段开始时，孙登可以令一名其他角色将至多三张牌置于孙登的武将牌上，称为“匡弼”。这些牌最多保留到本阶段结束。

只要还有“匡弼”牌，孙登每次使用牌时都要比较花色。

- 若有同花色的“匡弼”牌，移去一张该花色的牌。孙登与提供“匡弼”牌的角色各摸一张牌。
- 若没有同花色的“匡弼”牌，随机移去一张。只有孙登摸一张牌。

例如，武将牌上有一张红桃和一张方块。孙登先使用红桃牌，移去红桃，双方各摸一张牌。孙登再使用黑桃牌时，剩下的方块与黑桃花色不同，移去方块，只有孙登摸牌。

百科没有细分同花色多张时的操作和移去后的去向。这里沿用公开寄存区，由孙登选择同花色的一张，移去的牌和阶段结束时剩下的牌均进入弃牌堆。没有花色的用牌按未匹配处理。群体牌只按一次使用结算，【无懈可击】等响应使用另算一次。若移牌后触发了其他技能，先完成这些结算，再发放已确定的摸牌奖励。

经典版在出牌阶段主动发动。孙登下个回合开始时获得这些牌，提供者再摸等量的牌。

两版使用[同一技能包](../../../src/Characters/sun-deng/classic/Skills/classic-sun-deng.rules.json)，共用人物立绘键 `sun_deng`。图鉴将两版映射到 `sun-deng`，[本地立绘](../../../src/CardGame.Wpf/Assets/official-sun-deng.png)的 SHA-256 为 `7770AA8F95BFC3F68FDDD1747FD3A913A8FB7C69A5D4F28EED9217F9F65A33AB`。
