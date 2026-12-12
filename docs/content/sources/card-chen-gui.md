# 陈珪（经典）

依据 [BWIKI 陈珪](https://wiki.biligame.com/sgs/index.php?title=陈珪&oldid=79825) 的经典栏，收录于荟萃·天下归心，群，男，3 体力。武将牌按营图、从势的顺序登记，图鉴沿用 SP 分组和缺图显示。

- [营图](https://wiki.biligame.com/sgs/index.php?title=营图&oldid=62205) 每回合限一次。以实际获得手牌的角色为准，排除其本人摸牌阶段的得牌。一次摸多张牌只提供一次机会，经处理区返回原持有者手牌的牌不计入得牌。按当前存活座次判断上家和下家，发动时确定另一侧接收者。只剩两人时两侧都是对方。
- 陈珪从得牌者的手牌或装备里选一张取得，手牌按暗位选择。等获得牌的结算结束，再从自己的手牌或装备里选一张交给接收者。交付完毕后，以该实体当时的位置和可用性为准。若是接收者手中可以使用的装备牌，由接收者正常使用。普通手牌保持私密。
- [从势](https://wiki.biligame.com/sgs/index.php?title=从势&oldid=79824) 在任意角色使用装备牌结算结束后，按场上存活角色的实际装备区牌数比较。使用者并列最多时也触发。从营图发起的装备使用走同一条用牌流程。单纯把一张牌移入装备区不会触发。

[人物清单](../../../src/Characters/chen-gui/card/Content/card-chen-gui.character.json) · [技能声明](../../../src/Characters/chen-gui/card/Skills/card-chen-gui.rules.json) · [邻座及装备判断](../../../src/Characters/chen-gui/card/Runtime/Yingtu.cs) · [得牌窗口](../../../src/CardGame.Core/Runtime/Rules/CardsMovedWindowRuntime.cs) · [命令与重放](../../../tests/CardGame.Core.Tests/CardChenGuiChecks.cs)
