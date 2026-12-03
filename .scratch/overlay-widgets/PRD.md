# PRD: 覆盖层小组件（媒体控制、系统状态、时钟、音量交互）

Status: `ready-for-agent`

## Problem Statement

覆盖层目前只能显示信息：整窗鼠标穿透（`WS_EX_TRANSPARENT`），除编辑模式外任何元素都不能交互。用户希望在不打开播放器的情况下控制播放（上一曲/下一曲/播放/暂停/静音/取消静音），并在覆盖层上顺带看到系统状态（CPU、内存、GPU、网络）与时间日期。现有七种元素类型（封面、标题+作者、进度、多行歌词、卡拉 OK、音量、频谱）中没有任何可点击元素，代码库也没有媒体会话控制、硬件监控或时钟数据源。

## Solution

1. **局部可交互**：引入「交互元素」概念。覆盖层默认仍完全穿透；仅当光标位于交互元素外框内时临时取消穿透（保留 `WS_EX_NOACTIVATE`，点击不抢焦点）。两种点击模式在检查器全局页切换：**悬停可点**（默认）与**按住修饰键可点**（默认 Ctrl）。全屏隐藏、临时穿透变淡状态下强制完全穿透（见 ADR 0006）。
2. **媒体控制元素**（第八种元素类型）：通过 Windows SMTC（`GlobalSystemMediaTransportControlsSessionManager`）控制系统当前媒体会话，任何接入 SMTC 的播放器均可用（见 ADR 0005）。一个元素内含有序按钮列表（上一曲、播放/暂停、下一曲、静音），横排或竖排；播放/暂停按钮随播放状态换字形，静音按钮随端点静音状态换字形；会话不支持的操作按钮变暗不可点。
3. **系统状态元素**（第九种元素类型）：默认用 Windows 内置 API 读取 CPU 占用率、内存占用、GPU 占用/显存、网络上下行速率；可选在全局页开启 HWiNFO 共享内存数据源，追加温度/风扇/功耗读数（见 ADR 0007）。
4. **时钟元素**（第十种元素类型）：显示本地时间与可选日期行，格式可选预设或自定义。
5. **音量元素交互**：光标在音量元素上滚轮调节系统输出音量（步长可配，默认 2%），点击音量图标切换静音。

时钟与系统状态元素不依赖播放器：无曲目时仍显示。所有新元素类型增量加入，旧配置无需迁移，版本号不变（未知类型已按 `UnknownJson` 原样回写）。

## User Stories

1. 作为用户，我希望在编辑模式添加「媒体控制」元素实例，以便在覆盖层上直接控制播放
2. 作为用户，我希望媒体控制元素控制系统当前媒体会话（任何支持系统媒体控制的播放器），以便不局限于 YesPlayMusic
3. 作为用户，我希望在检查器中配置按钮序列（上一曲/播放暂停/下一曲/静音）的增删与顺序，以便只放需要的按钮
4. 作为用户，我希望按钮可横排或竖排，按钮大小与间距可调，以便融入布局
5. 作为用户，我希望播放/暂停按钮随播放状态显示对应图标，以便知道点击后的效果
6. 作为用户，我希望静音按钮切换系统默认输出设备的静音，并随静音状态换图标，以便与音量元素一致
7. 作为用户，我希望会话不支持的操作（如无下一曲）或无媒体会话时按钮变暗且不可点，以便不误操作
8. 作为用户，我希望默认把光标移到按钮上即可点击，平时覆盖层依旧鼠标穿透，以便不影响桌面操作
9. 作为用户，我希望可改为「按住修饰键才可点击」模式并选择修饰键，以便避免误触
10. 作为用户，我希望点击覆盖层按钮不会抢走当前窗口焦点，以便游戏或输入不被打断
11. 作为用户，我希望光标悬停在交互元素上时覆盖层不触发悬停变淡，以便看清要点的按钮
12. 作为用户，我希望全屏隐藏或临时穿透变淡时覆盖层完全穿透，以便全屏应用不受干扰
13. 作为用户，我希望按钮悬停与按下有可见反馈，以便确认点击命中
14. 作为用户，我希望在音量元素上滚动滚轮调节系统音量，以便快速调音量
15. 作为用户，我希望点击音量图标切换静音，以便一键静音
16. 作为用户，我希望添加「系统状态」元素实例并选择显示哪些指标（CPU、内存、GPU 占用、显存、下行、上行），以便监控电脑负载
17. 作为用户，我希望系统状态默认零依赖可用，以便不必安装额外软件
18. 作为用户，我希望可选开启 HWiNFO 数据源，追加 CPU/GPU 温度、风扇转速、功耗等读数，以便看到内置 API 拿不到的数据
19. 作为用户，我希望 HWiNFO 未运行或共享内存未开启时看到明确提示（含免费版 12 小时限制说明），以便知道如何修复
20. 作为用户，我希望系统状态的刷新间隔可调（默认 1 秒），以便平衡开销与实时性
21. 作为用户，我希望系统状态指标可横排或竖排、每项带简短标签，以便紧凑或清晰显示
22. 作为用户，我希望添加「时钟」元素实例显示时间，可选显示日期行，以便覆盖层兼作桌面时钟
23. 作为用户，我希望时钟格式可选预设（24 小时、12 小时、含秒）或自定义格式串，以便符合习惯
24. 作为用户，我希望时钟与系统状态元素在播放器未运行时仍显示，以便独立使用
25. 作为用户，我希望新元素沿用主题取色、字体面板、布局方案与导入导出，以便与现有元素一致

