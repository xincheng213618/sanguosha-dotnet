# 群雄逐鹿 · 网页客户端

游戏在浏览器里运行。主机上的 .NET 服务执行规则、AI 和房间操作。React 负责牌桌与菜单，PixiJS 和 GSAP 按服务器确认的公开事件播放战斗特效。玩家设备只需要浏览器。

## 启动与加入

Windows 用户可双击 [Play.cmd](../Play.cmd)。从源码启动需要 PowerShell 7、[指定的 .NET SDK](../global.json)、Node.js 22.12+ 和 npm。首次运行会安装锁文件列出的依赖。在仓库根目录也可以按需运行以下任一条命令。

```powershell
# 本机游戏
./tools/Start-Web.ps1

# 在受信任的局域网开服
./tools/Start-Web.ps1 -Lan -Port 5088

# 指定另一个本机端口并保持浏览器现状
./tools/Start-Web.ps1 -NoOpen -Port 5098
```

默认打开 `http://127.0.0.1:5088/`。再次启动会复用已有的本机服务。旧版页面仍在使用默认端口时，启动器会在 5098 启动新版，原牌局可以继续。重新构建前请先退出该端口上的牌局，在其启动终端按 Ctrl+C。不同端口使用独立的 `.artifacts/web/<端口>/` 运行目录。

局域网主机请使用 `-Lan`，从终端列出的地址中选择与其他玩家在同一网段的地址。打开「联机房间 → 创建房间」，在等待页复制邀请链接，或将房间号告诉已经连接这台服务器的朋友。页面地址中的 `127.0.0.1` 只对主机自己有效。房主可以补齐 AI。所有真人准备且席位到齐后才能开局。详见[房间说明与协议](LAN_PROTOTYPE.md)。

## 从大厅选玩法

| 入口 | 玩法与操作 |
| --- | --- |
| 快速开局 | 五人或八人身份，标准 108 张或军争 160 张，初代 25 位武将，其他席位由 AI 补齐 |
| 玩法大厅 → 身份 | 正式身份、八人双将和界限突破。单人场可指定身份、确认起手牌，并在规则允许时自选或使用自建武将 |
| 国战、协作 | 四人国战、张角版、六人野心家以及公开阵营 2v2。国战主副将独立明置 |
| 活动场 | 剑阁决战、驱鬼逐邪、虎牢关、挑战年兽、十殿阎罗、神武再世、文和乱武、龙舟争渡和官渡之战。各自提供对应年份、难度和阵营选项 |
| 单骑无双 | 可与另一名玩家或 AI 对战，回合内点商店图标可预览下一页商品。按商店倒计时选战法、消费虎符、刷新或锁定商品 |
| 山河图 | [单人征程](SHANHE_CAMPAIGN.md)。选篇章和难度，配战法、探索地图、挑战关卡并领取奖励。可直接进入 `/#shanhe` |
| 新手教学、演武场 | `/#tutorial` 提供四个实操练习。`/#practice` 提供出牌、命中、闪避、技能特写与判定的可拖动时间条 |
| 武将图鉴、自定义 | [图鉴](GENERAL_GALLERY.md)可分系列浏览、查技能、换皮肤和试听可用台词。[自定义工坊](CUSTOM_GENERALS.md)可从 `/#custom` 进入 |

房间目录共有 35 项开局配置，山河图、教学和演武场使用独立入口。能开房的配置会显示「创建联机房」。剑阁和龙舟可两人同队，首领活动最多三人合作。固定角色带锁，其他玩家只能加入开放席。房主转交后，战斗站位和玩家阵营保留。

## 牌桌操作与演出

