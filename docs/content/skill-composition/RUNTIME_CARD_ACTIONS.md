# 牌身份、转换与实际用牌

牌动作使用同一原生合法性、费用、响应、效果和完成链。相关配置入口见[运行时](RUNTIME.md)。

## 可选转换与持续身份

`viewAs` 声明输入区域、实体数量、牌型/花色过滤、输出牌型以及使用/响应资格。选定后冻结 SkillId、转换绑定、技能实例、实际材料和有效牌型；移动保留物理身份。是否按“使用”或“打出”进入原生链，由具体请求决定，不能只看最终牌名。

`cardIdentities` 表达持续有效牌名，匹配时不保留原牌名的普通入口。`zones`、`inputKinds`、`inputSuits` 和 `outputKind` 显式配置；牌种与花色筛选同时存在时取交集。动作接受后即使实体离开手牌进入 `Processing`，该动作仍保留声明时冻结的身份。

`cardIdentities` 的 `appliesToJudgmentResult` 将同一牌名规则应用于该技能持有者的判定结果。判定结果携带有效牌名，移动和实体校验继续使用印刷牌名。`afterDamageApplied` 的 `damageSinglePhysicalCardKind` 须和 `damageCardKinds` 配置在一起，分别核验该伤害的原始用牌唯一实体的印刷牌名和实际伤害牌名。

[经典武神](../../../src/Characters/guan-yu/classic/Skills/classic-shen-guan-yu.rules.json)以红桃手牌作为普通杀，并用 `sourceCardIdentityId` 绑定对应距离修正。距离无限不会自动改变杀次数、目标数、可响应性、防具或伤害属性。牌名规则与数值策略分别声明。

转换后的触发以精确 `conversionChain`/绑定来源判断，不能仅凭有效牌型猜测发动了哪个技能。参考 [SP 赵云龙胆/冲阵](../../../src/Characters/zhao-yun/sp/Skills/sp-zhao-yun.rules.json)。

`grantTurnHandColorRestriction` 可将 `useFrozenSuit` 与 `matchAllMaterials` 同时设为 `true`，按一次使用或打出的完整实体牌组校验。牌组非空且全部属于目标手牌区、全部符合支付时的颜色才封禁。

在本人的准备阶段触发中，两项均为 `true` 时可再声明 `oppositeColorAfterSlashDamage: true`。原回合的结束阶段开始时，若同一目标已受到发动者在该实际回合造成的【杀】伤害，则追加另一种颜色的手牌限制，立即生效到目标下一个实际回合结束。 [海外服界马岱配置](../../../src/Characters/ma-dai/card-overseas-jie/Skills/card-overseas-jie-ma-dai.rules.json)

`grantDirectedTurnCardPolicy` 的 `armorColorSourceBind` 可将单独声明的 `ignoreArmor` 限定为支付时冻结的实际弃牌颜色。当前防具符合颜色时，该策略对指定使用者与目标生效。

`viewAs.usesPerActualTurn` 除既有出牌路径外，支持单张实体、`extendedUse` / `useOnly`、牌堆顶费用的原生【闪】使用。实际响应付款与出牌付款共用限次账本；只是打出、代供和其他响应方向不因此获得使用许可。`usageGroup` 可让不同属性的【杀】共用牌名额度，实体同名牌的使用不消耗该转换额度。

## 猜同类手牌数

`guessMatchingHandCount` 放在已注册的 `cardUseCommitted` 观察者的第一步。启用 `singleActionInstance` 和 `includeResponseUses`，每次用牌至多提问一次。`maxStreak` 限制连续猜对次数，`resultBind` 保存当前连续次数，`outcomeBind` 保存猜测与实际数量的绝对差。后续 `amountExpr` 和 `condition.expr` 通过 `["number", "绑定名"]` 读取结果。

