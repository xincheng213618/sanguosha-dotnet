# 规则修正、状态与真实时间边界

查询、状态、触发和主动入口分别声明，不能从“锁定技”等标签生成执行行为。入口见[运行时](RUNTIME.md)，元数据见[技能标签与状态](SKILL_METADATA_V1.md)。

## 查询与持续规则

`discussionVotes` 计算每名议事参与者的票数，基础值为 1。额外票须声明为本人的无条件 `add` 修正，固定值为 1。额外票沿用原意见的颜色，不增加展示实体或参与人数。[朝争配置](../../../src/Characters/liu-hong/shan-ol/Skills/shan-liu-hong.rules.json)

`modifiers` 声明 `query`、`operation`、数值/表达式、条件和必要来源。常见查询包括摸牌数、手牌上限、杀次数、双向距离、杀/用牌距离、攻击范围及目标数。`add`、`set`、`unlimited` 的允许范围由对应查询约束；无限距离不自动等于无限次数。

解析器校验纯查询依赖，查询过程不推进规则、不消耗随机数、不修改状态。动态数值可读取允许的公开角色事实、拥有区域数量、标记或真实使用账本。多个修正的确定顺序由当前查询归约器维护。

`damageModifiers` 与临时伤害授予明确牌种、来源作用域、条件和金额。`cardPolicies` 声明响应限制、防具忽略、救援及目标等特定策略，不能用一项策略偷带另一项语义。

`dyingPeachRescueMaximumDistance` 以 `cardKinds: ["peach"]` 和正整数 `value` 限定持有者可用【桃】救援其他濒死角色的最大距离。见[用牌资格](contracts/USE_LEGALITY.md)。

`setTurnHandLimitFromPlayDamage` 在持有者的出牌阶段开始时设置该回合的手牌上限，数值随该阶段实际造成的伤害变化。可同时指定 `drawResultBind` 和 `phaseEndRecoveryTrigger`。前者引用紧邻此指令、等待移动后续结算的持有者 `draw` 结果；后者引用同一技能内仅回复持有者 1 点体力的强制 `actualPhaseEnded` 后续效果。原阶段结束时，伤害达到实际摸牌数才结算回复。额外阶段分别计算，最近一次设置决定回合手牌上限。

`grantTurnTargetRecoveryTrigger` 在持有者的实际回合内绑定一名已经选定的其他角色。用 `triggerId` 引用同一技能中强制、`isSkillInvocation: false` 的 `afterHpRecovered` 触发，并设 `hpChangeOccurrence: perEvent`。该触发由目标的每次实际回复签发，结算权限持续到原实际回合结束。

## 额度与状态

次数账本按明确用途及事件、实际阶段、实际回合、轮或整局作用域维护。额外阶段具有独立阶段身份；额外回合不自动推进真正的新轮。技能实例变化是否刷新额度由该能力的身份合同决定，不能用新实例绕过稳定技能额度。

`states` 保存转换面、布尔状态等明确规则状态。技能重置只修改声明的状态和额度；失去、重获、派生授予、永久成长和已发行义务各自保存其来源及期限。

`changeAttributedMarker` 等归属标记保留拥有者/施加者来源，公开快照可只显示合计。候选选择、到期和清理读取对应来源，多个同名技能不会互相覆盖或清除。

## 技能升级与派生

