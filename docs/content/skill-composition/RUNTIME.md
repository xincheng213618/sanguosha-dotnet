# 技能程序运行时

技能规则由 `SkillProgramCatalog` 严格解析，按已注册能力执行。它是一组受控的规则节点及类型化原生流程，不从技能中文描述推断效果。

## 文件、版本与身份

人物资料和技能路径见 [人物模块说明](../../CHARACTER_MODULES.md)。内嵌规则的根对象只声明 `skills` 数组，由 `SkillProgramCatalog.LoadCurrent` 读取，修改后需要重新编译。外部规则通过 `SkillProgramCatalog.Load` 或 Inspector 校验时，根对象还须声明 `schemaVersion`。展示文件声明自己的 `schemaVersion`，其 `skills` 是以 SkillId 为键的对象。规则与展示的 ID 必须对应。

规则和展示的当前格式版本、运行时标识来自 [SkillProgramCatalog](../../../src/CardGame.Core/SkillPrograms.cs) 的 `RulesSchemaVersion`、`PresentationSchemaVersion` 和 `RuntimeVersion`。内嵌格式示例见 [standard-active-cutover.rules.json](../../../src/Characters/_shared/Skills/standard-active-cutover.rules.json) 和 [对应展示文件](../../../src/Characters/_shared/Skills/standard-active-cutover.presentation.json)。

每项技能有稳定的 `id` 和正整数 `revision`。规则节点、顺序及语义进入玩法指纹；空白、属性顺序和展示文字不改变玩法指纹。可选新增字段保持明确默认值与规范化省略。`minimumRulesVersion` 是加载器保留的指纹元数据，不控制当前运行或 Checkpoint 恢复，也不作为普通新人物的版本门禁。

未知字段、重复属性/ID、错误类型、越界数值、无效绑定、能力资源冲突及含糊的字段组合在加载时拒绝。数量、深度、绑定引用和每种操作允许的字段由当前解析器及操作描述符约束。

### 同包技能复用

技能完整相同时，武将直接引用同一技能 ID。不同版本仅在部分规则上有差别时，可以在同一个 `*.rules.json` 中复用已经声明的整段配置。例如[势陈到测试版](../../../src/Characters/chen-dao/card-overseas-shi/Skills/card-overseas-shi-chen-dao.rules.json)与海外服共用按伤害点数触发的【弘毅】，各自保留初始数量和上限。

```json
{
  "id": "card:test-shi-hongyi",
  "revision": 1,
  "reuse": { "from": "card:overseas-shi-hongyi", "sections": ["triggers"] }
}
```

`from` 指向本文件前面一项没有使用 `reuse` 的技能。`sections` 可选非空的 `states`、`activations`、`triggers` 数组。每段只能声明一次，接收方不能再覆盖同名段。加载器按接收技能的 ID 展开并重新校验状态、条件、操作和绑定。玩法指纹等同于在接收技能中直接声明这些内容。未引用的段、展示文字和来源技能的版本号互不传递。见[复用校验用例](../../../tests/CardGame.Core.Tests/SkillProgramReuseChecks.cs)。

若一个版本只在某个主动技中增加步骤，`reuse.insertAfter` 可以指定导入的 `activation` ID、其中唯一的 `op` 和非空的 `effects` 数组。加载器在接收方展开这些步骤，再进行常规的资源校验和玩法指纹计算。缺少指定入口、没有导入 `activations` 或同一入口有多个匹配步骤时，加载会失败。

例如[界司马朗的去疾](../../../src/Characters/sima-lang/ol/Skills/ordinary-sima-lang.rules.json)沿用普通版的支付、选人、回复和黑牌失去体力，在 `recover` 之后插入一次按受伤状态筛选的摸牌。

## 配置入口

| 技能字段 | 职责 | 详细说明 |
| --- | --- | --- |
| `modifiers`、`damageModifiers` | 纯规则查询、持续伤害修正 | [状态、阶段与规则修正](RUNTIME_STATE_AND_TURNS.md) |
| `viewAs`、`cardIdentities` | 可选转换、持续牌名身份 | [牌动作与选择](RUNTIME_CARD_ACTIONS.md) |
| `activations` | 主动选牌/选目标及顺序效果 | [基础配置与步骤](RUNTIME_CONFIGURATION.md) |
| `triggers` | 显式规则窗口、条件、选择及顺序效果 | [判定与生命流程](RUNTIME_JUDGMENT_AND_HEALTH.md) |
| `contributions` | 由符合资格的其他角色向拥有者贡献实体手牌 | [牌动作与选择](RUNTIME_CARD_ACTIONS.md) |
| `states`、`cardPolicies` | 结构化状态与特定牌策略 | [状态、阶段与规则修正](RUNTIME_STATE_AND_TURNS.md) |
| 操作中的牌绑定/移动字段 | 私有与公开牌集合、实际来源、实体消费 | [移动与拥有牌区](RUNTIME_MOVEMENT_AND_ZONES.md) |
| 效果步骤 `condition` 的 `expression` | 执行时读取参与者状态的类型化判断 | [表达式条件](RUNTIME_EXPRESSIONS.md) |

简单技能用 JSON 组合已有操作，复杂规则直接用类型化 C# 表达。现有 JSON 操作按描述符声明解析、资源、执行及 AI 和交互适配。可用的 JSON 操作见 `SkillProgramEffectOp` 和当前操作目录。

执行、命令投影和待决状态见[运行时契约](contracts/RUNTIME_BOUNDARIES.md)，存档兼容与恢复见[存档说明](../../SAVE_AND_RESUME.md)。

### 无来源伤害

`damage` 可设置 `"sourceLess": true`，与 `sourceRef` 互斥。例如 `{"op":"damage","target":"owner","amount":1,"nature":"fire","sourceLess":true}` 表示拥有者受到 1 点无来源的火焰伤害。省略此字段时沿用原有伤害来源。结算与连环传导见[伤害调整](contracts/USE_RESOLUTION.md#damage-adjustments)。

## 来源与验证

技能标签、状态和触发形态、主动入口分别显式声明，见 [技能元数据](SKILL_METADATA_V1.md)。规则版本、产品线和裁定依据见 [内容与来源入口](../CONTENT_MANIFEST.md#来源与素材) 及对应人物来源档案。

纯配置复用现有加载器、Registry 和机制检查。新行为或修复补上未覆盖的行为检查。格式升级和玩法批次验收按 [开发门禁](../../DEVELOPMENT_GATES.md) 执行。
