# 表达式条件

条件用 `{"kind":"expression","expr":[...]}`，数量用整数表达式，集合表达式可读取冻结的牌事实。各字段的适用场景见[技能配置和步骤](RUNTIME_CONFIGURATION.md)。

## 写法

```json
{ "op": "draw", "target": "owner", "amount": 1,
  "condition": { "kind": "expression", "expr":
    ["and", ["alive", "selectedTarget"], ["<", ["handCount", "selectedTarget"], ["maxHp", "selectedTarget"]]] } }
```

`expr` 是 `[运算符, 参数...]` 形式的 JSON 数组，必须是布尔值。条件对象只接受 `kind` 与 `expr`。

| 类型 | 写法 |
| --- | --- |
| 布尔字面量 | `true`、`false` |
| 整数字面量 | -99 到 99 |
| 参与者 | `"owner"`、`"selectedTarget"`（恰好一名已选目标）、`"eventSource"`、`"eventTarget"`；量词内的 `"it"` |
| 参与者集合 | `"living"`（存活角色，座位顺序）、`"livingOthers"`（除拥有者外的存活角色） |
| 逻辑 | `["and", b, b, ...]`、`["or", b, b, ...]`（2–8 项）、`["not", b]` |
| 比较 | `["<" / "<=" / ">" / ">=" / "==" / "!=", i, i]`、`["same", p, p]` |
| 原始队伍 | `["sameTeam", p, p]` 读取实际 TeamId，包含自己；已知角色没有队伍则为假，参与者未知则为未知，不使用 AI 敌友估计 |
| 攻击范围 | `["withinAttackRange", attacker, target]` 读取求值时的实际攻击范围，包含装备和已生效的角色关系。需要在后续子结算中沿用同一次判断时，先用 `captureNumber` 保存结果。 |
| 角色状态 | 布尔：`alive`、`hasHp`、`faceDown`、`chained`；整数：`hp`、`maxHp`、`lostHp`、`handCount`、`handLimit`、`equipmentCount` |
| 窗口冻结事实 | `["windowHp", "owner" / "eventTarget"]`、`["windowHandCount", "owner" / "eventTarget"]` 读取原触发窗口的体力或手牌数；不读取后来子结算改变的现值 |
| 运算 | `["+", i, ...]`、`["min", i, ...]`、`["max", i, ...]`（2–8 项）、`["-", i, i]`、`["floorDiv", i, i]`；`["when", b, i]` 在 b 为真时取 i，否则未知 |
| 绑定读取 | 整数 `["number", "name"]`、`["boundCount", "cards"]`、`["boundSuitCount", "cards"]`、`["boundDistinctSuitCount", "cards"]`、`["boundDistinctRankCount", "cards"]`、`["boundRank", "singleCard"]`。布尔值 `["boundIsEquipment", "singleCard"]`。 |
| 物理牌标记 | `["cardMarkCount", p, "mark-id", "hand"]`，牌区也可为 `"equipment"`；按当前牌区读取永久实体标记 |
| 手牌印刷花色 | `["handPrintedSuitCount", p, "spade"]`，花色也可为 heart/club/diamond/none；只数当前手牌的实体印刷花色，不应用花色改写 |
| 条件授予事实 | `["ruleWounded", p]` 读规则受伤。`["noTreasure", p]` 读宝物栏是否没有实际占用者。`["equipmentSuitCount", p]` 读独立来源改写后的装备花色数。`["publicPileCount", p, "skill:id"]` 读本人该技能全部来源的公共堆实体数 |
| 持久牌区牌数 | `["ownerPersistentZoneCount", "authority"]` 读取技能拥有者当前指定持久牌区的实体数。接受 `authority`、`buquWound`、`chunlao`、`privateReserve`、`woodenOxGrain`。需要跨选择保留该数值时，先用 `captureNumber` 绑定。 |
| 量词 | `["all", set, b]`、`["any", set, b]` 返回布尔；`["count", set, b]` 返回整数；`b` 内用 `"it"` 表示当前成员 |

加载器校验运算符、参数数目、类型、字面量范围和深度上限（12 层）。`it` 只在角色集合谓词内有效。完整语法见 [ProgramExpressions](../../../src/CardGame.Core/ProgramExpressions.cs)。

