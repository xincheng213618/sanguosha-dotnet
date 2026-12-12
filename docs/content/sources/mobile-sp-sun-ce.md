# SP 孙策·移动版

[移动版百科·SP 孙策](https://wiki.biligame.com/msgs/index.php?title=SP孙策&oldid=41005)的经典栏列为群势力、男性、4 体力。采用[连讨](https://wiki.biligame.com/msgs/index.php?title=连讨&oldid=40951)。身份模式将池新增 `mobile:sp-sun-ce`，与普通移动版孙策共用 `character:sun-ce`，版本标识为 `sp`。百科标注为比赛将池专属，本项目依清单放入经典身份将池。

## 连讨

出牌阶段开始时可选定一名其他角色。目标先选颜色，孙策再公开所有手牌。按展示时的手牌顺序依次将选中颜色的每张牌当作【决斗】使用，每张牌都可单独响应。展示后新获得的牌以及离手再回来的牌均不参与。逐张核对使用限制，无法使用的材料略过。

- 任一方进入濒死就停止追加【决斗】，救回也不继续。未使用的牌留在原处。
- 按这些【决斗】中孙策对所选目标造成的实际伤害点数摸牌。目标未因此受伤时摸一张牌，本回合手牌上限增加一，且不能使用【杀】。孙策自己受到的伤害不计入奖励。
- [身份技能](../../../src/Characters/sun-ce/mobile-sp/Skills/mobile-sp-sun-ce.rules.json)与[无双技能 3301](../../../src/Activities/Wushuang/Skills/wushuang-skills-b.rules.json)通过同一个 `resolveWushuangLiantao` 操作执行。选色和逐张发起决斗、判定伤害及濒死、回合内限制都共用原有结算入口。

[连续决斗、展示与回合限制](../../../tests/CardGame.Core.Tests/MobileSpSunCeChecks.cs) · [双方濒死及救援](../../../tests/CardGame.Core.Tests/MobileSpSunCeChecks.Dying.cs)
