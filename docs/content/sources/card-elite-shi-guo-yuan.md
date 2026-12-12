# 势国渊·精英测试 I、II、III

[BWIKI 兵势篇武将修改记录，修订 40483](https://wiki.biligame.com/msgs/index.php?title=武将修改相关记录页面（兵势篇）&oldid=40483#势国渊)将测试服与精英测试 I 列在同一行，两者合并登记。三版均为魏势力，男，3 体力，在经典八人身份模式中可选。三版共用[移动版](../../../src/Characters/guo-yuan/mobile-shi/Content/mobile-shi-guo-yuan.character.json)的【清蹈】（`mobile:shi-qingdao`），可从牌堆或弃牌堆中获得所需的牌。[巅峰斗地主版](card-peak-doudizhu-shi-guo-yuan.md)另有自己的【清蹈】。

## 修耕

国渊在回合开始时记录所选角色各自的手牌数。每名被记录的角色进入摸牌阶段时，用当时的手牌数与本人的记录值比较一次。

| 版本 | 至多记录 | 少于记录值 | 等于记录值 | 多于记录值 |
| --- | --- | --- | --- | --- |
| [精英测试 I](../../../src/Characters/guo-yuan/card-elite-i-shi/Content/card-elite-i-shi-guo-yuan.character.json) | 2 人 | 摸至记录值 | 手牌上限加一 | 手牌上限加一 |
| [精英测试 II](../../../src/Characters/guo-yuan/card-elite-ii-shi/Content/card-elite-ii-shi-guo-yuan.character.json) | 3 人 | 摸至记录值 | 手牌上限加一 | 手牌上限加一 |
| [精英测试 III](../../../src/Characters/guo-yuan/card-elite-iii-shi/Content/card-elite-iii-shi-guo-yuan.character.json) | 3 人 | 摸两张牌 | 摸两张牌，手牌上限加一 | 手牌上限加一 |
| 移动版 | 2 人 | 摸两张牌 | 摸两张牌，手牌上限加一 | 手牌上限加一 |

例如，记录值为 4，摸牌阶段开始时只有 1 张手牌。精英测试 I、II 会补摸 3 张，精英测试 III 会摸 2 张。前两版补到 4 张后不会再次比较手牌数。

## 陈赦

其他角色进入濒死状态时，国渊可以依次弃置自己、濒死角色和伤害来源各一张牌。三者均因此弃牌且满足下列条件时，濒死角色将体力回复至上限，国渊失去【陈赦】。

| 版本 | 技能 ID | 弃牌要求 | 救援失败后 |
| --- | --- | --- | --- |
| 精英测试 I | `card:elite-i-shi-chenshe` | 同花色 | 已用掉本局的限定技次数 |
| 精英测试 II、III | `card:elite-ii-shi-chenshe` | 同颜色 | 已用掉本局的限定技次数 |
| 移动版 | `mobile:shi-chenshe` | 同花色 | 以后仍可发动 |

例如，三张牌分别为红桃、方块、红桃。精英测试 II、III 满足同为红色的条件，精英测试 I 与移动版的同花色条件不成立。

修改记录给前三个测试版和「精英测试 IV 版/正式版」的【陈赦】都标注了限定技。[BWIKI 势国渊正文，修订 39500](https://wiki.biligame.com/msgs/index.php?title=势国渊&oldid=39500)未标注限定技，只在救援成功后失去技能。前三个测试版采用修改记录，每局只能发动一次。移动版继续采用武将正文，保留原有的失败后可再次发动规则。

## 登记与立绘

三个历史版本依次登记为 `card:elite-i-shi-guo-yuan`、`card:elite-ii-shi-guo-yuan`、`card:elite-iii-shi-guo-yuan`。各版【修耕】分别使用 `card:elite-i-shi-xiugeng`、`card:elite-ii-shi-xiugeng`、`card:elite-iii-shi-xiugeng`，与【陈赦】一起登记在[移动版势国渊技能包](../../../src/Characters/guo-yuan/mobile-shi/Skills/mobile-shi-guo-yuan.rules.json)。

图鉴「势」组的五个版本共用立绘键 `mobile-shi-guo-yuan`。[本地立绘](../../../src/CardGame.Wpf/Assets/official-mobile-shi-guo-yuan.jpg)的 SHA-256 为 `3801E6311163500480D60A93FA899F454EC99B70C20EAFC1B0D4B16E24F5E7AD`。
