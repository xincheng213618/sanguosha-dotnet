# 浏览器与局域网房间

一个 .NET 服务可以同时承载多个独立牌桌。服务端执行规则、AI、随机数和命令，浏览器用 HTTP 提交操作，WebSocket 只推送本座位的最新视图。每张桌子分别串行处理操作，房间列表和其他牌桌无需等待某一桌的 AI 结算。

## 开局

在仓库根目录使用 PowerShell 7，按[环境配置](GETTING_STARTED.md)安装 SDK 和前端依赖。

```powershell
# 仅本机
./tools/Start-Web.ps1 -Port 5088

# 允许同一受信任局域网内的其他设备连接
./tools/Start-Web.ps1 -Port 5088 -Lan
```

加 `-NoOpen` 可禁止自动打开浏览器。本机访问 `http://127.0.0.1:5088`，其他设备输入服务器的局域网地址，例如 `http://192.168.1.10:5088`。检查测试网段能否访问所选端口。按 Ctrl+C 停止服务。

- **快速开局** 将其余座位自动补为 AI，直接进入选将。该桌不会出现在房间列表中。
- **联机房间** 由房主建房。其他玩家可点击邀请链接、输入六位房间号或从列表加入。每位玩家使用各自的浏览器会话。房主可在空位增删 AI，或者一次补齐。满员并且所有真人准备后，房主开始对局。
- **临时断网** 保留座位。浏览器在当前标签页的 `sessionStorage` 保存凭证，刷新后可恢复。WebSocket 断开时客户端通过 HTTP 补读并重连。清除会话、关闭标签页或禁用存储后可能失去凭证。
- **离线座位** 在该席所有已认证的 WebSocket 都关闭，且连续两分钟没有通过验证的 HTTP 访问后，其他真人成员可主动释放座位。等待中的空位可重新加入，已开局的座位交给 AI。离线期间不会自动替换玩家。
- **确认离开** 立即撤销座位凭证。等待时释放座位，开局后由 AI 代打到本局结束，原玩家无法重新加入。房主离开后由仍在房间的第一位真人接任。最后一人离开即关闭牌桌。

| 模式 | 房间 modeId | 牌堆 | 将池 |
| --- | --- | --- | --- |
| 五人、八人军争身份 | `identity:lan-military-5`、`identity:lan-military-8` | `classic:standard-deck`，160 张 | 初代 25 位正式武将，三选一 |
| 五人、八人标准身份 | `identity:lan-5`、`identity:lan-8` | `classic:standard-108`，108 张 | 初代 25 位正式武将，三选一 |

两种牌堆对外保留各自的房间模式标识。服务端通过 `LanMode.ContentModeId` 映射到 `identity:classic-lan-standard-*` 或 `identity:classic-lan-military-*`，启用经典身份的基础体力和战斗规则。初代武将与完整经典内容包共用原始角色声明和技能实现。联机注册表只绑定所选名册的技能包。

仅运行服务端可用 `./tools/Start-LanServer.ps1 -Port 5088`，默认监听所有网卡。

## 完整模式与开局设置

`GET /api/modes` 返回 35 项开局配置，以及人数、规则分组、难度和可选设置。客户端按 `multiplayer` 开放联机入口。每种配置也可以由一名玩家快速开局，其余席位由 AI 补齐。

| 模式 | 标识 | 真人座位 |
| --- | --- | --- |
| 完整身份、双将身份、界限突破 | `identity:classic-5`、`identity:classic-8`、`identity:classic-dual-8`、`identity:classic-boundary-5`、`identity:classic-boundary-8` | 一人或多人 |
| 双人协作 | `team:standard-2v2` | 一人或多人 |
| 国战 | `national:lite-4`、`national:zhang-jiao-4`、`national:ambitious-6` | 一人或多人 |
| 剑阁、龙舟 | `activity:jiange-*`、`activity:dragon-boat-2018` | 一至两人同队 |
| 首领挑战 | `activity:` 下的驱鬼、虎牢、年兽、十殿阎罗、神武各版 | 一至三人同队 |
| 官渡、文和 | `activity:guandu-2023`、`activity:guandu-2026`、`activity:wenhe-2019` | 一至八人 |
| 单骑无双 | `wushuang:solo` | 一至两人 |

客户端按模式返回的 `deckChoices`、`teamChoices`、`guanduRoleChoices`、`aspirationRanks` 选择 `deckId`、`humanTeamId`、`humanGuanduRole`、`wenheAspirationRank`，缺省值依该模式规则生成。完整身份可以在 108 张标准和 160 张军争牌堆间切换。服务端拒绝指定模式未提供的选项。

