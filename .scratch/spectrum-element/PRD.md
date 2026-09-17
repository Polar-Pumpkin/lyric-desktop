# PRD: 频谱元素

Status: `ready-for-agent`

## Problem Statement

覆盖层现有元素都是「读状态」型（进度、音量、歌词……），缺少直接反映**音乐本身动态**的组件。用户希望新增音频频谱可视化元素：一组随实时音频律动的条形，让覆盖层「活」起来。代码库现状：不存在任何音频采集能力——仅有的两处音频相关代码是系统音量的 CoreAudio COM interop（`CoreAudioVolumeProvider`，只读音量标量与静音）与 YesPlayMusic 本地 API 轮询（只有曲目元数据与进度，无频谱数据）；项目保持零 NuGet 依赖。

## Solution

新增第七种元素类型「频谱」：通过 **WASAPI loopback** 抓取默认输出设备的系统混音（数据源决策见 ADR 0002），实时 FFT、按对数频带聚合，渲染为一组随音乐律动的条形。**纯音频驱动**——不按播放器播放状态门控，系统在放什么它就反映什么（ADR 0002）。

核心形态：条形阵列 + 镜像开关；四向生长方向（上/下/左/右，镜像始终垂直于生长轴）；沿频率方向的双色渐变；可调条数、间隙、圆角、最小高度、平滑度、灵敏度与刷新帧率。无声时条形自然衰减到零后整体淡出；捕获不可用时元素隐藏、恢复后自动出现。捕获+FFT 管线全局单例，多实例共享；仅当覆盖层可见且存在可见频谱实例时运行（省电优先，见实现决策）。编辑模式播放内置示例律动。

## User Stories

1. 作为用户，我希望在编辑模式添加「频谱」元素实例，以便在桌面覆盖层显示随音乐律动的频谱
2. 作为用户，我希望频谱反映系统正在播放的真实音频（FFT 实时分析），以便它真的「跟着音乐动」
3. 作为用户，我希望频谱听默认输出设备的系统混音，以便任何来源的音乐都能驱动它（ADR 0002）
4. 作为用户，我希望通知音等短暂声音也能被如实反映、但不愿频谱按播放器状态装死，以便行为诚实可预期
5. 作为用户，我希望条形可选向上/向下/向左/向右生长，以便贴着屏幕任意边缘摆放
6. 作为用户，我希望开启镜像后条形沿垂直于生长轴的中心线对称展开，以便获得上下/左右对称的经典观感
7. 作为用户，我希望调整条数（8~160）、间隙、圆角与最小高度，以便从细密栅格到稀疏粗条自由定形
8. 作为用户，我希望条宽随元素宽度自动推导（条数 + 间隙决定布局），以便拖拽缩放即时改变条形粗细
9. 作为用户，我希望条形颜色可选单色，或开启双色渐变（低频色→高频色，沿频率方向过渡），以便匹配桌面配色
10. 作为用户，我希望调节平滑度控制条形的拖尾衰减（关=立即跟随，高=柔缓舞动），以便选择节奏感或柔和感
11. 作为用户，我希望调节灵敏度补偿安静的音乐/激昂的音乐，以便不同音源都有合适的律动幅度
12. 作为用户，我希望刷新帧率可选 24/30/60，以便在流畅与省电间取舍
13. 作为用户，我希望无声（音乐停止）时条形自然衰减到零后元素淡出、声音恢复后立即重现，以便不显示死掉的组件
14. 作为用户，我希望没有可用输出设备或捕获失败时元素隐藏、设备恢复后自动重现并自动重试，以便无需手动干预
15. 作为用户，我希望可以添加多个频谱实例（不同形态/参数），并且它们共享同一份采集数据，以便组合造型而不成倍耗电
16. 作为用户，我希望覆盖层隐藏或所有频谱实例不可见时采集自动停止、需要时自动重启，以便不白耗电
17. 作为用户，我希望编辑模式下频谱播放内置示例律动（无需真实音频），以便随时选中、定位与调参
18. 作为用户，我希望拖拽缩放自由调整频谱的宽与高，且画布分辨率变化时按比例迁移，以便适配多显示器
19. 作为用户，我希望升级后旧存档不加修改即可继续使用，以便不丢失既有布局

## Implementation Decisions

### 数据流与线程模型

