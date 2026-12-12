# 公孙度（经典）

依据 [BWIKI 公孙度](https://wiki.biligame.com/sgs/index.php?title=公孙度&oldid=77522) 的经典栏，归入荟萃·异军突起。群，男，4 体力。技能顺序按百科序号，沿用图鉴 SP 分组和缺图显示。

- [震泽](https://wiki.biligame.com/sgs/index.php?title=震泽&oldid=45624) 在自己的弃牌阶段开始时可发动，手牌未超限也能发动。比较各存活角色手牌数与自身当前体力值，分为大于、等于、小于。选定效果时确定整组名单，从自己开始按座次处理。与公孙度关系相同的角色包括本人。若选另一项，关系不同的角色各失去 1 点体力，期间先结算濒死救援，再处理下一人。失去体力不计算为伤害。
- [安辽](https://wiki.biligame.com/sgs/index.php?title=安辽&oldid=45641) 每个出牌阶段以存活群势力角色数作为当前上限。可选自己，手牌和装备区均无牌的角色不能选。公孙度可以选择装备或自己的具体手牌，选择他人手牌时只看到牌位。
- 按“你可以重铸”的执行主体与 [BWIKI 重铸定义](https://wiki.biligame.com/sgs/index.php?title=重铸&oldid=53564)，由公孙度执行重铸并摸牌。被选牌的持有者可以是另一人。共用重铸流程保留原位置，先结算实体牌离开引起的事件，再由执行者摸一张。重铸本身不触发弃置类技能。

[人物资料](../../../src/Characters/gongsun-du/card/Content/card-gongsun-du.character.json) · [技能规则](../../../src/Characters/gongsun-du/card/Skills/card-gongsun-du.rules.json) · [震泽](../../../src/Characters/gongsun-du/card/Runtime/Zhenze.cs) · [安辽](../../../src/Characters/gongsun-du/card/Runtime/Anliao.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardGongSunDuChecks.cs)
