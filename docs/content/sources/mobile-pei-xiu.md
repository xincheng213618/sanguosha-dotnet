# 裴秀·移动版

采用[移动版百科经典身份，修订 33910](https://wiki.biligame.com/msgs/index.php?title=裴秀&oldid=33910)。男性，3 体力，称号「晋图开秘」。百科标注“群（晋）”，经典身份将池按群势力登记，图鉴使用 `mobile:pei-xiu`。未引入外部立绘或语音。

[OL 百科裴秀](https://wiki.biligame.com/sgsol/index.php?title=裴秀&oldid=34464)收录的是【茂著】【尽览】【采风】，与本版本分开统计。移动版的两项技能不替代地图规则。

## 行图

按[行图，修订 29424](https://wiki.biligame.com/msgs/index.php?title=行图&oldid=29424)的经典栏。每回合限摸两张的旧限制已划去。锁定技比较本人连续两次实际使用牌的有效点数，同点数同时符合两条。

- 本张整除上张时，使用牌时摸一张。沿用界沮授的[实际用牌顺序](../skill-composition/contracts/USE_RESOLUTION.md#actual-use-and-phase-history)，跨阶段、跨回合。响应【杀】而使用的【闪】和使用【无懈可击】算用牌，为【决斗】打出的【杀】不算。没有上张，或任一张没有正点数时均不满足。无点数的使用仍占据紧邻位置。
- 本张为上张的倍数时，只免去本次用牌的次数限制和扣次，仍检查距离、合法目标和使用禁令。【酒】的既有效果不能叠加。对转化牌按有效牌面判断，经典规则下的丈八双牌按合成点数判断。

## 爵制

按[爵制，修订 29425](https://wiki.biligame.com/msgs/index.php?title=爵制&oldid=29425)的经典栏。出牌阶段不限次，可从手牌和装备区合选至少两张。支付前固定这些牌的点数总和对 13 的余数，零按 13 处理。整组弃牌及相关失牌触发结算后，从此时的牌堆中随机获得一张点数匹配的牌。没有匹配时结束，不洗牌，也不从弃牌堆补取。

[行图规则与响应测试](../../../tests/CardGame.Core.Tests/MobilePeiXiuChecks.Xingtu.cs)和[爵制、随机取牌与全 AI 测试](../../../tests/CardGame.Core.Tests/MobilePeiXiuChecks.cs)使用真实选牌和用牌命令，覆盖冷恢复和命令重放。
