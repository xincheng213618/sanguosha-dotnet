# 张嫙（经典）

[BWIKI 张嫙](https://wiki.biligame.com/sgs/张嫙) 收录于荟萃·才子佳人。按经典栏登记为吴势力、女、4 体力。人物数据对应本地 BWIKI 修订 79305。

- [同礼](https://wiki.biligame.com/sgs/同礼)（修订 80101）在自己的出牌阶段，按本次实际使用牌的序号与指定目标后剩余手牌的有效花色数比较。无花色不计，序号与花色数相等时按整张牌询问一次。选择发动后，额外执行的次数固定为当时的花色数。
- 按张嫙页的补充说明，每次额外执行前都需要完整的原目标。距离变化不影响额外执行，原目标变化或失去合法性则终止这次和后续次数。引擎使用原牌的额外效果流程，保留原花色和正常的响应窗口，不重复收取用牌材料或次数，也不再触发同礼。当前覆盖基本牌、普通锦囊的目标效果，装备及延时锦囊不重复放置实体。百科注释所说的额外虚拟使用在这里不单独登记为新的用牌动作。
- [奢葬](https://wiki.biligame.com/sgs/奢葬)（修订 53748）在张嫙本人进入濒死时，或其他角色在张嫙的回合内进入濒死时询问，两种情况共用每轮一次的额度。采用张嫙人物页注明的顺序，从牌堆底取第一张尚未取得过其花色的牌。每次获得结算完毕，再从当时的牌堆底寻找下一种花色。跳过的牌保持原顺序，缺少的花色不补。取得的牌可用于随后进行的濒死求救。

[资料](../../../src/Characters/zhang-xuan/card/Content/card-zhang-xuan.character.json) · [规则](../../../src/Characters/zhang-xuan/card/Skills/card-zhang-xuan.rules.json) · [同礼](../../../src/Characters/zhang-xuan/card/Runtime/Tongli.cs) · [奢葬](../../../src/Characters/zhang-xuan/card/Runtime/Shezang.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardZhangXuanChecks.cs)
