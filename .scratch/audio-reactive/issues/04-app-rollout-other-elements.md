# 04 - 音频反应式动态：铺开其余元素

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

把 03 的动效钩子铺到剩余元素：

- `CoverVisual`、`TitleArtistVisual`、`VolumeVisual`：接入默认辉光+缩放实现（封面不变色）。
- `ProgressVisual`：默认辉光+缩放 + override 追加色彩流动——渐变沿条长方向缓慢平移，幅度 ∝ 低频能量 × Intensity（`RatioDisplayConfig` 的 Bar/Ring 两种形态都要生效）。
- `SpectrumVisual`：确认默认 `DynamicsMode.Off` 生效、不叠加动效（其自身即音频反应）。
- 多实例：同类型多元素各自持有包络实例、共享同一特征源，动效一致。

## Acceptance criteria

- [ ] 上述元素播放时有呼吸/脉冲反应，幅度与全局强度成比例；暂停后缓回静止
- [ ] 封面与标题元素颜色不变；进度条 Bar 与 Ring 形态的渐变均有流动
- [ ] 频谱元素默认无叠加动效
- [ ] 同类型多实例动效同步、无相互干扰
- [ ] 全局 Off 或元素 Off 时完全静止且不计入采集需求
- [ ] Core 全部测试无回归；渲染层手工验证观感

## Blocked by

03
- 已实现并提交（见 feature/audio-reactive 分支对应 commit）。
