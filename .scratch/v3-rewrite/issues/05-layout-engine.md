# 05 - 布局引擎与显示器适配

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

Core/Layout：锚点 + 归一化偏移 ↔ 像素矩形互转；吸附（移植 SnapMath）；DisplayPolicy 选择目标显示器（Primary/ByDeviceName/FollowCursorAtStart，断开回退主屏）；按设计工作区高度等比缩放。

## Acceptance criteria

- [ ] 分辨率/缩放变化后元素相对位置不变
- [ ] 显示器断开回退主屏、重连回原屏
- [ ] 吸附测试移植通过

## Blocked by

01
