# PRD：Lyric Overlay v3 重写

## Context

现状：WPF/.NET 10，约 14.5K 行。核心痛点在 App 层：
- `EditorWindow.Panel.cs`（1641 行）用一长串 `is XConfig` 判断切换约 9 个面板分区，再手工把字段一一拷进控件，配了约 75 个只提交单个字段的事件处理器。每加一个参数要改 4 处（Config、XAML、Sync、Handler）。
- `MainWindow.xaml.cs` 按类型维护 5 个视觉列表，每帧分别循环更新。编辑器是独立窗口，和画布割裂。
- 配置模型冗余：`CoverConfig` 的 Width/Height 永远相等；进度/音量的组成片段是一堆扁平的 bool+Anchor 字段；`ConfigStore.Load` 遇到损坏的 JSON 时静默回退默认值，用户布局直接丢失。
- 卡拉 OK「一行多处同时开始填色」：默认居中对齐下，`FollowAlignment` 被解析成 `CenterOut`（`Core/Configuration/KaraokeGradientLayout.cs`），会从两端同时向中间填色。另外，现在是**行级**按时间比例扫色，不是逐字（`LrcParser` 不解析 YRC 逐字时间轴）。

用户已确定：Core+App 全部重写（仍用 WPF）；画布内浮动检查器取代独立编辑器窗口；Fluent 毛玻璃风格；参数分「基础/高级」两层；v2 配置自动迁移；新功能包括主题/预设与布局方案、全局热键与智能显隐（悬停变淡、全屏程序时切换、按程序名单、暂停后淡出）、罗马音、显示器变动时自动适应。

重写不等于丢弃逻辑。已有测试覆盖的算法（轮询状态机、进度外推、歌词链与缓存、MCP 客户端、频谱 DSP、吸附数学）以现有测试为规格移植，接口重新整理。

## 执行方式

1. 在新分支 `rewrite-v3` 上开发，master 保持可用。
2. 先按仓库惯例写 `.scratch/v3-rewrite/PRD.md` 和 `issues/NN-*.md`（`Status: ready-for-agent`），内容即本方案；写一份 ADR `docs/adr/0004-v3-architecture.md`，并同步 `CONTEXT.md` 的新术语（布局方案、主题、显隐规则、参数层级）。
3. 按下文 issue 顺序逐个实现，每个 issue 完成后跑测试并提交。

## 架构

### 解决方案结构（保持两个项目 + 测试）

```
src/LyricOverlay.Core      net10.0，无 UI，纯逻辑，全部可单测
  Config/        v3 模型、Schema、迁移、存储
  Playback/      播放源（旧 API / MCP / Auto）、轮询编排、进度外推
  Lyrics/        LRC 解析、来源链、缓存、副歌词（翻译/罗马音）
  Audio/         频谱 DSP、动感（呼吸/脉冲/色流）
  Visibility/    显隐规则引擎（输入快照 → 目标透明度/布局）
  Layout/        归一化坐标、锚点、吸附、显示器适配
  Theming/       主题与颜色令牌解析
src/LyricOverlay.App       net10.0-windows，WPF
  Shell/         托盘、单实例、热键、前台/全屏监视、显示器事件
  Overlay/       透明穿透覆盖窗口 + 渲染器
  Editor/        浮动工具条、检查器、图层、选择/拖拽/缩放
  Platform/      WASAPI、CoreAudio 音量、DWM 背景、注册表自启
```

### 配置模型 v3（`Core/Config`）

- `AppConfig { Version=3, ActiveLayoutId, Layouts[], Themes[], Hotkeys, VisibilityRules, Connection, Lyrics, Dynamics, General }`。
- `LayoutScheme { Id, Name, ThemeId, DisplayPolicy, Elements[] }`：一个「布局方案」就是一组元素加一个主题。
- `Element { Id, Type, Name, Visible, Frame, Opacity, Dynamics, Props }`：
  - `Frame { Anchor(9 宫格), OffsetX, OffsetY（相对锚点、按显示器工作区归一化 0..1）, Width, Height }`。所有元素统一用 Width/Height，去掉 Cover 的重复字段和各类型自定义尺寸字段。
  - `Props` 按类型强类型（`LyricsProps`、`KaraokeProps`、`SpectrumProps`…），继续用多态 JSON 转换器；未知类型原样保留（沿用现在的行为）。
  - 进度/音量的组成片段改成列表：`Parts: [{ Kind: Elapsed, Anchor: Top }, …]`，取代扁平 bool+Anchor 字段。
