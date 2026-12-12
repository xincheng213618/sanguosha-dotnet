# 骥李典·移动版

[移动版百科·骥李典](https://wiki.biligame.com/msgs/index.php?title=骥李典&oldid=38196)经典栏，袖里乾坤·千里之骥，魏势力、男性、3 体力。`mobile:ji-li-dian` 与普通及界李典共用 `character:li-dian`，使用独立的 `ji` 版本。百科的【合御】引用写作“概公”，技能标题与本页技能栏写作“慨公”，项目统一显示【慨公】。

## 断津

按[技能页](https://wiki.biligame.com/msgs/index.php?title=断津&oldid=37271)，李典使用的基本牌结算完毕后，可从本回合已使用过牌的另一名存活角色处弃置一张手牌或装备。以基本牌完成时的实际回合记录判定，包括使用【闪】响应，仅在【决斗】中打出【杀】不计。暗手牌按位置盲选。

## 慨公

按武将页的现行技能栏，造成和受到伤害共用每回合一次的次数。伤害双方中选定一人，再从该角色手牌中选择一或两张。选别人的牌时只见位置，公开所选手牌后与牌堆底等量交换。手牌按选择顺序从最底向上排列，交换的牌合计至少三种花色时，李典可立即使用其中一张。

项目采用以下结算口径。

- 交换受当前牌堆可供交换的实体数量限制。展示后若所选手牌离开原区域，不补选其他实体。交换本身不算摸牌或交给。
- 花色按本次交换涉及的实体牌计算。可用范围包括置于底部的原手牌和进入手中的原底牌，离开本次交换落点的牌失去资格。只使用其中一张原牌，保留正常目标与距离限制，不受使用次数限制且不计次数。

## 合御

[合御](https://wiki.biligame.com/msgs/index.php?title=合御&oldid=35345)通过[共享阵营判定](../../../src/Characters/_shared/Runtime/MobileJiAlliance.cs)识别另一名在场的指定骥将。经典身份局按主忠、反贼分别组队，内奸独立。普通同名武将或仅势力相同不满足条件。

- 同阵营骥乐进在场时，等【断津】的弃牌结算完成后，获得仍在本次弃牌记录上的原牌。若已被其他效果取走，不追回。
- 同阵营骥张辽在场时，仅【慨公】获准使用的这一张牌不能被响应。

[技能规则](../../../src/Characters/li-dian/mobile-ji/Skills/mobile-ji-li-dian.rules.json) · [断津用例](../../../tests/CardGame.Core.Tests/MobileJiLiDianChecks.Duanjin.cs) · [交换和额外用牌](../../../tests/CardGame.Core.Tests/MobileJiLiDianChecks.cs) · [合御阵营与响应](../../../tests/CardGame.Core.Tests/MobileJiLiDianChecks.Alliance.cs)
