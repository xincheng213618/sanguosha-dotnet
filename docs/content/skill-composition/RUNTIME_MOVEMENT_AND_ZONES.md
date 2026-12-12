# 牌绑定、移动与拥有牌区

实体位置由牌区存储和统一移动入口维护。通用移动边界见[材料与移动契约](contracts/MATERIALS_AND_MOVEMENT.md)，程序入口见[运行时](RUNTIME.md)。

## 具名绑定

`captureSelectedCards`、区域捕获、亮牌、私有看牌、判定结果及实际摸牌可通过 `resultBind` 产生牌集合。绑定保存真实实体与声明时的来源，不用数量替代牌。`sourceBind` 引用已有结果，`exceptBind` 等集合操作只能组合合法来源。

固定张数的 `draw` 可用 `choiceIs` 限定并同时声明 `resultBind` 和 `awaitMovementTriggers: true`。只有进入该分支才会产生实际摸牌绑定，消费该绑定的程序须沿用分支条件。

[备预](../../../src/Characters/sima-fu/anniversary/Runtime/Beiyu.cs)在补牌后执行 `placeHandSuitAtBottom`。原技能帧保留手牌实体、入区记录、有效花色与已选顺序。仅本人可见的选牌过程中不移动实体。全部确定后一次性暗置于牌堆底，等待失牌触发，再结束技能。

`draw` 同时设置 `fromBottom: true` 和 `awaitMovementTriggers: true` 后，本次摸牌从牌堆底取牌，保留摸牌替换和洗牌流程。该指令不能附加 `replacementSuits` 筛选。后续指令在摸牌及其子结算完成后读取手牌。[督持](../../../src/Characters/sima-fu/anniversary/Skills/anniversary-sima-fu.rules.json)用 `selectOwnedCards` 绑定此时的全部手牌并用 `revealBoundCards` 展示，再以 `boundCardsSameColor` 为 `nullifyCurrentCardEffect` 的条件。只有绑定非空且颜色一致，当前牌才对技能拥有者无效。

`selectCardSubset` 从绑定中选择子集。通常最多枚举 8 张候选牌。若最少和最多均为 1 且未要求每种花色选一张，则逐张筛选，可处理由体力值等动态决定大小的来源。此时显式启用 `allowFewerWhenInsufficient` 后，空来源直接绑定空结果并继续。要求 `availableAtSourceOnly` 的交牌步骤仍在原区域已无候选时终止。完整排列、私有顺序选择与普通无序子集分开校验，不能含重复或漏牌。

`holdTargetCards` 的结果只包含此次扣置的牌。以[一将成名界徐盛](../../../src/Characters/xu-sheng/card-anniversary-jie/Skills/card-anniversary-jie-xu-sheng.rules.json)为例，先按类别分别绑定锦囊和装备，私下选出一张装备移动到弃牌堆，再按原锦囊绑定的张数判断是否摸牌。扣置区全体可见张数，原持有者可查看牌面，选择者只在私选期间看到本次候选装备。

`boundCardsMatchKinds`、类别/花色过滤、同色及绑定数量都使用对应的实体事实与有效牌面规则。绑定有效不意味着实体永久留在原区域；消费时复验真实当前位置和已消费身份。

## 移动与付款

`discardEquipmentAndResolveJiqiao` 接在本人出牌阶段开始时的 `selectOwnedCards` 后。默认只允许装备牌，保留选择零张时不付款的处理。设置 `allowNonEquipmentCost: true` 时，发动后从手牌和装备区至少选一张，不设牌名或花色限制。付款时冻结实际牌数和其中的装备牌数，按两数之和亮出牌堆顶的牌。所有版本都在弃牌引起的结算完成后才亮牌，取得仍在处理区的非装备牌，将剩余牌移入弃牌堆。[界版配置](../../../src/Characters/huang-yueying/card-jie-sp/Skills/card-jie-sp-huang-yueying.rules.json) · [OL 配置](../../../src/Characters/huang-yueying/ol-sp/Skills/ol-sp-huang-yueying.rules.json)

