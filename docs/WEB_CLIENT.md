# 网页身份场

在源码仓库里双击 [Play.cmd](../Play.cmd)，或在仓库根目录的 PowerShell 7 里运行下面任意一条命令。第一次启动需要 npm 获取锁文件指定的依赖。开发环境使用 [global.json](../global.json) 对应的 .NET SDK、Node.js 22.12+ 和 npm。

```powershell
./tools/Start-Web.ps1
./tools/Start-Web.ps1 -Lan -Port 5088
./tools/Start-Web.ps1 -NoOpen -Port 5089
```

第一条只监听本机，默认地址为 `http://127.0.0.1:5088/`。第二条监听所有网卡，适用于受信任的局域网。多网卡时核对终端列出的地址，房间邀请会复制浏览器当前的地址。第三条自选端口并关闭自动打开浏览器的行为。保留启动终端，按 Ctrl+C 会停止服务并清空内存牌局。服务器运行时再次双击启动器会打开已有本机服务。要重新构建，请先停止原服务。

浏览器直接运行 React 和 PixiJS。玩家设备只需要浏览器。游戏规则、AI、座位授权与联机房间都在服务端运行。项目的原 Windows 模式、桌面存档和活动场可通过 [Start-Game.ps1](../tools/Start-Game.ps1) 使用，网页当前覆盖身份场。

## 从大厅到牌桌

- 点击左上角头像更改昵称和本机头像。图鉴里的皮肤仅修改本机显示，受击与技能特写也使用当前皮肤。
- 选择五人或八人、标准或军争。两个牌堆分别有 108 和 160 张牌，使用初代 25 位武将的正式规则。快速开局直接补齐 AI。联机房间可邀请同服玩家，房主可以增减 AI。
- 身份随机分配。按提示选将，查看基础体力和技能后确认出征。只在轮到自己时显示个人决定。
- 点击亮起的手牌，再选亮起的武将。也可以按住手牌向上拖，指向线变成金色时松手即可选中目标，仍需确认出牌。松手时没有指向合法目标，或在拖动中按 Esc，会保留此前的选择。选中多名目标时，头像上的数字表示顺序。
- 主动技能、响应、重铸和额外选项按当前提示处理。悬停或长按手牌看效果，点武将旁的资料按钮查看技能、装备与判定区。
- 数字键 1–9 选牌或选将，Enter 确认，Esc 清除选择，Ctrl + Enter 结束出牌，空格跳过本机演出。战报显示最近的公开动作。
- 同一标签页刷新会用本页凭证回到原座位。明确离场后无法恢复该座位。开局后离场由 AI 接管。如果仅仅断开连接，其他人要等离线两分钟后才能手动释放。房间生命周期、权限与重试见[联机说明](LAN_PROTOTYPE.md)。

## 演武场和实战

从大厅点击「演武场」，或在新标签页直接打开 `http://127.0.0.1:5088/#practice`。可以更换攻击者与目标，在「基础与技能」「锦囊与判定」间切换。点击预设即可重放，拖动时间条可以定格，播放键从当前帧继续。这里的场景数据用于预览，不会写入真实房间。

[战斗反馈](BATTLE_FEEDBACK.md)采用同一套渲染代码。飞牌、刀光、火焰、雷击、闪避、技能切入、锦囊与判定牌依据实际座位和牌面定位。客户端只在服务端确认伤害或回复后展示体力变化。播放速度和关闭特效只影响本机。浏览器禁用 WebGL 或设备丢失时会尝试使用 Canvas。设置和皮肤存在本机浏览器，座位凭证仅放在当前标签页的会话存储。

在「设置」里打开「战斗音效」可以听到项目已有的[原创短音效](../src/CardGame.Wpf/Assets/Audio/README.md)。默认静音，拖动时间条和切到后台时不会补播。网页没有背景音乐和武将语音。

## 开发

在仓库根目录先运行 `./tools/Start-Web.ps1 -NoOpen`。另开终端运行以下命令启动支持热更新的开发页面。

```powershell
Set-Location ./src/CardGame.Web
npm run dev
```

Vite 把 `/api`、WebSocket、`/health` 和 `/art` 转给 .NET。用 `$env:CARD_SERVER` 可指定另一个本机地址。完整运行时入口见 [WebClient.cs](../src/CardGame.Server/WebClient.cs)，默认托管 [前端](../src/CardGame.Web) 的 `dist` 输出，从现有 [Assets](../src/CardGame.Wpf/Assets) 读取图片。主机配置 `WebClientRoot` 和 `CardArtRoot` 可覆盖目录。相对路径基于服务端内容根。网页运行无需构建 WPF，也不读取桌面存档。

| 修改内容 | 位置 |
| --- | --- |
| 大厅、联机等待与邀请 | [Lobby.tsx](../src/CardGame.Web/src/Lobby.tsx) |
| 鉴权、重连与原请求重试 | [useRoom.ts](../src/CardGame.Web/src/useRoom.ts)、[transport.ts](../src/CardGame.Web/src/transport.ts) |
| 选项、选牌与顺序 | [decision.ts](../src/CardGame.Web/src/game/decision.ts)、[materials.ts](../src/CardGame.Web/src/game/materials.ts) |
| 牌桌布局、选将与结算 | [Table.tsx](../src/CardGame.Web/src/Table.tsx)、[Battle.tsx](../src/CardGame.Web/src/Battle.tsx) |
| 公开特效与表现状态 | [LanBattleCue.cs](../src/CardGame.Lan/LanBattleCue.cs)、[useEffects.ts](../src/CardGame.Web/src/useEffects.ts) |
| 动画节奏、攻击与锦囊 | [timeline.ts](../src/CardGame.Web/src/effects/timeline.ts)、[paint.ts](../src/CardGame.Web/src/effects/paint.ts)、[tricks.ts](../src/CardGame.Web/src/effects/tricks.ts) |
| 预览场景 | [Practice.tsx](../src/CardGame.Web/src/Practice.tsx) |

## 定向检查

在 `src/CardGame.Web` 内执行。浏览器检查需要 Playwright 对应的 Chromium 和运行中的游戏服务。可通过 `$env:CARD_WEB_URL` 指定测试服务，默认访问本机 5088 端口。每个用例使用自己的浏览器会话。

```powershell
npm run build
node --import tsx --test tests/decision.test.ts tests/visible.test.ts
npm run test:rooms
npx playwright test tests/effects.spec.ts
npx playwright test tests/table.spec.ts
npx playwright test tests/aim.spec.ts
```

要用独立进程验证多席位决策，先从仓库根目录执行 `dotnet build src/CardGame.Server`，再到前端目录运行下面的脚本。它在随机回环端口创建测试服务，默认覆盖四个模式，每桌两位 HTTP 玩家。第二条指定满席八人军争。

```powershell
node --import tsx tests/decision.lan.ts ../CardGame.Server/bin/Debug/net8.0/CardGame.Server.dll
node --import tsx tests/decision.lan.ts ../CardGame.Server/bin/Debug/net8.0/CardGame.Server.dll identity:lan-military-8 8
```

规则变更沿用[开发门禁](DEVELOPMENT_GATES.md#verification-workflow)的固定种子对局与重放验收。
