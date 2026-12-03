# 03 - 时钟元素

Status: `resolved`

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

新增第十种元素类型「时钟」：显示本地时间，可选第二行日期。`ClockProps`：`Format`（`H24`、`H24Seconds`、`H12`、`Custom`）、`CustomFormat`、`ShowDate`、`DateFormat`（默认 `yyyy-MM-dd ddd`）。Core `ClockFormatter` 基于 `IClock` 格式化，非法自定义格式回退对应预设。字体沿用文字元素的字体面板与主题取色。内容不依赖播放器（`HasContent` 恒真），按秒级变化重绘而非每帧重建文本。

## Acceptance criteria

- [x] 编辑模式可添加「时钟」元素实例；注册表、工厂默认实例、图标、默认外框就绪
- [x] 播放器未运行时时钟仍显示且每秒（或每分）正确跳变
- [x] 预设与自定义格式切换实时生效；非法格式串不崩溃且回退预设
- [x] 日期行可开关，跟随元素字体参数
- [x] 配置 JSON 往返正确；未知 `Format` 值回退 `H24`
- [x] Core 测试通过：`ClockFormatter`（各预设、12 小时上午/下午、自定义、非法回退、日期行）、配置往返、工厂默认值

## Blocked by

None - can start immediately

## Comments

### 2026-12-03 — 实现完成

- Core：`Config/ClockFormat.cs`、`Presentation/ClockFormatter.cs`，`ClockProps`（`ElementProps.cs`）、`ElementCatalog`（名称/图标/默认外框 TopLeft 320 宽）、`ParamSchema` 时钟参数（日期相关参数仅在 `ShowDate` 时可见，`DateScale` 0.2–1.5）。
- App：`Overlay/Renderers/ClockRenderer.cs`，在 `IElementRenderer.cs` 注册；`EnumLabels.cs` 增加格式标签；`OverlayClock` 的 `FrameContext` 提供 `LocalTime`。渲染循环由 `OverlayController.SetVisible/Start` 控制，不依赖播放器连接。
- 测试：`tests/LyricOverlay.Core.Tests/V3/ClockTests.cs` 覆盖各预设、12 小时 AM/PM（含 0 点、12 点）、自定义与非法回退、日期行与日期格式回退、工厂默认值、归一化修复、配置往返、JSON 中未知 `Format` 回退 `H24`。
- 验证：`dotnet build` 0 错误 0 警告；`dotnet test` 626/626 通过。
- 人工确认（2026-12-03）：第 2、4 条（无播放器时逐秒跳变、日期行字体跟随）已在运行中的程序里目视检查通过。
