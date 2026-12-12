# 界诸葛瞻

依据[萌娘百科「诸葛瞻」的界限突破 2026 栏](https://zh.moegirl.org.cn/三国杀:诸葛瞻#界限突破2026)（核对时修订号 8805443），登记《雁翎耀光·雷寂》实体版 [`card:jie-zhuge-zhan`](../../../src/Characters/zhuge-zhan/card-jie/Content/card-jie-zhuge-zhan.character.json)。编号 JX.SHU 068，蜀，男，3 体力。[移动版 BWIKI 的爆料版](https://wiki.biligame.com/msgs/index.php?title=界诸葛瞻&oldid=40999)为 4 体力，准备阶段自选摸牌数，本次未收录。

- 【罪论】准备阶段可摸三张。即使放弃摸牌，结束阶段也要结算。沿用[经典版的三项判定](../../../src/CardGame.Core/EngineOwners/CoreGameEngineQuotaTopProgramsRuntime.QuotaTopPrograms.cs)，检查本回合是否造成过伤害、是否没有弃置过牌，以及此时手牌数是否为存活角色中最少，并列也算。放回牌前一次确定缺几项。
- 每缺一项放回一张手牌，不足时放回全部。由持有者私下选择顺序，先选的在最上方，一批暗置。若三项均缺，持有者选一名其他角色，自己先失去一点体力，待濒死等后续结算完毕，若对局仍在继续且所选角色仍存活，该角色再失去一点体力。
- 【父荫】每次被【杀】或【决斗】指定后都比较手牌数。若使用者的手牌不少于诸葛瞻，该牌对诸葛瞻无效。受伤时这层保护仍然生效。
- 百科注明本产品未指定衍生技版本。按词条列出的版本，未受伤时直接取得[界卧龙诸葛亮的【火计】【看破】](../../../src/Characters/zhuge-liang/boundary-mobile/Skills/boundary-wolong-zhuge-liang-mobile.rules.json)，可将手牌或装备区里的红牌转为【火攻】，黑牌转为【无懈可击】。

[技能规则](../../../src/Characters/zhuge-zhan/card-jie/Skills/card-jie-zhuge-zhan.rules.json) · [手牌置顶及失去体力](../../../src/Characters/zhuge-zhan/card-jie/Runtime/ReturnHandForUnmetQuota.cs) · [命令回归](../../../tests/CardGame.Core.Tests/JieZhugeZhanChecks.cs)