快速开局还可以指定身份局的 `humanRole` 和开局换牌 `confirmOpeningHand`。完整身份、双将和界限突破的单人快速局允许 `useCustomGenerals`，自建武将由玩家自己的浏览器凭证加载。选将时只有本席出现 `RequestGeneralRoster` 才可切换自选和候选，`fullRoster` 为操作后的范围。龙舟和官渡保留专属选将流程。默认启用 `manualDiscard`，可在创建牌局时关闭。

单人身份局选定第一名武将前，`quickIdentity` 会带回这局的开局选项。改选身份时重新开局，再离开旧桌，旧凭证和选牌不会带入新桌。联机、教学、征程和已经选定主将的对局没有此字段。

联机由服务端分配身份与对抗阵营，使用默认起手规则和公共将池。国战主副将独立明置，对手视图只公开已经明置的槽位和势力。每位玩家收到自己座位的胜负和独立的战绩编号。

协作房间的 `humanSeatSlots` 是从零开始的可加入席位。剑阁为 0、5，龙舟为 0、4，首领挑战为 0、1、2。房主可在创建时为剑阁或龙舟指定全队的 `humanTeamId`，其他席位由 `fixedAi` 标记并锁定。转交房主不会移动队伍或更换阵营。

官渡联机随机分配军队和职责，双方主帅均存活而牌堆耗尽时按平局结算，详见[官渡说明](GUANDU_ACTIVITY.md)。文和联机全员以夺魁为目标，单人开局可自行选择志向。单骑无双沿用原模式标识，双方各自操作限时商店。

## HTTP 协议

协议版本为 `1`。JSON 使用 camelCase 属性、字符串枚举和从零开始的座位号。数据契约见 [LanContracts.cs](../src/CardGame.Lan/LanContracts.cs) 和 [protocol.ts](../src/CardGame.Web/src/game/protocol.ts)。创建或加入成功返回 `{connection: {roomId, token, seat}, view}`。需要凭证的 HTTP 请求发送 `Authorization: Bearer <token>`，用户无权通过请求体指定决策人。

| 请求 | 参数与结果 |
| --- | --- |
| `GET /health`、`GET /api/modes`、`GET /api/generals`、`GET /api/cards` | 服务状态、可用模式、公开武将图鉴与两个牌堆的公开牌名及说明 |
| `GET /api/modes/{id}/generals`、`GET /api/modes/{id}/cards?deckId=...` | 该模式的公开名册和牌名。牌名包含活动场替换，省略牌堆参数时采用模式默认值 |
| `GET /api/rooms` | 公开房间摘要，可按 `?modeId=...` 筛选 |
| `POST /api/rooms` | 传入 `{name, playerName, modeId}`，创建等待中的房间 |
| `POST /api/rooms/quick` | 同建房参数。在公布房号前完成补位和开局。初始化失败时释放预留名额 |
| `POST /api/rooms/{id}/join` | 传入 `{playerName, seat?}`，只能加入等待中的空位 |
| `GET /api/rooms/{id}` | 需要凭证，返回本人 `RoomView` |
| `GET /api/rooms/{id}/advice` | 需要凭证，自己的出牌阶段返回 `{revision, action, selection, reason}`。其他阶段或座位返回 409 |
| `POST /api/rooms/{id}/edit` | 需要凭证，传入 `{expectedVersion, operation, seat?, ready?}`。所有人可 `ready`，房主可 `ai:add`、`ai:remove`、`ai:fill`、`start`。其他真人座位离线满两分钟后，当前成员可 `seat:release` |
| `POST /api/rooms/{id}/input` | 需要凭证，传入 `{requestId, expectedRevision, promptId, actionId, cardIds?, targetSeats?}` |
| `DELETE /api/rooms/{id}/member` | 需要凭证，主动离座，成功返回 HTTP 204 |

释放离线座位需指定 `operation: "seat:release"` 及目标 `seat`，只有 `seats[seat].canRelease` 为真时可用。已订阅房间每两秒检查一次，HTTP 访问时会即时复核。断线宽限从最后一次有效访问或最后一条连接关闭算起，取较晚者。资格变化会更新房间版本并触发推送。重连立即取消资格，普通心跳不更新版本。

房间操作使用 `view.version`。对局命令使用 `view.game.revision` 和 `pendingDecision.promptId.value`，`actionId` 必须来自该座位当前 `actions`。固定出牌、响应和目标组合已绑定在动作编号内，客户端根据 `fixedCardIds`、`fixedTargetSeats` 做点选匹配，另行选择的费用和目标通过 `cardIds` 和 `targetSeats` 回传。变长技能同时给出数量、候选、目标组合与花色约束，最终以引擎校验为准。

顺手牵羊和过河拆桥的单目标手牌分支允许提交可选的 `targetHandSlot`。编号从 0 开始，按目标公开的 `handCount` 给出，不包含暗手牌的实体编号。服务端核验动作、目标区域和范围，其他动作或公开目标牌不接受该参数。若未指定，或结算前目标手牌发生移动，由引擎在结算时重新询问。