## 求值语义

- 普通角色状态在步骤执行时读取当前公开状态；先完成的摸牌、移动及其子结算会影响后续步骤的判断。显式 `windowHp` / `windowHandCount` 使用原 `WindowContext.Facts`；缺少窗口/目标或体力未定义、尚未选择体力池时返回未知。AI 也只使用提供给它的同一冻结事实，没有窗口时不猜测。
- 三值逻辑：缺失的参与者（例如未选目标、事件没有来源）、未定义体力（`hp`、`lostHp`）以及未知集合都是“未知”。比较与运算遇到未知返回未知；`not` 保持未知；`and` 遇到确定的假即为假，`or` 遇到确定的真即为真；整个条件最终为未知时按假处理并跳过步骤。
- 因此需要“没有体力值的角色不参与比较”时要明确写出，例如 `["or", ["not", ["hasHp", "it"]], ["<", ["hp", "it"], ["hp", "owner"]]]`。

- 表达式只读。AI 缺少上下文提供的参与者、集合或已授权事实时使用未知值。

- `handLimit` 读取实际规则计算后的手牌上限；AI 只在公开上下文提供该值时使用。`floorDiv` 按数学意义向下取整，除零或商超出整数范围返回未知。未选定独立体力池而两个体力值不同时，`hp`、`lostHp` 也返回未知，不能默认选择其中一人；这与隐匿角色的 `hasHp=false` 不同。

## 适用范围

布尔表达式可用于效果步骤的 `condition`（包括 `all`/`any`/`not` 组合内）。`skillStates` 的 `when` / `while` 与 `skillState.match.filter` 使用同一求值器，加载器分别限制为该上下文能够提供的只读事实；它们不借用运行中的程序帧。其他入口是否接受表达式仍由各自加载边界决定。整数表达式还可以用于下述数量字段。

