# 势王昶·精英测试 I

[BWIKI 兵势篇武将修改记录，修订 40483](https://wiki.biligame.com/msgs/index.php?title=武将修改相关记录页面（兵势篇）&oldid=40483#势王昶)在「势王昶」表中将测试服与精英测试 I 列为同一版本。两者合并为[势王昶·精英测试 I](../../../src/Characters/wang-chang/card-elite-i-shi/Content/card-elite-i-shi-wang-chang.character.json)（`card:elite-i-shi-wang-chang`），魏势力，男，3 体力。精英测试 II 与正式版由[移动版势王昶](../../../src/Characters/wang-chang/mobile-shi/Content/mobile-shi-wang-chang.character.json)收录。

## 开济

精英测试 I 与移动版共用 `mobile:shi-kaiji`。准备阶段，王昶可以选择至多 X 名角色各摸一张牌。X 为曾进入濒死状态且仍存活的人数，至少为 1。只要有人因此获得非基本牌，王昶就额外摸一张牌。[精英测试 III](card-elite-iii-shi-wang-chang.md)允许 X 为零，并将额外摸牌的条件改为获得方块牌。

## 慑叛

精英测试 I 的 `card:elite-i-shi-shepan` 在王昶成为其他角色使用的基本牌或普通锦囊牌的目标后触发。每回合限发动一次，每轮对每种牌名也限发动一次。普通【杀】和各种属性【杀】共用一个牌名次数。额外回合会刷新回合次数，同一轮内的牌名次数保留。

王昶可以摸一张牌，或将使用者手牌区、装备区或判定区的一张牌放到牌堆顶。完成所选操作后再比较双方的手牌数。若手牌数相同，原来的牌对王昶无效。移动版和精英测试 III 的【慑叛】只针对伤害牌，且只能将使用者的一张手牌放到牌堆顶。

例如，对方对王昶和另一名角色使用【铁索连环】后，双方各剩两张手牌。此时王昶可以把对方的一件装备放到牌堆顶。两人手牌数仍然相同，【铁索连环】对王昶无效，另一名角色照常结算。

精英测试 I 与移动版的规则均在[势王昶技能包](../../../src/Characters/wang-chang/mobile-shi/Skills/mobile-shi-wang-chang.rules.json)中。图鉴「势」组的三个版本共用立绘键 `mobile-shi-wang-chang`，[本地立绘](../../../src/CardGame.Wpf/Assets/wiki-mobile-shi-wang-chang.png)的 SHA-256 为 `778C18CD6697FA3653B9E1A750B3B8A784AB695B7E36127550A9EDC6F30D0A97`。
