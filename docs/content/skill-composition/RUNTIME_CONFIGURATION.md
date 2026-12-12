# 技能配置、条件与顺序步骤

本页与[运行时入口](RUNTIME.md)一起使用。以下示例是技能或效果片段；完整根对象的格式版本取当前 `SkillProgramCatalog`，可直接参照仓库正式规则文件。

## 主动入口

`activations[]` 用稳定 `id` 定位主动绑定。`minCards`/`maxCards` 限定初始材料数量，`sourceZones` 限定拥有者来源区，`minTargets`/`maxTargets` 与 `targetKind` 限定目标；`usesPerTurn` 等显式额度限定其使用作用域。数量、来源和目标组合必须被对应能力接受。

`categoryTargetLedgerId` 为一张材料与一名目标的组合分别记用量。类别与目标默认每个实际出牌阶段各限一次，声明 `categoryTargetLedgerCategoryScope: "turn"` 后，只有类别额度改按实际回合计算。`targetKind` 决定能否选自己。`categoryTargetTurnUsage` 读取本回合累计发动数，包含本次已接受的发动。

`cardCountExpression: "previousPhaseActivationsUpToMaxCards"` 用本次实际出牌阶段中该主动额度组已经发动的次数确定当前材料数，并以 `maxCards` 为上限。`minCards` 为 0，`maxCards` 为有限正数，首步使用无条件、无 `amount` 的 `discardSelected` 弃置全部选中材料。当前材料数为 0 时直接进行后续效果。进入新的实际出牌阶段后从 0 开始计算，即使两个出牌阶段属于同一回合。 [界顾雍配置](../../../src/Characters/gu-yong/card-anniversary-jie/Skills/card-anniversary-jie-gu-yong.rules.json)

`selectedCardCountMatchesTargets: true` 要求一次主动提交选取等量的牌和目标，数量至少为一。初始选牌与选目标区间须有正数交集，实际最大数量还受双方当时的合法候选限制。

例如，青囊的效果片段先支付真实手牌，再令所选受伤角色回复：

```json
{
  "id": "discard-and-heal",
  "minCards": 1,
  "maxCards": 1,
  "sourceZones": ["hand"],
  "minTargets": 1,
  "maxTargets": 1,
  "targetKind": "anyWounded",
  "usesPerTurn": 1,
  "effects": [
    { "op": "discardSelected", "target": "owner", "amount": 1 },
    { "op": "recover", "target": "selectedTarget", "amount": 1 }
  ]
}
```

该片段来自[主动技能演示规则](../../../src/Characters/_shared/Skills/standard-active-cutover.rules.json)。同名正式人物规则可能具有不同的次数或效果，应引用各自稳定 ID。

主动绑定可声明 `otherCharactersOnly: true`，将入口提供给其他当前出牌角色。共用入口要求零初始选牌、零初始选目标、`usesPerPhase` 和无条件的 `activator` 效果。`activator` 指发动者，原帧的 `owner` 指技能拥有者。

`offerRandomPlayPhaseSkill` 用 `skillIds` 声明技能候选池，`amount` 指一次抽取的候选数，`target` 可为 `owner` 或 `activator`。触发器使用该节点时只接受本人的实际出牌阶段开始窗。技能拥有者从冻结的私有候选中选择，结果公开授予并绑定该阶段期限。[注册与阶段授予](../../../src/CardGame.Core/SharedPhaseSkills.cs) · [钟琰配置](../../../src/Characters/zhong-yan/ol/Skills/ol-zhong-yan.rules.json)

触发声明可用 `effectsFromActivation` 引用同一技能的主动绑定 ID，和内联 `effects` 二选一。加载时在触发窗口重新解析这组效果，因此不会继承主动入口的材料、目标或次数。规则指纹与等价的内联声明一致。示例见[薛灵芸](../../../src/Characters/xue-ling-yun/card/Skills/card-xue-ling-yun.rules.json)。

在同一规则包中，`resetTurnTriggerGroup` 用 `skillId` 和 `group` 清除拥有者在该技能下的回合触发计数。被引用的触发须声明 `namedUsageGroup` 和 `usageScope: turn`。主动技能次数、其他玩家和其他作用域的计数保持不变。

## 规则条件

条件通过 `kind` 声明。基础条件包括 `always`、`ownTurn`、`notOwnTurn`、`wounded`、`hpAtLeast`、`handCountAtLeast`；`all`、`any`、`not` 通过 `children` 组合。主体通常是技能拥有者，指定事件/目标事实的条件按各自定义读取。

拥有牌选项的 `hasOwnedCardCategory` 要求非空 `zones`，只接受 `hand`、`equipment`。`cardCategories` 和 `cardKinds` 至少一项非空，同时声明时取交集，付款步骤沿用相同过滤。

效果步骤的 `condition` 还可以使用 `{"kind":"expression","expr":[...]}` 读取参与者的体力、手牌、装备与存活等当前状态并组合比较，见[表达式条件](RUNTIME_EXPRESSIONS.md)。只是判断“是否执行已有操作”时优先用它，不新增人物专用操作。