`upgradeConversionTier`、`setBooleanState`、`toggleBooleanState`、`grantSkills` 和 `loseOwnerSkillsAndGrant` 沿原程序帧提交。派生技能用稳定 ID 绑定具体版本。合法开局窗口允许第零回合升级，同来源重复授予及超过最大转换层级的请求保持幂等。[技能变更](contracts/SKILLS_AND_STATES.md#skill-changes-and-availability) · [技能变更入口](../../../src/CardGame.Core/Runtime/Rules/ProgramSkillChangeRuntime.cs)

## 摸牌计划与选择组

`DrawPhaseStarting` 相关触发可选择加量计划或替代正常摸牌。成功替代终止相应后续候选并跳过普通摸牌，跳过替代继续剩余候选与一次正常摸牌。动态数值、亮牌、私有子集及牌堆顺序都属于原计划帧。

`choiceGroup` 选择一个互斥方案。`orderGroup` 仅用于没有 `choiceGroup` 的可选 `turnEnding` 触发器。同拥有者、同优先级的连续可执行成员可任选先发动，剩余成员仍保留机会，取消跳过本次提供的成员。

`earnedActualEnding` 把每次已取得的机会交给对应的实际结束阶段。阶段已打开时，机会插在当前结算之后。可选绑定接受时消耗本次机会，放弃或不再符合条件时也消耗该次机会。其他机会仍由原结束阶段游标推进。

## 跳过、插入阶段与额外回合

`skipTurnPhases` 仅在受支持窗口接受允许的阶段值。当前阶段跳过、额外阶段、正常流程恢复与额外回合分别保留实际帧和游标；不靠 UI 阶段文案推断真实边界。

`playEnding` 中的 `insertPhase` 可让当前回合角色再执行一个出牌阶段，即使原阶段也是额外阶段。例如【当先】期间发动【观微】，先执行【观微】授予的出牌阶段，随后从原候选继续结清【当先】的出牌阶段，再恢复正常的准备阶段流程。【观微】的支付与【当先】的阶段开始效果各执行一次。见[阶段调度与返回契约](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)。

巧变配置使用的判定/摸牌跳过入口及出牌后续点见[当前规则文件](../../../src/Characters/zhang-he/classic/Skills/classic-zhang-he.rules.json)。这种窗口选择的实现时点需要按实际配置描述，不能从官方“阶段开始”文字推定引擎在同一时点询问。

`pendExtraTurn` 将额外回合提交给原生调度。`roundEnding` 在旧轮最后一次实际回合的 `afterTurnEnded` 和子结算完成后、归还游标前打开。正常轮末先结算扣留牌返还，再执行冻结候选。已排队的存活者额外回合优先于轮末；轮末新发行的额外回合仍保留，旧轮只关闭一次，新轮由下一普通回合推进。`roundEnding` 只提供通用回合效果资源。

## 到期与动作限制

`currentTurnEnd` 与 `nextOwnerTurnStart` 是不同期限。后者绑定下个本人实际回合开始，额外回合与翻面跳过按实际开始边界消费，不能退化成当前回合号。距离规则、伤害/回复修正、手限豁免和布尔收益只有在对应能力声明时才使用该期限。

`grantTurnCardActionProhibition` 可指定 `selectedTarget` 受体、`suits`、`physicalMaterialCount:1` 与统一 `until`。受体默认本人；旧纯 `cardKinds` 节点仍使用原默认回合期限。按花色的声明不混合 `cardKinds`，只限制实际使用；静态加载会拒绝不支持的维度组合。

在自己的 `playPhaseStarting` 窗中，`grantTurnCardActionProhibition` 可用 `currentPlayPhase: true` 将本人牌名禁用绑定到这次实际出牌阶段，并以 `actionTypes` 分别声明 `use` 与 `response`。`grantTurnRuleModifier` 同样接受该期限，用于增加【杀】次数或取消【杀】的距离限制。同一回合的新出牌阶段会使用新的阶段标识。 [界曹彰配置](../../../src/Characters/cao-zhang/card-anniversary-jie/Skills/card-anniversary-jie-cao-zhang.rules.json)

`until` 的 `actualUse` 以原生真实声明或严格自身用牌响应的首次历史位置为 occurrence，`skipIssued:true` 避开已发生的本次使用；`actualTurnReturned` 使用实际回合返回边界。二者可与其他既有 Until 边界按 OR 组合，Before／After 与主体语义不变。普通打出、群攻响应及提供给其他使用者的材料不作为本人另一次实际使用。定义里的所有 Until 都编译对应事实需求。

最终材料花色来自原生外观，材料数独立判断。已施加限制按声明的期限保留，来源消失不撤销其当前效力。[已有状态期限](contracts/SKILLS_AND_STATES.md#applied-state-lifetimes)

## 永久物理牌标记

```json
{ "op": "markInitialHand", "target": "owner", "mark": "zheng" }
{ "op": "markCards", "bind": "shown-cards", "mark": "zheng" }
```

`markInitialHand` 只用于开局触发，读取真实开局母帧在任何开局子结算之前冻结的原始手牌；原候选已获签发后，来源消失或拥有者死亡不会把这批牌改成稍后的手牌。`markCards` 读取已有牌集合绑定，不重新选择、移动或支付。两者写同一种共享实体事实，重复标记不重复产生同一标记；初始牌的原主人是独立的来源信息，后续移动不覆盖它。

`["cardMarkCount","target","zheng","hand"]` 按当时受体的手牌计算；在持续状态里 `target` 是受体，效果表达式使用其支持的参与者名称。该读取也接受 `equipment`，离开牌区会改变计数，但不删除永久实体标记。标记本身不授予手牌上限、距离或其他收益，这些规则仍声明自己的有效技能及对象条件。

展示文件用 `cardMarks: {"zheng":"筝"}` 指定标签，同一标记的不同声明必须使用同一文字；加载器拒绝冲突。UI 只为原本允许该观察者看到的实体附加文字，标记 ID 与标签不混用。翻转标记、离区到期租约及尚未提交的批次不是永久标记，不能直接套用本节点。

## 攻击范围关系的只读事实与声明

- `["isFaction", "eventSource", "wu"]`：读取该角色当前生效的势力；未定义或不可读时返回 unknown。
- `["distance", "owner", "eventTarget"]`：读取现有有向距离查询的结果，包括模式转换与距离修正。自身数值距离为零，范围成员关系单独排除自身。

普通范围应用复用策略节点，显式说明来源资格与期限：

```json
{"op":"grantDirectedTurnCardPolicy","target":"owner",
 "actorRef":{"kind":"owner"},"targetRef":{"kind":"selectedTarget"},
 "effects":["inAttackRange"],"requiresEffectiveSource":false,
 "captureOnUse":false,"until":[],"while":["isFaction","eventSource","wu"]}
```

范围关系不带 `cardKinds`，不能与其他策略效果混用，不捕获为某张用牌的距离豁免；期限继续复用现有 `until`。以上空期限是本局持续，回合或轮次关系须声明实际边界。

持续来源直接写在 program 中：

```json
"attackRangeRelations":[{"id":"near-source","ownerRole":"lord",
 "while":["and",["not",["same","eventSource","owner"]],
   ["isFaction","eventSource","wu"],["==",["distance","owner","eventTarget"],1]]}]
```

关系表达式中的 `owner` 是来源，`eventSource` 是范围使用者，`eventTarget` 是待判断角色；这是只读关系上下文，不创建事件或结算帧。`ownerRole` 使用现有实际技能来源资格；来源需存活且有效。`while` 只读持久座位事实，不能读取帧绑定、窗口历史、手牌上限或技能递归事实。unknown 不授予关系；AI 没有对应事实时仍保持 unknown。
