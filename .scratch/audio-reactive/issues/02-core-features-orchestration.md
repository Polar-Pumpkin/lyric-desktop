# 02 - 音频反应式动态：SpectrumMonitor 需求合并与特征分发

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

把 `SpectrumMonitor` 从「频谱专用门控」扩展为「音频管线共享门控」，不新建第二套采集：

- 帧分发路径上挂 `AudioFeaturesExtractor`：每帧 `SpectrumFrame` 产出 `AudioFeatures`，暴露给订阅方（volatile 交换或事件，沿用现有无锁发布风格）。
- **需求计数合并**：需求方从「可见频谱实例」扩展为「可见频谱实例 ∪ 参与动效的元素（DynamicsMode ≠ Off 且 Visible）」；任一存在即采集，归零停止。全局 `Dynamics.Enabled=false` 时动效订阅方不计入需求。
- inactive（静默判定）状态随特征一并可见，供 `DynamicsEnvelope` 做缓回静止。
- 假 source + 假钟可测（先例：`VolumeMonitor` 门控节奏）。

## Acceptance criteria

- [ ] 任一需求方存在即启动采集，全部归零即停止（与既有频谱门控行为兼容，频谱既有测试无回归）
- [ ] `DynamicsMode=Off` 或全局 Enabled=false 的元素不计入需求
- [ ] 静默 → inactive 转换对订阅方可见，恢复即时
- [ ] 特征输出与输入帧一一对应（同一 TimestampMs 可追溯）
- [ ] 全部新测试通过，Core 既有测试无回归

## Blocked by

01
- 已实现并提交（见 feature/audio-reactive 分支对应 commit）。