## Implementation Decisions

- **元素类型**：`ElementType` 追加 `MediaControls`、`SystemStatus`、`Clock`（追加在末尾，不改既有值）；`ElementCatalog` 各分支（显示名、json 键、MDL2 图标、Props 类型、默认外框、文字字体类型）补齐。
- **交互基础（App）**：`OverlayWindow.ApplyExStyle` 拆分 `WS_EX_TRANSPARENT` 与 `WS_EX_NOACTIVATE`：交互时只去掉前者。`OverlayController` 在存在可交互元素且非编辑时轮询光标（帧钩子内；渲染暂停时用约 33ms 的低频计时器），命中测试交互元素外框（Core 纯函数 `InteractionHitTester`），按模式决定 `ClickThrough`。现有 `CanvasCursor` 的「仅 HoverDim 才轮询」规则扩展为「HoverDim 或存在交互元素」。
- **交互配置（Core）**：`AppConfig.Interaction`（新类 `InteractionRules`：`Mode` = `Hover`/`Modifier`，`Modifier` = `Ctrl`/`Alt`/`Shift`，默认 `Hover` + `Ctrl`），GlobalSchema 新增「交互」分组。新增属性，旧配置缺省即默认值，不升版本。
- **交互判定（Core 纯逻辑）**：`InteractionPolicy.Decide(editing, hiddenForFullscreen, passThroughHotkeyOn, mode, modifierDown, cursorOverInteractive) → bool clickable`；悬停变淡在 `cursorOverInteractive` 时抑制。
- **媒体会话（Core 接口）**：`IMediaSession`：`MediaSessionState? Current`（`IsPlaying`、`CanPrevious`、`CanNext`、`CanPlayPause`），`Task Previous/Next/TogglePlayPause()`。App 实现 `SmtcMediaSession`，事件回调封送到 UI 线程。
- **TFM**：App 与 App.Tests 改为 `net10.0-windows10.0.19041.0`，`SupportedOSPlatformVersion` = `10.0.17763.0`（SMTC 管理器自 1809 起提供）；Core 保持 `net10.0`。
- **按钮列表**：`MediaControlsProps { List<MediaButtonKind> Buttons; Orientation; ButtonSize; Gap; Color; HoverColor }`，`MediaButtonKind` = `Previous`/`PlayPause`/`Next`/`Mute`，默认 `[Previous, PlayPause, Next]`。检查器把 `BuildParts` 泛化为有序列表编辑器（锚点列可选），按钮列表复用之。
- **静音写入**：`IVolumeProvider` 旁新增 `IVolumeController { SetLevel(double); SetMuted(bool); }`，由 `CoreAudioVolumeProvider` 同时实现（`IAudioEndpointVolume::SetMasterVolumeLevelScalar` / `SetMute`）。媒体控制的静音按钮与音量元素交互共用。
- **音量交互**：`VolumeProps` 新增 `WheelStep`（默认 0.02，0 = 关闭滚轮）与 `ClickIconToMute`（默认开）；滚轮依赖系统「悬停时滚动非活动窗口」设置（Win10 默认开）。
- **系统状态（Core）**：`ISystemMetricsSource.Sample() → SystemMetrics`（各指标可空）；`SystemMetricsMonitor` 按 `IntervalMs`（默认 1000，范围 250~5000）门控，在后台线程采样，帧钩子只取最新快照。内置实现：CPU = `GetSystemTimes` 差分；内存 = `GlobalMemoryStatusEx`；GPU = PDH 计数器 `\GPU Engine(*)\Utilization Percentage`（按引擎类型取最大）与 `\GPU Adapter Memory(*)\Dedicated Usage`；网络 = `NetworkInterface.GetIPStatistics` 差分（汇总运行中的非回环网卡）。不引入 NuGet 包。
- **HWiNFO（可选）**：`AppConfig.SystemStatus.HwinfoEnabled`（默认关）。`HwinfoSharedMemorySource` 以 `MemoryMappedFile.OpenExisting("Global\\HWiNFO_SENS_SM2")` 只读解析头/传感器/读数表；按读数标签（不区分大小写子串）匹配用户配置的条目。打不开时状态为「不可用」并在检查器提示。
- **系统状态元素**：`SystemStatusProps { List<MetricEntry> Metrics; Orientation; ShowLabels; Gap }`，`MetricEntry { MetricKind Kind; string Label; string HwinfoMatch }`，`MetricKind` = `Cpu`/`Memory`/`GpuLoad`/`GpuMemory`/`NetDown`/`NetUp`/`Hwinfo`。数值格式由 Core `MetricFormatter` 负责（百分比取整、内存 `GB` 一位小数、速率自适应 `KB/s`/`MB/s`）。无数据显示 `—`。
- **时钟元素**：`ClockProps { ClockFormat Format; string CustomFormat; bool ShowDate; string DateFormat }`；Core `ClockFormatter` 用 `IClock` 本地时间格式化，非法自定义格式回退预设。
- **内容门控**：时钟与系统状态元素 `HasContent` 不依赖 `HasTrack`；媒体控制元素在无会话时仍显示（按钮变暗）。

