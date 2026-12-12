# 界蔡邕

据[萌娘百科蔡邕的十周年界限突破 2022 栏](https://zh.moegirl.org.cn/三国杀:蔡邕#十周年界限突破2022)（核对修订 8734572），登记[界蔡邕](../../../src/Characters/cai-yong/card-jie/Content/card-jie-cai-yong.character.json)，群，男，3 体力，JX.QUN 065，界限突破·天机。沿用项目内蔡邕头像。

- [BWIKI 辟撰](https://wiki.biligame.com/sgs/index.php?title=辟撰&oldid=62037)写作指定目标后，初始上限为四。这里按萌娘百科同版规则集，在本人使用黑桃牌时或被其他角色的黑桃牌指定为目标后，可将牌堆顶一张牌公开置为“书”。前者包括响应时的使用，同一使用只算一次。每张“书”增加一点手牌上限。
- [BWIKI 通博](https://wiki.biligame.com/sgs/index.php?title=通博&oldid=62036)的界限突破栏写作分配所有“书”。萌娘百科的十周年简述和规则集均明确为四张，因此采用选出四张、其余保留。摸牌阶段结束时可发动，先以至少一张手牌或装备区里的牌等量交换。若换后至少有四张“书”，可保留全部，也可以将其中四张分给一名或多名其他存活角色。
- 仅当本次实际交出的四张牌的花色各不相同时，回复一点体力并获得一枚“撰”。满体力仍可获得“撰”。“书”的上限为四加上“撰”数与当前存活角色数中的较小值。存活角色减少时，已有的“书”保留，下一次放入时检查上限。
- [规则](../../../src/Characters/cai-yong/card-jie/Skills/card-jie-cai-yong.rules.json)复用公开牌堆存放、手牌上限、等量交换和分配。静态容量 16 是共享交换操作支持的存储上界，[动态储存条件和给牌结算](../../../src/Characters/cai-yong/card-jie/Runtime/JieCaiYong.cs)独立检查当时的实际上限，并依据原分配帧的给牌回执判断奖励。

[命令、冷恢复与重放检查](../../../tests/CardGame.Core.Tests/CardJieCaiYongChecks.cs)
