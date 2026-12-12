# 卞喜

一将成名「荟萃·千里单骑」，魏势力、男性、4 体力。采用 [BWIKI 卞喜修订 77563](https://wiki.biligame.com/sgs/index.php?title=卞喜&oldid=77563) 的经典版本和 [钝袭修订 63417](https://wiki.biligame.com/sgs/index.php?title=钝袭&oldid=63417) 的现版。[人物清单](../../../src/Characters/bian-xi/card/Content/card-bian-xi.character.json) 注册八人经典身份将池。本地暂无立绘，图鉴沿用缺图展示。

## 对局口径

- [发放标记](../../../src/Characters/bian-xi/card/Skills/card-bian-xi.rules.json) 在伤害牌确定目标后、牌的效果发生前进行。只能选一名其他目标。即使指定多人也仅询问一次，无需实际造成伤害。
- [消耗标记](../../../src/Characters/bian-xi/card/Runtime/Dunxi.cs) 由持有者的实际用牌触发。按持有者记录“钝”，卞喜阵亡后已给出的标记仍保留。装备、打出响应以及指定多个主目标的牌不消耗标记。
- 每次消耗一个“钝”。从包括原目标在内的合法角色中随机选一名。借刀杀人按持刀者确定主目标，保留原定的【杀】的目标。更换顺手牵羊或过河拆桥的目标后，重新在新目标处选牌。
- 保留原目标时，失去体力的是使用者。仅当使用者正处于自己的出牌阶段时，才结束该阶段。先处理失去体力和可能的濒死，再继续原牌，余下的“钝”保留。无中生有等只能指定自己的牌也会消耗标记。
