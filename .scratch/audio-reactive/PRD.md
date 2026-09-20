# PRD: 音频反应式动态

Status: `ready-for-agent`

## Problem Statement

覆盖层的七种元素里，只有频谱随音乐动；其余元素（歌词、封面、标题、进度、音量）都是「读状态」型静态呈现。用户希望整个覆盖层随音乐「活」起来：歌词随电平呼吸、鼓点带来短促脉动、色彩随能量流动。现状：实时音频管线（`ISpectrumSource` + `SpectrumMonitor` + `SpectrumAnalyzer`，ADR 0002）已经存在，但产出的频带数据只服务频谱条形，没有面向全部元素的通用「音频特征」抽象；`OverlayVisual` 也没有动效挂钩。可复用资产：`CompositionTarget.Rendering` 逐帧驱动 + 手工 easing（歌词元素已有逐帧缩放机械）、全局阴影配置、`SpectrumMonitor` 的需求门控与静默判定。

## Solution

把频谱管线**泛化**为通用 **AudioFeatures** 特征服务：每帧产出「电平 + 低频能量 + 节拍事件」，任何元素都可订阅（无第二套采集）。动效分两层叠加：

- **呼吸层**（电平驱动）：慢速、克制的持续律动——辉光模糊/不透明度起伏、整元素缩放 ±1~2%；
- **脉冲层**（节拍驱动）：bass onset 触发的短促脉动——缩放 pop ~4% 弹回、辉光闪烁、色彩提亮。

效果词汇（共识）：**辉光/阴影、缩放、色彩流动**三通道；不使用不透明度通道。全部七种元素可参与（频谱元素本身即音频反应，默认不叠加）；每元素三态开关（跟随全局/关/自定义强度）；全局一套「动感」主控参数；暂停/静音时动效约一秒缓回静止姿态。

## User Stories

1. 作为用户，我希望播放时歌词元素有轻微的辉光与缩放呼吸，以便覆盖层随音乐「活着」而不干扰阅读
2. 作为用户，我希望鼓点到来时元素轻微 pop 一下，以便获得节拍感
3. 作为用户，我希望卡拉OK已唱部分的颜色随电平呼吸、节拍瞬间提亮，以便演唱进度本身也有律动
4. 作为用户，我希望进度条渐变随低频能量缓慢流动，以便低调的色彩动感
5. 作为用户，我希望暂停或静音后动效约一秒内缓回静止姿态，以便安静时不显示还在动的界面
6. 作为用户，我希望有一个全局「动感」主控（开关/强度/呼吸-脉冲配比），以便一处调节全局观感
7. 作为用户，我希望每个元素可单独关闭或自定义强度，以便封面等元素保持稳重
8. 作为用户，我希望没有任何元素订阅动效时不产生额外采集/计算开销，以便省电（沿用需求门控）
9. 作为用户，我希望编辑模式下动效冻结在静止姿态，以便摆放与调参不受干扰
10. 作为用户，我希望旧布局存档升级后零修改可用，以便不迁移配置

## Implementation Decisions

### 特征服务（Core 层）

- `Audio/AudioFeatures`：不可变快照 `{ float Level; float Bass; bool Beat; long TimestampMs }`——Level 全带归一电平（0~1）、Bass 20~160 Hz 频带能量（0~1）、Beat 本帧是否 bass onset。
- `Audio/AudioFeaturesExtractor`：从既有 `SpectrumFrame`（dB 幅值谱）推导，复用 FFT 输出；onset 判定 = Bass 超过其短期均值 ×1.4 且高于绝对下限，不应期 150 ms。
- **编排复用**：不新建管线。在 `SpectrumMonitor` 的帧分发路径上挂特征提取；**需求计数合并**——可见的频谱实例或任何「参与动效」的元素（DynamicsMode ≠ Off 且 Visible）任一存在即采集，需求归零即停止（先例：频谱/音量门控节奏）。
- `Audio/DynamicsEnvelope`（纯函数，假钟可测）：输入特征 + dt + 配置权重 → 输出 breath/pulse 两个标量。breath = Level 经 **2× 调优增益**（典型混音下呼吸可见）后钳制 0~1、约 400 ms 低通；pulse = onset 即时置 1、约 150 ms 指数回落；信号静默（monitor inactive）时包络目标 0，约 1 s 缓回（共识：缓回静止）。全部按 dt 归一、帧率无关。

### 渲染（App 层）

