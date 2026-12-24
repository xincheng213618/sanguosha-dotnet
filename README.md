# Sanguosha.NET · 群雄逐鹿

[English](README.en.md) · [开发起步](docs/GETTING_STARTED.md) · [文档目录](docs/README.md) · [参与贡献](CONTRIBUTING.md)

[![CI](https://github.com/xincheng213618/sanguosha-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/xincheng213618/sanguosha-dotnet/actions/workflows/ci.yml)

**群雄逐鹿在浏览器中运行。** C# / .NET 8 负责规则、存档和房间，React 与 PixiJS 负责操作和演出。一个服务可以同时承载多个房间，参与者在各自的浏览器中操作。

本项目为社区独立实现，与三国杀官方无隶属或背书关系。玩法以各模式和武将明确记录的版本为准。实现范围见[模式与规则](docs/MODES_AND_RULESETS.md)、[活动场清单](docs/ACTIVITY_MODES.md)和[国战说明](docs/NATIONAL_WAR_EXPERIENCE.md)。

## 这个项目能提供什么

| 你想做的事 | 已有基础与入口 |
| --- | --- |
| 在浏览器里玩 | [网页客户端](docs/WEB_CLIENT.md)提供快速身份对战、完整将池、双将、2v2、国战、活动场、单骑无双、山河图和新手教学 |
| 局域网开房 | [联机房间](docs/LAN_PROTOTYPE.md)支持真人与 AI 混合入座、准备、重连与离场接管 |
| 查阅或创建武将 | [武将图鉴](docs/GENERAL_GALLERY.md)支持检索、换肤和台词试听，[自定义工坊](docs/CUSTOM_GENERALS.md)可编排和校验技能 |
| 接入自己的界面 | 提交命令后展示当前座位的快照，见[可运行示例](samples/CardGame.Headless/README.md) |
| 扩展武将和技能 | 按人物、版本组织的内容声明、技能 JSON 和运行模块。[人物注册](docs/CHARACTER_MODULES.md#内容声明) |
| 研究结算和回放 | 命令校验、嵌套结算、原子牌区移动、玩家隐私投影、checkpoint 与命令回放；见[架构说明](docs/ARCHITECTURE.md) |
| 尝试 AI 策略 | 可读的规则查询与现有决策实现；见[AI 说明](docs/TACTICAL_AI.md)和 [SimpleAi.cs](src/CardGame.Core/SimpleAi.cs) |

当前以源码方式运行，内容扩展随项目编译。引擎、房间服务和无界面示例以 `net8.0` 为目标。联机入口用于可信局域网，尚未提供公网账号服务。

## 快速运行

安装 Git 和 [global.json](global.json) 指定的 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。从源码启动网页还需要 PowerShell 7、Node.js 22.12+ 和 npm。

```powershell
git clone https://github.com/xincheng213618/sanguosha-dotnet.git
Set-Location sanguosha-dotnet

# 启动网页，按 Ctrl+C 停止服务
./tools/Start-Web.ps1

# 无界面：提交真实命令、读取玩家快照、序列化 checkpoint 并恢复回放
dotnet run --project .\samples\CardGame.Headless\CardGame.Headless.csproj
```

Windows 用户可双击 [Play.cmd](Play.cmd)。默认仅本机可访问。局域网开房时运行 `./tools/Start-Web.ps1 -Lan`，再在房间内邀请好友。详细操作见[网页指南](docs/WEB_CLIENT.md)。

接入自己的界面时请使用 `CreateSnapshot(viewerSeat)` 生成玩家视图。结算栈与 checkpoint 属于可信宿主数据，可能包含私有信息，不应直接发送给其他玩家。

## 玩法与操作

- 初次游玩可进「新手教学」学习出牌、响应、回复和弃牌。「演武场」可以逐帧查看战斗特效。
- 「快速开局」提供五人或八人身份局。「玩法大厅」提供完整身份、国战、协作、活动和单骑无双。35 项配置都能单人开局或与朋友同房，首领活动可三人联手，剑阁与龙舟可两人同队。
- 先选武将并确认出征。点选或拖动手牌，按提示选择合法目标。按 Enter 确认，Esc 撤销，Ctrl+Enter 结束出牌。按 F1 查看当前操作与牌面规则。
- 刷新原标签页可恢复仍保留的座位。普通局结束后在浏览器保存战绩。[山河图](docs/SHANHE_CAMPAIGN.md)单独保存征程进度，可导入旧存档。

| 功能 | 说明 |
| --- | --- |
| 选牌、目标与响应 | [目标选择](docs/CARD_TARGET_SELECTION.md)、[手牌响应](docs/HAND_RESPONSES.md)、[技能交互](docs/SKILL_INTERACTION.md) |
| 铁索与重铸 | [铁索连环](docs/IRON_CHAIN_RECAST.md) |
| 教学与指南 | [新手教学](docs/NEW_PLAYER_TUTORIAL.md)、[玩家指南](docs/PLAYER_GUIDE.md) |
| 保存与继续 | [征程保存与对局记录](docs/SAVE_AND_RESUME.md) |
| 设置与反馈 | [本机偏好](docs/PLAYER_PREFERENCES.md)、[战斗反馈](docs/BATTLE_FEEDBACK.md)、[音频](docs/BATTLE_AUDIO.md) |
| 战绩与观战 | [战绩](docs/MATCH_HISTORY.md)、[对局速度与观战](docs/PLAYBACK_AND_SPECTATING.md) |
| 创建自己的武将 | [自定义武将与可视化技能编辑](docs/CUSTOM_GENERALS.md) |
| 武将与素材 | [武将图鉴](docs/GENERAL_GALLERY.md)、[素材目录](docs/RESOURCE_CATALOG_DESIGN.md) |

## 开发入口

| 职责 | 入口 |
| --- | --- |
| 领域模型与玩家快照 | [Domain.cs](src/CardGame.Core/Domain.cs) |
| 命令、询问与精确选择 | [Commands.cs](src/CardGame.Core/Commands.cs) |
| 引擎与提交会话 | [GameEngine.cs](src/CardGame.Core/GameEngine.cs)、[GameEngine.CommandSession.cs](src/CardGame.Core/GameEngine.CommandSession.cs) |
| 结算帧与事件 | [Resolution.cs](src/CardGame.Core/Resolution.cs)、[Events.cs](src/CardGame.Core/Events.cs) |
| 卡牌区域与移动 | [CardZones.cs](src/CardGame.Core/CardZones.cs) |
| 内容注册与指纹 | [ContentRegistry.cs](src/CardGame.Core/ContentRegistry.cs) |
| 人物资料、技能与运行能力 | [人物目录](src/Characters/README.md)、[注册约定](docs/CHARACTER_MODULES.md) |
| 技能配置与执行 | [SkillPrograms.cs](src/CardGame.Core/SkillPrograms.cs)、[配置说明](docs/content/skill-composition/RUNTIME.md) |
| AI 策略 | [SimpleAi.cs](src/CardGame.Core/SimpleAi.cs)、[AI 说明](docs/TACTICAL_AI.md) |
| Checkpoint 与回放 | [Replay.cs](src/CardGame.Core/Replay.cs) |
| 网页牌桌与特效 | [CardGame.Web](src/CardGame.Web)、[公共表现事件](src/CardGame.Presentation/BattleCue.cs) |
| 对局与联机 | [GameRoom.cs](src/CardGame.Lan/GameRoom.cs)、[LanServer.cs](src/CardGame.Server/LanServer.cs) |
| 玩家数据与素材 | [PlayerStorage](src/CardGame.Server/PlayerStorage.cs)、[WebGallery](src/CardGame.Server/WebGallery.cs)、[牌面与原创插画](docs/WEB_ART.md) |

[架构说明](docs/ARCHITECTURE.md) 介绍当前调用链；[机制契约](docs/content/skill-composition/contracts/README.md) 说明提交、结算和隐私边界。内容职责与开发检查见 [开发门禁](docs/DEVELOPMENT_GATES.md)；规则来源及内容资料见 [参考数据](docs/content/BWIKI_REFERENCE_DATA.md)。

## 验证

本地验收和定向排错按 [开发门禁](docs/DEVELOPMENT_GATES.md#verification-workflow) 执行。CI 运行 [冒烟检查](tools/VerificationScopes.psd1) 和无界面示例。提交问题、规则依据或扩展前请看 [贡献指南](CONTRIBUTING.md)。

## 许可与素材

本项目原创软件代码、脚本与自写文档采用 [MIT License](LICENSE)。第三方图片、音频、商标、抓取页面及引文（包括嵌入源码或内容文件的原文）不在此授权范围内；来源与具体边界见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。复用规则引擎时，可以从不依赖桌面素材的 Core 和无界面示例开始。
