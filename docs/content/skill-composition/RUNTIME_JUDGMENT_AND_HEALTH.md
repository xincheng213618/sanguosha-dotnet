# 判定、伤害、回复与死亡

所有这些操作进入原生结算帧并沿类型化父返回继续。技能字段的完整合法组合由当前解析器校验，入口见[运行时](RUNTIME.md)。

## 判定与改判

`startJudgment` 显式指定判定主体、稳定 `judgmentReason` 和必填的 `resultBind`；即使后续步骤不消费结果，也需要该绑定。`visibility` 必填且只接受 `public`，最终牌事实以公开绑定保存。技能拥有者、判定发起者和判定主体是不同对象。原牌或响应父帧等待完整判定、改判、最终结果和后续子结算后再继续。

`judgmentReplacing` 触发器可订阅 `owner` 或 `any`，以 `excludedReasons` 排除稳定原因。`replaceJudgment` 的 `zones` 显式限定手牌/装备成本，`suits` 限定选牌时的有效花色，`oldCardDestination` 指定旧判定牌去弃牌堆或拥有者手牌。

改判先原子提交费用与有效判定，再处理离场子结算。

`judgmentFinalized` 读取改判后的有效花色、点数及最终实体。可用 `judgmentReasons`、`excludedReasons`、`judgmentSource` 等显式过滤。判定结果绑定用于后续领取、伤害或直接死亡。前序候选已领走最终判定牌时，后序候选仍可按生效结果执行回复等独立指令。原判定牌已离开判定主体的判定区时，领取步骤直接结束。

连续判定读取每次最终花色，领取按该次原入区身份处理。[原生判定返回](contracts/RESPONSES_AND_VISIBILITY.md#response-requirements-and-applied-relations)

正式示例见[经典张角](../../../src/Characters/zhang-jiao/classic/Skills/classic-zhang-jiao.rules.json)、[界张角](../../../src/Characters/zhang-jiao/boundary/Skills/boundary-zhang-jiao.rules.json)和[国战张角](../../../src/Characters/zhang-jiao/national/Skills/national-zhang-jiao.rules.json)。三者的主体、分支、旧牌去向及贡献过滤分别定义。

## 伤害事实与触发

伤害先经过其原生前置修正、替代与防止，再提交真实扣减和相应事实。触发器用 `subject` 区分受伤者、伤害来源或其他允许角色；`damageOccurrence` 区分一次伤害与每点伤害。伤害性质、实际来源、实际量、动作材料和原生因果身份不能由最终 HP 差倒推。

`damageAppliedBeforeDying` 是受控的伤害已落地、濒死前窗口，不能任意开询问或新伤害。原生濒死/救援/死亡完成后，伤害后窗口按已冻结和当前仍有效的资格继续。具体专门能力可保留致死前标记等精确合同；不得把所有伤害后技能都提前到濒死之前。

`afterDamageApplied` 的 `choiceGroup` 至少包含两个可选分支。各分支使用相同的 `subject` 和优先级，声明 `damageOccurrence: "perDamage"`，并以 `usageScope: "turn"` 和 `usageLimit: 1` 设定各自的回合额度。该组只接受这套固定额度，省略命名额度和动态额度字段。一次实际伤害为同一技能实例列出仍可发动的分支，玩家至多选择一个。跳过时各分支的额度均不消耗。[界全琮配置](../../../src/Characters/quan-cong/card-anniversary-jie/Skills/card-anniversary-jie-quan-cong.rules.json)

伤害取其原窗口冻结的距离、装备与体力事实。[伤害结算](contracts/USE_RESOLUTION.md#damage-adjustments)

## 回复与体力变化

`recover`、`recoverTo`、`loseHp`、上限变化与伤害分别进入对应流程，不能互相替代。实际回复受目标状态和上限约束，回复被替代或触发 HP 子窗口时，原回复收据留在其拥有帧。

固定数额的 `recover` 可以为 `owner` 或 `selectedTarget` 声明 `resultBind`，支持无条件执行或以 `choiceIs` 作为条件。原收件人实际回复至少 1 点体力时绑定 `perform`，其余已执行情况绑定 `skip`。条件为假时不会创建绑定。结果在本次原生回复和它的子窗口结束后写入原程序帧。

需要判断回合首次体力值变化时，实际回合记录各座位第一次真实变化，原 HP 上下文冻结该次是否为首次。伤害、失去体力、回复和上限夹取都按变化前后的体力值判断，单纯改变上限时体力值不变。是否发动技能不改变首次记录。

用牌回复修正按真实用牌者冻结，普通、转换及零实体桃均保留同一动作的回复收据。濒死酒按实际饮酒者归属；外部材料提供者不把自己的修正传给使用者。[战意](../../../src/Characters/zhu-ling/ol/Skills/ol-zhu-ling.rules.json)通过显式 `recoveryBonus` 与到期策略使用该能力。

无有效体力值的隐匿状态不能作为普通受伤/回复目标或以内部数值参与上限计算。实际登场、首次扣减及其子流程按对应原生合同处理。

`dyingEntering` 可使用 `subject: "any"` 和必需条件 `firstOtherDyingEntry`。条件读取原生濒死帧冻结的首次进入事实，排除技能拥有者自己。它适用于伤害、失去体力等实际濒死入口。原濒死帧等待技能和它的子结算完成，再进入常规求桃。[界诸葛诞规则](../../../src/Characters/zhuge-dan/card-jie/Skills/card-jie-zhuge-dan.rules.json)

## 死亡与牌区清理

`characterDied` 提供精确死亡事实及允许的死亡牌区清理窗口。`claimDeathCleanupCards` 只申领该死亡流程中仍可取得的实际遗留实体，不扫描弃牌堆或复制另一候选已取得的牌；普通暗手牌仅向获得者开放牌面。

拥有者死亡技能在 `ownerDied` 等明确窗口保留合法控制者和选择主体。`maximumAttributedMarker` 只选择该来源归属、仍存活且标记为正的最大并列角色；公开总数不暴露内部来源桶。

`causeDeath` 或 `causeDeathUnlessBoundCardKind` 进入统一死亡帧，不制造 Damage、失去体力、求桃或击杀来源。嵌套死亡技能按父链返回；游戏已结束时只完成必要的原生收尾，不再发行未来选择。参考[当前武魂规则](../../../src/Characters/guan-yu/Skills/nightmare-death-skills-v53.rules.json)。

死亡、失源与终局的继续权限见[死亡与返场](contracts/DEATH_AND_RETURN.md)和[原帧续接](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)。
