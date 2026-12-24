# 开发入门 / Developer quick start

[中文](#中文) · [English](#english) · [Host API](#host-api) · [人物注册 / Character registration](CHARACTER_MODULES.md#内容声明)

## 网页客户端 / Web game

源码目录的默认入口需要 PowerShell 7、Node.js 22.12+、npm 以及 [global.json](../global.json) 指定的 SDK。详见[网页指南](WEB_CLIENT.md)和[联机协议](LAN_PROTOTYPE.md)。

Use PowerShell 7, Node.js 22.12+ with npm and the SDK pinned in the repository. The launcher builds the browser client and starts a local server. Add `-Lan` for a trusted network or `-NoOpen` to skip opening the browser.

```powershell
./tools/Start-Web.ps1
```

## 运行示例 / Run the sample

在仓库根目录运行。Run from the repository root with the SDK selected in [global.json](../global.json).

```powershell
dotnet run --project samples/CardGame.Headless
dotnet run --project samples/CardGame.Headless -- --custom-general
```

## 中文

无界面示例通过 `Submit` 开局和选将，检查对手手牌的隐藏，并比较 checkpoint 恢复及命令重放后的各座位视图。完整流程和预期输出见 [示例说明](../samples/CardGame.Headless/README.md)。运行 WPF 客户端需要 Windows。

`--custom-general` 提供宿主自带内容的例子。`IGameContentPackage.Register` 注册武将，派生模式通过 `GeneralPoolIds` 让其可选。宿主用 `ContentRegistry.Build` 组装标准包和练习包。见 [练习内容包](../samples/CardGame.Headless/TrainingGeneralPackage.cs) 和 [宿主入口](../samples/CardGame.Headless/Program.cs)。

后续命令使用当前视图发布的候选、修订号和询问 ID。提交后检查 `Accepted`，再刷新玩家视图。向玩家发送 `CreateSnapshot(viewerSeat)`。Checkpoint、命令记录与结算栈留在可信宿主，恢复失败时保留原存档。见 [运行时边界](content/skill-composition/contracts/RUNTIME_BOUNDARIES.md) 和 [存档恢复](SAVE_AND_RESUME.md)。

内置武将在人物目录中注册。玩法批次验收见 [开发门禁](DEVELOPMENT_GATES.md#verification-workflow)。

## English

The headless sample submits a start command and a general selection. It checks hidden hands and compares every seat's view after checkpoint restoration and command replay. See the [sample README](../samples/CardGame.Headless/README.md) for expected output. The WPF client requires Windows.

`--custom-general` shows a host-supplied `IGameContentPackage`. It registers a general and adds it to a separate mode's `GeneralPoolIds`. The host combines the standard and training packages with `ContentRegistry.Build`. See the [training package](../samples/CardGame.Headless/TrainingGeneralPackage.cs) and [host source](../samples/CardGame.Headless/Program.cs).

Use the current view's choices, revision and prompt ID for subsequent submissions. Check `Accepted` and refresh the view. Send each player their `CreateSnapshot(viewerSeat)` and keep the checkpoint, command journal and resolution stack on the trusted host. Preserve the original save on restore failure. See [runtime boundaries](content/skill-composition/contracts/RUNTIME_BOUNDARIES.md) and [save and resume](SAVE_AND_RESUME.md).

For built-in content use [character registration](CHARACTER_MODULES.md#内容声明). For gameplay batch acceptance follow the [development gates](DEVELOPMENT_GATES.md#verification-workflow).

## Host API

```csharp
using System;
using CardGame.Content.Standard;
using CardGame.Core;

var registry = StandardContentRegistry.Create();
var engine = GameEngine.CreateStandard(new GameOptions
{
    ModeId = "identity:standard-5",
    PlayerCount = 5,
    HumanSeat = 0,
    HumanRole = Role.Lord,
    UseInteractiveSetup = true,
    AiPolicyVersion = AiDecisionPolicy.CurrentVersion
}, registry);

var start = engine.Submit(new StartGameCommand(engine.Revision));
if (!start.Accepted)
    throw new InvalidOperationException(start.Error?.Message);

var playerView = engine.CreateSnapshot(viewerSeat: 0);
```
