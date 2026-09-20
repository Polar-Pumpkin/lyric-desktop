# 03 - 音频反应式动态：App 动效渲染钩子与歌词元素试点

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

App 层动效挂钩，先在歌词两个元素上试点：

- `OverlayVisual` 动效钩子：持有 `DynamicsEnvelope`，`UpdateFrame` 中从特征源取数计算 breath/pulse，走虚方法 `ApplyDynamics(float breath, float pulse)`。
- **默认实现 = 辉光 + 缩放**：
  - 辉光以现有全局阴影为载体——`DropShadowEffect.BlurRadius/Opacity` 在全局阴影基准上呼吸（满强度约 +12 px 模糊，脉冲 +18 px）；全局阴影未启用则不走辉光通道。
  - 缩放：`RenderTransform` 以元素中心为原点，scale = 1 + Intensity·(BreathWeight·breath·0.015 + PulseWeight·pulse·0.04)。
- **性能纪律**：breath/pulse 均低于 0.01 跳过脏化；effect/transform 对象复用，不在帧内重建。
- 编辑模式：不订阅需求（门控不计入）、包络保持 0（动效冻结）。
- 试点接入：`KaraokeLineVisual`（默认辉光+缩放，override 追加已唱色 HSL 亮度呼吸 ±8%、脉冲 +12% 提亮 150 ms 回落）与 `VerticalLyricsVisual`（默认辉光+缩放）。
- Visual 构造注入特征源（先例：频谱/音量 visual 经构造收 monitor）。

## Acceptance criteria

- [ ] 播放时歌词元素可见呼吸（辉光+缩放），鼓点有短促 pop，幅度与全局强度配置成比例
- [ ] 卡拉OK已唱色随电平呼吸、节拍瞬间提亮后 150 ms 回落，色相不变
- [ ] 暂停/静音后约 1 s 缓回静止姿态；恢复播放重新呼吸
- [ ] 编辑模式进入后动效冻结，且不触发采集（可由 02 的门控计数验证）
- [ ] breath/pulse < 0.01 时不产生重绘（可用帧计数/脏标记验证）
- [ ] 全局 `Dynamics.Enabled=false` 时全部试点元素静止
- [ ] Core 全部测试无回归；渲染层手工验证观感（含贴边元素中心缩放不漂移）

## Blocked by

02
- 已实现并提交（见 feature/audio-reactive 分支对应 commit）。