允许在锦囊生效后查看手牌时，手牌动作带 `deferTargetHand: true`，房间拒绝预填 `targetHandSlot`。只有当次私有询问的 `visible-target-hand-card-id` 可用于将牌位与获准查看的牌面对应。既有暗牌预选因目标手牌变动失效时，重选者的私有询问包含 `targetHandChanged: true`，不附原牌位。额外弃置的结束选项标为 `isDecline`。批量获得目标牌时，以当前帧的 `selection-count` 和 `selection-index` 表明总数和进度。玩家一次确认后，网页按同一帧的新询问逐次提交合法选项，最终由引擎一次移动，若询问改变则停止。

`edit`、`input` 返回 `{accepted, error, view}`。操作过期时以新视图重新决策。一次输入使用一个非空 GUID，超时重试原样发送同一请求。每席保留最近 128 个请求的结果，同编号同内容只执行一次，同编号不同内容拒绝。越权、无效凭证和不存在的房间以 HTTP 错误及 `{error}` 返回。

手动弃牌时，只有行动席会收到 `LanAction.recommendedCardIds`。建议按保留价值排序，受伤时优先留桃，同分按卡号稳定排序。点击推荐仅选中牌，玩家可以调整后再确认。

## 牌桌、计时与教学

普通房间会直接提交两种没有其他合法操作的唯一选项。其一是濒死救援时只能放弃，其二是顺手牵羊或过河拆桥只能选择目标唯一的手牌槽位。引擎仍通过原座位的完整命令结算并记录这些选择，所以一次提交后局面版本可能增加多次。出现可选技能、亮将、救援用牌或其他手牌槽位时，继续等待玩家操作。

进入正式回合后，房间中有两名及以上真人时，每次出牌或响应限时 20 秒。公开出牌显示行动席位，私有询问只向受邀者显示本席，其他人只看到剩余时间。多人同时受邀时共用同一次计时。刷新、重连、查看商店和其他玩家答复都不会重置当前窗口。真人退出后只剩一名玩家时撤销操作时限，暂时断线仍保留真人座位。选将、起手和限时商店沿用各自流程。

房间可选字段 `decisionClock` 包含窗口号 `windowId`、可公开的 `seat`（可为空）、操作时长 `durationMilliseconds` 和剩余操作时间 `remainingMilliseconds`。另有 `delayMilliseconds` 表示操作前剩余的演出时间。公开出牌和响应按出牌席位预留，真人每张 350 毫秒，AI 每张 600 毫秒。五谷亮牌和真人取牌各预留 420 毫秒，AI 取牌每张 600 毫秒，顺拆的目标牌移动每张 500 毫秒。独立伤害等特效可单独预留 350 毫秒，整段演出最多预留 3 秒。整局时限优先。客户端只显示读秒。服务器到时自动结束出牌或放弃可选响应，必须作答时由本席策略选择合法动作，仍走正常命令校验和回放。下一次询问继续由本人操作。

出牌建议只使用该席可见的角色信息、合法动作及本人本回合的重铸信息，独立计算，不推进对局。浏览器只展示与当前局面版本一致的建议。技能进度 `skillProgress` 按自己的公开或私有技能投影，其他座位的私有标记不会随同返回。国战主将、副将分别检查明置状态。

多人同时受邀时，各真人先收到本席的私有选项。真人答复后，仍待答的 AI 按各自视角独立判断，房间逐条验证并提交实际答复。出现新的真人操作时立即交还控制。

单骑无双和年兽在开局准备完成后按服务器单调时钟计时。浏览器通过 `clockRunning`、`game.wushuang.remainingMilliseconds`、`shopRemainingMilliseconds` 或 `nian.remainingMilliseconds` 展示倒计时。读取、刷新和切换标签页不能延长时限。单骑开局战法限时 15 秒，超时选择首项，每位玩家的普通购物各限时 20 秒，超时结束本轮购物，购买、锁定或刷新均不重置时限。单骑全局 15 分钟，年兽 30 分钟，超时按模式规则结算。战法文本、关卡状态及年兽共享复活次数分别由 `wushuangTactics`、`stageText`、`nian` 提供。

单骑的 `game.wushuang.canPreview` 表示本人可只读查看商店，`waitingForShop` 表示对手正在选购。服务端只向当前购买席位提供可用操作和本次购物剩余时间。

`GET /api/tutorial` 列出四节教学。`GET /api/tutorial/{lesson}` 进入指定一课，`POST` 到同一路径提交一次 `RoomInput`。服务端从对应的固定初始局面恢复真实决策，仅接受这节课指定的操作，并检查真实结算事件。教学不创建房间、不写战绩，重练不影响已有牌局。

