# 02 - 媒体控制元素：SMTC 全链路

Status: `resolved`

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

新增第八种元素类型「媒体控制」，通过 Windows SMTC 控制系统当前媒体会话（见 `docs/adr/0005-smtc-media-control.md`）。App 与 App.Tests TFM 升级为 `net10.0-windows10.0.19041.0` + `SupportedOSPlatformVersion` `10.0.17763.0`。Core 定义 `IMediaSession` / `MediaSessionState` 与 `MediaButtonKind`（`Previous`/`PlayPause`/`Next`/`Mute`）；App 实现 `SmtcMediaSession`（会话切换、播放状态与能力变化事件封送 UI 线程）。`MediaControlsProps`：按钮有序列表（默认上一曲/播放暂停/下一曲）、横/竖排、按钮尺寸、间距、颜色、悬停色。渲染器用 Segoe MDL2 Assets 字形；播放/暂停随状态换字形，静音按钮随端点静音换字形（写入走 01 的 `IVolumeController`）；不支持的操作或无会话时按钮变暗不可点。检查器把 `BuildParts` 泛化为有序列表编辑器（锚点列可选），按钮列表复用。元素作为交互元素接入 01 的命中测试（逐按钮命中）。

## Acceptance criteria

- [x] 编辑模式可添加「媒体控制」元素实例；注册表、工厂默认实例、图标、默认外框就绪
- [x] 用 YesPlayMusic、浏览器视频、Spotify 任一验证：上一曲/下一曲/播放暂停生效，状态变化约 1 秒内反映到按钮字形
- [x] 静音按钮切换系统默认输出静音，与音量元素显示同步
- [x] 无媒体会话或会话不支持某操作时对应按钮变暗、点击无效
- [x] 按钮列表可增删、排序、切换横/竖排，实时生效；进度/音量元素的片段编辑器行为不回退
- [x] 未知 `MediaButtonKind` 值加载时被丢弃而非崩溃；配置 JSON 往返正确
- [x] 构建产物在 Windows 10 1809+ 运行；App.Tests 在新 TFM 下通过
- [x] Core 测试通过：按钮可用性计算（状态 × 能力）、按钮布局（横/竖排命中矩形）、配置往返、工厂默认值

## Blocked by

- `.scratch/overlay-widgets/issues/01-interaction-base-and-volume.md`

## Comments

### 2026-12-03 — 实现完成，待人工验证

- 代码核对：TFM `net10.0-windows10.0.19041.0` + `SupportedOSPlatformVersion` `10.0.17763.0`（App 与 App.Tests）；`ElementCatalog` 注册、图标 ``、默认外框；`SmtcMediaSession` 经 `Dispatcher` 封送 `CurrentSessionChanged`/`PlaybackInfoChanged`；渲染器逐按钮命中（`MediaButtonLayout.Hit`），不可用按钮 `Opacity 0.35` 且 `ActionAt` 返回 null；静音走 `IVolumeController.SetMuted` 并 `Invalidate` 音量状态；`EnumList` 编辑器支持添加/上移/移除，`BuildParts` 未改动；`ConfigNormalizer` 丢弃未定义的 `MediaButtonKind`。
- 验证：`dotnet build` 0 错误 0 警告；`dotnet test` Core 696、App 108 全部通过。
- 待人工确认：真实播放器（YesPlayMusic/浏览器/Spotify）上一曲/下一曲/播放暂停与约 1 秒字形同步；静音与音量元素同步；无会话/不支持操作时变暗不可点；按钮列表编辑与横/竖排实时生效、进度/音量片段编辑器无回退；Windows 10 1809+ 运行。

### 2026-12-03 — 关闭

- 人工确认全部验收项通过（真实播放器控制、静音同步、变暗不可点、列表编辑与横/竖排、进度/音量片段编辑器无回退、Win10 1809+）。
- 后续增强：按钮组在元素外框内的水平（左/中/右）与垂直（上/中/下）对齐。