- 颜色既可以写字面值（`#FFFFB300`），也可以写主题令牌（`@text`、`@accent`、`@karaokeFill`、`@shadow`）。字体同理（`@font`）。换主题时，引用令牌的元素自动跟着变。
- **Schema 驱动**：每个 Props 类型在 Core 中用声明式描述 `ParamSpec { Path, Label, Group, Tier(Basic|Advanced), Editor(Slider|Color|Font|Enum|Toggle|Parts), Min, Max, Step, VisibleWhen }`。同一份 Schema 同时负责 Normalize 时的钳制、检查器控件生成、撤销记录。新增参数只改一处。
- `ConfigStore`：原子写（临时文件 + `File.Replace`）；解析失败时把原文件重命名为 `config.corrupt-<时间>.json` 并在托盘气泡提示，不再静默丢弃。
- `ConfigMigrator`：识别 `Version<=2`，先备份为 `config.v2.bak.json`，再迁移：Elements → 名为「默认」的布局方案；像素坐标 → 按当时的 Canvas 尺寸换算成归一化偏移，锚点取最近的 9 宫格；Cover.Width → Frame 宽高；bool+Anchor → Parts；全局颜色/字体中最常用的值 → 生成一个「我的主题」。迁移是纯函数，用 v2 样例 JSON 做快照测试。

### 渲染（`App/Overlay`）

- 每个**目标显示器**一个覆盖窗口（`AllowsTransparency`，带 `WS_EX_TRANSPARENT|NOACTIVATE|TOOLWINDOW|LAYERED`，沿用现有做法）。
- 统一接口 `IElementRenderer { FrameworkElement View; void Apply(Element, ResolvedTheme); void Tick(in FrameContext); }`，渲染器注册表按 `Type` 创建实例。MainWindow 只维护一个列表，去掉按类型分开的 5 个列表和类型专属循环。
- `FrameContext`：播放快照（曲目、外推位置、是否播放）、当前歌词行/下一行、频谱帧、音量、动感值、显隐透明度。由 `OverlayClock` 在 `CompositionTarget.Rendering` 中统一生成。保留编辑模式 30Hz 节流（分层窗口走软件合成）。
- 频谱采集按需启停（沿用 `UpdateSpectrumDemand` 的思路）：活动布局里没有可见的频谱元素时关闭 WASAPI。

### 编辑器：画布内浮动检查器（`App/Editor`）

- 进入编辑模式（托盘 / 热键 / 双击托盘图标）：覆盖窗口去掉穿透，显示网格与元素外框。
- **浮动工具条**（画布顶部居中）：添加元素（带图标的类型菜单）、对齐/分布、撤销/重做、布局方案下拉、主题下拉、设置、完成。
- **检查器卡片**：停靠在选中元素旁（避开元素，可拖动、可钉在屏幕边缘）。选中多个元素时只显示共有参数；未选中时显示「画布/全局」页（连接、热键、显隐规则、歌词源、主题编辑）。
  - 顶部「基础」显示每种类型 4–6 个常用参数（尺寸、字号、颜色、对齐、样式预设），「高级」折叠区按 Schema 分组列出其余参数。提供搜索框过滤参数。
  - 控件全部由 `ParamSpec` 生成（`InspectorBuilder`），绑定到 `ElementViewModel` 的属性路径，修改走 `UndoStack.Apply(SetParam(path, old, new))`，连续拖动滑块合并成一步撤销。