## WebSocket 与特效

使用与页面同源的 `ws(s)://<host>/api/rooms/{id}/stream`，握手必须有匹配 HTTP 协议和主机端口的 `Origin`。反向代理需要保留对应的协议和 Host。路径不接受查询参数。连接后 8 秒内只发送一条不超过 256 字节的文本消息 `{"token":"<座位凭证>"}`。不要把凭证写进链接、日志或分享内容。

验证成功后先返回本人完整 `RoomView`，随后按版本更新。慢连接可能合并中间版本，客户端只接受同一房间、同一座位且版本更新的快照。凭证失效或尝试通过订阅提交命令时，服务端发送 `{error}` 并关闭连接。断线重连使用原凭证，无需重新占座。

`RoomView.cues` 提供最近 64 条已提交的公开表现事件。客户端按房间内单调递增的 `sequence` 去重，`revision` 对应引擎状态。首次进入以最新快照为准。已在桌内的浏览器发现序号断档时，用原座位凭证请求 `GET /api/rooms/{id}/cues?after=起始序号&through=结束序号`，取回不含起点、包含终点的连续公开事件。服务只保留最近 4096 条，超出范围返回 410，客户端恢复到最新牌桌。表现事件可用于播放出牌、响应、技能、武器发动、判定结果、回合、摸牌、伤害、失去体力、回复、连环传导、濒死、脱离濒死与阵亡。摸牌只公布数量，判定只展示已公开的有效牌面。询问、暗牌、私有选项、种子、完整事件与命令日志均不进入公共表现流。

五谷丰登的 `harvest` 用 `Open`、`Pick`、`Close` 及同次亮牌的 `key` 标记牌池。领取事件按数值牌位 `slot` 对应最初的公开牌，领取者为 `targetSeats[0]`。

顺拆等目标移动事件使用 `CardTransfer`、`CardDiscard` 或 `CardRemoved`。公开场上牌离场即销毁时，目标事件标记 `LeftGame`，只投影移出游戏，不向任何席位加牌。`sourceSeat` 为失去者，有明确发起者时由 `originSeat` 指明，`originZone` 为原区域，获得者在 `targetSeats`。装备和判定牌可带公开编号 `publicCardId` 和已公开的 `publicCard`。暗手牌不附编号、牌名或花色点数。

## 状态与边界

- 服务端仅在内存保存房间。每个进程最多 64 桌，包含快速局和开局预留名额。查询或创建房间时回收空桌，以及连续两小时无有效活动且无订阅等待的房间。重启服务会清空全部房间。
- 未确认离开的玩家断网后，游戏会等待玩家恢复连接，或由其他成员在宽限期后主动释放。当前没有账户找回、自动超时接管、跨进程存档、公开匹配和额外旁观席。
- 接管离场或离线座位的 AI 使用原座位私有视图、合法动作和已发布选项，通过 `GameEngine.Submit` 提交决策。开局的 `HumanSeats` 与回放记录保持原有语义。接管出牌使用 `SimpleAiBrain`，对缺少公开估值的可选响应采取保守策略。
- 本地 HTTP 适用于受信任测试网络。房间号用于邀请和定位，持有座位凭证即可操作该席。当前服务不提供公网账号验证或传输加密部署。

## 主机故障诊断

意外故障会在服务进程账号的 `%LOCALAPPDATA%\CardGame\Logs\Exceptions` 下建立独立报告。可用服务端配置 `CardReportsRoot` 改到仅主机管理员可读写的专用目录。不要把报告放入网站、素材或公共文件共享目录。浏览器只能收到错误提示及报告编号，没有下载报告的 HTTP 接口。

报告可能包含隐藏身份、牌面和随机种子，供可信主机本地排障使用。先查看 `exception.txt`、`manifest.json` 和可能存在的 `capture-errors.txt`。引擎命令抛错时，`checkpoint.json` 保存最近一次可信命令前缀，`failed-command.json` 记录失败的引擎指令。可用匹配的程序集和内容包通过 `GameReplay.Restore` 还原该前缀，再提交失败指令。异常时的结算栈、区域和玩家快照只供诊断，不能作为恢复源。普通拒绝、无效凭证及陈旧操作不会触发报告。

## 定向验证

```powershell
./tools/Test-Changed.ps1 -CoreFilter @('Multiplayer:', 'LAN rooms:')
```

覆盖真实回环 HTTP、同源 WebSocket、跨房及跨座位隔离、断线重连、凭证撤销、并发重试、公开特效、快速开局、军争选将、离场接管、离线宽限与主动释放、回收和正常终局。跨设备网络与浏览器显示需另行实测。常规玩法验收遵循 [AGENTS.md](../AGENTS.md)。
