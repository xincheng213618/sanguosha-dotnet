# 服务端异常报告与复现

[GameExceptionReportStore](../src/CardGame.Lan/GameExceptionReportStore.cs) 以运行服务的账号写入 `%LOCALAPPDATA%\CardGame\Logs\Exceptions\`。每份报告独立使用 UTC 时间和随机编号命名。可用 `CardReportsRoot` 指定主机的私有目录。服务拒绝把目录配置在公开站点和素材目录内。只向可信主机管理员开放文件系统权限，禁止通过共享盘或反向代理公开该目录。

游戏命令抛出异常时，服务先保存堆栈和最后可信的命令前缀，让故障房间停止推进。定时器、主动提交和 AI 接管走同一个记录入口。教学和山河图的引擎操作也可保留失败指令。HTTP 层遇到已记录的异常时复用原编号，其他意外异常只记录可获得的诊断信息。正常的规则拒绝、身份校验失败、过期输入和断开连接不会生成报告。

浏览器只收到安全的错误提示和已成功生成的报告编号。目录不可写时请查看主机服务日志。报告不会自动上传或进入玩家战绩。排查完成后可由主机管理员按需删除，报告不会自动轮换覆盖。

| 文件 | 用途 |
| --- | --- |
| `exception.txt` | 入口、时间、原始异常及内部异常的调用堆栈，优先写入并刷盘 |
| `manifest.json` | 运行时、系统、程序集版本与模块 ID、引擎修订号和故障状态 |
| `checkpoint.json` | 健康会话的已提交命令或故障局的最后可信命令前缀，包含随机种子、选项、内容包与指纹 |
| `failed-command.json` | 直接导致引擎抛错的未提交命令，非命令入口可能无此文件 |
| `battle-log.json` | 最近 400 条牌局记录 |
| `resolution-stack.json` | 故障时的结算帧 |
| `card-zones.json` | 故障时的完整实体牌位置 |
| `player-snapshot.json` | 引擎主视角状态，可能含私有数据 |
| `capture-errors.txt` | 单项采集失败的原因，其余材料会继续保存 |
| `README.txt` | 文件说明和复现步骤 |

## 本机复现

1. 通过 `manifest.json` 和内容指纹确认匹配的引擎与内容包。保留原始报告，在独立进程中复现。
2. 用 `GameCheckpointJson.Deserialize` 和 `GameReplay.Restore` 恢复 `checkpoint.json`。如果缺失或校验失败，保留现有材料并检查 `capture-errors.txt`。
3. 若有 `failed-command.json`，用 `CommandJson.Deserialize` 读取其中的唯一指令并通过 `Submit` 提交。结算栈、牌区和快照只作诊断，无法代替可信命令前缀。

报告可能包含所有座位的隐藏手牌、身份与尚未公开的选择。请勿把整个目录发送给其他玩家。更多联机边界见[浏览器房间协议](LAN_PROTOTYPE.md)。
