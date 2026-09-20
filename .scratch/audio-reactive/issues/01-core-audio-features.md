# 01 - 音频反应式动态：Core 特征提取与包络

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

Core 层（纯 C#，零依赖）的音频特征与动效包络，不触碰音频硬件：

- `Audio/AudioFeatures`：不可变快照 `{ float Level; float Bass; bool Beat; long TimestampMs }`（Level 全带归一电平 0~1、Bass 20~160 Hz 频带能量 0~1、Beat 本帧是否 bass onset）。
- `Audio/AudioFeaturesExtractor`：从既有 `SpectrumFrame`（dB 幅值谱）推导，复用 FFT 输出、无第二套采集；onset = Bass 超过短期均值 ×1.4 且高于绝对下限，不应期 150 ms。
- `Audio/DynamicsEnvelope`：纯函数、假钟可测——输入特征 + dt + 配置权重，输出 breath/pulse 标量。breath = Level 约 400 ms 低通；pulse = onset 即时置 1、约 150 ms 指数回落；inactive 时包络目标 0、约 1 s 一阶缓回；按 dt 归一（帧率无关）。
- `Configuration`：`AppConfig.Dynamics { Enabled=true, Intensity=1.0 (0~2), BreathWeight=0.6, PulseWeight=1.0 }`；`ElementConfig` 基类新增 `DynamicsMode { FollowGlobal, Off, Custom }`（默认 FollowGlobal）与 `DynamicsIntensity=1.0`；`SpectrumConfig` 默认 `DynamicsMode.Off`；`ConfigStore.Normalize` 补默认 + 未知枚举回退；`ElementConfigConverter` 兼容（新字段对旧存档透明）。

数值细节以 PRD「Implementation Decisions」为准。

## Acceptance criteria

- [ ] AudioFeaturesExtractor：纯弦输入 Level/Bass 落在合理区间；增益扫描单调；低频阶跃恰好触发一次 onset、不应期内不重复；静音输入不触发
- [ ] DynamicsEnvelope：稳态输入收敛；onset 后按 ~150 ms 回落；inactive 后 ~1 s 缓回 0；不同 dt 序列结果等价；权重为 0 的通道恒 0
- [ ] 配置：`Dynamics` 节与元素三态字段 JSON 往返；未知 `DynamicsMode` 回退 FollowGlobal；`Normalize` 补默认；`SpectrumConfig` 默认 Off；旧档（无新字段）反序列化后行为不变
- [ ] 全部新测试通过，Core 既有测试无回归

## Blocked by

（无）
- 已实现并提交（见 feature/audio-reactive 分支对应 commit）。
