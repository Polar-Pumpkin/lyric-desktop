# 07 - App 外壳：单实例、托盘、Fluent、显示器事件

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

App/Shell：单实例、NotifyIcon + WPF Fluent ContextMenu（显示/隐藏、编辑、布局方案子菜单、退出）、ThemeMode.System、DisplayMonitor（DisplaySettingsChanged/WM_DPICHANGED）、开机自启（移植）。

## Acceptance criteria

- [ ] 托盘菜单功能完整、跟随深浅色
- [ ] 显示器变动触发重排

## Blocked by

05