- **图层面板**：工具条按钮打开的小卡片，可拖动排序、切换显示、重命名。
- 保留现有交互：8 向缩放手柄、吸附（`SnapMath` 移植）、多选、Ctrl+D、Ctrl+Z/Y、方向键微移（Shift ×10）、Delete、Esc 退出。
- **技术要点**：分层透明窗口（`AllowsTransparency`）无法使用 DWM 亚克力背景。工具条和检查器改用独立的无边框 owned 窗口（`Owner=覆盖窗口`，不设置 AllowsTransparency），通过 `DwmSetWindowAttribute(DWMWA_SYSTEMBACKDROP_TYPE=DWMSBT_TRANSIENTWINDOW)` 和 `DWMWA_WINDOW_CORNER_PREFERENCE` 获得真正的亚克力和圆角，位置跟随选区。

### 视觉风格：Fluent 毛玻璃

- 使用 .NET 9+ WPF 内置的 Fluent 主题（`Application.ThemeMode = ThemeMode.System`），跟随系统深浅色与强调色，不引入第三方 UI 库。
- 自定义部分统一放进 `App/Styles/`：8px 圆角、4/8/12/16 间距、Segoe Fluent Icons 图标、分组卡片、滑块+数值框组合控件、颜色控件（取色器 + 主题令牌下拉，替代现有 `ColorField`）。
- 托盘菜单同样采用 Fluent 样式的 WPF ContextMenu，替代 WinForms 菜单（WinForms 仍只用于 `NotifyIcon`）。

## 新功能设计

### 主题 / 预设 / 布局方案（`Core/Theming`, `Core/Config`）
- `Theme { Id, Name, Tokens{ text, textSecondary, accent, karaokeFill, karaokeRemaining, shadow, outline }, Font, ChineseFont, ShadowStrength }`。内置 4 套（清透白、霓虹、暖橙、极简黑），内置主题只读，可「另存为」后再修改。
- 元素样式预设：每种类型 2–3 个一键样式（例如歌词「居中大字 / 左侧双行」、频谱「镜像渐变 / 细条」），在检查器「基础」区显示为缩略卡片。
- 布局方案：可新建/复制/重命名/删除；托盘子菜单和热键可切换；导入导出 `.lyriclayout.json`（扩展现有 `EditorWindow.LayoutIO.cs` 的格式，附带主题）。

### 全局热键（`App/Shell/HotkeyService`）
- `RegisterHotKey` + 消息钩子；冲突时在设置页标红并提示。默认值：显示/隐藏 `Ctrl+Alt+L`，编辑模式 `Ctrl+Alt+E`，下一个布局方案 `Ctrl+Alt+N`，临时穿透变淡 `Ctrl+Alt+H`。均可在「全局 → 热键」中录制修改或清除。

### 智能显隐（`Core/Visibility/VisibilityEngine`，纯函数）
- 输入 `VisibilitySnapshot { ForegroundProcess, ForegroundIsFullscreen, IsPlaying, PausedFor, CursorPos, ElementBounds[] }`，输出 `{ LayoutId?, GlobalOpacity, PerElementOpacity[] }`，渐变由渲染层插值（约 250ms）。
- 规则（按优先级）：
  1. **按程序名单**：`[{ Process: "game.exe", Action: Hide | SwitchLayout(id) | Dim(0.3) }]`。
  2. **全屏程序时**：`Hide | SwitchLayout | None`。用 `SHQueryUserNotificationState`，再加上「前台窗口矩形等于显示器矩形」判断；排除桌面和本程序。
  3. **暂停后淡出**：暂停超过 N 秒（默认 5 秒）后淡出到 0，恢复播放时浮现。
  4. **鼠标悬停变淡**：光标进入元素外框（加 12px 余量）时，该元素淡到 20%，并保持点击穿透。
- 采集：前台切换用 `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)`；光标位置在帧回调里调用 `GetCursorPos`（只有启用悬停规则时才调用）。编辑模式下所有规则暂停。

### 罗马音（`Core/Lyrics`）
- 网易云请求增加 `romalrc`（与 `tlyric` 同一接口返回），`LyricsDocument` 增加 `Romanization` 时间轴。MCP `get_lyrics` 若有罗马音字段也接入。
- 歌词元素的「副行」选项：`无 / 翻译 / 罗马音 / 翻译+罗马音`，取代 `ShowTranslation` bool（迁移时 true→翻译）。缓存格式升级，旧缓存视为缺少罗马音，按需重新拉取。

