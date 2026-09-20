# 06 - 元素实例化完善：多实例/增删/显隐/角柄缩放

Status: `ready-for-agent`

## Parent

`.scratch/lyric-overlay/PRD.md`

## What to build

编辑体验补全：同类型元素允许多实例；侧栏元素列表支持新增、删除、逐实例显隐开关；元素选中后显示角柄可缩放；Esc 退出编辑模式。全部元素类型（封面/标题作者/进度/多行歌词/卡拉 OK）统一支持。

## Acceptance criteria

- [ ] 任意类型元素可新增多个实例，各自独立配置、位置、显隐
- [ ] 侧栏列表可删除实例（最后一个实例删除后允许空列表）、可切换实例显隐（隐藏的实例不渲染、编辑模式仍可选中）
- [ ] 角柄拖拽缩放元素（多行歌词/卡拉 OK 缩放改变字号或区域宽度的行为符合直觉，无崩溃）
- [ ] Esc 退出编辑模式
- [ ] 实例化配置持久化，重启后布局完整还原
- [ ] 显隐开关在非编辑模式同样生效（隐藏元素不显示）

## Blocked by

- `.scratch/lyric-overlay/issues/03-cover-and-progress.md`

## Comments

### QA（2026-09-20）：角柄缩放"过于灵敏/超放大"修复

**症状**：编辑模式下拖拽角柄调尺寸时元素暴涨，远超指针位移，松手前就顶到尺寸上限；难以精细调整。该缺陷自本 issue 引入角柄缩放起即存在（非回归）。

**根因**：`OverlayVisual.ContinueResize` 每次鼠标移动都把"从拖拽起点累计的指针 delta"传给 `ElementResizePolicy.ApplyResize`，而后者每次都读"当前 config 值"当基线再整体加上 delta——基线已被上一次事件改写，累计 delta 被反复叠加，尺寸按 O(事件数×位移) 复合放大（60Hz 下 +60px 的拖拽可放大近 10 倍）。对齐锚点分支的 `shiftX = 累计dw` 逐事件累加到 Config.X，位置同样复合漂移。移动路径的同类问题（snap 累积）已在早前修复，缩放路径当时漏掉。

**修复**：手势语义统一为"拖拽起点冻结基线 + 累计 delta 的纯函数"：

- `ElementResizePolicy` 新增基线/目标双实例 `ApplyResize` 重载（基线值从冻结快照读，结果写回实时 config，基线不可变）；单实例重载保留一次性语义并委托之。
- 新增 `ElementResizeGesture`（Core）：`Start` 冻结 config 快照/起点位置/渲染参考尺寸，`Update` 吃累计 delta 返回未钳制位置；对齐锚点放大几何从 App 层移入。
- `OverlayVisual.BeginResize/ContinueResize/EndResize` 变为 gesture 馈送器，内联缩放数学删除。

**回归接缝**：`ResizeGestureProtocolTests`（Core.Tests）按真实手势协议驱动——`Start` 一次 + 每事件喂累计 delta，断言"最终尺寸 = 起始 + 最终 delta"与位置线性（最小复现：2 次事件）。修复前该协议下 220px 封面 +60px 拖拽实测放大到 800（上限钳制值），修复后 460 项测试全绿。

**已知缺口**：App 层手势接线（鼠标捕获、钳制）无 UI 测试接缝，依赖此协议测试 + 人工验证。

### QA（2026-09-20）：新增尺寸预设（横向填充/纵向填充/铺满）

**需求**：为元素尺寸提供一键预设，例如横向填充或纵向填充。

**实现**：

- Core 新增 `ElementSizePolicy`（枚举 `ElementSizePreset`：FillHorizontal/FillVertical/FillBoth）：纯函数把预设映射到类型专属尺寸字段，钳制范围与 `ElementResizePolicy` 完全一致；`SupportedPresets` 报告每个类型支持的预设（卡拉 OK/标题+作者/条形比例显示仅横向；环为三向；封面为正方形边长向对应跨度拉伸；频谱/多行歌词三向）。
- `OverlayVisual.ApplySizePreset`：调策略改尺寸后钉住被填充边——横向填充 X=左缘（对齐锚定类型 X=锚点×画布宽，锚点保持对齐语义）、纵向填充 Y=0，再走既有钳制与 ApplyConfig。
- 编辑面板「位置与大小」区新增「尺寸预设」下拉，条目按所选元素支持情况动态填充（进度/音量随条形↔环形样式切换刷新），应用后复位为空可重复选；无支持预设的类型整行隐藏。

**回归接缝**：`ElementSizePolicyTests`（14 项）：各类型映射、AutoFill 条宽下限、上限钳制、不支持组合 no-op、封面保持正方形。475 项测试全绿。

### QA（2026-09-20）：缩放手柄 4 角 → 周围一圈 8 柄

**需求**：编辑模式下除了四角，还能直接拖元素边中点调宽度/高度。

**实现**：

- `ResizeCorner` 更名 `ResizeHandle` 并新增 `Top/Bottom/Left/Right` 四个边中点成员；App 层 `CreateResizeHandle` 生成 8 个手柄（边缘居中摆放，上下 SizeNS、左右 SizeWE 光标），`ContinueResize` 按手柄映射单/双轴 delta（左/上手柄符号取反保持「正 delta = 变大」）。
- 边手柄的单轴语义由策略层兜底：`ApplyResize` 入口对边手柄把被动轴 delta 归零，契约不自赖调用方。环形样式的 Top/Bottom 手柄直径改走 `deltaHeight`（原实现只读 `deltaWidth`，垂直手柄对环会失效）。
- 对齐锚定类型（卡拉OK/标题+作者）：左右边手柄沿用锚点补偿几何（居中对齐拖一侧边宽出 2×delta、锚点不动），上下手柄只缩放字号。

**回归接缝**：`ElementResizePolicyTests` +5（封面左/上边单轴、频谱下边、环形上边直径、卡拉OK下边字号）；`ResizeGestureProtocolTests` +3（右边柄 60 事件宽度追踪、下边柄高度追踪、居中锚定右边柄 2×delta）。483 项测试全绿。
