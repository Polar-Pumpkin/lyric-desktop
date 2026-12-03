# 媒体控制使用 Windows SMTC，App 目标框架升级到 Windows 10 SDK

媒体控制元素通过 `GlobalSystemMediaTransportControlsSessionManager` 控制系统当前媒体会话（上一曲、下一曲、播放/暂停），而非调用 YesPlayMusic 接口。这样任何接入系统媒体控制的播放器（YPM、Spotify、浏览器、系统播放器）都能被控制，也不受 YPM 旧版 API 与 3.0 MCP 两套来源的差异影响（ADR 0003）。备选方案的否决理由：YPM 旧版 HTTP API 只读、MCP 的控制能力依赖用户手动开启且只覆盖 YPM；模拟媒体键（`keybd_event` VK_MEDIA_*）无法得知会话是否支持某操作、也拿不到播放状态来切换按钮字形。静音不属于 SMTC，按钮直接写默认输出设备的端点静音，与音量元素（ADR 0001）共用同一 CoreAudio 端点。

为调用 WinRT，`LyricOverlay.App` 与 `LyricOverlay.App.Tests` 的 TFM 从 `net10.0-windows` 改为 `net10.0-windows10.0.19041.0`，并设 `SupportedOSPlatformVersion` 为 `10.0.17763.0`（SMTC 会话管理器自 Windows 10 1809 提供）。TFM 只决定编译所用的 SDK 引用程序集，运行时最低版本由 `SupportedOSPlatformVersion` 决定。`LyricOverlay.Core` 保持 `net10.0`，只定义 `IMediaSession` 接口与状态，便于在无 WinRT 的测试中用假实现。

接受的代价：输出目录增加 Windows SDK 投影程序集（`Microsoft.Windows.SDK.NET.dll`，约 20 MB 级）；控制的是「系统当前会话」，多个播放器同时运行时由系统决定当前会话，本应用不提供选择；SMTC 事件在后台线程触发，必须封送到 UI 线程；部分播放器对 `CanNext`/`CanPrevious` 上报不准确，按钮可用性以会话上报为准。
