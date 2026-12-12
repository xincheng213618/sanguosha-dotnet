# 骥乐进·移动版

[移动版百科·骥乐进](https://wiki.biligame.com/msgs/index.php?title=骥乐进&oldid=38195)经典栏，袖里乾坤·千里之骥，魏势力、男性、4 体力。`mobile:ji-yue-jin` 与 OL 乐进共用 `character:yue-jin`，使用独立的 `ji` 版本。

## 陷坚和折锐

[陷坚](https://wiki.biligame.com/msgs/index.php?title=陷坚&oldid=37750)要求一张非转化的实体【杀】。以最终指定的唯一目标为准。发动时选择摸弃或放置，选择放置后即使目标闪避，也在此牌结算完毕后询问空栏。

- 摸弃由乐进摸一张。目标的场上牌数取其装备区与判定区之和，至少计一。目标从自己的手牌和装备中选够可弃数量后一次弃置，判定牌只参与计数。
- 放置时由乐进选择空栏。该牌公开保留原牌面，占用实际栏位，不提供装备效果。若目标死亡、没有可用栏位或实体已由【奸雄】等效果收走，放置失效。即使同一实体后来又被弃置，也不能追回。
- 按武将页【折锐】的写法，满足条件就执行，只有【合御】标为锁定技。装备区有“陷坚”的角色以实体、非转化【杀】指定目标时，每次使用触发一次。该角色决定选项，乐进仍是摸牌人和选栏人。角色失去装备区的“陷坚”牌时，每张分别受乐进造成的 1 点伤害。

## 合御

与骥李典共用[在场和同阵营判定](../../../src/Characters/_shared/Runtime/MobileJiAlliance.cs)。身份局中主忠同阵营，反贼互为同阵营。

- 有同阵营的骥张辽时，发动【陷坚】的原【杀】对该目标造成伤害后，乐进可以再执行未选的一项。补选摸弃立即执行，补选放置仍等该牌结算完毕。无伤害不补选。
- 有同阵营的骥李典时，每个实际回合首次有“陷坚”牌离开装备区，乐进摸一张。同批离开多张也只摸一次。

[规则声明](../../../src/Characters/yue-jin/mobile-ji/Skills/mobile-ji-yue-jin.rules.json) · [实体牌与转化](../../../tests/CardGame.Core.Tests/MobileJiYueJinChecks.Materials.cs) · [弃置与放置](../../../tests/CardGame.Core.Tests/MobileJiYueJinChecks.cs) · [失去装备](../../../tests/CardGame.Core.Tests/MobileJiYueJinChecks.Loss.cs) · [补选与重放](../../../tests/CardGame.Core.Tests/MobileJiYueJinChecks.Heyu.cs)
