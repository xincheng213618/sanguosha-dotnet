# 纪灵

按 [BWIKI 纪灵](https://wiki.biligame.com/sgs/index.php?title=纪灵&oldid=77754) 经典栏登记[纪灵](../../../src/Characters/ji-ling/card/Content/card-ji-ling.character.json)，荟萃·代汉涂高，群，男，4 体力。头像保留资源键 `card-ji-ling`，沿用客户端缺图显示。

[双刃](https://wiki.biligame.com/sgs/index.php?title=双刃&oldid=65708) 取经典栏。本版拼点未赢时保留出牌阶段。国战栏的单目标与结束阶段规则未在本版启用。

- [出牌阶段开始时](../../../src/Characters/ji-ling/card/Skills/card-ji-ling.rules.json)，若有合法对手可选，纪灵可以发动一次原生拼点。平点和点数较小均视为没赢。本出牌阶段限制使用普通及属性【杀】，仍可在【决斗】中打出【杀】。
- [拼点获胜后的目标选择](../../../src/Characters/ji-ling/card/Runtime/Shuangren.cs)保留原对手。只选一人时必须是对手，选两人时另一人须与对手当前势力相同，先后顺序任选。按经典栏先指定角色再视为使用的写法和“距离”分类，指定目标时不检查攻击范围，其他用牌与目标限制仍生效。若原对手已不是合法目标，本次不发出【杀】。
- 每组目标只生成一次原生【杀】使用，逐一结算响应，不消耗普通出杀次数。后续使用的【杀】继续按通常距离检查。

[命令、冷恢复与重放检查](../../../tests/CardGame.Core.Tests/CardJiLingChecks.cs)
