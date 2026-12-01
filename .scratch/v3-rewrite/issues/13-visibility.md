# 13 - 智能显隐

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

Core/Visibility/VisibilityEngine 纯函数（程序名单 > 全屏 > 暂停淡出 > 悬停变淡）；App 侧采集前台进程/全屏（SetWinEventHook、SHQueryUserNotificationState）、光标；渲染层 250ms 插值；编辑模式暂停规则。

## Acceptance criteria

- [ ] 规则表单测覆盖优先级
- [ ] 悬停变淡时仍可点击穿透

## Blocked by

08
