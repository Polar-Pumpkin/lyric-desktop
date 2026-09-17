# 频谱元素的数据源是系统音频 loopback

频谱元素通过 WASAPI loopback 抓取 Windows 默认输出设备（eRender/eConsole）的系统混音，实时 FFT 出频谱，纯音频驱动——不按 YesPlayMusic 的播放状态门控。备选方案的否决理由：补丁 YesPlayMusic 本地 API 增加频谱字段需要魔改 YPM（同 ADR 0001 的否决理由）；进程级 Process Loopback API 复杂度高且把「听什么」绑定到单一进程，与「读系统端点」的既有取向相悖；模拟动画不真实、观感穿帮。纯音频驱动的推论是有意接受的：通知音等其他系统声音也会让频谱律动，这是诚实行为的代价而非缺陷。若未来 Fork YPM 魔改出频谱 API，可重新评估数据源与门控。

实现取向上维持仓库零 NuGet 依赖：WASAPI interop 手写 `[ComImport]`（先例 `CoreAudioVolumeProvider`），FFT 手写 radix-2 并进 Core 配单测。
