# 界曹植·一将成名

[BWIKI 界曹植](https://wiki.biligame.com/sgs/界曹植) 的「一将成名 2011」界限突破栏与 [BWIKI 酒诗](https://wiki.biligame.com/sgs/酒诗) 的「界限」栏记录了本版。魏势力，男，3 体力。项目将其登记为 [`card:anniversary-jie-cao-zhi`](../../../src/Characters/cao-zhi/card-anniversary-jie/Content/card-anniversary-jie-cao-zhi.character.json)，保留 OL 和移动版各自的玩法。

- 【落英】直接使用 `classic:luoying`。其他角色因判定或弃置失去的梅花牌进入弃牌堆时，曹植可以获得该牌。
- 【酒诗】从[经典曹植的同包声明](../../../src/Characters/cao-zhi/classic/Skills/classic-cao-zhi.rules.json)复用翻面用酒、自救和受伤后翻回的操作。只有受到该次伤害时和结算后都背面朝上，才可以翻回。正面受伤后因濒死自救而翻面，不能借同一次伤害翻回。
- 每次曹植用【酒】结算完毕，出牌阶段用【杀】的上限增加一次。实体酒、视为使用的酒和濒死自救的酒共用这条规则。回合外授予的次数保留到曹植本人的实际回合结束，可以和本回合的额度累加。自救酒只增加次数，不给下一张【杀】加伤。

[结算与时机](../../../src/Characters/cao-zhi/card-anniversary-jie/Runtime/AnniversaryJieJiushi.cs) · [实战回归](../../../tests/CardGame.Core.Tests/AnniversaryJieCaoZhiChecks.cs)

复用本地界曹植立绘 `official-boundary-cao-zhi.png`，SHA-256 为 `CD93AB4634BB93F12E2647FE17620B0B96B12EB5D94B0DCE1352161B7ADAD02F`。