`cardsMoved` 的 `perOtherOwnerLoss` 在拥有者的实际回合内，按其他角色每批一次的失牌触发。固定使用 `subject: "owner"`、`sourceZones: ["hand", "equipment"]`，不附加移动筛选。`eventSource` 是该批次的原持有人，`grantNextDamageTakenBonus` 可对其发放本回合下一次受伤的加值。[诱战配置](../../../src/Characters/wu-ban/card/Skills/card-wu-ban.rules.json)

`selectAndMoveOwnedCard` 的 `excludeDiscardPhaseSuits: true` 仅用于 `discardPhaseEnded`。由拥有者本人从手牌或装备区必选一张牌弃置，设置 `awaitMovementTriggers: true`，不叠加其他花色条件。按拥有者的有效花色排除无花色牌和回合角色本弃牌阶段已弃过的花色。该阶段没有弃牌时四种花色均可选。[摇佩配置](../../../src/Characters/wang-tao/card/Skills/card-wang-tao.rules.json)

`moveBoundCards` 将允许的实体移到明确目的地；实际移动先整体验证来源、目标、重复 ID 和装备槽位，再整体生效。`awaitMovementTriggers` 为受支持的目的地声明等待移牌后子结算，完成后返回原程序帧。不同操作的目的地与可等待组合由描述符限制。

`selectAndMoveOwnedCard` 明确 `cardOwnerRef`、`zones`、牌型/花色过滤、目的地及接收者。自己的精确手牌和他人的不透明手牌位使用不同私有投影。手牌观察不自动授权移动；公开装备/判定牌的精确 ID 也不授权读取其他区域。

当 `destination` 为 `drawPileTop` 时，`chooserRef` 为 `owner`，选择一张牌并声明 `resultBind` 和 `awaitMovementTriggers: true`。选择自己的牌仅限手牌。选择用牌者（`cardOwnerRef: actor`）的牌须由 `choiceIs` 分支开启，`zones` 可以只含 `hand`，也可以同时包含 `hand`、`equipment`、`judgment`。选择用牌者的牌时不得按类别、牌名或花色过滤，也不得冻结所选牌的花色。使用者手牌仍按暗位选择，装备与判定牌使用选择者可见的牌面。

伤害后的 `selectAndMoveOwnedCard` 可以让 `chooserRef` 和 `cardOwnerRef` 同时为 `turnOwner`。此用法从该角色的手牌选择一张，使用 `ownerPersistentZone` 和 `destinationZone` 放入技能拥有者的持续牌区，并等待移牌子结算。

`bindRandomOwnedZoneCards` 在发动时按 `zone`、`sampleDivisor` 和 `resultBind` 取样。数量为该牌区实体数除以 `sampleDivisor` 后向上取整，最小除数为二。它只绑定不同的实体和原牌区。随后用 `moveBoundCards` 提交移动。普通发动入口需要对应牌区至少有一张牌。

`selectedTargetCorrespondingZone` 把判定区牌放入接收者判定区，或装备牌置入其对应装备槽；`targetRef` 必填。装备/判定区是其基础来源；允许手牌来源时，必须仅筛选装备类别并声明 `prohibitReplacingEquipment: true`，例如直谏。槽位合法性、已有装备处理与离场后果由原生规则负责。置入不是一次使用装备牌，不能伪造装备使用触发。

一次性弃置多张时，原帧暂存已选未付的实体，选择完成后统一移动。规则规定逐张弃置时，每次支付后先处理该次子结算。[桌面选择方式](../../LOCAL_PLAY.md)

主动技已从手牌或装备区选定固定一至两张牌时，`captureSelectedCards` 可以紧接一个同绑定的 `recastBoundCards`。牌的类别由主动技输入筛选。重铸保留每张牌的实际来源，等待移动、摸牌及其子窗口结束后，才继续下一条指令。