### 显示器变动自适应（`Core/Layout`, `App/Shell/DisplayMonitor`）
- 监听 `SystemEvents.DisplaySettingsChanged` 与 `WM_DPICHANGED`；重新枚举显示器（移植 `DisplayEnumerator`），按「锚点 + 归一化偏移」重排元素，因此分辨率、缩放、方向变化后布局保持相对位置。
- `DisplayPolicy`：`Primary | ByDeviceName(name) | FollowCursorAtStart`；目标显示器断开时回退到主屏，重新接上后自动回到原屏。
- 字号与尺寸按「布局设计时的工作区高度」等比缩放（可在高级选项中关闭）。

### 卡拉 OK 修复（`Core/Lyrics/KaraokeSweep`）
- `FollowAlignment` 一律解析为从左到右（右对齐也从左到右，因为阅读方向不变）；`CenterOut` 只在用户明确选择时生效。修复后，「一行多处同时开始填色」的现象消失。
- 渐变改用 `MappingMode=Absolute`，按实际文字墨迹宽度计算起止点，避免元素宽度大于文字宽度时扫色位置不准。
- 说明：当前是行级时间比例扫色。逐字（YRC）不在本次范围内，但 `LyricsLine` 预留 `Words[]` 字段，方便以后扩展。

## Issue 拆分（`.scratch/v3-rewrite/issues/`）

| # | 内容 | 依赖 |
|---|---|---|
| 01 | Core v3 配置模型 + Schema + Normalize + 原子存储/损坏备份 | – |
| 02 | v2→v3 迁移器 + 快照测试 | 01 |
| 03 | 播放/歌词/MCP/缓存移植到新接口（现有测试迁移） | – |
| 04 | 罗马音 + 副行模式 + 卡拉 OK 扫色修复 | 03 |
| 05 | 布局引擎：锚点/归一化/吸附/显示器适配（纯逻辑） | 01 |
| 06 | 主题与令牌解析 + 内置主题 + 样式预设 | 01 |
| 07 | App 外壳：单实例、托盘（WPF 菜单）、Fluent 主题、DisplayMonitor | 05 |
| 08 | 覆盖窗口 + `IElementRenderer` + 7 个渲染器 + OverlayClock + 频谱/音量平台层 | 06, 07 |
| 09 | 编辑器：选择/拖拽/缩放/吸附/撤销 + 浮动工具条（亚克力 owned 窗口） | 08 |
| 10 | Schema 驱动检查器（基础/高级、多选、搜索）+ 图层面板 + 画布/全局页 | 09 |
| 11 | 布局方案管理 + 导入导出 + 主题编辑 | 10 |
| 12 | 全局热键服务 + 设置页 | 07 |
| 13 | 智能显隐引擎 + 前台/全屏/光标采集 + 渐变 | 08 |
| 14 | 删除旧代码、README/CONTEXT/ADR 更新、端到端验收 | 全部 |

## 验证

- `dotnet build` 与 `dotnet test`（Core 测试：Schema 钳制、迁移快照、VisibilityEngine 规则表、KaraokeSweep 各方向偏移、布局重排、主题令牌解析、罗马音解析；移植的原有测试全部通过）。
- 迁移实测：把当前 `%AppData%\LyricOverlay\config.json` 复制到测试目录，启动后比对元素位置和样式，并确认生成了 `config.v2.bak.json`。
- 运行应用手动验收：YesPlayMusic 旧版与 3.0 MCP 均能显示歌词；卡拉 OK 居中长句只从左侧开始填色；编辑模式下工具条和检查器为亚克力、跟随系统深浅色；基础/高级切换正常，改参数后撤销/重做正确；切换布局方案和主题；热键生效；全屏视频/名单内程序触发隐藏或换布局；暂停 5 秒淡出；鼠标悬停变淡且仍可点击下层；修改分辨率/缩放、拔插副屏后布局相对位置不变；日文歌显示罗马音。
