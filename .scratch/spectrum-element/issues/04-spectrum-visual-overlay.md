# 04 - 频谱元素：覆盖层渲染与帧钩子接线

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

App 层频谱可视化与 MainWindow 接线：

- `SpectrumVisual : OverlayVisual<SpectrumConfig>`：池化 `Rectangle` 条形（`RadiusX/Y` 圆角）；结构参数（条数/方向/镜像/尺寸）变化重建池，其余每帧只改几何；颜色为按索引线性插值纯色（沿频率方向 BaseColor→GradientColor，`UseGradient=false` 时全 BaseColor）；`MinBarHeight` 底座。
- 生长方向 `Growth { Up, Down, Left, Right }` 默认 `Up`；镜像渲染第二组条形、沿垂直于生长轴中心线对称。
- 每帧消费：`UpdateFrame` 从共享管线取最新帧 → 每实例 频带映射+灵敏度+平滑 → 节流到 `Fps`（24/30/60，按 dt）→ 更新几何。
- 静默/失败表现：inactive 时条形自然衰减到 0，随后元素淡出（约 200 ms）；信号恢复立即重现。
- MainWindow 接线：`CreateVisual` switch、注册/注销链、`OnFrameRendering` 接入、需求门控（可见性变化 → `SpectrumMonitor` 需求计数）。
- 编辑模式：不采集，`SpectrumSampleContent` 驱动示例律动（对齐 `ApplyEditModeSamples` 既有机制）；幽灵显示沿用基类。
- 跟随全局阴影设置；不参与描边。

## Acceptance criteria

- [ ] 播放音乐时频谱实时律动，暂停后条形衰减到零、元素淡出，恢复播放立即重现
- [ ] 四个方向 + 镜像组合渲染正确（几何对称、锚定边正确）；圆角/间隙/最小高度生效
- [ ] 渐变沿频率方向过渡；关闭渐变回纯色；颜色修改实时生效
- [ ] 条数修改即时重建且布局 AutoFill（拖拽宽度改变条宽）
- [ ] 多实例共存：不同参数互不干扰，仅一路采集（日志/断点确认单管线）
- [ ] 托盘隐藏覆盖层后采集停止；重新显示自动恢复
- [ ] 编辑模式显示示例律动，无需真实音频；幽灵显示正常
- [ ] 全局阴影开关对频谱生效；Core 既有测试无回归

## Blocked by

- `.scratch/spectrum-element/issues/01-core-spectrum-dsp.md`
- `.scratch/spectrum-element/issues/02-spectrum-config.md`
- `.scratch/spectrum-element/issues/03-app-wasapi-loopback-capture.md`

## Comments

- 已实现：`SpectrumVisual`（池化 Rectangle、结构签名变更才重建池、每帧只改几何、fps 节流、四向+镜像几何、沿频率方向逐条插值纯色、静默条形衰减后 200ms 淡出、捕获失败隐藏）；MainWindow 接线（CreateVisual/注册链/帧钩子/`UpdateSpectrumDemand` 需求门控：非编辑模式 && 窗口可见 && 存在 Visible 实例）；编辑模式走 SpectrumSampleContent。
- 实现说明：淡出作用于条形画布（`_barsHost.Opacity`）而非 Root——Root 透明度由基类的配置透明度/幽灵规则管理，二者分离互不干扰；全局阴影经基类 ApplyShadow 自动作用于条形画布。
- 消费端说明：多实例每帧各自调 `monitor.Update()`——该调用无门控副作用（只读最新帧+静默计时），重复调用幂等。

- code-review 修复轮：① 静默时序修正——最小高度仅在活跃态生效（静默即撤除底座），条形随 smoother 自然衰减到 0 之后才开始 200ms 淡出，淡出完成后才隐藏条形池（原实现条形停在底座上被硬切、淡出永不渲染）；② 布局签名从每帧字符串改为元组比较（消除每帧分配）；③ 频带映射写入复用缓冲 + smoother 按 bandCount 切片（渲染路径零分配）；④ 需求门控不再只依赖帧钩子——挂上 IsVisibleChanged 并在 SetEditMode 即时触发，防止 WPF 停渲染隐藏窗口时采集停不下来（用户故事 16）。

- 真机冒烟再抓一 bug：评审轮引入的 Span 重载带 `ThrowIfNotEqual(destination.Length, bandCount)` 严格校验，而 SpectrumVisual 传的是整块 MaxBarCount（160）缓冲——首个渲染帧即 ArgumentOutOfRange 崩溃、整个进程退出（默认 48 条）。修复：调用方按 bandCount 切片（`_bandBuffer.AsSpan(0, bandCount)`）并把 bandCount 钳制到 [1, MaxBarCount]。教训：WPF 渲染薄壳无单测覆盖，逐帧异常会杀死 Dispatcher——这类修复必须跑真应用验证。

- 镜像圆角缝隙修复（2026-09-20）：条形由 `Rectangle` 换为 `Border` 逐角圆角——镜像时两根条在对称轴相接，原四角统一圆角使两侧收口处各被削出一个圆角，沿对称轴留下一串尖缝。现轴侧两角取 0、外端两角照常倒圆（圆角=0 或条宽 < 2×半径时自然退化为直角）；非镜像渲染不变。半径帽从 RadiusX/RadiusY 分轴钳制改为统一 `min(半径, min(宽,高)/2)`（Border 会对超额角做比例收缩，视觉等价）。