同一用牌窗口内，`useVirtualSlash` 使用 `target: owner` 并指定 `targetRef: { kind: eventSource }` 时，技能拥有者向用牌人出【杀】。将 `targetRef` 换成 `actorRef` 可令用牌人向拥有者出【杀】。两项互斥。参见[费曜的配置](../../../src/Characters/fei-yao/card/Skills/card-fei-yao.rules.json)和[原生结算契约](contracts/USE_RESOLUTION.md#native-execution-and-typed-returns)。

## 选择本阶段用牌花色

主动技的 `choosePlaySuit` 向拥有者列出本次出牌阶段各花色的实际用牌数。只统计拥有者使用时的生效花色，无花色牌不计入四种花色。可以选零次的花色。`resultBind` 同时提供花色选项和 `["choiceNumber", "绑定名"]`，后续操作读取确认时的数值。`oncePerPhase: true` 会隐藏本阶段该入口已选过的花色，入口次数上限最多为四次。

`boundCardSuitMatchesChoice` 可比较此前公开展示的单牌，或本人通过 `selectAndMoveOwnedCard` 弃置的一张牌。弃牌须设置 `freezeMovedCardSuit` 和 `awaitMovementTriggers`，比较使用弃置时冻结的生效花色。`addPhaseUse` 为当前入口增加一次可用次数，`maximum` 指增加后的总上限。它要求独立的固定 `usesPerPhase`，同一入口只能声明一次。[邴原的配置](../../../src/Characters/bing-yuan/mobile/Skills/mobile-bing-yuan.rules.json)展示了如何按选定花色摸牌并在匹配时追加次数。

## 按花色限制转化次数

固定两至四张手牌当【杀】的 `viewAs` 可声明 `eachInputSuitOncePerPhase`、`distanceUnlimited`、`ignoreSlashLimit`。三项分别控制每种牌面花色的阶段次数、距离和普通【杀】次数。只允许主动出牌，须由单个 `useSelectedCardsAs` 主动技以其他存活角色为目标。声明花色次数时主动技同时设置 `selectedCardsDistinctSuits: true`。实际用牌时一次扣去所有材料花色。参见[董绾的配置](../../../src/Characters/dong-wan/card/Skills/card-dong-wan.rules.json)和[用牌合法性](contracts/USE_LEGALITY.md#quotas-directed-rights-and-attack-range)。

逐个目标区分命中结果时，在 `cardUseCompleted` 指明 `ownerRelation: conversionSource`、`sourceSkillId` 和 `sourceViewAsId`。条件 `cardUseDamagedEventTarget` 判断该目标实际受到的伤害。`loseHp` 可用 `target: owner` 配合 `targetRef: { kind: eventTarget }` 令该目标失去体力。参见[原生结算契约](contracts/USE_RESOLUTION.md#native-execution-and-typed-returns)。

## 原生动作与零实体牌

零实体动作由具体策略和生产入口授权，材料为空，仍走原生响应、效果和完成返回。真实使用者、材料提供者、请求者和父窗口见[用牌结算](contracts/USE_RESOLUTION.md#native-execution-and-typed-returns)。

`drawTurnOwnerThenDiscardMaximumHandForDodge` 可用 `zones` 指定手牌、装备或判定区域的非空子集。摸牌后按在场角色的手牌数确定最大值，再对并列最多的角色筛选可弃的牌。省略 `zones` 时沿用既有的三个区域。选中其他角色的手牌时仅显示暗置牌位。

## 目标与角色

目标选择支持单人、多人及有序组合。`livingPairDistinct` 为两名互异的存活角色，顺序保留；`selectedFirst`/`selectedSecond` 在能力允许时分别引用来源与去向。借刀杀人使用持武器者与其攻击目标的完整有序对，不能拆成彼此独立的目标。

`selectTargets` 配合 `minimumTargets`、`maximumTargets` 及允许的 `numberExpression` 冻结选择范围；执行时仍处理死亡和失效。选中的集合不是任意后续动作都可消费的目标集合，每种操作有自己的校验。

直接 `selectTargets` 可用 `maximumTargetsExpr` 引用已绑定的整数。候选提示和提交按同一个表达式校验，并受静态上限和可选角色数约束。

用牌目标修改必须绑定当前动作和原拥有帧。`addCurrentCardUseTarget` 可在受支持的唯一杀目标窗口由该目标拥有者驱动；`replaceCurrentCardUseActor` 仍要求当前使用者身份。不能据此任意篡改牌的来源或增加不合法目标。

`protectOtherSoleCardTarget` 用于 `cardUseTargetsFinalized` 的可选观察者触发。`allowEqualHp` 允许唯一目标与保护者当前体力相同。`requireDistinctActorAndTarget` 要求实际用牌者与唯一目标互异。两项均默认为 `false`。用牌者和唯一目标始终是保护者以外的角色。 [用牌准入](contracts/USE_LEGALITY.md#target-eligibility-and-action-restrictions)

`selfOnly` 目标限制可显式绑定 `SubjectSeat`；未指定时作用于授予者。它与 `TargetSeat` 的指定目标策略分开，避免把“使他只能指定自己”错误授予给技能拥有者。

## 跨拥有者贡献

`contributions[]` 表达“拥有者持有技能，符合资格的其他出牌角色交一张自己的实体手牌给拥有者”。

| 字段 | 合同 |
| --- | --- |
| `id` | 与同一技能的主动绑定共用身份命名空间 |
| `providerFactions` | 非空且不重复的实际提供者势力 |
| `ownerRole` | 拥有者资格，例如 `lord`；本人不能向自己贡献 |
| `cardKinds`、`cardSuits` | 对提供者实体手牌取并集匹配；两数组不能同时为空 |
| `usesPerPlayPhase` | 按提供者、拥有者、SkillId 和绑定记录实际出牌阶段额度 |

命令携带独立技能拥有者座位。提交时复验人物、势力、技能实例、实体来源与次数，再以真实移动进入接收者手牌。黄天的不同规则版本分别配置牌过滤，见[张角规则](../generals/ZHANG_JIAO_JUDGMENT_MIGRATION.md)。贡献能力不替代护驾、激将等响应供牌链。

## 观察与收益

`cardActionRankDividesPreviousActualUse` 用于 `cardUseCommitted` 的 `actor` 条件。上张和本张均有正点数，且上张点数能被本张整除时满足。按本次声明之前紧邻的本人实际用牌计算，不能推迟到效果结算时重算。参见[移动版裴秀](../sources/mobile-pei-xiu.md)。

`cardActionMatchesPreviousActualUse` 用于 `cardUseCommitted` 的 `actor` 条件。比较本人此次与上一次实际用牌声明时的有效花色或正点数，任一相同即满足。沿用跨回合的[实际用牌顺序](contracts/USE_RESOLUTION.md#actual-use-and-phase-history)，在候选生成时固定结果。已登记响应使用契约的技能可用 `includeResponseUses: true` 将本人响应使用的牌也作为触发时机。只在出牌阶段比较的技能继续使用 `cardActionMatchesPreviousPlayCard`。

`cardUseTargetsFinalized`、`cardResponseAccepted` 等窗口消费规范化动作与对抗主体。冲阵的“对方”来自原生请求上下文，供牌者、伤害来源和回合角色都不能直接替代它。

`restoreLimitedTriggerOnMatchingDiscardRank` 在 `cardUseCommitted` 窗口结束本次技能。`sourceBind` 引用本帧已支付且等完移动子结算的单张本人手牌或装备弃置。比较支付牌的牌面点数与原用牌动作冻结的有效点数。`skillId` 和 `triggerId` 指向有 `Limited` 标签且每局只能发动一次的独立可选触发。两牌同点时，清除持有实例已消耗的本局次数。 [界关平规则](../sources/card-anniversary-jie-guan-ping.md)

材料申领、回收及无效化分别见[材料所有权](contracts/MATERIALS_AND_MOVEMENT.md#claims-deliveries-and-retirement)和[响应及失效](contracts/RESPONSES_AND_VISIBILITY.md#card-action-invalidation)。

## 已签发的用牌加伤

```json
{"op":"addCurrentCardDamage","target":"owner","targetScope":"currentTarget",
 "amount":1,"cardKinds":["slash","fireSlash","thunderSlash"],"damageLayer":"cardDamage",
 "condition":{"kind":"expression","expr":[">=",["windowHp","eventTarget"],["windowHp","owner"]]}}
```

`targetScope` 默认为 `use`，也可指定 `currentTarget`；后者按原窗口目标签发，不限制为杀。`amountExpr` 与 `amount` 互斥，复用既有整数求值和未知值处理。`cardKinds` 可限制实际伤害牌种，完整旧杀族的寒冰杀匹配仍用共同匹配函数；未指定则不限制。`damageLayer` 默认为 `additionalDamage`，`cardDamage` 同时参与牌伤害层计算。

该动作接在真实用牌的 committed、finalized 或 Slash-before-response 窗口；当前目标范围要求后两者。数值在步骤执行时确定，归原用牌帧；具体伤害结算读取共同调整，连环传播继承已确定的伤害，不再加一次。修改当前伤害仍使用原伤害操作。技能的资格、成本和后续惩罚分别保留在它们的原窗口。

## 本次用牌的响应规则

`offerSameTypeDifferentNameOrExtraTarget` 可以声明 `forbidAddedTargetResponse`。默认关闭。开启时，正式目标窗口限于四种【杀】，旧式虚拟【杀】使用 `otherActualUseTargeted`。仅在追加目标成功后向本次用牌签发该座位的禁响应规则。原目标和交牌者不受影响。参见[一将成名界伏皇后](../../../src/Characters/fu-huang-hou/card-anniversary-jie/Skills/card-anniversary-jie-fu-huang-hou.rules.json)。

`issueCurrentResponseRule` 在原 `CardUseCommitted`、`CardUseTargetsFinalized` 或 `SlashBeforeResponse` 窗口给真实用牌签发一行规则；不重新发动源技能、不模拟一个用牌帧。最低响应数按 max 合并，`forbid` 按 OR 合并。

```json
{ "op": "issueCurrentResponseRule", "target": "owner", "minimum": 2,
  "actorRef": {"kind":"eventSource"}, "opponentRef": {"kind":"eventSource"},
  "incomingKinds": ["duel"], "requiredKinds": ["slash"],
  "condition": {"kind":"choiceIs","choiceBind":"response-kind","optionId":"duel"} }
```

`audience` 默认 `targets`，`all` 包含原使用者和非目标无懈候选。`actorRef`、`opponentRef`、`responderRef` 可冻结 owner/eventSource/eventTarget，后者只限制该角色；没有声明则不增加这项过滤。`incomingKinds`、`requiredKinds` 限制响应牌种对，`matchUseKind` 另要求本次原牌种类与 incoming 一致。`while` 复用响应规则公开事实的表达式子集，在实际查询时读逻辑响应者和原使用者，不把材料提供者当成响应者。

`while` 的 `eventSource` 是原用牌者，`eventTarget` 是逻辑响应者。如 `["<=",["handCount","eventTarget"],["handCount","eventSource"]]` 比较实时手牌数量；`handPrintedSuitCount` 可比较印刷花色。该作用域只能读取受支持的角色事实。声明依赖原 `CardUse`，单独决斗、反无懈节点和濒死救援保留自己的协议。[原生响应契约](contracts/RESPONSES_AND_VISIBILITY.md#response-requirements-and-applied-relations)

## 原杀转移的付款范围声明

`selectAndMoveOwnedCard` 的 `slashRedirectPostCostRange: true` 声明这次本人手牌／装备弃置与原杀转移目标的范围约束。它用于 `slashTargetRedirecting` 窗口；绑定以 `selectTarget` 的 `slashRedirectable` 目标选择开始，下一步就是该付款，后面由 `redirectCurrentAttack` 消费同一选中目标：

```json
[
  {"op":"selectTarget","target":"owner","targetKind":"slashRedirectable"},
  {"op":"selectAndMoveOwnedCard","target":"owner",
   "chooserRef":{"kind":"owner"},"cardOwnerRef":{"kind":"owner"},
   "zones":["hand","equipment"],"count":1,"destination":"discardPile",
   "awaitMovementTriggers":true,"slashRedirectPostCostRange":true},
  {"op":"redirectCurrentAttack","target":"selectedTarget"}
]
```

加载器编译三项指令的关联，不要求整段程序恰好三步。付款可保留原有的 `resultBind`／`freezeMovedCardSuit`；付款与转移之间可放不改变选中目标、不插入独立阶段的真实效果，转移后也可继续其他效果。关联中的选择、付款和转移必须无条件，付款固定为一张本人手牌或装备并等待移动子结算；静态牌种、类别、花色过滤可复用，动态 `countExpr`、`exceptBind` 和 `suitFrom` 尚不支持；初始选择不附带区域、标记、actorRef 或 targetSetExpr 筛选，加载器明确拒绝这些未组合的形状。

目标先要求有可配对的材料。支付装备时以移去该实体后的攻击范围复验；原目标在付费子窗后失效时恢复原杀，已支付材料不退还。[准入与范围](contracts/USE_LEGALITY.md#quotas-directed-rights-and-attack-range)

## 原指令的原生用牌结果

`useVirtualSlash`、`useVirtualCard`、`offerUnlimitedVirtualSlash`、`offerVirtualSlashOrDraw` 可选 `resultBind`，命名空间与其他帧绑定互斥。后续 `["useResultTargets","bind"]`返回该次原生完成执行目标的角色集合；原结果另保存有序槽位，表达式集合按首次出现去重。没有发行或尚未完成为 unknown，已完成但所有目标取消为空集合。

```json
{"op":"useVirtualSlash","target":"selectedTarget","resultBind":"attack"}
```

后续条件可用 `["count",["useResultTargets","attack"],true]` 判断目标数，或用 `filter`、`intersect` 与存活角色集合组合。结果不隐式替换父 `selectedTarget`。需要后续选择实际目标时，由 JSON 显式 `selectTargets`／`targetSetExpr`／`replaceSelection` 表达；`anyLiving` 配合 `allTargets` 可自动消费已经由表达式限定的存活目标集合，`minimumTargets:1` / `maximumTargets:1` 保留单目标资源契约，超限不会任取第一名。

同一次真实用牌只交付一个结果，循环的下一次发行清除旧绑定。[原生完成目标](contracts/USE_RESOLUTION.md#native-execution-and-typed-returns)
