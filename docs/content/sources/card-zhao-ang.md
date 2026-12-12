# 赵昂（经典）

依据 [BWIKI 赵昂](https://wiki.biligame.com/sgs/index.php?title=赵昂&oldid=74700) 的经典栏，收录荟萃·计将安出版本。魏，男，初始体力 3，体力上限 4。沿用图鉴现有分组和默认肖像，未引入外部立绘。

- [忠节](https://wiki.biligame.com/sgs/index.php?title=忠节&oldid=62169) 在濒死结算开始时检查进入濒死的原因。只有失去体力才可发动，伤害即使没有来源也不满足。赵昂可救自己，每轮共用一次机会，放弃不消耗。先让濒死角色回复 1 点体力，再由该角色摸一张牌。
- [夙守](https://wiki.biligame.com/sgs/index.php?title=夙守&oldid=52956) 检查实际出牌阶段角色的手牌数，须严格多于其余存活角色。赵昂失去 1 点体力，若因此濒死，先完成救援。存活后以此时已损失的体力确定摸牌数和替换上限。自己的出牌阶段到摸牌为止。
- 其他角色的出牌阶段，等摸牌的后续效果结算后再取该角色当时的手牌。百科未指定由谁挑选观看的牌，采用对局随机源无放回抽取一半，向下取整。样本仅赵昂可见，可以只看不换。逐对选择后一次性交换，按牌移动规则处理，双方手牌均不公开。

[人物资料](../../../src/Characters/zhao-ang/card/Content/card-zhao-ang.character.json) · [规则](../../../src/Characters/zhao-ang/card/Skills/card-zhao-ang.rules.json) · [结算](../../../src/Characters/zhao-ang/card/Runtime/ZhaoAng.cs) · [命令检查](../../../tests/CardGame.Core.Tests/CardZhaoAngChecks.cs)