## Testing Decisions

- 只测外部行为：给定输入状态，断言输出（是否可点击、格式化文本、门控采样次数、配置往返）。
- Core 测试：`InteractionPolicy` 真值表、`InteractionHitTester`（外框/缩放/锚点）、`SystemMetricsMonitor`（假源 + 假钟：间隔门控、源异常→指标为空）、CPU/网络差分计算、`MetricFormatter` 边界、HWiNFO 解析器（构造的字节缓冲：签名错误、版本、读数匹配）、`ClockFormatter`（预设/自定义/非法回退）、新 Props 的配置往返与规范化钳制、工厂默认实例、未知 `MediaButtonKind`/`MetricKind` 值的容错。
- 参考既有测试：`tests/LyricOverlay.Core.Tests/VolumeMonitorTests.cs`、`SpectrumMonitorTests.cs`、`V3/` 下的配置测试。
- SMTC、PDH、CoreAudio 写入、窗口样式只做手动 QA（清单写在各 issue）。

## Out of Scope

- 喜欢/收藏按钮、下一曲预告（用户明确不要）。
- 用 SMTC 作为曲目/歌词数据源（播放状态仍来自 YesPlayMusic，见 ADR 0003）。
- 指定控制某个特定进程的媒体会话（只控制系统当前会话）。
- 系统状态的折线历史图、阈值告警。
- HWiNFO 以外的第三方硬件源（LibreHardwareMonitor、AIDA64 等）。
- 触摸/笔输入专门适配。

## Further Notes

- HWiNFO 免费版共享内存运行 12 小时后自动关闭且需手动重开；7.0 起该选项默认关闭。提示文案需说明这两点。
- 交互模式与悬停变淡共存：光标在交互元素上时不变淡，在其他元素上照旧变淡。
- 新术语见 `CONTEXT.md`：交互元素、点击模式、媒体控制元素、媒体按钮、系统状态元素、系统指标、HWiNFO 数据源、时钟元素。
