# 吴班

一将成名「荟萃·匡鼎炎汉」，蜀势力、男性、4 体力，收录于八人经典身份将池。采用 [BWIKI 吴班修订 77591](https://wiki.biligame.com/sgs/index.php?title=吴班&oldid=77591) 的经典版和 [诱战修订 63533](https://wiki.biligame.com/sgs/index.php?title=诱战&oldid=63533) 的现版锁定技。[人物清单](../../../src/Characters/wu-ban/card/Content/card-wu-ban.character.json) 使用 `card:wu-ban` 和 `card:youzhan`。仓库暂无本地立绘，图鉴按缺图处理。

## 对局口径

- 在吴班的实际回合内，其他角色从手牌或装备区失去牌时，按同一批移动中每名失牌者各一次计算。一次交出一张手牌和一张装备只算一次，用两张手牌响应一张牌也只算一次。处理区里的牌结算完再进入弃牌堆不重复计数。
- [诱战配置](../../../src/Characters/wu-ban/card/Skills/card-wu-ban.rules.json) 使吴班每次摸一张。这次实际摸到的牌在本回合免计手牌上限。每名失牌者独立累加本回合的下一次受伤加值，按每次失牌加一点处理。伤害被防止时保留加值，实际受到伤害后消耗本次已计入的加值。
- [结束阶段补偿](../../../src/Characters/wu-ban/card/Runtime/Youzhan.cs) 按入窗时的记录计算。仍存活、失去过牌且本回合没受过伤害的其他角色，按各自失牌次数摸至多三张。受伤后回复体力仍算受过伤害。按座次依次结算每人的摸牌和后续触发。