可选重铸用 `selectOwnedCards` 声明 `minimumCards: 0`、`maximumCards: null`，并选择拥有者手牌或装备区。下一步用 `recastBoundCards` 声明 `maximumCards: null`，沿用选牌绑定和同一条件。选零张直接结束，非空集合按一次原生重铸结算。

需要从指定公开牌堆重铸时，由带有 `IBoundRecastSource` 的类型化操作在原帧记录选择和准确来源。操作只授权本次选择的牌堆，重铸的执行者、摸牌角色和次数记录仍归发动者。[苏越](../../../src/Characters/su-yue/mobile/Runtime/Zhudian.cs)使用这条路径。普通 `recastBoundCards` 仍只接受自己的手牌和装备。

固定重铸一半手牌（向上取整）用 `selectOwnedCards` 的 `numberExpression: "handHalfCeiling"`，选牌只限拥有者手牌。数量在原选牌提示签发时确定。后续无张数上限的 `recastBoundCards` 沿用该绑定，原生重铸的移动、摸牌及子窗口完成后才继续下一步。

`exchangeSelectedTargetEquipment` 可声明 `targetKind: "livingPairDistinct"`，对已选的两名不同存活角色结算交换。原交换帧负责真实装备移动及其子结算，后续步骤再读取现场装备数或体力。交换后的表达式分支可用 `selectOwnedCards` 选择本人的可弃牌，紧接一个等待子窗的 `moveBoundCards` 弃置步骤；两步须使用同一个表达式条件和对应绑定。

### 废除装备栏与使用牌堆装备

`abolishEquipmentSlot` 由技能拥有者选择一个可用栏并废除，`resultBind` 在原技能帧记录支付的副类别。触发条件中的 `currentAvailableEquipmentSlotCount` 是窗口建立时的可用栏数。`draw` 的同名 `numberExpression` 读取执行摸牌时受益人的可用栏数，包含刚结算的废栏或恢复。

`useRandomDeckEquipment` 可成对指定 `sourceBind` 和 `outcomeBind`。前者必须来自较早的 `abolishEquipmentSlot`，后者记录 `used`、`unavailable` 或 `missing`，供 `choiceIs` 分支使用。这种写法要求先用 `selectTarget` 无条件选定一名 `otherLiving`，使用步骤填 `target: owner`、不设 `targetRef`。`resultBind` 仍记录实际使用的牌。缺牌与有牌但不能使用分别处理。见[险卫](../../../src/Characters/cao-an-min/card/Skills/card-cao-an-min.rules.json)。

## 公开与私有牌堆

`exchangePublicPile` 从手牌或装备区选牌与指定的公开牌堆等量交换。`minimumCards` 默认为 0，允许直接结束选牌。设为 1 时，若持有人没有可换入的牌，跳过触发。发动后必须至少选一张才能结束换入步骤，上限仍由该牌堆的实际牌数决定。

Authority、Field、创、PrivateReserve 等拥有区域按已注册能力管理，数量公开程度、牌面可见者、清理与返还分别声明。不能凭技能文案中的“所有牌”把这些区域自动并入普通手牌/装备/判定区集合。

牌堆顶/底的私有看牌与重排保存实际租约、顺序和来源。`drawPileBottom` 需要准确剩余集合及完整排列；牌源不足按明确配置处理。私有牌面只投影给有权角色，公开移动只发布允许的数量或牌面。

公开寄存区 `publicDeferredPile` 可接收另一名角色用 `selectOwnedCards` 选定的至多三张手牌或装备。下一回合取回用 `depositBoundCardsUntilNextTurn`。仅在当前出牌阶段存放时，在 `playPhaseStarting` 用 `depositBoundCardsUntilPlayEnd`，同技能在本人 `cardUseCommitted` 时配对使用以下两步。

