# 星王朗·移动版

[移动版百科的星王朗条目](https://wiki.biligame.com/msgs/index.php?title=星王朗&oldid=41030)将其列入将星独具，群势力、男性、4 体力。按经典身份现行版本收录。使用 `character:wang-lang` 的独立版本 `mobile:star-wang-lang`，保留 [OL 王朗](../../../src/Characters/wang-lang/ol/Content/ol-wang-lang.character.json)。

## 负隅

[技能页](https://wiki.biligame.com/msgs/index.php?title=负隅&oldid=39412)分别限制用牌者和目标两个方向。每回合各可发动一次，放弃不消耗机会。只计基本牌和普通锦囊牌，确认唯一目标时检查双方的拼点资格。

王朗发起拼点。用牌者拼赢时，原牌的效果多结算一次，用牌记录、实体牌和使用次数仍只有一份。用牌者输了或平局，此牌无效。比较两次拼点时，采用王朗本人的结果，首次不摸牌。

## 瞻势

[技能页](https://wiki.biligame.com/msgs/index.php?title=瞻势&oldid=39414)现行版每选中一名胜者摸三张牌，历史爆料版为两张。所有人确定拼点牌后、亮牌前，王朗先选人再弃牌。王朗可以选择自己或其他参与者，每选一人弃一张可弃置的手牌或装备，已用于拼点的牌不可再付。【审断】取出的牌和【天辩】选定的牌堆顶牌会保留到亮牌。若【斗誉】交换了双方的牌，以交换后的胜负计算摸牌数。

## 百科未细分的情况

- 【负隅】连续两次结果按胜、负、平三种分别比较。两个方向和不同回合共用上一次结果，其他拼点不改写这项记录。
- 【借刀杀人】以持有武器者为目标。其受命使用的【杀】另按实际使用者和目标判断。
- 【瞻势】按拼赢的不同角色计数。多人拼点中同一人赢多场只计一次，平局双方都不算赢。

[技能配置](../../../src/Characters/wang-lang/mobile-star/Skills/mobile-star-wang-lang.rules.json) · [负隅对局](../../../tests/CardGame.Core.Tests/MobileStarWangLangChecks.cs) · [瞻势对局](../../../tests/CardGame.Core.Tests/MobileStarWangLangChecks.Zhanshi.cs)
