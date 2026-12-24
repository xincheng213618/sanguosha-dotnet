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

仅运行服务端可用 `./tools/Start-LanServer.ps1 -Port 5088`，默认监听所有网卡。已有桌面联机客户端可继续通过 HTTP 访问同一服务。其本地模式、存档与联机房间相互独立。

## HTTP 协议

协议版本为 `1`。JSON 使用 camelCase 属性、字符串枚举和从零开始的座位号。数据契约见 [LanContracts.cs](../src/CardGame.Lan/LanContracts.cs) 和 [protocol.ts](../src/CardGame.Web/src/game/protocol.ts)。创建或加入成功返回 `{connection: {roomId, token, seat}, view}`。需要凭证的 HTTP 请求发送 `Authorization: Bearer <token>`，用户无权通过请求体指定决策人。

| 请求 | 参数与结果 |
| --- | --- |
| `GET /health`、`GET /api/modes`、`GET /api/generals`、`GET /api/cards` | 服务状态、可用模式、公开武将图鉴与两个牌堆的公开牌名及说明 |
| `GET /api/rooms` | 公开房间摘要，可按 `?modeId=...` 筛选 |
| `POST /api/rooms` | 传入 `{name, playerName, modeId}`，创建等待中的房间 |
| `POST /api/rooms/quick` | 同建房参数。在公布房号前完成补位和开局。初始化失败时释放预留名额 |
| `POST /api/rooms/{id}/join` | 传入 `{playerName, seat?}`，只能加入等待中的空位 |
| `GET /api/rooms/{id}` | 需要凭证，返回本人 `RoomView` |
| `POST /api/rooms/{id}/edit` | 需要凭证，传入 `{expectedVersion, operation, seat?, ready?}`。所有人可 `ready`，房主可 `ai:add`、`ai:remove`、`ai:fill`、`start`。其他真人座位离线满两分钟后，当前成员可 `seat:release` |
| `POST /api/rooms/{id}/input` | 需要凭证，传入 `{requestId, expectedRevision, promptId, actionId, cardIds?, targetSeats?}` |
| `DELETE /api/rooms/{id}/member` | 需要凭证，主动离座，成功返回 HTTP 204 |

释放离线座位需指定 `operation: "seat:release"` 及目标 `seat`，只有 `seats[seat].canRelease` 为真时可用。已订阅房间每两秒检查一次，HTTP 访问时会即时复核。断线宽限从最后一次有效访问或最后一条连接关闭算起，取较晚者。资格变化会更新房间版本并触发推送。重连立即取消资格，普通心跳不更新版本。

房间操作使用 `view.version`。对局命令使用 `view.game.revision` 和 `pendingDecision.promptId.value`，`actionId` 必须来自该座位当前 `actions`。固定出牌、响应和目标组合已绑定在动作编号内，客户端根据 `fixedCardIds`、`fixedTargetSeats` 做点选匹配，只回传需要手动选择的 `cardIds` 和 `targetSeats`。变长技能同时给出数量、候选、目标组合与花色约束，最终以引擎校验为准。

`edit`、`input` 返回 `{accepted, error, view}`。操作过期时以新视图重新决策。一次输入使用一个非空 GUID，超时重试原样发送同一请求。每席保留最近 128 个请求的结果，同编号同内容只执行一次，同编号不同内容拒绝。越权、无效凭证和不存在的房间以 HTTP 错误及 `{error}` 返回。

## WebSocket 与特效

使用与页面同源的 `ws(s)://<host>/api/rooms/{id}/stream`，握手必须有匹配 HTTP 协议和主机端口的 `Origin`。反向代理需要保留对应的协议和 Host。路径不接受查询参数。连接后 8 秒内只发送一条不超过 256 字节的文本消息 `{"token":"<座位凭证>"}`。不要把凭证写进链接、日志或分享内容。

验证成功后先返回本人完整 `RoomView`，随后按版本更新。慢连接可能合并中间版本，客户端只接受同一房间、同一座位且版本更新的快照。凭证失效或尝试通过订阅提交命令时，服务端发送 `{error}` 并关闭连接。断线重连使用原凭证，无需重新占座。

`RoomView.cues` 提供最近 64 条已提交的公开表现事件。客户端按房间内单调递增的 `sequence` 去重，`revision` 对应引擎状态。首次进入或游标落在保留范围之外时，以最新快照为准。表现事件可用于播放出牌、响应、技能、武器发动、判定结果、回合、摸牌、伤害、失去体力、回复、连环传导、濒死、脱离濒死与阵亡。摸牌只公布数量，判定只展示已公开的有效牌面。询问、暗牌、私有选项、种子、完整事件与命令日志均不进入公共表现流。

## 状态与边界

- 服务端仅在内存保存房间。每个进程最多 64 桌，包含快速局和开局预留名额。查询或创建房间时回收空桌，以及连续两小时无有效活动且无订阅等待的房间。重启服务会清空全部房间。
- 未确认离开的玩家断网后，游戏会等待玩家恢复连接，或由其他成员在宽限期后主动释放。当前没有账户找回、自动超时接管、跨进程存档、匹配和观战。
- 接管离场或离线座位的 AI 使用原座位私有视图、合法动作和已发布选项，通过 `GameEngine.Submit` 提交决策。开局的 `HumanSeats` 与回放记录保持原有语义。接管出牌使用 `SimpleAiBrain`，对缺少公开估值的可选响应采取保守策略。
- 本地 HTTP 适用于受信任测试网络。房间号用于邀请和定位，持有座位凭证即可操作该席。当前服务不提供公网账号验证或传输加密部署。

## 定向验证

```powershell
./tools/Test-Changed.ps1 -CoreFilter @('Multiplayer:', 'LAN rooms:')
```

覆盖真实回环 HTTP、同源 WebSocket、跨房及跨座位隔离、断线重连、凭证撤销、并发重试、公开特效、快速开局、军争选将、离场接管、离线宽限与主动释放、回收和正常终局。跨设备网络与浏览器显示需另行实测。常规玩法验收遵循 [AGENTS.md](../AGENTS.md)。
