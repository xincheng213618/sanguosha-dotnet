# 星马岱·移动版

[移动版百科的经典身份条目](https://wiki.biligame.com/msgs/index.php?title=星马岱&oldid=41001)列为群势力、男性、4 体力，所属系列为将星独具。沿用 `character:ma-dai`，以 `mobile:star-ma-dai` 单独入池。已有马岱、界马岱的【潜袭】保持原状，【马术】共用 `classic:mashu`。

## 结算口径

- [隐锋](https://wiki.biligame.com/msgs/index.php?title=隐锋&oldid=40934)在伤害实际扣血前由参与伤害的持有者选择。选择禁止回复时，伤害来源与受伤者均受限至本回合结束。选择收牌时，只有仍可取得的伤害牌移入受伤者手中。若同一张牌依次造成多次伤害，星马岱仍可为后续伤害选择第二项，牌已被取走时受伤者只减上限。减上限等待本次伤害及濒死救援结束，伤害未落实或受伤者已死亡时跳过。
- [陇骁](https://wiki.biligame.com/msgs/index.php?title=陇骁&oldid=40935)按每名角色的每次上限实际变化摸一张，一次变化多点仍摸一张。比较双方的体力上限与体力值之差，严格小于持有者才允许不限次数。仅体力值变化不会产生摸牌。
- [决仇](https://wiki.biligame.com/msgs/index.php?title=决仇&oldid=40936)每局一次，发动时确定范围，按座次逐人调整。每次调整产生的上限变化先结算，再处理下一人。

## 百科未细分的情况

- 距离 1 以内包括本人。与其他角色的距离计入【马术】和坐骑。发动无需手选目标，所有人已满体力时仍可消耗限定次数。
- 一次使用有多个初始目标时，沿用【狭勇】已有的判断方式。所有初始目标都满足同一免次数条件时，才保留本次普通额度。后续追加目标、回复和伤害不回算本次扣次。

[武将登记](../../../src/Characters/ma-dai/mobile-star/Content/mobile-star-ma-dai.character.json) · [技能配置](../../../src/Characters/ma-dai/mobile-star/Skills/mobile-star-ma-dai.rules.json) · [定向对局](../../../tests/CardGame.Core.Tests/MobileStarMaDaiChecks.cs)
