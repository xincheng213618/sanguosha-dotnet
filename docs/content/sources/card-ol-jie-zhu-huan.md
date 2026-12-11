# Card 界朱桓（OL）

界朱桓为吴势力、4 体力、男性，作为独立武将进入八人经典身份将池，图鉴使用默认占位图。采用萌娘百科修订 8713374 的「OL 界限突破 2026」栏目，人物编号为 JX.WU 034。武将 ID 为 `card:ol-jie-zhu-huan`，技能 ID 为 `card:ol-jie-fenli` 与 `card:ol-jie-pingkou`。 [萌娘百科武将条目](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9C%B1%E6%A1%93#OL%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42026)

- 【奋励】临近摸牌、出牌、弃牌阶段时，分别比较本人手牌数、当前体力值、装备区牌数与场上存活角色。并列最大可以发动，各阶段独立选择是否跳过。各角色的装备区均为空时，装备数为 0 也符合条件。 [萌娘百科 OL 奋励](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9C%B1%E6%A1%93#OL%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42026)
- 【平寇】在本人结束阶段询问，按本回合已实际跳过的阶段数量确定上限。发动时至少选一名其他角色，各造成 1 点普通伤害。伤害及其后续处理全部完成后，仍在场的发动者可选择一项合并的后续效果，先摸两张牌，再执行本回合跳过的一个阶段。后续机会来自本次技能结算，伤害被防止也可以继续。 [萌娘百科 OL 平寇](https://zh.moegirl.org.cn/%E4%B8%89%E5%9B%BD%E6%9D%80:%E6%9C%B1%E6%A1%93#OL%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42026)

可补行范围由当前回合的实际跳过记录确定。仓库现有阶段入口会记下判定、摸牌、出牌和弃牌的跳过，记录包含原回合和阶段角色。其他技能、延时锦囊造成的跳过同样要按该记录判断。阶段遭替换或额外阶段再次被跳过时，原生入口以各自的实际记录为准。补行的阶段按原生规则结算，完成后从原结束阶段的进度继续。 [实际阶段记录](../../../src/CardGame.Core/Runtime/Rules/ActualDiscardRecoveryPhaseRuntime.cs) · [常规回合入口](../../../src/CardGame.Core/EngineOwners/CoreActualTurnsRuntime.Main.cs) · [阶段续接](../../../src/CardGame.Core/Runtime/Rules/ProgramPhaseSchedulingRuntime.cs)

OL BWIKI 武将页修订 34714 标为测试版本，奋励与上述栏目的阶段和装备资格相同。测试版【平寇】在回合结束时按每名实际造成伤害的目标摸一张，技能页修订 34673 也记录这一写法。Card 采用萌娘百科标注为已上线的 OL 栏目，按其结束阶段、摸两张和补行阶段的顺序结算。 [OL BWIKI 测试武将](https://wiki.biligame.com/sgsol/%E7%95%8C%E6%9C%B1%E6%A1%93) · [OL BWIKI 测试平寇](https://wiki.biligame.com/sgsol/%E5%B9%B3%E5%AF%87/%E7%95%8C%E6%9C%B1%E6%A1%93)
