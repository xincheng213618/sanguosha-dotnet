# 马腾（经典）

按 [三国杀 BWIKI 武将资料](https://wiki.biligame.com/sgs/马腾)（修订 77779）登记荟萃·异军突起，群，男，4 体力。选将与图鉴按一个版本登记，SP 分组，缺少本地立绘时使用客户端默认显示。

- [马术](https://wiki.biligame.com/sgs/马术/马腾)（修订 64410）沿用 `classic:mashu` 的距离修正。只减少马腾到他人的距离。
- [雄异](https://wiki.biligame.com/sgs/雄异)（修订 64405）采用经典栏。出牌阶段限定，指定另一名存活角色。马腾与对方依次摸三张，分别等待得牌结算。此时若马腾的体力值严格低于所有其他存活角色，回复 1 点体力。
- “此后”按完成一次发动后生效处理。马腾本人成功脱离濒死时，已消耗的限定次数复原，移除回复体力的效果。以后用过再获救仍可复原次数。首次发动前获救不影响回复效果。濒死死亡、其他角色获救均不会复原。
- [清单](../../../src/Characters/ma-teng/card/Content/card-ma-teng.character.json) · [发动与回复条件](../../../src/Characters/ma-teng/card/Skills/card-ma-teng.rules.json) · [脱离濒死](../../../src/Characters/ma-teng/card/Runtime/Xiongyi.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardMaTengChecks.cs)