- 查看候选的体力与技能，选择武将，再点「确认出征」。同一候选有多个版本时，先在详情切换版本。自选将池可按系列、势力、姓名和技能检索。 单人身份局在确认主将前可以「改选身份」，会保留开局选项并重新抽取候选。
- 自己的武将在右下，技能紧靠武将左侧。出牌时选手牌或点亮起的技能，依次选择目标并确认。可拖牌指向目标。弃牌可以采用推荐后继续调整。五谷丰登在桌面独立选牌。详见[玩家指南](PLAYER_GUIDE.md)和[技能交互](SKILL_INTERACTION.md)。
- 数字键 1–9 选牌或选将，Enter 确认，Esc 撤销，Ctrl + Enter 结束出牌，L 查看战报。按 F1 查本局提示、玩法、卡牌图鉴和快捷键。教学会另开标签页，原局的计时照常继续。
- [战斗反馈](BATTLE_FEEDBACK.md)默认启用。牌桌按位置播放飞牌、刀光、火焰、雷击、残影、切入、连环传导和阵亡。浏览器禁用 WebGL 或设备丢失时可切换到 Canvas。手动关闭特效后会记住选择，AI 仍逐张出牌。
- 多人房间在操作提示下方显示自己或其他玩家的剩余时间，每次出牌或响应限时 20 秒。单人打 AI 时没有单次操作时限。商店和整局的时限按玩法执行。详见[房间计时](LAN_PROTOTYPE.md#牌桌计时与教学)。
- [声音设置](BATTLE_AUDIO.md)默认静音。Ctrl + M 切换游戏声音。在本机打开游戏可沿用桌面版的大厅和对局音乐。玩家也可选择自己的文件。卡牌和武将优先使用项目已有素材，缺图与版本共用规则见[网页素材](WEB_ART.md)。

## 保存和恢复

同一标签页刷新可回原座位。主动离开后凭证失效，其他玩家还在时由 AI 接管。断网超过两分钟后，同房真人可以手动释放离线席。普通牌局保存在服务进程内，服务重启会结束这些房间。房间之间独立，凭证不放在邀请链接里。

| 数据 | 保存位置与换设备方式 |
| --- | --- |
| 山河图、山河册、自建武将 | 服务端按浏览器身份隔离。分别在[存档管理](SAVE_AND_RESUME.md)和工坊中导入导出。旧文件不会被自动改写 |
| 声音、动画、头像、皮肤 | 当前站点的浏览器偏好，可在设置中[导入旧版设置](PLAYER_PREFERENCES.md) |
| 对局战绩 | 当前浏览器的 IndexedDB。按本席记录结果，显示最近 50 局，支持[历史导入与全部导出](MATCH_HISTORY.md) |

清理浏览器数据、改主机名或换设备之前先导出需要保留的数据。同一浏览器个人资料内的标签页共享玩家身份，座位凭证仅在各自标签页中使用。两位玩家共用电脑时请分用两个浏览器个人资料。

## 开发与定向检查

服务入口为 [LanServer.cs](../src/CardGame.Server/LanServer.cs) 和 [WebClient.cs](../src/CardGame.Server/WebClient.cs)。`WebClientRoot` 指向编译好的静态站点，`CardArtRoot` 指向已有图片目录。`CardPlayerRoot` 和 `CardReportsRoot` 分别存储私有玩家文件与主机诊断报告，必须在公开目录之外。相对路径基于服务端内容根。

在一个终端启动独立测试服务，另开 PowerShell 终端从仓库根目录运行以下命令。Vite 的 `CARD_SERVER` 代理 HTTP 和 WebSocket。Playwright 的 `CARD_WEB_URL` 指定测试目标，`CARD_WEB_OUTPUT` 可指定本次验证专用的空输出目录。

```powershell
# 终端一
./tools/Start-Web.ps1 -Port 5098 -NoOpen

# 终端二
Set-Location -LiteralPath ./src/CardGame.Web
$env:CARD_SERVER = "http://127.0.0.1:5098"
$env:CARD_WEB_URL = $env:CARD_SERVER
npm run check
node --import tsx --test tests/decision.test.ts tests/visible.test.ts tests/battle.test.ts
npx playwright test tests/rooms.spec.ts tests/migration.spec.ts
npx playwright test tests/effects.spec.ts tests/aim.spec.ts tests/table.spec.ts
# 独立进程按公布的选择打完一桌，最后一个数字为真人席数
$server = "../../.artifacts/web/5098/server/bin/CardGame.Server/release/CardGame.Server.dll"
node --import tsx tests/decision.lan.ts $server national:ambitious-6 6
node --import tsx tests/decision.lan.ts $server group:jiange,group:dragon-boat 2
# 需要热更新时启动
npm run dev
```

定位问题可从[大厅](../src/CardGame.Web/src/Lobby.tsx)、[玩法选择](../src/CardGame.Web/src/Modes.tsx)、[会话与重连](../src/CardGame.Web/src/useRoom.ts)、[选择与确认](../src/CardGame.Web/src/game/decision.ts)、[牌桌](../src/CardGame.Web/src/Battle.tsx)、[公开演出事件](../src/CardGame.Lan/LanBattleCue.cs)和[演出时间线](../src/CardGame.Web/src/effects/timeline.ts)进入。规则变更按[开发门禁](DEVELOPMENT_GATES.md#verification-workflow)做固定种子对局与重放验收。
