# 02 - 频谱元素：元素类型与配置

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

Core 层第七种元素类型的配置与注册面：

- `ElementType.Spectrum` + `ElementTypeRegistry`（标签「频谱」，slug `spectrum`，All 列表追加在音量之后）。
- `SpectrumConfig : ElementConfig`（不继承 TextElementConfig）：`Width=480, Height=120, BarCount=48, Gap=2, BarRadius=2, MinBarHeight=2, Growth=Up, Mirror=false, BaseColor=#FFFFFF, UseGradient=false, GradientColor=#7FD4FF, Smoothing=0.5, Sensitivity=1.0, Fps=60`；`SizeHint` 返回 (Width, Height)。
- `ElementConfigConverter` 两处 switch 增加 `spectrum` 映射。
- `ElementFactory`：默认实例 id `spectrum-N`、锚点画布底部居中、沿用交错偏移。
- `ElementResizePolicy`：频谱分支——宽高双向自由缩放，钳制下限保证条宽 ≥ 1（条宽 = (W − (N−1)·Gap) ÷ N）。
- `ConfigStore.Normalize`：补频谱默认值；未知 `Growth`/`Fps` 回退默认。

## Acceptance criteria

- [ ] 注册表含频谱项，标签/slug 正确
- [ ] `SpectrumConfig` JSON 往返字段与类型无损；未知 `Growth`/`Fps` 值回退默认
- [ ] 转换器 `spectrum` ↔ `Spectrum` 双向映射正确
- [ ] 工厂默认实例：id 序号、底部居中锚点、默认参数齐全
- [ ] 缩放策略：拖宽/拖高按分支生效；极小宽度下条宽钳制 ≥ 1
- [ ] `Normalize` 对空字段补默认；旧存档（无 spectrum 类型）不受影响，既有测试无回归

## Blocked by

（无，可与 01 并行）

## Comments

- 已实现并通过测试。枚举/注册表/SpectrumConfig/转换器两处 switch/工厂底部居中锚点/缩放策略（条宽 ≥1 钳制）/Normalize 全部落位。
- 偏差：Normalize 在验收标准之外额外钳制 BarCount(8~160)、Sensitivity(0.25~4)、Smoothing(0~1)——防御手改配置产生超界值；未知 Growth 由 NullTolerantEnumConverterFactory 兜底为零值 Up，Normalize 的 Enum.IsDefined 检查为纵深防御。

- 条数上限 160→256（2026-09-20）：2048 点 FFT@48 kHz 在 20 Hz–16 kHz 对数跨度内约 680 个 bin，256 条仍保证低频段以外的每个频带可独占 bin。配套补齐 AutoFill 不变式的最后一环：`SpectrumVisual.ApplyConfig` 现在把元素宽度钳制到 ≥ 条数+间隙（与缩放策略同一下限）——此前仅拖拽路径有该下限，面板直接拉高条数会让默认宽度元素的条宽算出负值、整条频谱消失。