- **采集（App 层）**：`WasapiLoopbackSource` 手写 `[ComImport]` interop（先例：`CoreAudioVolumeProvider`）——默认渲染端点上 `IAudioClient.Initialize(SHARED, LOOPBACK)` + `IAudioCaptureClient` 轮询读取；典型格式 IEEE float32 混音，按 `(L+R)/2` 合成单声道。独立后台线程（`ThreadPriority.Lowest`），**零 NuGet 依赖**。
- **DSP（Core 层，可单测）**：`SpectrumAnalyzer`——FFT 窗长 2048、跳距 512（48 kHz 下约 10.7 ms/帧，≈94 帧/秒）、Hann 窗、radix-2 手写实现；输出 dB 归一化幅值谱（下限 −60 dB 映射 0~1）。频带映射 `SpectrumBandMapper`——20 Hz~16 kHz 对数分带（上限 clamp 到 Nyquist），带内取最大值。**灵敏度为 dB 域平移**：`+20·log10(gain)`（gain 0.25~4.0，默认 1.0）后再归一。
- **共享管线**：采集线程产出**不可变** `SpectrumFrame { float[] Magnitudes; int SampleRate; long TimestampMs }`，以 volatile 引用交换发布（无锁）；UI 线程每帧仅取最新帧。频带映射、灵敏度、平滑均为**每实例**在 UI 线程执行的 Core 纯函数（条数是实例参数）。
- **每实例平滑（Core `SpectrumSmoother`）**：上升紧跟（1 帧内到位）、下降按平滑度参数的指数衰减，按 `dt` 归一（帧率无关）；平滑度 0~1（默认 0.5）；输出 clamp 0~1。

### 无声、失败与门控

- **静默判定**：频带总能量低于阈值持续 300 ms → 管线标记 inactive；恢复即时。inactive 时各实例条形自然衰减到 0，随后元素整体淡出（约 200 ms）；信号恢复立即重现。
- **失败处理**：设备丢失/初始化失败 → 管线 inactive（元素隐藏），按 1s→2s→…→5s 封顶的退避自动重试；沿用音量元素「无设备即隐藏、恢复自动出现」的语义（ADR 0001 精神）。
- **需求门控（省电优先）**：`SpectrumMonitor`（Core，先例 `VolumeMonitor` 的门控节奏 + 假钟可测）统计「需求方」：覆盖层可见（非托盘隐藏、非编辑模式）且存在 `Visible=true` 的频谱实例时启动采集，需求归零即停止并释放 `IAudioClient`；默认设备变更以 500 ms 门控轮询检测，变更即重启捕获。编辑模式不采集，走示例内容。
- **最小高度与静默的关系**：最小高度仅在活跃态生效（条形有底座）；静默判定基于音频信号本身，不受最小高度影响。

### 渲染（App 层）

- `SpectrumVisual : OverlayVisual<SpectrumConfig>`：条形为池化 `Rectangle`（`RadiusX/Y` 实现圆角），结构参数（条数/方向/镜像/尺寸）变化时重建池，其余每帧只改几何。条形颜色用**按索引线性插值的纯色**（沿频率方向 BaseColor→GradientColor，视觉上等价于线性渐变、免去逐条画刷对齐）。
- 生长方向枚举 `Growth { Up, Down, Left, Right }`（默认 `Up`，即锚定元素盒底边向上生长）；镜像渲染第二组条形，沿垂直于生长轴的中心线对称。`MinBarHeight` 给条形底座。
- 每帧更新走既有 `UpdateFrame` 帧钩子（`CompositionTarget.Rendering`）；帧率旋钮按 dt 节流形状更新（24/30/60，默认 60）。
- 跟随全局阴影设置；描边为文字元素特性，频谱不参与描边。

### 元素模型与配置（Core 层）

