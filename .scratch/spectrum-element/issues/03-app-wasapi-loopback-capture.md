# 03 - 频谱元素：WASAPI Loopback 采集

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

App 层手写 WASAPI loopback 采集（零 NuGet 依赖，先例 `CoreAudioVolumeProvider` 的 `[ComImport]` 风格）：

- `WasapiLoopbackSource : ISpectrumSource`：默认渲染端点 `IAudioClient.Initialize(SHARED, LOOPBACK)` + `IAudioCaptureClient` 轮询；float32 混音 `(L+R)/2` 合成单声道；独立后台线程（`ThreadPriority.Lowest`）按跳距喂 `SpectrumAnalyzer`，产出不可变 `SpectrumFrame` volatile 发布（无锁）。
- 生命周期：Start/Stop 释放 COM 对象（`Marshal.ReleaseComObject`，先例同音量）；设备格式协商失败/设备移除 → 报告失败交 `SpectrumMonitor` 退避重试。
- 默认设备变更：500 ms 门控轮询默认端点 id（复用 MMDeviceEnumerator interop），变更即重启捕获。
- 与 `SpectrumMonitor` 对接：需求门控（覆盖层可见 + 存在可见频谱实例时才运行）、静默 inactive 透传。
- 频率范围外的处理、缓冲溢出（discontinuity 标志）丢弃重同步。

## Acceptance criteria

- [ ] 播放任意系统音频时 `Latest` 帧持续更新（时间戳前进、幅值非全零）；停止播放后 300 ms 内转 inactive
- [ ] 无音频设备/初始化失败不崩溃：source 报告失败，Monitor 进入退避重试，设备恢复后自动重启
- [ ] 需求归零后采集线程退出、COM 对象释放（无泄漏；重复 Start/Stop 稳定）
- [ ] 切换默认输出设备后捕获跟随新设备
- [ ] Core 侧 `SpectrumMonitor` 测试保持通过；interop 层手工验证清单（播放/暂停/静音、拔设备、切设备）记录在 issue 评论

## Blocked by

- `.scratch/spectrum-element/issues/01-core-spectrum-dsp.md`

## Comments

- 已实现：`WasapiLoopbackSource`（手写 IAudioClient/IAudioCaptureClient interop，200ms 缓冲、float32/int16 双格式、EXTENSIBLE SubFormat 解析、SILENT/丢包重同步、专用后台线程 Lowest 优先级、volatile 帧发布）。
- 采集线程内 500ms 轮询默认设备 id，变更即重开会话；重开失败 → `_running=false` 交还 SpectrumMonitor 退避重试（1s→5s 封顶）——与 Monitor 的假件测试协同覆盖了需求门控与失败语义。
- 自动化测试覆盖 Monitor 层（假 source）；**interop 本体需要真机手工验证，待办**：① 播放音乐 Latest 持续更新 ② 暂停 300ms 后 inactive ③ 播放中拔设备→隐藏、重插→自动恢复 ④ 切换默认设备跟随 ⑤ 反复 Start/Stop 无泄漏。留待用户跑 app 验证（见 issue 06 清单）。

- code-review 修复轮（关键）：COM 释放所有权转移——原实现在 TryOpenDevice 的 finally 里立即 ReleaseComObject，而采集线程整个会话都在使用那些 RCW（会导致 RCW 断连后调用抛异常、或引用滞留至 finalizer）。现在 CaptureSession 持有 client/capture RCW 并在 Dispose 中释放；TryOpenDevice 仅在失败路径释放；设备 RCW（open 后不再使用）维持立即释放。另：RunSession 的 catch 增加 InvalidComObjectException；删除死字段 `_session`；float/int16 混音合并为共享 AppendMono 循环。
- **崩溃修复（2026-09-24，crash dump 取证）**：`LyricOverlay.App.exe.58668.dmp`（进程运行 3 天 16 小时后崩溃，未处理 CLR 异常）定位为采集线程「重开失败」路径的 NRE：RunSession 返回（设备变更或会话死亡）→ `TryOpenDevice` 失败把 `out session` 置 null → 循环 return 触发 finally 的 `session.Dispose()` 空引用。cdb 反汇编证实异常 IP 落在 CaptureLoop 的 finally funclet（栈上 CaptureLoop 双帧 +0x13c/+0x12a 即方法体与 funclet）。这正是本 issue AC「无音频设备/初始化失败不崩溃」的违反——之前只能真机手工验证的场景③④（拔设备/切默认设备）首次被自动化覆盖。修复：`TryOpenDevice` 改为返回 `ICaptureSession?`（失败显式 null，废除 `null!` 出参），finally 改 `session?.Dispose()`；新增 `tests/LyricOverlay.App.Tests`（App csproj 加 InternalsVisibleTo；`ICaptureSession` + `RunCaptureLoopForTests` 作为测试缝，免去真机 WASAPI 依赖），回归测试修复前红（复现同型 NRE 双帧栈）、修复后绿；全量 483 Core + 3 App 测试通过，Debug/Release 0 错误且 WasapiLoopbackSource 的 CS8602 警告消除。
- **复查修复轮（2026-11-30）**：① 修复类 XML 注释错位——`ICaptureSession` 原先插在类注释与类声明之间，连续 `///` 会合并，导致两个 summary 都挂到接口上、`WasapiLoopbackSource` 丢失类文档，接口已移至类注释之前；② `RunCaptureLoopForTests` 先置 `_running=true`，`IsRunning` 断言不再是恒真空断言；③ `CaptureSession.Dispose` 加幂等标志——重开会话时 `TryOpenDevice` 若抛异常（而非返回 null），finally 会对已释放的旧会话二次 `ReleaseComObject`；④ `CaptureLoop` 外层加兜底 catch：后台线程未处理异常会终止整个进程（与 dump 同型风险），现在降级为 `Debug.WriteLine` + not-running 交 Monitor 退避；⑤ 补「重开抛异常不逸出」用例；⑥ 测试工程删除非必需的 `UseWPF`。全量 **483 Core + 4 App** 通过，Debug/Release 0 错误（`MainWindow.xaml.cs:303` 的 CS8602 为既存告警，与本次无关）。
