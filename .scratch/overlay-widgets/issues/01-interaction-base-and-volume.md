# 01 - 交互基础（悬停可点）+ 音量元素滚轮/点击静音

Status: `resolved`

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

打通「覆盖层局部可交互」全链路，以音量元素为第一个交互元素（见 `docs/adr/0006-hover-click-interaction.md`）。`OverlayWindow.ApplyExStyle` 拆分 `WS_EX_TRANSPARENT` 与 `WS_EX_NOACTIVATE`；`OverlayController` 在存在交互元素且非编辑时轮询光标，命中交互元素外框时取消穿透（保留不激活）。Core 新增 `InteractionRules`（`AppConfig.Interaction`，本 issue 只实现 `Hover` 模式）、`InteractionPolicy` 与 `InteractionHitTester` 纯逻辑；悬停在交互元素上时抑制悬停变淡；全屏隐藏与临时穿透变淡时强制穿透。新增 `IVolumeController`（`SetLevel`/`SetMuted`），`CoreAudioVolumeProvider` 实现；`VolumeProps` 增加 `WheelStep`（默认 0.02，0 关闭）与 `ClickIconToMute`（默认开），音量元素滚轮调音量、点击图标切静音，悬停/按下有视觉反馈。

## Acceptance criteria

- [x] 光标不在音量元素上时覆盖层完全穿透，行为与现状一致
- [x] 光标移入音量元素：滚轮按步长调节系统音量（钳制 0~100%），点击图标切换静音；点击不抢当前前台窗口焦点
- [x] 编辑模式下点击仍是选择元素，不触发静音/调音量
- [x] 全屏隐藏、临时穿透变淡（Ctrl+Alt+H）期间光标在音量元素上也完全穿透
- [x] 光标在音量元素上时不触发悬停变淡；在其他元素上照旧变淡
- [x] 关闭悬停变淡后，存在交互元素时仍轮询光标；不存在交互元素时不轮询（保留原 PRD 规则）
- [x] 检查器：音量面板新增滚轮步长与「点击图标静音」；全局页新增「交互」分组
- [x] 旧配置（无 `Interaction`、无新音量字段）加载后取默认值，JSON 往返正确
- [x] Core 测试通过：`InteractionPolicy` 真值表（编辑/全屏/临时穿透/命中组合）、`InteractionHitTester`（锚点、偏移、缩放、尺寸为 0 时按内容尺寸）、音量步进钳制、配置往返与规范化

## Blocked by

None - can start immediately

## Comments

### 2026-12-03 — 实现完成

- 人工确认（2026-12-03）：穿透、滚轮调音量、点击图标静音且不抢焦点、编辑模式仍为选择、全屏隐藏与临时穿透期间强制穿透、悬停变淡抑制、轮询规则，均已在运行中的程序里验证通过。
- 验收后修复：进度条、音量条的轨道长度不再随两侧文字变化（`RatioRows.DigitTemplate` 加占位文本列）。
- 验证：`dotnet build` 0 错误 0 警告；`dotnet test` Core 659、App 108 全部通过。