```json
[
  { "op": "spendDeferredCardByUseSuit", "target": "owner" },
  { "op": "draw", "target": "selectedTargets", "amount": 1, "awaitMovementTriggers": true }
]
```

第一步按本次用牌的有效花色从对应公开寄存区移去一张牌。同花色时由使用者选择，摸牌名单为本人和存活的提供者。没有同花色时随机移去一张，只有本人摸牌。移动触发结算完后按名单逐人摸牌。该出牌阶段结束时将余牌置入弃牌堆。参见[界孙登](../../../src/Characters/sun-deng/classic/Skills/classic-sun-deng.rules.json)。

七星、谦逊的查看与选择见[私有牌堆交互](PRIVATE_RESERVE_INTERACTION.md)。

### 私看后放回牌堆

`revealTopCards` 的 `numberExpression: remainingTurnUsesIncludingCurrent` 须在有名回合触发的第一步使用，固定上限为 1 到 4。次数已在接受发动时扣除，本次张数等于剩余额度加一。`moveBoundCards` 的 `destination: drawPileTopOrBottom` 只处理同根私看集合扣除 `exceptBind` 后的余牌，根集合上限四张。无余牌时继续，否则拥有者可将余牌原序放回顶部，或指定全部余牌从底向上的顺序。

### 本回合进入弃牌堆的实体

`discardPileReceived` 使用 `subject: owner`、`discardOwnerScope: own`、`movementOccurrence: perBatch`、`suits` 且不限定来源或弃置原因时，按手牌或装备离区时的有效花色和原持有人认定，经处理区的用牌、打出也计入。只要本批有匹配项就触发一次。

`selectTarget` 的 `declineEndsBinding: true` 允许不选并结束本绑定，使用时必须已处理待清理的牌。后接同条件的 `selectTurnDiscards` 时，候选不足 `amount` 张或没有合法目标也直接结束。拥有者逐张选择 1 到 20 张不同的实体，选齐后交由 `selectedTarget` 一次获得。[暗织](../../../src/Characters/xue-ling-yun/card/Skills/card-xue-ling-yun.rules.json) 将此数量定为二。

## 绑定后分配

```json
{ "op": "selectPublicPile", "target": "owner", "amount": 4,
  "skillIds": ["classic:bizhuan"], "resultBind": "pile" }
```

`distributeBoundCards` 的 `sourceBind` 接受原始 `selectPublicPile` 输出，可用 `targetKind:"otherLiving"` 与表达式条件。条件在发行时检查一次，已付子窗后从原游标继续，绑定只消费一次。

`distributeOwnedCards` 可用 `onePerSelectedTarget: true` 将主动提交的等量牌与其他角色逐一分配。先以 `captureSelectedCards` 绑定这批牌，并在分配前公开展示。每张牌和每名角色只能分配一次。全部配对确认后才交牌，`resultBind` 记录实际交到原受领者手牌区的实体和各自的目的地。 [海外势于吉配置](../../../src/Characters/yu-ji/mobile-overseas-shi/Skills/card-overseas-shi-yu-ji.rules.json)

## 实际移牌结果

`grantTurnOwnerSlashFromDiscard` 紧跟在无条件且等待移动子结算的 `moveBoundCards` 后。后者须以弃牌堆为目的地。前者的 `sourceBind` 引用后者的 `resultBind`。声明 `target: owner` 指明技能来源，受益者由实际回合确定。每张实际支付的牌为当前回合角色本回合增加一次出杀次数。[拒降配置](../../../src/Characters/zhu-jun/shan-ol/Skills/shan-zhu-jun.rules.json)

`drawUntilHandSuitCount` 读取刚结束的 `moveBoundCards` 弃置结果。主动步骤依次捕获已选牌、弃置并等待移动子结算，然后逐张摸牌。每次摸牌和子结算返回后重新检查拥有者当前手牌的印刷花色数，直至达到支付张数。 [结算边界](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)

