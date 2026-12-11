# Card 界伏皇后·一将成名

采用「一将成名 2013」的十周年界限突破 2021 版，群势力、女性、3 体力。[武将资料](../../../src/Characters/fu-huang-hou/card-anniversary-jie/Content/card-anniversary-jie-fu-huang-hou.character.json)登记为 `card:anniversary-jie-fu-huang-hou`，技能顺序为【惴恐】【求援】。[BWIKI 界伏皇后，修订 9572](https://wiki.biligame.com/sgs/%E7%95%8C%E4%BC%8F%E7%9A%87%E5%90%8E) · [萌娘百科伏皇后，十周年界限突破 2021](https://moegirl.uk/index.php?title=%E4%B8%89%E5%9B%BD%E6%9D%80%3A%E4%BC%8F%E7%9A%87%E5%90%8E&variant=zh-sg#%E5%8D%81%E5%91%A8%E5%B9%B4%E7%95%8C%E9%99%90%E7%AA%81%E7%A0%B42021)

## 惴恐

BWIKI 将发动时机写为其他角色的回合开始时，萌娘百科将其列在准备阶段。Card 采用 BWIKI 的时机，复用 [`boundary:zhuikong-current`](../../../src/Characters/fu-huang-hou/boundary/Skills/boundary-fu-huang-hou.rules.json) 的 `otherActualTurnStarted` 触发。准备阶段不再重复询问。

伏皇后已受伤且双方能拼点时，可以与回合角色拼点。伏皇后赢时，该角色本回合使用牌只能指定自己。伏皇后没赢时，包括平点，她获得对方本次的拼点牌，随后对方视为对她使用一张【杀】。

## 求援

[`card:anniversary-jie-qiuyuan`](../../../src/Characters/fu-huang-hou/card-anniversary-jie/Skills/card-anniversary-jie-fu-huang-hou.rules.json) 在伏皇后成为他人使用的【杀】的目标时生效。她可以从使用者和已有目标以外选一名角色求援。伤害锦囊不触发这一版【求援】。

- 被求援者可以交给伏皇后一张【杀】以外的基本牌。普通【杀】和属性【杀】均不能交付。交牌后，该角色不会因此成为目标。
- 未交牌时，若该角色符合其余目标条件，忽略距离将其加入这张【杀】的目标。仅该新增目标不能响应这张【杀】。伏皇后和其他原目标仍按各自的响应条件结算。

本版与 `boundary:qiuyuan-current` 复用求援交牌和追加目标的流程，通过 `forbidAddedTargetResponse` 限制新增目标。萌娘百科「规则集描述」另列一枚「信」，BWIKI 武将页没有这项效果，本版不添加该标记。

沿用本地界伏皇后立绘，资源键为 `boundary_fu_huang_hou`，文件 SHA-256 为 `8DF34043FFC82FEEFDF2CDEA7C392B19C1EACAD977C13F613AFC9FC07525AF3E`。[实战回归场景](../../../tests/CardGame.Core.Tests/CardAnniversaryJieFuHuangHouChecks.cs)
