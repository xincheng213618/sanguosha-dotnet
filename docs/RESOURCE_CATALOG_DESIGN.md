# 武将与卡牌资源目录

规则内容与静态素材分别维护：`ContentRegistry` 决定武将、技能、卡牌和模式的规则身份；资源目录保存图片、录音、来源与适用绑定。素材存在不表示对应武将或规则已经实现。

| 关系 | 当前表示 |
| --- | --- |
| 武将与技能 | `ContentGeneralDefinition.Id` → `SkillIds` → `ContentSkillDefinition.Id` |
| 武将与立绘 | `general-art-catalog.json` 按外观键保存默认皮肤和 skins |
| 卡牌与牌面 | `card-art-catalog.json` 关联牌种与本地图片，运行时叠加实体花色点数 |
| 短音效 | [事件播放映射](../src/CardGame.Web/src/useBattleSounds.ts) 选取已有的本地 WAV |
| 音乐与录音 | `game-audio-catalog.json` 的 assets 保存文件，bindings 保存适用关系 |
| 图鉴装饰 | `gallery-ui-assets.json` 记录背景、卡框、徽章与 atlas 帧 |

## 运行关系

```text
内容武将 ID → 技能 ID → 技能定义／规则程序
        ↓ 玩家可见身份
武将外观键 → 本机选中的 skinId
        ↓
已提交技能／阵亡事件 → 音频 bindings → asset → 本地播放器
```

图鉴列出该武将已核实的台词，支持逐句试听。对局自动配音要求武将版本、当前皮肤与技能／阵亡用途匹配；尚未匹配本地皮肤的录音可以列出试听，不凭相似姓名自动套用。

`sourceGeneralIds`、`sourceSkinIds`、`sourceSkillIds` 与 `sourceGeneralClasses` 保留来源系统标识；本地 `generalKey` 和 `skinId` 用于素材关联。普通、界、神、SP、谋等版本独立对应，不能仅凭中文同名合并。

文件来源记录包括原始地址、来源证据、格式、字节数、时长和 SHA-256。OGG 导入为 PCM WAV 时分别记录原始与交付哈希，台词文字和绑定关系独立于文件保存。同一录音可供多个绑定引用，无需重复存储。

## 导入与表现边界

### 代码、目录与素材的交付

| 内容 | 交付方式 | 读取入口 |
| --- | --- | --- |
| 操作、样式与公共演出 | React、CSS、PixiJS 和 GSAP 由 Vite 构建 | [Web 客户端](WEB_CLIENT.md) |
| 素材关联与规则资料 | 按程序集内逻辑名嵌入选定的 JSON | [房间服务](../src/CardGame.Lan/CardGame.Lan.csproj) 和相应目录加载器 |
| 立绘与牌画 | 原项目图片和独立图集 | [WebGallery](../src/CardGame.Server/WebGallery.cs) 与 [Web 美术](WEB_ART.md) |
| 音效、台词和选定的音轨 | 选定的短音效随页面构建，台词按 ID 读取，用户自选文件只保存在浏览器 | [音频](BATTLE_AUDIO.md) |

原项目的 [Assets](../src/CardGame.Wpf/Assets) 继续作为数据目录。房间服务通过 `/art` 仅提供 PNG、JPG 和 WebP。服务器可用 `CardArtRoot` 指定本机目录，浏览器不能指定服务器文件路径。皮肤清单只包含已解析且存在的文件。武将、技能与外观的关系见[武将图鉴](GENERAL_GALLERY.md)。

公开的已提交事件决定演出，资源加载或播放失败不会改变规则。隐匿武将在身份公开前不会触发泄露角色身份的配音。偏好见[本机设置](PLAYER_PREFERENCES.md)，模块职责见[架构说明](ARCHITECTURE.md)。