`resolvePrepDiscardOrImmediateDraw` 可声明 `discardRewardRequiresNoEquipment: true`，在自己的准备或结束阶段使用。原帧按实际支付的牌类别决定是否给出奖励，装备牌从手牌区或装备区支付时均计入。实际弃牌全部是非装备牌时，技能拥有者在弃置自己一张牌和令原目标立即摸等量牌之间选择。

普通同步移牌可将真正移动的实体写入一个新绑定，后续数量读取与原选择分开：

```json
{ "op":"moveBoundCards", "target":"owner", "sourceBind":"cost", "destination":"discardPile", "resultBind":"moved", "awaitMovementTriggers":true }
{ "op":"draw", "target":"owner", "amountExpr":["boundCount","moved"] }
```

`resultBind` 目前仅用于无条件的 discardPile／ownerHand／drawPileTop 路径，必须与输入、排除及其他绑定不同名。实际零张也产生空结果，`boundCount` 为零而不是未知。原输入绑定不变；全手牌选择等奖励继续读取原选择语义。

结果按输入顺序记录实际移动及去向，后续转移不刷新绑定。输出是私有观察绑定，不授予付款或清理权。底部排序、指定目标赠牌和专用牌区没有这一结果字段。

## 接受材料后再履约

需要在展示或其他子窗之前接受材料时，先捕获集合，再明确签发原帧承诺：

```json
{ "op":"acceptBoundCardMovement", "target":"owner", "sourceBind":"candidates", "resultBind":"accepted", "destination":"discardPile",
  "continuation":{"sourceLoss":"retain","ownerDeath":"drain"} }
{ "op":"revealBoundCards", "target":"owner", "sourceBind":"witnesses" }
{ "op":"moveBoundCards", "target":"owner", "sourceBind":"accepted", "destination":"discardPile", "resultBind":"actual", "awaitMovementTriggers":true }
{ "op":"draw", "target":"owner", "amountExpr":["+",["boundCount","actual"],["boundCount","actual"]], "condition":{"kind":"expression","expr":["alive","owner"]} }
```

接受操作当前只支持本人可弃材料到 discardPile。`OwnDiscardQueries` 在接受时校验材料；接受集合为空则取消。后面的原目的地付款必须为单次、无条件步骤，不能把接受绑定转赠、筛分或重复消费。接受时冻结实体与来源；展示返回后仅过滤已离开原来源的实体，不重判见证、牌名或弃牌资格。真正移动的结果由 `actual` 绑定回答。

`sourceLoss` 可为 stop／retain，`ownerDeath` 可为 stop／drain，分别缺省 stop。retain 让本次已接受程序继续履约，不是重新授予技能。drain 排空已发出的原 post 窗口，只完成原承诺的付款，不新发摸牌、选择或其他步骤；原帧仍负责子返回与游标，观察绑定本身不创造这些权限。

## 可选绑定给牌

`giveBoundCard` 可声明 `targetSetExpr`，在 `anyLiving`／`otherLiving` 的当前目标域内再筛选。提示和回答都使用原程序 world 求值；表达式未知时没有可猜测的收牌人。它只给原绑定中当前仍处于原来源区域的实体，空绑定直接结束，保留选项仍可跳过；实体离开后又回到同一区域依旧可给。需要锁定原驻留的规则应另用 `cardStillAtSource` 过滤。

`awaitMovementTriggers: true` 在实际给牌后等待原移动子窗。[指令交付与调用](contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)

## 通用移牌的给予语义

`cardsMoved` 的 `movementOccurrence:"perOwnerCardsObtained"` 用于其他角色实际取得技能拥有者的牌。声明 `subject:"owner"`，在 `sourceZones` 列出 `hand` 或 `equipment`。同一批次同一接收者的一组取得只触发一次。明确的给予不计入这个触发。

