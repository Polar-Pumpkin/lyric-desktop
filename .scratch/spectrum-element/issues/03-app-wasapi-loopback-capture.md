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
