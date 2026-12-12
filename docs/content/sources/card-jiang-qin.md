# 蒋钦

依据 [BWIKI 蒋钦](https://wiki.biligame.com/sgs/index.php?title=蒋钦&oldid=77762) 的经典栏，登记[蒋钦](../../../src/Characters/jiang-qin/card/Content/card-jiang-qin.character.json)（荟萃·百战虎贲，吴，男，4 体力）。国战栏的暗将查看和阵法围攻另属国战。未引入外部画像。

- [尚义](https://wiki.biligame.com/sgs/index.php?title=尚义&oldid=64434) 每个出牌阶段限一次。指定一名其他角色，先由其看蒋钦的手牌，再由蒋钦看其手牌。空手跳过对应的观看步骤。两次观看分别只向当时的查看者开放，选择不弃牌也会消耗次数。按目标手牌的有效花色，黑桃和梅花各至多弃一张。首选可撤回，最后由蒋钦一次弃置选定的牌。
- [鸟翔](https://wiki.biligame.com/sgs/index.php?title=鸟翔&oldid=64403) 为锁定技。在【杀】逐目标进入响应窗口时，检查该目标的攻击范围是否覆盖蒋钦。若覆盖，将该目标所需【闪】的下限设为两张。共用本次用牌的响应规则，重复的双闪要求取最大值。普通、火、雷、冰【杀】共用此规则。

[规则](../../../src/Characters/jiang-qin/card/Skills/card-jiang-qin.rules.json) · [尚义的私有选择](../../../src/Characters/jiang-qin/card/Runtime/Shangyi.cs) · [虚拟杀动作](../../../src/Characters/jiang-qin/card/Runtime/Niaoxiang.cs) · [命令回归](../../../tests/CardGame.Core.Tests/CardJiangQinChecks.cs)
