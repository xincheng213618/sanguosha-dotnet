# 架构说明

## 程序边界

| 层 | 职责与入口 |
| --- | --- |
| Core | [GameEngine](../src/CardGame.Core/GameEngine.cs) 公开命令、视图和回放所需接口，装配本局的状态与规则模块。 |
| Content.Standard | [StandardContentRegistry](../src/CardGame.Content.Standard/StandardContentPackage.cs) 组合标准内容包，由 [ContentRegistry](../src/CardGame.Core/ContentRegistry.cs) 校验并冻结本局内容、计算指纹。 |
| Characters | [人物目录](../src/Characters/README.md) 按人与版本保存人物定义、规则、展示及可选的运行和界面模块。 |
| Modes | [MatchModeRuntime](../src/CardGame.Core/Modes/MatchModeRuntime.cs) 根据当前模式装配功能。开局与胜负由模式处理，跨关进度与资源归各自的征程会话。规格见 [模式与规则](MODES_AND_RULESETS.md)。 |
| Lan / Server | [GameRoom](../src/CardGame.Lan/GameRoom.cs) 持有独立引擎与座位授权。[LanServer](../src/CardGame.Server/LanServer.cs) 接受命令，按座位推送快照并提供网页和共享美术资源。 |
| Presentation | [BattleCueProjector](../src/CardGame.Presentation/BattleCue.cs) 从已提交的事件中投影演出数据。[PublicBattleFeed](../src/CardGame.Lan/LanBattleCue.cs) 仅允许公开字段进入房间表现流。 |
| Web | [React 入口](../src/CardGame.Web/src/main.tsx) 装配大厅、联机房间和牌桌。[决策模型](../src/CardGame.Web/src/game/decision.ts) 消费座位候选，[PixiJS 演出](../src/CardGame.Web/src/effects/index.ts) 和规则推进各自计时。 |
| 玩家数据 | [PlayerStorage](../src/CardGame.Server/PlayerStorage.cs) 用受保护的浏览器凭证隔离征程和武将库。偏好、战绩与自选音轨由浏览器按来源保存。 |

人物运行模块编译到 Core，人物与技能 JSON 嵌入 Content.Standard，角色进度投影由 Presentation 汇总。注册结构见 [人物模块约定](CHARACTER_MODULES.md)，图片及音频交付见 [资源交付边界](RESOURCE_CATALOG_DESIGN.md#代码目录与素材的交付)。

## 命令与提交

房间服务和无界面宿主共用 [GameEngine.Submit](../src/CardGame.Core/GameEngine.cs)。Core 校验行动者、Revision、PromptId 和已公布的候选。[CommandSession](../src/CardGame.Core/Session/CommandSession.cs) 执行并准备结果，提交命令及事件历史后派发通知。集合冻结、提交后通知和事件规则入口见 [提交与投影契约](content/skill-composition/contracts/RUNTIME_BOUNDARIES.md#command-commits-and-public-projections)，故障恢复见 [异常材料](EXCEPTION_REPORTS.md)。

浏览器只提交房间为本座位发布的选项标识与允许补充的牌、目标。服务端把选项映射为引擎命令。相同请求号可安全重试原操作。网络断开、主动离场、AI 接管的区别见[联机协议](LAN_PROTOTYPE.md)。

## 推进与暂停

`AdvanceCommand` 推进到输入或终局边界，`AdvanceOneStepCommand` 推进一步。房间在服务端推进规则与限时操作，浏览器按事件序号播放演出。关闭战斗特效只影响当前浏览器的画面。遇到玩家输入时，Core 通过 `PendingDecision` 公布候选，接受相应命令后在原帧续接。候选、付款和子结果的归属见 [帧与续接契约](content/skill-composition/contracts/RUNTIME_BOUNDARIES.md#owning-frames-delivery-and-invocation)。

## 规则执行

[CardZoneStore](../src/CardGame.Core/CardZones.cs) 管理实体牌位置，[SkillProgramExecutor](../src/CardGame.Core/SkillProgramExecutor.cs) 执行技能步骤。按 [机制契约](content/skill-composition/contracts/README.md) 查移动、用牌、响应、伤害与回复等原生边界，按 [能力地图](content/skill-composition/CAPABILITY_MAP.md) 查生产入口和现有用例。

## 玩家投影与可信数据

向座位提供信息时使用默认权限的 `CreateSnapshot(viewerSeat)`。命令记录、完整事件、牌区诊断、结算栈及 checkpoint 供可信宿主使用，可能包含私有信息。AI 从自己的玩家视图和公布的合法候选决策，策略版本记录在本局选项中。详见 [投影契约](content/skill-composition/contracts/RUNTIME_BOUNDARIES.md#command-commits-and-public-projections) 和 [AI 决策](TACTICAL_AI.md)。

## 持久化

[GameReplay.Restore](../src/CardGame.Core/Replay.cs) 校验 checkpoint 的格式和内容身份，经公开命令重放已接受前缀，重建终局或暂停状态。山河图恢复失败时的处理见 [存档恢复](SAVE_AND_RESUME.md)。实现核对入口见 [开发门禁](DEVELOPMENT_GATES.md#verification-workflow)。