- `OverlayVisual` 增加动效钩子：持有 `DynamicsEnvelope`，`UpdateFrame` 中计算后走虚方法 `ApplyDynamics(float breath, float pulse)`；**默认实现 = 辉光 + 缩放**，子类可 override 追加色彩（KaraokeLine、Progress）。
- **辉光**：以现有全局阴影为载体叠加——`DropShadowEffect.BlurRadius/Opacity` 在全局阴影基准上呼吸（满强度约 +12 px 模糊，脉冲再闪 +18 px）；不新增「凭空发光」，全局阴影未启用的元素只走缩放通道。
- **缩放**：`RenderTransform` 以元素中心为原点，scale = 1 + Intensity·(BreathWeight·breath·0.015 + PulseWeight·pulse·0.04)。
- **色彩流动**：KaraokeLine 已唱色 HSL 亮度呼吸 ±8%、脉冲瞬间 +12% 提亮 150 ms 回落（色相不动）；Progress 渐变上叠加一道流光——流速随低频能量加速（位移幅度 ∝ 低频能量 × Intensity）、亮度同样随低频缩放，节拍推动加速。其余元素不变色；封面只参与辉光/缩放。
- **性能**：breath 与 pulse 均低于 0.01 时跳过脏化（不重绘静止画面）；`DropShadowEffect`/`Transform` 对象复用、不在帧内重建；特征提取已在采集 hop 率（≈94 Hz）完成，UI 每帧只做插值。

### 配置（Core 层）

- `AppConfig` 新增 `Dynamics` 节：`Enabled=true, Intensity=1.0 (0~2), BreathWeight=0.6 (0~1), PulseWeight=1.0 (0~1)`。
- `ElementConfig` 基类新增 `DynamicsMode { FollowGlobal, Off, Custom }`（默认 FollowGlobal）与 `DynamicsIntensity=1.0 (0~2，仅 Custom 生效)`。**例外**：`SpectrumConfig` 默认 `DynamicsMode.Off`——频谱自身即音频反应，叠加会造成双重律动。
- 编辑模式：门控不采集，动效冻结在静止姿态（先例：编辑模式频谱走示例内容；动效的示例预览见 Out of Scope）。
- 旧存档无新字段 → `ConfigStore.Normalize` 补默认，零迁移；未知枚举回退默认。

### 编辑器（App 层）

- 全局设置区新增「动感」节：总开关、强度滑杆、呼吸/脉冲配比两滑杆。
- 每元素面板通用节新增三态下拉（跟随全局/关/自定义）+ 自定义强度滑杆（Custom 时可见）。

## Testing Decisions

- Core xUnit，只测外部行为（先例：频谱 36 用例、`ProgressTracker` 假钟）。
- **AudioFeaturesExtractor**：已知频率纯弦 → Level/Bass 落在合理区间且增益扫描单调；低频阶跃信号恰好触发一次 onset、不应期内不重复；静音输入不触发。
- **DynamicsEnvelope**：稳态输入收敛；onset 后按 ~150 ms 回落；inactive 后 ~1 s 缓回 0；不同 dt 序列结果等价（帧率无关）；权重为 0 的通道恒为 0。
- **SpectrumMonitor 门控合并**（假 source + 假钟）：频谱实例与动效订阅者任一存在即启动、归零停止；`DynamicsMode=Off` 的元素不计入需求。
- **配置**：`Dynamics` 节与元素三态字段 JSON 往返；未知 `DynamicsMode` 回退；`Normalize` 补默认；`SpectrumConfig` 默认 Off。
- WPF 渲染层薄壳手工验证：呼吸/脉冲观感、暂停缓回、编辑模式冻结、中心缩放锚点在贴边元素上不漂移。

## Out of Scope

- 不透明度通道（共识明确排除）
- BPM/风格自适应强度（慢歌呼吸、快歌脉冲的自动切换）
- 环境光/氛围层（第 8 种元素类型）
- 独立位移/弹跳通道（中心缩放已含视觉位移感）
- 编辑模式下的示例律动预览（频谱已有先例，动效预览留待真实需求）
- 频谱形态变体、按进程过滤、按播放器状态门控（沿用 spectrum PRD 的既有 deferred；ADR 0002）

## Further Notes

- **不新增 ADR**：数据源沿用 ADR 0002（系统音频 loopback）；特征泛化是同一管线的消费方扩展，不改变数据源决策。
- CONTEXT.md 术语（音频特征/动效/呼吸/脉冲/三态开关）与 README 元素介绍在落地 issue 06 中同步。
- 触点清单：`AppConfig.Dynamics` → `ElementConfig` 三态字段 → `SpectrumMonitor` 需求合并 → `OverlayVisual` 动效钩子 → 各 Visual `ApplyDynamics`（Karaoke/Progress override）→ 编辑器全局节 + 元素通用节 → `ConfigStore.Normalize`。
