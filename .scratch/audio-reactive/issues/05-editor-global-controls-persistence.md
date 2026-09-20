# 05 - 音频反应式动态：编辑器动感主控与元素三态

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

编辑器面板与持久化收口：

- 全局设置区新增「动感」节：总开关（Enabled）、强度滑杆（Intensity 0~2）、呼吸配比滑杆（BreathWeight 0~1）、脉冲配比滑杆（PulseWeight 0~1）。
- 每元素面板通用节新增三态下拉（跟随全局/关/自定义）+ 自定义强度滑杆（仅 Custom 时可见/生效）。
- 修改即时生效（沿用现有 UpdatePanel → 视觉刷新链路），undo 纳入既有 `EditUndoStack`。
- 布局导入导出（`EditorWindow.LayoutIO`）自然携带新字段。
- config.json 往返 + `Normalize` 测试补齐（01 已建模型，此处补 UI 链路回归）。

## Acceptance criteria

- [ ] 全局节四项控件修改即时反映到所有 FollowGlobal 元素
- [ ] 元素三态切换即时生效；Custom 强度滑杆独立于全局强度
- [ ] 频谱元素面板显示默认「关」，可改但改回后行为正常
- [ ] undo/重做覆盖新控件；布局导出→导入后动效配置无损
- [ ] 旧存档加载零报错、零迁移；全部测试无回归

## Blocked by

01, 03
- 已实现并提交（见 feature/audio-reactive 分支对应 commit）。
