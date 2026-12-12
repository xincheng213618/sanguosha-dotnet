# 田丰（经典）

采用 [BWIKI 田丰](https://wiki.biligame.com/sgs/index.php?title=田丰&oldid=77751) 的荟萃·计将安出经典栏。群，男，3 体力。按技能页的技能序号登记死谏、随势。沿用 SP 图鉴分组和缺图显示。

- [死谏](https://wiki.biligame.com/sgs/index.php?title=死谏&oldid=64392) 复用手牌区移动前后的数量。在同一批移动中由有手牌变为没有手牌时，田丰可以弃置一名其他存活角色的一张牌。同批失去多张手牌只询问一次。经典栏写的是“一张牌”，按手牌和装备牌处理。选对方的手牌时只给出暗牌位置。没有合法弃牌对象时不询问。
- [随势](https://wiki.biligame.com/sgs/index.php?title=随势&oldid=64393) 是锁定技。其他角色因伤害进入濒死时，检查该次伤害的实际来源和田丰的当前势力。相同则田丰摸一张牌。无来源伤害和失去体力均不满足条件。其他角色死亡时，检查死者和田丰的势力，相同则由田丰私下选择至少一张手牌并一次弃置，允许弃光并引发死谏。没有手牌时不作选择。两项分别结算，即使受到救援而存活，入濒死时的摸牌仍然保留。

官渡活动的随势在同势力角色死亡时失去体力。势田丰的死谏另有每回合两次和背水选项，谋田丰使用执谏、效竭。经典版沿用手牌移动、目标选择和弃牌共用流程，保留上述各版本的独立规则。

[人物资料](../../../src/Characters/tian-feng/card/Content/card-tian-feng.character.json) · [规则](../../../src/Characters/tian-feng/card/Skills/card-tian-feng.rules.json) · [随势的资格判定](../../../src/Characters/tian-feng/card/Runtime/Suishi.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardTianFengChecks.cs)
