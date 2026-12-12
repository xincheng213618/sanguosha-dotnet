# 费曜

一将成名 2023，魏势力、男性、4 体力。采用 [BWIKI 费曜修订 71133](https://wiki.biligame.com/sgs/index.php?title=费曜&oldid=71133) 经典版本和[镇锋修订 63428](https://wiki.biligame.com/sgs/index.php?title=镇锋&oldid=63428)。[人物清单](../../../src/Characters/fei-yao/card/Content/card-fei-yao.character.json) 注册八人经典身份将池。本地暂无立绘，图鉴沿用缺图展示。

## 对局口径

- [镇锋](../../../src/Characters/fei-yao/card/Skills/card-fei-yao.rules.json) 检查其他角色在自己回合内的实际用牌。用牌材料已离开手牌，原牌尚未结算。按此时的剩余手牌数与体力值比较。多目标牌只询问一次。响应中实际使用的牌也可触发，单纯打出不触发。跳过询问仍可对本回合后续用牌发动。
- 按使用牌的生效类别和剩余手牌的牌面类别计数。基本牌、锦囊牌、装备牌分开，普通锦囊和延时锦囊同类。选项从零到剩余手牌数，空手时可猜零。确认前只使用公开信息。
- 猜对后连续次数加一，最多摸五张。任何猜错都重置连续次数，未发动则保持。猜错一张时没有后续【杀】，差值按绝对值计算。
- 百科未单列【杀】的距离和次数，沿用指定角色视为使用【杀】的处理。双方均跳过距离和出牌次数检查，不消耗普通【杀】次数，仍检查用牌和目标禁令。先结算奖励摸牌，再处理【杀】，最后继续原牌。原牌是【无懈可击】时仍可继续反无懈。

[触发条件校验](../../../src/Characters/fei-yao/card/Runtime/Zhenfeng.cs) · [实牌和回放测试](../../../tests/CardGame.Core.Tests/FeiYaoZhenfengChecks.cs)
