# 06 - 点击模式：按住修饰键可点

Status: `resolved`

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

在 01 的交互基础上实现第二种点击模式（见 `docs/adr/0006-hover-click-interaction.md`）。全局页「交互」分组新增点击模式选择（悬停可点 / 按住修饰键可点）与修饰键选择（Ctrl / Alt / Shift，默认 Ctrl）。修饰键模式下，仅当光标命中交互元素且修饰键按下时取消穿透；轮询时读取修饰键状态（`GetAsyncKeyState`）。修饰键未按下时悬停反馈不显示，也不抑制悬停变淡。

## Acceptance criteria

- [x] 修饰键模式下，光标在按钮上但未按修饰键时点击穿透到下层窗口
- [x] 按住所选修饰键后同一位置可点击按钮、滚轮调音量；松开后立即恢复穿透
- [x] 切换模式与修饰键实时生效，无需重启
- [x] 配置 JSON 往返正确；未知模式值回退 `Hover`
- [x] Core 测试通过：`InteractionPolicy` 真值表补充修饰键维度

## Blocked by

- `.scratch/overlay-widgets/issues/01-interaction-base-and-volume.md`

## Comments

### 2026-12-03 — 实现完成

- 人工确认（2026-12-03）：修饰键模式下未按键时穿透、按住后可点击和滚轮、松开立即恢复穿透、切换模式和修饰键即时生效，均已在运行中的程序里验证通过。
- 验证：`dotnet build` 0 错误 0 警告；`dotnet test` Core 659、App 108 全部通过。
