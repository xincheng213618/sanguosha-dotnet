# Card 一将成名界文聘

Card 登记的界文聘为魏势力、5 体力，独立进入八人经典身份将池与「界一将」图鉴。选将键为 `card:anniversary-jie-wen-pin`，沿用图鉴缺图占位。 [BWIKI 界文聘修订 51645](https://wiki.biligame.com/sgs/index.php?title=%E7%95%8C%E6%96%87%E8%81%98&oldid=51645) · [BWIKI 张裕技能池](https://wiki.biligame.com/sgs/%E5%BC%A0%E8%A3%95%E6%8A%80%E8%83%BD%E6%B1%A0)

【镇卫】在【杀】或黑色锦囊牌的唯一目标确定时判定。用牌者、目标和文聘须为三名不同角色，且目标的当前体力不高于文聘。文聘弃置一张牌后，可以摸一张牌并代替原目标，也可以令此牌失效，等本实际回合结束再将该牌的实体材料交还原用牌者。

玩法复用 `protectOtherSoleCardTarget` 的原生改目标和回合末归还流程。此版本同时启用体力相等和用牌者、目标分席的规则选项。
