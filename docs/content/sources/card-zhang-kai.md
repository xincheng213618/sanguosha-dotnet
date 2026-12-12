# 张闿（经典）

按 [BWIKI 张闿](https://wiki.biligame.com/sgs/index.php?title=张闿&oldid=77704) 的经典栏收录于荟萃·太平甲子，群，男，4 体力。图鉴沿用 SP 分组，未引入外部立绘。

- [相鼠](https://wiki.biligame.com/sgs/index.php?title=相鼠&oldid=61593) 只在其他角色的实际出牌阶段开始时询问，并要求该角色手牌数不小于其体力值。张闿选择 0 到 5 的整数，再决定是否弃一张手牌保密。免费声明写入公共日志，保密声明只由张闿本人选择，其他玩家可见实际弃牌。
- 声明与当次出牌阶段绑定。插入的出牌阶段有独立的声明。已签发的声明在失去技能来源后仍会结算。张闿或其预测的角色死亡时取消这次声明。
- 在对应出牌阶段结束时，对手牌数与声明数字取绝对差。相差至多 1 时，张闿从该角色的手牌和装备牌中获得一张。若数字相同，获得牌的移动结算完成后再造成 1 点伤害。两项均采用取得牌之前的手牌数。猜中 0 且无牌可获得时，伤害仍会结算。

[人物资料](../../../src/Characters/zhang-kai/card/Content/card-zhang-kai.character.json) · [规则](../../../src/Characters/zhang-kai/card/Skills/card-zhang-kai.rules.json) · [声明与结算](../../../src/Characters/zhang-kai/card/Runtime/Xiangshu.cs) · [命令检查](../../../tests/CardGame.Core.Tests/CardZhangKaiChecks.cs)