- `ElementType.Spectrum`（编辑器标签「频谱」，slug `spectrum`，注册表 All 列表追加在音量之后）；`ElementFactory` 默认实例：id `spectrum-N`、锚点画布底部居中、默认 480×120、交错偏移沿用现有规则。
- `SpectrumConfig : ElementConfig`（不继承 `TextElementConfig`——频谱无文字）：`Width=480, Height=120, BarCount=48 (8~160), Gap=2 (0~16), BarRadius=2 (0~8), MinBarHeight=2 (0~16), Growth=Up, Mirror=false, BaseColor=#FFFFFF, UseGradient=false, GradientColor=#7FD4FF, Smoothing=0.5, Sensitivity=1.0, Fps=60 (24/30/60)`。
- **尺寸模型（AutoFill，唯一模式）**：条数 + 间隙是旋钮，条宽 = (W − (N−1)·Gap) ÷ N 自动推导；拖拽元素宽度即改变条宽。`ElementResizePolicy` 新分支：宽高双向自由缩放，钳制下限保证条宽 ≥ 1；`SizeHint` 返回 (Width, Height) 供画布迁移按比例缩放。
- `ElementConfigConverter` 两处 switch 增加 `spectrum` 映射；`ConfigStore.Normalize` 补默认值（含未知 `Growth`/`Fps` 回退）。旧存档无 `spectrum` 字段，零迁移风险；未知类型仍按基类保留不渲染（既有行为）。

### 编辑器（App 层）

- 新增可折叠「频谱面板节」：方向下拉（向上/向下/向左/向右）、镜像开关、条数/间隙/圆角/最小高度滑杆、颜色 `ColorField` ×2 + 渐变开关、平滑度/灵敏度滑杆、帧率下拉（24/30/60）。
- `BadgeFor` 加频谱图标（Segoe MDL2 Assets Equalizer 字形，与音量图标的做法一致）；「新元素」下拉自动经注册表获得频谱项。

## Testing Decisions

- **只测外部行为**，Core 层 xUnit，先例：`ProgressTrackerTests`（假钟）、`VolumeLayoutTests` 等。
- **SpectrumAnalyzer**：已知频率纯弦输入 → 能量落在预期 bin；全零输入 → 全零输出；能量守恒 sanity（Parseval 粗检）。
- **SpectrumBandMapper**：对数频带边缘单调、覆盖 20 Hz~16 kHz（clamp Nyquist）、无空频带；不同条数重映射正确；灵敏度 dB 平移与归一、clamp。
- **SpectrumSmoother**：持续输入收敛到目标值；静默衰减到 0；平滑度 0 = 立即跟随；按 dt 归一（不同 dt 序列等价）。
- **SpectrumMonitor**（假 source + 假钟）：需求门控启停、设备失败 → inactive → 退避重试、静默 300 ms 判定与即时恢复。
- **配置**：`SpectrumConfig` JSON 往返；未知 `Growth`/`Fps` 回退默认；`Normalize` 补空；转换器类型映射；工厂 id/锚点；缩放策略分支；`SizeHint` 迁移缩放。
- **示例内容**：`SpectrumSampleContent` 同时刻确定性输出。
- **WPF 渲染层**：薄壳，手工验证（方向/镜像/渐变观感、无声淡出、失败隐藏、多实例共享、托盘隐藏停采）。

## Out of Scope

- 环形/波形线/粒子/点阵形态（RatioDisplay 的 Wavy 预留不适用，频谱形态枚举留待真实需求）
- 按进程过滤采集（Process Loopback API，复杂度高且违背 ADR 0002 取向）
- 按播放器播放状态门控（ADR 0002；未来可加开关）
- Fixed 条宽模式（条数自动填充为唯一尺寸模型）
- 频率范围可配（固定 20 Hz~16 kHz 对数分带）
- 左右声道分离显示（固定单声道混音）
- 频谱对音量/进度元素的联动

## Further Notes

- ADR 0002 记录数据源决策（系统音频 loopback vs 补丁 YPM vs 进程级 loopback vs 模拟动画）与「纯音频驱动不门控」。
- CONTEXT.md 术语已更新：频谱元素、频带、生长方向、镜像频谱、采集管线；元素类型总数与示例内容条目同步修正。
- README 的元素类型介绍在落地 issue（06）中补充（注意：README 当前有未提交的本地改动，需在其基础上追加）。
- 注册面清单（新元素类型的全部触点）：ElementType 枚举+注册表 → Config 子类 → `ElementConfigConverter`（2 处）→ `ElementFactory.AnchorFor` → `ElementResizePolicy` → `MainWindow.CreateVisual`/注册链/帧钩子/编辑模式示例 → `ConfigStore.Normalize` → 编辑器 XAML 面板节 + `Panel.UpdatePanel` + `BadgeFor`。
