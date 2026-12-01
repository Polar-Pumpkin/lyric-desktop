# 06 - 主题、颜色令牌与样式预设

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

Core/Theming：Theme{Tokens, Font...}、4 个内置只读主题、@token 解析（颜色与字体）、元素样式预设（每类型 2–3 个）。

## Acceptance criteria

- [ ] 令牌解析、未知令牌回退、字面值透传测试
- [ ] 切换主题后引用令牌的元素颜色变化，字面值不变
- [ ] 预设应用只改预设覆盖的参数

## Blocked by

01
