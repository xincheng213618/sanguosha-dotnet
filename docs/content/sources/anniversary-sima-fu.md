# 司马孚·一将成名

按[一将成名百科司马孚，修订 77570](https://wiki.biligame.com/sgs/index.php?title=司马孚&oldid=77570)的经典身份栏，魏势力，男性，3 体力，称号「仁孝忠德」。百科列入一将成名 2023，[萌娘百科同一技能组合](https://moegirl.uk/index.php?title=三国杀:司马孚&variant=zh-sg)收在十周年 SP 2024 版。图鉴沿用这批武将的 SP 分组。未引入外部立绘或语音。

登记 `anniversary:sima-fu`，和[移动版司马孚](card-sima-fu-panxiang.md)的 `card:sima-fu` 同属 `character:sima-fu`。两个版本分别提供【备预】【督持】和【蹒襄】【臣节】，不改变已有武将的 ID 或技能。

## 备预

[备预，修订 67797](https://wiki.biligame.com/sgs/index.php?title=备预&oldid=67797)按实际出牌阶段限一次。先按体力上限与当前手牌数之差摸牌。达到或超过上限时仍可发动，直接进入后半段。

摸牌及其触发结算完毕后，在现有手牌中选择一种花色。该花色的全部手牌同时暗置于牌堆底。选花色和排序仅本人可见。百科未指定多张牌的相对顺序，沿用牌堆底先选先摸的约定，允许本人逐张决定或将余牌按当前手牌顺序放置。最后一张自动补齐。直到确认完整顺序才移动。

## 督持

[督持，修订 67798](https://wiki.biligame.com/sgs/index.php?title=督持&oldid=67798)每回合限一次。其他角色使用牌指定司马孚为目标后可以发动。跳过不消耗次数。先从牌堆底摸一张，再展示此时的全部手牌。展示的牌均为同一颜色时，该牌仅对司马孚无效。红桃与方块均为红色，单张手牌也满足条件。展示后若有不同颜色，原牌继续结算，次数照常消耗。

[规则配置](../../../src/Characters/sima-fu/anniversary/Skills/anniversary-sima-fu.rules.json) · [私下排序与移动](../../../src/Characters/sima-fu/anniversary/Runtime/Beiyu.cs) · [实战和重放检查](../../../tests/CardGame.Core.Tests/AnniversarySimaFuChecks.cs)
