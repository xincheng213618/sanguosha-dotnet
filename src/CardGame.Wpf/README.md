# 共享素材

这里仅保留 [Assets](Assets)。原有工程已经移除，素材路径继续供内容清单、维护脚本、开发中的游戏进程和新 Web 客户端使用，无需 Windows 桌面运行时。

- [WebClient](../CardGame.Server/WebClient.cs) 仅对外提供图片文件，台词按已登记的标识访问。
- [CardGame.Lan](../CardGame.Lan/CardGame.Lan.csproj) 嵌入山河图的布局与图鉴数据。
- [Web 前台](../CardGame.Web/src) 使用项目的牌画和短音效。新增插画在 [public](../CardGame.Web/public)，来源和取样顺序见[美术说明](../../docs/WEB_ART.md)。

从仓库根目录的 [Play.cmd](../../Play.cmd) 启动。
