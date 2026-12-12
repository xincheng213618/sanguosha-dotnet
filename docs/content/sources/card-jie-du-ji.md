# 界杜畿

依据 [BWIKI 杜畿](https://wiki.biligame.com/sgs/index.php?title=杜畿&oldid=77794) 的界限突破栏和[萌娘百科界限突破 2022](https://zh.moegirl.org.cn/三国杀:杜畿#界限突破2022)（修订 8431833），登记[界杜畿](../../../src/Characters/du-ji/card-jie/Content/card-jie-du-ji.character.json)。编号 JX.WEI 056，魏，男，3 体力。当前项目没有杜畿的专属立绘，图鉴采用默认显示。

- [安东](https://wiki.biligame.com/sgs/index.php?title=安东&oldid=60517) 在其他存活角色造成伤害前可发动。来源选择防止伤害时，其红桃手牌在本回合免计手牌上限，包括之后得到的红桃。选择另一项时，仅杜畿可查看来源手牌，并取得其中的红桃。若来源原本空手，杜畿下次发动时自己选，跳过发动会保留此权利。按萌娘百科的“秘·安东”说明，代选一次后恢复普通选择权。
- [应势](https://wiki.biligame.com/sgs/index.php?title=应势&oldid=60896) 先选展示手牌和其他角色甲。展示后亮出牌堆中花色与点数均相同的所有牌，再选甲以外的一名角色乙，可以选自己。按萌娘百科规则集，乙可无视距离对甲使用一张不计次的【杀】。复用原生使用流程，由乙私下选牌，未使用不结算奖励。
- 该【杀】结算后，乙取得展示牌。杜畿自己使用展示的【杀】时，可收回此次使用实际进入弃牌堆的牌。只有该次使用造成过伤害时，乙才获得亮出的牌。百科未要求移动未获得的亮出牌，因此亮出时保留原牌序，已被其他效果取走的牌不追索。

[技能声明](../../../src/Characters/du-ji/card-jie/Skills/card-jie-du-ji.rules.json) · [安东结算](../../../src/Characters/du-ji/card-jie/Runtime/Andong.cs) · [应势选择](../../../src/Characters/du-ji/card-jie/Runtime/Yingshi.cs) · [应势回执](../../../src/Characters/du-ji/card-jie/Runtime/YingshiReturn.cs) · [安东回归](../../../tests/CardGame.Core.Tests/CardJieDuJiAndongChecks.cs) · [应势回归](../../../tests/CardGame.Core.Tests/CardJieDuJiChecks.cs)
