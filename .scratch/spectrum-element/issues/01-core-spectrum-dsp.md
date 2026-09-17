# 01 - 频谱元素：Core DSP 管线

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

Core 层（纯 C#，零依赖）频谱信号处理管线，不触碰音频硬件：

- `Spectrum/SpectrumAnalyzer`：手写 radix-2 FFT（窗长 2048、跳距 512）、Hann 窗、单声道输入 → dB 归一化幅值谱（下限 −60 dB 映射 0~1）。
- `Spectrum/SpectrumFrame`：不可变帧 `{ float[] Magnitudes; int SampleRate; long TimestampMs }`。
- `Spectrum/SpectrumBandMapper`：20 Hz~16 kHz 对数分带（上限 clamp Nyquist），带内取最大值；灵敏度 = dB 域平移 `+20·log10(gain)`（0.25~4.0）后归一，clamp 0~1。
- `Spectrum/SpectrumSmoother`：上升紧跟、下降按平滑度（0~1，默认 0.5）指数衰减，按 `dt` 归一（帧率无关），输出 clamp 0~1。
- `Spectrum/ISpectrumSource`：帧源接缝（App 层 WASAPI 实现之；测试用假实现）。
- `Spectrum/SpectrumMonitor`：需求门控编排（假钟可测，先例 `VolumeMonitor`）——需求计数启停采集、设备失败退避重试（1s→2s→…→5s 封顶）、静默判定（频带总能量低于阈值持续 300 ms → inactive，恢复即时）。
- `Presentation/SpectrumSampleContent`：编辑模式示例频带（同一时刻确定性输出）。

数值细节以 PRD「Implementation Decisions」为准。

## Acceptance criteria

- [ ] SpectrumAnalyzer：440 Hz 纯弦（48 kHz 采样）能量落在预期 bin；全零输入全零输出；Parseval 能量粗检通过
- [ ] SpectrumBandMapper：频带边缘单调、覆盖 20 Hz~16 kHz、无空频带；条数 8/48/160 重映射正确；灵敏度平移与 clamp 正确
- [ ] SpectrumSmoother：持续输入收敛；静默衰减到 0；平滑度 0 立即跟随；不同 dt 序列结果等价
- [ ] SpectrumMonitor（假 source + 假钟）：需求 0→1 启动、1→0 停止；失败 → inactive → 退避重试序列正确；静默 300 ms → inactive、恢复即时
- [ ] SpectrumSampleContent 同时刻两次调用输出一致
- [ ] 全部新测试通过，Core 既有测试无回归

## Blocked by

（无，可与 02 并行）

## Comments

- 已实现并通过全部测试（36 个频谱用例；全套 421 通过）。FFT 为预计算 twiddle 表的迭代 radix-2，窗长 2048 / 跳距 512 / Hann / −60 dB 归一；对拍测试与朴素 DFT 逐 bin 误差 < 0.01。
- 偏差：`SpectrumSmoother.Smoothing` 改为可写属性（原设计只读）——编辑器面板需要运行时改平滑度，避免重建 smoother。
- 验收对照：SpectrumAnalyzer 纯弦峰值/零输入/朴素 DFT 对拍/削波钳制/错误长度抛出 ✓；BandMapper 单 bin 定带/单调/无死带/增益平移/空帧 ✓；Smoother 收敛/衰减/帧率无关/钳制/变长 ✓；Monitor 需求启停/退避序列/静默 300ms/即时恢复 ✓；SampleContent 确定性 ✓。

- code-review 修复轮：`SpectrumFrame.Peak` 跳过 bin 0（DC）——与频带映射的 DC 排除对齐，防止直流偏置信号让静默检测永不判定无声；`SpectrumBandMapper` 增加 Span 目标重载供渲染路径零分配复用（数组重载保留给测试）；`SpectrumSampleContent` 把不随频带变化的 beat 提升到循环外。Parseval 验收以更强形式落实：朴素 DFT 逐 bin 对拍（<0.01）替代粗检。