`selectAndMoveOwnedCard` 和 `moveBoundCards` 可以声明 `"giveBy":"owner"`、`"giveBy":"selectedTarget"` 或 `"giveBy":"materialOwner"`，表示原技能所有者、已选角色或原材料共同持有人是逻辑给予者。只支持手牌目的地；省略时仍是普通移动。显式给予可以有非手牌来源，不能把普通获得／交换按同一物理路线自动提升为给予。

另一名角色的出牌阶段开始时，向阶段角色进行的最后一次等待式给予，可通过 `phaseEndIfNoDamage` 指定同技能的阶段末绑定。交牌后绑定归原实际出牌阶段。阶段角色确实造成伤害时取消，否则在原阶段结束时执行，即便给予者已失去该技能。

所选角色按既有参与者绑定校验；materialOwner 必须能从原材料得到唯一实际持有人，没有持有人的牌堆材料应明确声明真正的 giver。内建 `giveBoundCard` 等给予节点保留自己的逻辑给予者，不重复填写声明。

主公在身份模式的出牌阶段可用 `collectFactionGifts` 依座次询问其他指定势力的角色。它单独占用一个无需选择牌和目标的主动技能入口。每名角色可交给主公一张符合要求的手牌，交牌结算后再询问下一人。最后主公可令所有实际交牌者各摸一张牌。

```json
{
  "op": "collectFactionGifts", "target": "owner", "providerFactionId": "shu",
  "requiredKind": "slash", "excludeFromAllHandSkill": "card:anniversary-jie-zhanjue"
}
```

这里的 `slash` 包含属性杀。可选字段 `excludeFromAllHandSkill` 指向使用 `useAllHandCardsAsOrdinaryTrick` 的技能。该技能在本回合排除实际交到手里的对应实体，剩余手牌为空时不能发动。排除不影响其他技能和正常出牌。

给予只记录实际到达原受领者手牌的实体。`cardsMoved` 的 `movementOccurrence:"perNativeGive"` 每次给予触发一次，`subject` 固定为 `owner`（给予者），`eventTarget` 为受领者。该形状不接受纯物理的区域、牌面或理由过滤。[原生给予与精确移动](contracts/MATERIALS_AND_MOVEMENT.md#acquisition-give-and-exact-movement-requests)

```json
{
  "id": "after-give", "window": "cardsMoved", "subject": "owner",
  "movementOccurrence": "perNativeGive", "optional": true,
  "condition": {"kind": "expression", "expr": ["alive", "eventTarget"]},
  "effects": [
    {"op": "selectTarget", "target": "owner", "targetKind": "eventTarget"},
    {"op": "draw", "target": "selectedTarget", "amount": 1}
  ]
}
```

足额区域牌请求复用 `selectAndMoveOwnedCard`：固定 `count` 或 `countExpr` 二选一；新精确请求使用同一 chooserRef／cardOwnerRef、hand／equipment 与 Hand 目的地，要求 resultBind 和 awaitMovementTriggers。可用 exceptBind 排除已绑定实体，onInsufficient 默认 cancelBinding，bindEmpty 则在不足时返回空集合。结果是已经接受的选择，不是实际收到牌，不能以实际 Give 是否出现决定是否再次补偿。

```json
{ "op":"selectAndMoveOwnedCard", "target":"owner",
  "chooserRef":{"kind":"eventTarget"}, "cardOwnerRef":{"kind":"eventTarget"},
  "zones":["hand","equipment"], "destination":"ownerHand",
  "countExpr":["number","count"], "exceptBind":"forbidden",
  "onInsufficient":"bindEmpty", "resultBind":"reply",
  "awaitMovementTriggers":true, "giveBy":"materialOwner" }
```

死亡清理、材料申领和移牌后续接见[材料与移动契约](contracts/MATERIALS_AND_MOVEMENT.md)。玩家快照、事件和 AI 的读取权限见[投影契约](contracts/RUNTIME_BOUNDARIES.md#command-commits-and-public-projections)。