`condition` 与触发器 `condition` 的可用种类不同。触发条件可读取冻结的 CardAction、Damage、Death、移动及实际阶段事实；不得把宿主输出事件或相邻移动拼成不存在的原生动作。

移动触发器（`cardsMoved`、`cardsGained`）可加 `ownerZoneLoss` 资格，例如 `{"zones":["hand","equipment"],"expectedValue":true}`。它读取原移动批，判断是否有牌从拥有者指定区域集合移到集合之外；集合内转移不算损失，同批获得新牌也不抵消损失。`expectedValue:false` 要求没有这种损失，缺少移动批时两种期望都拒绝。区域支持手牌、装备和判定区，在可选询问和支付之前检查。

`nativeDrawActualTurnOrdinalIs` 读取当前实际回合的原生摸牌调用序号。初始发牌、零请求及没有真实牌堆摸牌的结果不计入序号。[事实采集契约](contracts/RUNTIME_BOUNDARIES.md#native-fact-demand)

## 值与对象引用

`amount` 表达固定值；`numberExpression` 表达被该操作明确允许的数量，例如 `ownerLostHp`、`boundCardCount`。动态表达式需要的来源绑定必须已存在且类型正确，不能与互斥的固定数量字段混写。

`target` 指定 `owner`、`selectedTarget` 或受支持的集合/参与者；部分操作用 `targetRef` 指定 `eventSource`、`eventTarget`、有序选择成员等。`selectedTarget` 需要先有合法选择。事件来源不等于当前回合角色，也不等于提供材料的角色。

`resultBind` 产生具名的牌或参与者结果，`sourceBind`/`exceptBind` 等引用已经产生的结果。解析与资源验证拒绝前向引用、类型错误、重复消费以及不符合操作合同的引用。

`draw` 的 `numberExpression: "targetLostHp"` 在指令开始时取实际摸牌目标的体力上限减当前体力，最少为零。体力未知时按数量操作的取消与清理协议处理。

`revealHandColorDiscardAndTake` 可用 `resultBind` 保存展示时有效颜色的个数，后续通过 `["number", "绑定名"]` 取值。这个入口在双色时继续原生选色、弃牌和取牌，单色时把原帧交回后续效果。原展示窗口结算期间新获得的手牌不计入所展示的颜色费用。 [界公孙渊配置](../../../src/Characters/gongsun-yuan/card-jie/Skills/card-jie-gongsun-yuan.rules.json)

无条件的 `moveBoundCards` 向 `ownerHand` 移动牌并声明 `awaitMovementTriggers: true` 时，可以用 `receivedRankSumBind` 记录这次实际送达的实体牌点数之和。使用 `["number", "绑定名"]` 在后续步骤读取。没有牌送达时记录为 0，移动子结算中的转移和获得沿用原数值。 [界曹冲配置](../../../src/Characters/cao-chong/card-anniversary-jie/Skills/card-anniversary-jie-cao-chong.rules.json)

## 顺序与子流程

- `preventForeignEquipmentDiscard` 保护装备区的防具和宝物。`preventForeignDiscardOfEquipmentCards` 是无条件策略，保护手牌和装备区中的装备牌，适用于其他角色执行的弃置。
- `discardOwnerAndDamageSource` 用于【牂牁】。在 `afterDamageApplied` 的 `owner`、`perDamage` 可选触发中，由受伤者选出自己和伤害来源各一张牌，再一起弃置。双方需为不同的存活角色，且均有可弃牌。

在自己的 `turnEnding` 窗口，`draw` 可声明 `numberExpression: "assignedRecipientDraws"`。该绑定只包含这一条指令，使用 `target: "owner"` 和 `awaitMovementTriggers: true`，不设置结果绑定或目标引用。`IEndingDrawRule` 以技能和触发器 ID 注册，按入窗时的座次给每名存活角色分配张数。零张跳过，全为零时不生成候选。[诱战分配](../../../src/Characters/wu-ban/card/Runtime/Youzhan.cs)

触发条件 `anyRecoveryThisTurn` 表示本实际回合已有角色因回复而增加体力。跨阶段生效，下一实际回合开始时清零。[鸣鸾配置](../../../src/Characters/wang-yue/card/Skills/card-wang-yue.rules.json)

`effects` 按数组顺序执行。需要等待原生移动等子结算时使用对应续接能力。[原帧支付与续接](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)

在本人的可选 `drawPhaseStarting` 触发中，可以用单独的 `skipTurnPhases` 步骤跳过当前摸牌阶段。步骤须指定 `target:"owner"`、`phases:["draw"]`，触发分支采用默认的追加模式，触发器自身可声明发动条件。原生摸牌阶段保存已确认的跳过结果。

`scheduleAdditionalEndingPhases` 可在本人的 `turnEnding` 中为 `owner` 排入 `["draw"]`、`["play"]` 或 `["draw","play"]`。同一次发动确认的阶段按顺序排队，等原结束阶段和它的观察者全部结算后，在当前实际回合中依次进入相应原生阶段。 [界郭淮配置](../../../src/Characters/guo-huai/card-anniversary-jie/Skills/card-anniversary-jie-guo-huai.rules.json)

`selectTargets` 的条件不成立时不会创建选择，消费目标的后续步骤需要同一资格。`replaceSelection:true` 接受无条件的空集可用连环目标选择，或 `allTargets:true` 的单一表达式目标选择。`setChainedState` 的 `selectedTargets` 接受已经提交的空集合，加载器仍要求前置生产者。

`afterDamageApplied` 的 `ownerEventTargetDistance` 按本技能拥有者至仍存活受伤者的方向计算，自己到自己的距离为 0。可用 `chooserRef: { "kind": "eventTarget" }` 令原受伤者选择效果。`setFaceState`、`setChainedState` 和 `loseHp` 可用 `target: "owner"` 搭配 `targetRef: { "kind": "eventTarget" }` 结算在原受伤者身上。[协守配置](../../../src/Characters/chen-jiao/anniversary/Skills/card-chen-jiao-xieshou.rules.json)

结束阶段的 `offerCurrentTurnHandExchange` 接受 `eventTargetHandCount <= 1` 或 `eventTargetHandCount < turnOwnerHp` 条件，均使用这一结束阶段开始时记录的数值。默认按实际收到的张数返牌。设置 `allowDeclineBeforeFirst:true` 后，收牌方在选第一张返牌前可以放弃返还。可用牌不足以等量返还时跳过这次可选返还。

`draw` 同时指定 `target:"selectedTargets"`、`targetKind:"anyWounded"` 和 `awaitMovementTriggers:true` 时，只给该步骤开始时仍受伤的存活目标摸牌。数量须为固定正整数。先选择零至多名角色、再依次执行 `recover` 和这种 `draw` 时，已确认的空集会跳过摸牌并继续后续步骤。详见[摸牌流程](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)。

具名 `boundCardCount` 选人可将 `anyLiving` 的最少目标设为 0，并使用 `stable` 顺序。紧接的 `draw` 选择 `selectedTargets` 时，可接受已经确认的空集合并继续结算。加载器要求前置选择无条件，或与摸牌使用相同的绑定同色条件或布尔表达式。

`optional` 决定触发询问能否跳过，`condition` 决定资格。已签发调用的时点与续接权限见[调用与续接](#调用与续接)。

在 `cardUseTargetsFinalized` 的 `actor` 窗口中，可先用 `selectTarget` 指定 `targetKind: currentCardUseTargets` 和 `targetSetExpr: livingOthers`，再用 `changeParticipantMarker` 为 `selectedTarget` 增加一个标记。这种组合要求 `cardKinds` 全为伤害牌。没有其他有效目标时不询问。参见[卞喜的标记声明](../../../src/Characters/bian-xi/card/Skills/card-bian-xi.rules.json)。

## 调用与续接

用牌和响应触发可声明 `"invocation":{"source":"cardAction"}`，移动触发可声明 `"invocation":{"source":"movement"}`，实际回合后触发可声明 `"invocation":{"source":"afterTurnEnded"}`。权限随原候选实际接受而生效，允许失源后的本次续接，拥有者死亡默认停止新步骤。[原帧调用契约](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)

下例在原公开展示窗口签发调用。

```json
{
  "id":"first-public-heart", "window":"publicHandRevealed", "subject":"owner", "optional":false,
  "suits":["heart"], "usageScope":"round", "usageLimit":1, "namedUsageGroup":"first-public-heart",
  "invocation":{"source":"publicHandReveal","ownerDeath":"retain"},
  "effects":[{"op":"draw","target":"owner","amount":1,"awaitMovementTriggers":true}]
}
```

公开展示签发只接受必发、`subject:"owner"` 的触发器，不支持标记付款、Event 次数预留或 `evaluateConditionAtResolution:true`。`suits` 匹配有效花色，次数在展示签发时占用一次，恢复或重新获得技能不刷新次数。`ownerDeath` 默认 `stop`，`retain` 保留已签发权限，已死者不会开始尚未执行的奖励。[展示窗口契约](contracts/RESPONSES_AND_VISIBILITY.md#public-reveal-windows-and-history)

## 展示与 AI

只有一个操作且该操作作用于窗口指定角色时，操作描述器可以设置 `ProgramOperationAiPolicy.UsesWindowTarget`。若调用方尚未指定估值目标，AI 使用窗口的 `TargetSeat` 评估收益和伤害。该设置只影响 AI 估值，玩家的发动条件和目标仍由当前窗口决定。

展示 JSON 提供名称、说明、选项及状态文字，独立于玩法指纹。AI 估值和桌面选择使用各自座位的合法动作与提示。[命令与投影契约](contracts/RUNTIME_BOUNDARIES.md#command-commits-and-public-projections)
