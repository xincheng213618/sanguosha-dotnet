# Card 势陈到·测试版

按 [BWIKI 兵势篇修改记录的势陈到「测试版」](https://wiki.biligame.com/msgs/%E6%AD%A6%E5%B0%86%E4%BF%AE%E6%94%B9%E7%9B%B8%E5%85%B3%E8%AE%B0%E5%BD%95%E9%A1%B5%E9%9D%A2%EF%BC%88%E5%85%B5%E5%8A%BF%E7%AF%87%EF%BC%89#%E5%8A%BF%E9%99%88%E5%88%B0)（修订 40483），将 `card:test-shi-chen-dao` 加入八人经典身份将池。蜀势力，4 体力，沿用已有势陈到立绘。爆料版清空「毅」前可视为使用多张【杀】，测试版已移除此效果。

- 【往烈】复用 `mobile:shi-wanglie`。出牌阶段开始时可选定一张手牌，本阶段使用它无距离限制且无法响应。结算结束后，本阶段不能再对其他角色使用牌。
- 【弘毅】登记为 `card:test-shi-hongyi`。开局获得 2 枚「毅」，上限 4 枚。每造成或受到 1 点伤害获得 1 枚，对自己造成伤害时每点只计一次。准备阶段在摸牌与清空「毅」中任选一项，结束阶段执行余下的一项。摸牌数在准备阶段选择时确定，清空则移去执行时的全部「毅」。

[移动版武将条目](https://wiki.biligame.com/msgs/%E5%8A%BF%E9%99%88%E5%88%B0)（修订 35026）记载的正式版与测试版初始数量和上限相同，一次 2 点伤害只增加 1 枚。测试版与[海外服版](card-overseas-shi-chen-dao.md)共用按点数结算的触发配置，海外服版开局为 4 枚，上限 5 枚。

[武将资料](../../../src/Characters/chen-dao/card-test-shi/Content/card-test-shi-chen-dao.character.json) · [同包规则](../../../src/Characters/chen-dao/card-overseas-shi/Skills/card-overseas-shi-chen-dao.rules.json) · [实战回归](../../../tests/CardGame.Core.Tests/CardOverseasShiChenDaoChecks.cs)

复用本地势陈到立绘 `official-mobile-shi-chen-dao.jpg`，SHA-256 为 `37DD22B64647EBD29E70A0044B29C2C89167C5F164C0FBDB6EA7B4144E1FE6E0`。