`skillGrants[].while` 支持 `owner`、量词 `it` 和 `living` / `livingOthers`，不能访问原帧绑定、选项、事件参与者或窗口冻结事实。`ruleWounded`、`noTreasure`、`equipmentSuitCount` 可用于效果和条件授予，不能用于原始的受体持续限制条件。`publicPileCount` 在已知空堆时返回零，缺少参与者或查询权限时未知。[条件授予契约](contracts/SKILLS_AND_STATES.md#skill-changes-and-availability)

## 按回合和时点读取真实用牌

触发条件在其资格阶段求值，可读取原窗口截点或明确的当前点。没有窗口截点时 `window` 和 `currentUse` 返回未知。触发资格不提供程序绑定、选项或牌绑定。

| 写法 | 结果 |
|---|---|
| `["cardUses","window","latest"]` | 原窗口截点每次用牌的最新已知事实 |
| `["cardUses","now","observations"]` | 当前实际回合逐次采样的事实；后续取消不抹除旧观察 |
| `["cardUses","window","confirmations"]` | 原窗口截点以前每次真实原生目标确认的快照，按确认发生顺序；目标未改变也保留真实确认 |
| `["cardUses","window","accepted"]` | 原接受成员与顺序不变，actor／targets 读取截点时已知值；主要目标及 finalized／completed 状态取截至截点已达到的阶段 |
| `["cardUses","window","finalizations"]` | 按首次 finalized 发生顺序读取不可变快照，主要目标取当时的规范化结果；后来更新或完成不回写 |
| `"currentUse"` / `"use"` | 当前窗口用牌／事实集合谓词中的成员 |
| `["useActor",fact]` / `["useDeclarer",fact]` | 采样时使用者／首次接受者，均不等于材料提供者 |
| `["useTargets",fact]` | Latest／Observations 为完整 designated 目标；Confirmations 为原 TargetsConfirmed 的 raw 目标 |
| `["useConfirmedTargets",fact]` | 最近一次真实确认的原始完整目标；没有确认元数据则未知 |
| `["usePrimaryTargets",fact]` | 按视图读取规范化主要目标：latest／observations 是最近确认，accepted 是已达 finalized／completed 阶段，finalizations 是首次 finalized；借刀只取持刀者，区别于包含 victim 的 raw 目标 |
| `["useKindIs",fact,["slash","fireSlash","thunderSlash"]]` | 匹配原生声明时牌种，不读后来改写的 EffectiveKind；数组使用共同 ProgramCardKindMatch，完整旧杀族包含冰杀，单项 slash 仍仅普通杀 |
| `["usePhaseIs",fact,"play"]` | 最近一次真实确认发生时的实际 TurnPhase，不是当前阶段；无采样元数据则未知 |
| `["usePhaseIs",fact,"play","accepted"]` | 原接受时阶段；不代表当前仍在出牌阶段，也不代替确认时阶段 |
| `["useEstablished",fact]` / `["useDeclared",fact]` | 目标已在实际 finalized 时成立／已有真实原生声明身份；目标确认本身不等于 Established |
| `["useFinalized",fact]` / `["useCompleted",fact]` | 截点时已达到相应真实结算阶段；不把接受或确认当成完成 |
| `["useIsResponse",fact]` / `["useIsSelfNativeResponse",fact]` | 实际响应类型／既有自身原生响应协议 |
| `["atOrBefore",fact,"currentUse","accepted"]` | 双方有接受记录时按真实接受游标比较包含式截点；没有该元数据时保留真实长整数身份／声明顺序，不伪造 Action |
| `["first",facts]` / `["last",facts]` | 所选事实集的首项／末项；空集或未知集返回未知，不把接受、确认或完成顺序互换 |
| `["takeLast",facts,2]` | 取所选事实集的尾部两项，保持原顺序；数量可用整数表达式，已知非正数得到空集，未知数量仍未知 |
| `["samePlayPhase",fact,fact]` | 两项均在 Play 接受，且接受时实际回合、回合拥有者与 Play 实例相同；不隐含使用者相同 |
| `["sameUse",fact,fact]` | 双方有 native ID 时只比较该真实 ID；只有双方都没有 native ID 才比较真实 ActionId，单边缺失或没有可比身份时未知 |
| `["filter",set,predicate]` / `["targets",facts]` | 筛选事实或角色集合／按所选视图的 Targets 去重合并；不会隐式改成主要目标 |
| `["intersect",participants,participants]` | 角色集合交集，保持左侧顺序；任一集合未知时结果未知 |

`any`、`all`、`count` 支持事实与角色集合。事实谓词的 `use` 和角色谓词的 `it` 可嵌套，`contains` 判断角色是否在集合中。筛选谓词未知时整个集合未知。`turnOwner` 为观察点的实际回合拥有者。各视图均接受 `now` 或 `window`。

跨角色首次成为杀目标可由共同表达式组合。

```json
{"kind":"expression","expr":["sameUse",
  ["first",["filter",["cardUses","window","confirmations"],
    ["and",["useKindIs","use",["slash","fireSlash","thunderSlash"]],
      ["contains",["useConfirmedTargets","use"],"owner"]]]],
  "currentUse"]}
```

`selectTarget` 和 `selectTargets` 可用 `targetSetExpr` 将表达式集合与当前合法域取交集。[原生历史截点与视图契约](contracts/USE_RESOLUTION.md#actual-use-and-phase-history)

## 真正声明的使用与原回合结束点

`["cardUses","turnEnd","actualUses"]` 读取原实际回合真正结束时的使用序列。ActualUses 包含真正原生声明及严格自有原生响应，按该源的位置排序；accepted-only 尝试不进入，Response 类型及无 Action 身份保持原义。Actor 是原声明／响应时的实际使用者，EffectiveKind 读取截至该点的真实更新。`turnEnd` 尚不存在时为 unknown，不能当作零次。

`["useSuitCount", 事实集合]` 统计声明时冻住的不同花色。无花色贡献零，缺少声明花色事实时结果为 unknown。在使用该表达式的对局中，结束阶段开始的窗口可用 `["cardUses","window","actualUses"]` 与 `["windowHp","owner"]` 读取同一边界的用牌与体力。 [界郭淮配置](../../../src/Characters/guo-huai/card-anniversary-jie/Skills/card-anniversary-jie-guo-huai.rules.json)

`window` 仍表示候选原窗口的截点，`now` 仍表示当前实际点；它们不会被 turnEnd 覆盖。回合后此前的使用可以进入 window，却不进入原 turnEnd。

这些是规则执行侧的原始事实，可能含尚未公开的声明目标。AI 的估值上下文不转交原始历史集合；缺少面向观察者的事实投影时保持 unknown，不能因为其他窗口读取已授权就开放全部历史。

`["takeFirst", factSet, 2]` 返回最前两条共同事实，负数按零处理；takeLast 保持原行为。`["useKindIs","use",["dodge"],"effective"]` 显式读取有效牌种，省略最后参数仍读原 DeclaredKind。对未原生声明的 Response，默认声明牌种仍可为 unknown，应根据实际响应身份选择 effective，而不是造一个声明。

## 按回合和时点读取实际阶段

```json
["phaseCount","now","owner","play","entered"]
["phaseCount","window","eventTarget","all","skipped"]
```

`phaseCount` 返回非负整数。时点为 `now` 或原窗口的 `window`；参与者是阶段行动者，仍受该时点的实际回合及回合拥有者范围限制。阶段可为 `preparation`、`judgment`、`draw`、`play`、`discard`、`ending` 或 `all`，结果为 `entered` 或 `skipped`。缺少可用时点或参与者时返回未知；已有范围内没有对应事实才返回零。`phaseCount` 自动声明 `ActualDiscardRecoveryPhase` 身份事实需求，不因普通进入／跳过数量读取而请求阶段末观察窗口。

`entered` 计真实阶段开始，`skipped` 计实际跳过；同一实际阶段可以同时计入两者。只发出跳过请求时还没有 `skipped` 事实。[阶段历史](contracts/USE_RESOLUTION.md#actual-use-and-phase-history)

以下条件要求本回合实际进入出牌阶段，且没有一次出牌阶段被跳过。

```json
["and",
  [">",["phaseCount","now","owner","play","entered"],0],
  ["==",["phaseCount","now","owner","play","skipped"],0]]
```

## 整次获得的冻结牌事实

`Card` 是一张冻结的获得牌事实，`CardSet` 是有序集合。查询只开放当前技能拥有者在原窗口的获得收据；缺少收据或读取其他角色的私有集合时返回未知。

| 写法 | 结果 |
|---|---|
| `["gainCards","owner","incoming"]` | 整次物理到手集合；保留回到原手等与真正获得不同的情况 |
| `["gainCards","owner","previousHand"]` | 完成点排除全部 incoming 后冻结的原手牌，同次新牌不能互为旧手牌见证 |
| `["gainInitiallyAlive","owner"]` | 首次到达时是否存活，不重新读取当前存活状态 |
| `["gainActualTurn","owner"]` / `["gainRecipientAlive","owner"]` | 原获得收据的实际回合与完成点存活；与当前回合、当前存活及首次存活分别读取 |
| `["gainHasSource","owner","completion"]` | 原收据在 completion／initial 时点是否有当前候选或原程序来源；不代替当前发动资格 |
| `["gainFirstOutsideDraw","owner"]` | 收据中的首次 outside-Draw 事实；Processing 回到原手不消耗真正获得的首次 |
| `["gainPhaseIs","owner","draw","owner"]` | 冻结阶段为 Draw，且阶段执行者为指定参与者；阶段使用 TurnPhase 的 camelCase 名称，自己的额外 Draw 仍匹配 |
| `["cardActualGain","card"]` | 此实体是否真正获得，而非回到原手；不隐式过滤 incoming |
| `["cardKindIs","card",["slash","fireSlash","thunderSlash"]]` | 匹配冻结有效牌种，使用共同种类匹配；完整旧三杀兼容寒冰杀，单项 slash 仅普通杀 |
| `["cardSuitIs","card",["heart","diamond"]]` | 匹配冻结有效花色；可显式包含 none |
| `["sameCardKind",card,card]` / `["sameCardSuit",card,card]` | 精确比较两份冻结有效种类／花色；不把杀族合并为同种，已知 None 与 None 相等 |
| `["sameCardName",card,card]` | 比较冻结有效牌名，复用共享杀族归一；不重读当前牌面 |
| `["cardAt",card,"owner","hand"]` | 当前物理位置是否为该角色的 hand／equipment；不是冻结位置 |
| `["cardCanDiscard","owner",card]` | 接受阶段的本人当前弃牌资格；不证明后来已付款 |
| `["cardInBinding",card,"accepted"]` | 该实体 ID 是否属于原帧命名绑定；绑定须已生产 |

`all`／`any`／`count`／`filter` 同时支持 CardSet，双参数形式在谓词内使用默认 `card`。三参数形式 `[运算符, 集合, "变量名", 谓词]` 只用于牌集合，允许嵌套比较 incoming 与 previousHand：

```json
["filter", ["gainCards", "owner", "incoming"], "newCard",
  ["any", ["gainCards", "owner", "previousHand"], "oldCard",
    ["sameCardKind", "newCard", "oldCard"]]]
```

牌变量名最多 128 字符，以字母或下划线开头，随后可用字母、数字、下划线或连字符。内层谓词能访问外层变量，不能覆盖其名称、保留名或默认 `card`。未知筛选结果保持未知，已知空集保留为空。

## 数量表达式

在 `beforeDamageApplied` 中，`damageSourceIsOwner` 可与 `subject: "any"` 配合，包含自己对自己造成的伤害，排除无来源伤害。`adjustCurrentDamage` 可使用非零固定增减量，或用 `"amountExpr": ["windowAmount"]` 将当前窗口的伤害量再加一次。两种写法互斥。此处的表达式仅接受 `windowAmount`。

无条件调整后可以用 `loseOwnerSkillsAndGrant` 作为最后一步无条件换技，授予的技能必须在失去的技能列表之外。参见[界张春华](../../../src/Characters/zhang-chun-hua/card-anniversary-jie/Skills/card-anniversary-jie-zhang-chun-hua.rules.json)。

`draw`、`recover`、`loseHp`、`revealTopCards` 接受可选的 `amountExpr`，与 `amount`、`numberExpression` 按字段是否出现互斥；`damage` 仍保持原协议。表达式必须返回整数，使用与条件相同的节点、类型、深度与只读事实。

`draw` 可在 `cardUseCompleted` 中用 `ownRoundProhibitedSuitCount` 向技能拥有者摸牌。该数量读取同一技能实例通过 `chooseRoundSuitUseProhibition` 在真实轮首登记的有效花色。

```json
{ "op": "draw", "target": "owner",
  "amountExpr": ["-", ["handLimit", "owner"], ["handCount", "owner"]] }
```

在条件通过、步骤实际执行时求值；默认未知跳过这一步，负数按零处理。可显式设置 `"onUnknownAmount":"cancelBinding"`，复用整绑定取消与清理路径。取消型数量表达式的 `hp/lostHp` 依赖及 `captureNumber.valueExpr` 会接回原帧的独立体力池查询，不默认选择一人；默认跳步表达式仍把未确定的体力当作未知。`when(hasHp, ...)` 可保留旧规则要求的“有体力值才计算”，不改变 `maxHp` 这个读取本身。

后续步骤会重新读取当时的状态；同一个步骤的子结算恢复则使用首次签发的数量，不因手牌或体力已经变化而重新计算。`selectedTargets` 使用同一次求值的数量，仍逐个完成原生摸牌与观察窗口。零量没有牌或体力支付；带结果绑定的零量摸牌/翻牌仍生成空集合，供后续步骤读取和清理。

表达式摸牌带 `resultBind` 或表达式翻牌时必须设 `onUnknownAmount:"cancelBinding"`。已知零仍生产空绑定；翻牌集合仍须完整消费。

## 冻结数值与牌集合

```json
{ "op": "captureNumber", "target": "owner", "resultBind": "before",
  "valueExpr": ["handCount", "owner"] }
```

`captureNumber` 在原帧一次创建命名绑定，后续 `["number","before"]` 读取已保存的整数，包括负数，未知时取消整绑定。

```json
{ "op": "captureCards", "target": "owner", "resultBind": "gained",
  "cardsExpr": ["filter", ["gainCards", "owner", "incoming"], ["cardActualGain", "card"]] }
{ "op": "markCards", "target": "owner", "bind": "gained", "mark": "lingkong" }
```

`captureCards` 要求 `always` 条件并生成固定私有的观察绑定。未知时取消整绑定，空集仍产生绑定。捕获和派生绑定只记录实体及原来源观察，不授予移动、支付或清理权限。[绑定契约](contracts/RUNTIME_BOUNDARIES.md#selections-and-expression-bindings)

`chooseOption` 的全部选项都声明整数 `number` 时，后续 `["choiceNumber","选项绑定名"]` 读取已接受选项的冻结整数；加载器验证生产顺序，数值不能由回答命令提供。`offerGeneratedEquipment.amountExpr` 可复用该整数。`["number","equipment.destroyedThisTurn"]` 是共享实体来源事实，读取当前技能、拥有者在本回合产生装备的销毁批次数。

牌集合读取必须引用前面已生产的绑定。`boundCount` 读取原绑定实体数，分配后也不是剩余数；花色读取优先使用生产者已冻结的花色列表，否则读取绑定实体的物理花色。`boundSuitCount` 排除 `Suit.None`，`boundDistinctSuitCount` 包含它，以保留需要区分两种口径的规则。`boundRank` 和 `boundIsEquipment` 要求一个实体；牌面读取只使用公开绑定或拥有者可知的原手牌/装备绑定，其他私有绑定未知，AI 不猜牌面。

`boundDistinctRankCount` 统计原绑定中实体的不同印刷点数，不读取用牌改写后的点数。绑定为空时返回 0。

## 公开展示集合与原来源驻留

`["publicRevealCards","all"]` 返回每个已公开实体最后一份匹配的历史身份；scope 也可选 `actualTurn` 或 `actualPhase`，第三个参数缺省 `all`，可用 `explicit` 排除声明为材料披露的来源。先筛 scope／purpose，再去重实体。缺少实际阶段时读 actualPhase 为 unknown，不冒充空集合。集合只提供公开身份及原 Hand 驻留，不推测后来私区的牌面。

`["boundCards","drawn"]` 返回原程序绑定的只读实体与来源见证，加载器仍校验引用已经存在。`["cardStillAtSource","card"]` 要求实体还在原位置且原物理驻留未结束；`cardAt` 只判断当前位置，不能替代它。未捕获驻留时为 unknown，过滤、子集和再次捕获不得重新赋予一个当前 token。

```json
["==",["mod",["count",["publicRevealCards","all"],"shown",
  ["and",["cardAt","shown","owner","hand"],["cardStillAtSource","shown"]]],2],0]
```

`mod` 沿用整数余数语义，符号随被除数；零除数或未知操作数返回 unknown。零张已展示手牌的计数是零，因此上述偶数条件成立。真实摸牌结果可接：

```json
[
  {"op":"draw","target":"owner","amount":3,"resultBind":"drawn","awaitMovementTriggers":true},
  {"op":"captureCards","target":"owner","resultBind":"still-drawn",
   "cardsExpr":["filter",["boundCards","drawn"],["cardStillAtSource","card"]]},
  {"op":"revealBoundCards","target":"owner","sourceBind":"still-drawn",
   "condition":{"kind":"expression","expr":[">",["boundCount","still-drawn"],0]}}
]
```

原摸牌绑定只含该次真实摸得的牌。`cardStillAtSource` 排除后来移走或离手重入的实体。缺少授权牌面时，历史集合和绑定集合的牌面查询返回未知。[展示历史](contracts/RESPONSES_AND_VISIBILITY.md#public-reveal-windows-and-history)

`["windowAmount"]` 读取原窗口数量；`["givenCards","owner","eventTarget"]` 读取当前实际回合结束段内双方的已给予实体，可用 captureCards 冻结为排除集合。它保留实体与交付驻留，不猜牌面，非给予双方的私密读取返回未知。

## 扩展规则

优先组合现有操作和表达式。新的可复用只读事实从所属模块接入 [ProgramExpressionWorld](../../../src/CardGame.Core/NativeOwners/ProgramExpressionWorld.cs)。复杂技能直接用类型化 C# 组合原生能力。
