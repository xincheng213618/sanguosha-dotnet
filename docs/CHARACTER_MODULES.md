# 人物模块与注册

## 内容声明

1. 在 `src/Characters/<人物>/<版本>/Content/` 新建 `*.character.json`。沿用现有清单的 `formatVersion`，按实际版本确定 `packageId`、`characterId` 和武将 ID。在所属包中选未占用的 `registrationOrder`，并为 `pools` 中的每个选将池选择未占用的顺序。现有顺序影响固定种子结果。最小人物清单见[标准刘备](../src/Characters/liu-bei/standard/Content/standard-liu-bei.character.json)。
2. 复用已登记技能时，直接填写 `definition.skillId` 和可选的 `additionalSkillIds`，`skills` 中只声明本模块新登记的技能。授予或升级后才获得的新技能也需要登记。简单规则用 JSON 组合已有能力。通过 `programBundle` 指向 `Skills/` 中配对的 `*.rules.json` 和 `*.presentation.json`，多人共用的配置放在 `_shared/Skills`。见[经典黄盖清单](../src/Characters/huang-gai/classic/Content/classic-huang-gai.character.json)、[规则](../src/Characters/huang-gai/classic/Skills/classic-kujin-skills.rules.json)、[展示](../src/Characters/huang-gai/classic/Skills/classic-kujin-skills.presentation.json)和[配置语法](content/skill-composition/RUNTIME.md)。
3. 重新编译使资料与规则随 Content.Standard 嵌入，由 `CharacterContentCatalog` 加入所属包及其选将池。内置规则资源按文件名生成逻辑名称，新文件使用未占用的名称。人物肖像沿用资料里的 `portraitKey`。见[嵌入规则](../src/CardGame.Content.Standard/CardGame.Content.Standard.csproj)、[注册器](../src/CardGame.Content.Standard/CharacterContentCatalog.cs)与[版本和来源入口](content/CONTENT_MANIFEST.md#来源与素材)。

宿主自行组装内容包时，参考 [Headless 练习武将](GETTING_STARTED.md)。它通过 `IGameContentPackage.Register` 和独立模式的 `GeneralPoolIds` 注册原创武将并复用现有技能。

## C# 注册

复杂规则直接用类型化 C# 表达。人物专属代码放在版本的 `Runtime/`，同一人物跨版本共用的实现可放在人物直属的 `Runtime/`。它们编译进 Core，可选 `Presentation/` 代码编译进 `CardGame.Presentation`，只投影当前座位可见的技能进度。共享能力放在所属机制的 Core 模块。按实际改动查 [机制契约](content/skill-composition/contracts/README.md)。

在独立的 `static` 或密封非泛型类型上声明 `[ProgramRuntimeModule]`。实例类型使用单个构造函数注入专用查询、操作或显式共享入口。向效果宿主提供能力的实例类型同时声明 `[ProgramCapability]`，实现专用接口供 `host.GetCapability<T>()` 查找。见[运行模块发现](../src/CardGame.Core/ProgramRuntimeModules.cs)及[能力注册](../src/CardGame.Core/ProgramCapabilities.cs)。

在所属模块的处理方法旁声明注册，按该目录规定的签名和顺序域选择未占用的值。

| 工作 | 注册入口及签名来源 |
| --- | --- |
| 校验规则目录 | `[ProgramCatalogValidation(order)]` 接收静态 `void` 方法，参数为 `IReadOnlyDictionary<string, SkillProgram>` 或 `(string programId, SkillProgram program)`。[发现与校验](../src/CardGame.Core/ProgramCatalogValidations.cs) |
| 观察事件与状态 | `[ProgramRuleObserver(phase, order)]` 使用 `void`，接收零个参数或一个具体事件。`BeforeStatePublish` 使用无参方法。[观察器签名](../src/CardGame.Core/ProgramRuleObservers.cs) |
| 发动和触发资格 | `[ProgramActivationLegality]`、`[ProgramTriggerLegality]` 声明阶段、顺序和适用操作。[资格签名](../src/CardGame.Core/ProgramLegalityHooks.cs) |
| 选择与动作 | [选择模块](../src/CardGame.Core/ProgramSelectionModules.cs)、[提交重验](../src/CardGame.Core/ProgramSelectionValidation.cs)、[目标解析](../src/CardGame.Core/ProgramTargetResolvers.cs)、[动作注册](../src/CardGame.Core/ProgramActionModules.cs)、[玩家回答与 AI](../src/CardGame.Core/ProgramInteractionRouter.cs) |
| 用牌与伤害 | [用牌资格](../src/CardGame.Core/ProgramCardLegality.cs)、[目标资格](../src/CardGame.Core/ProgramTargetRules.cs)、[距离](../src/CardGame.Core/ProgramDistanceRules.cs)、[目标窗口](../src/CardGame.Core/ProgramTargetWindowProtocols.cs)、[付款](../src/CardGame.Core/ProgramCardUsePayments.cs)、[伤害](../src/CardGame.Core/ProgramDamageHooks.cs) |
| 原帧推进与恢复 | `[ProgramRuntimeHook(phase, order)]` 推进方法使用 `bool()`，失技和死亡等续接权限使用 `bool(ProgramSkillFrame)`。[运行钩子](../src/CardGame.Core/ProgramRuntimeHooks.cs)、[管线钩子](../src/CardGame.Core/ProgramPipelineHooks.cs)、[原生帧路由](../src/CardGame.Core/NativeFrameRoutes.cs)、[自动推进](../src/CardGame.Core/NativeFrameAutomaticSteps.cs) |
| 子结算返回 | [程序续接](../src/CardGame.Core/GameEngine.ProgramContinuations.cs)、[窗口返回](../src/CardGame.Core/ProgramWindowReturns.cs)、[摸牌返回](../src/CardGame.Core/ProgramNativeDrawReturns.cs)、[原生用牌与攻击返回](../src/CardGame.Core/ProgramNativeReturns.cs) |
| 玩家投影 | [玩家视图贡献](../src/CardGame.Core/ProgramViewContributors.cs)和[阶段用量投影](../src/CardGame.Core/ProgramPhaseUsedProjections.cs) |

共享 JSON 操作的解析、资源和事实需求沿用 [ProgramOperationDescriptorBase](../src/CardGame.Core/ProgramOperationDefinitions.cs)。开发与验收命令见 [开发门禁](DEVELOPMENT_GATES.md#verification-workflow)。
