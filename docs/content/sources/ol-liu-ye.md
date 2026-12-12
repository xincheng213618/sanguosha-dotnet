# 刘晔·OL

[OL 百科刘晔，修订 34240](https://wiki.biligame.com/sgsol/index.php?title=刘晔&oldid=34240)的经典身份版本。魏势力，男性，3 体力，称号「算谋励樑」。登记为 `ol:liu-ye`，使用已有的图鉴占位方式。未引入外部立绘或语音。

## 平垣

按[平垣，修订 34180](https://wiki.biligame.com/sgsol/index.php?title=平垣&oldid=34180)，游戏开始时和本人的实际回合开始时分别询问。跳过开局不影响首回合。

- 只查本人装备区。没有车且武器栏可用时，生成一张车并按正常置入流程顶替原武器。等待装备移动的触发处理完毕，再摸一张。
- 有车时，可将原车移到其他角色可用的空武器栏，或按通常的距离和用牌限制，视为使用一张无实体【杀】。两项均不摸牌。选择期间保留原车的实体及入区记录。
- 若上一辆车仍在他人装备区，本人下次无车时可另置一辆。百科依据为本人装备区的检查条件，未设全场唯一限制。

## 霹雳车

[OL 霹雳车，修订 34181](https://wiki.biligame.com/sgsol/index.php?title=霹雳车&oldid=34181)为方块 9，攻击范围 9。装备者对其他角色造成伤害后，可以弃置受伤者手牌区、装备区或判定区的一张牌。看不到的手牌只提供匿名位置。直接在装备区之间移动会转交技能，进入其他区域时销毁。弃置和重铸保留原支付原因。

[官渡活动刘晔](../../../src/CardGame.Content.Standard/StandardGuanduActivityPackage.cs)使用【破橹】【筹略】。该版本的车在离开原装备区时销毁，伤害后的效果限防具和防御坐骑。两种车分别登记，沿用同一套装备放置、武器范围和移动规则。

## 料意

按[料意，修订 34172](https://wiki.biligame.com/sgsol/index.php?title=料意&oldid=34172)，从本回合已经确定目标的用牌中找当前回合角色首次以刘晔为目标的一次，包括刘晔自己回合的自用牌。跳过后，同一回合不重复询问。选择摸一张或让牌仅对自己无效后，本局不能再对该使用者发动。其他使用者各自独立。

对应[规则配置](../../../src/Characters/liu-ye/ol/Skills/ol-liu-ye.rules.json)、[装备及重放检查](../../../tests/CardGame.Core.Tests/OlLiuYeChecks.cs)和[料意检查](../../../tests/CardGame.Core.Tests/OlLiuYeChecks.Liaoyi.cs)。
