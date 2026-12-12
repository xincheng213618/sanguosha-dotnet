# 步骘·小程序

[萌娘百科“步骘”2026 年 7 月版](https://zh.moegirl.org.cn/三国杀:步骘#2026年7月版)（修订 8742452）将这组规则列作十周年小程序曾使用的版本，编号 XH.WU 044，吴，男，3 体力。BWIKI 的两条技能把相同描述列在界限栏，[步骘人物条目](https://wiki.biligame.com/sgs/index.php?title=步骘&oldid=78805)未明确另有一张对应的界将。因此只收录[步骘·小程序](../../../src/Characters/bu-zhi/card-mini/Content/card-mini-bu-zhi.character.json)，图鉴复用已有步骘头像。

- [弘德](https://wiki.biligame.com/sgs/index.php?title=弘德&oldid=78793) 采用一次得牌或失牌至少两张时，可令一名角色摸一张的规则。小程序版可以选择自己，OL 版限其他角色。两者共用原生摸牌、移动批次判定和私有选择。
- [定叛](https://wiki.biligame.com/sgs/index.php?title=定叛&oldid=78794) 的出牌阶段上限取当前存活角色数，最多 5 次。OL 版仍按存活反贼数。两者均可选有装备的自己。目标摸牌后选由步骘弃置其一张装备，或将装备全部收回手中并受到步骘造成的 1 点伤害。合法动作与界面显示共用同一额度查询。原技能帧保留目标、实际摸牌结果与装备移动回执，后续选择和伤害结算可在恢复对局后继续。

[规则声明](../../../src/Characters/bu-zhi/card-mini/Skills/card-mini-bu-zhi.rules.json) · [版本差异](../../../src/Characters/bu-zhi/Runtime/BuZhiEditions.cs) · [共用结算](../../../src/Characters/bu-zhi/ol/Runtime/CharacterBuZhiOlRuntime.BuZhiPrograms.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardMiniBuZhiChecks.cs)
