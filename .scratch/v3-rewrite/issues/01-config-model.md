# 01 - v3 配置模型、参数 Schema 与原子存储

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

Core/Config：AppConfig v3（Layouts/Themes/Hotkeys/VisibilityRules/Connection/Lyrics/Dynamics/General）、LayoutScheme、Element{Frame, Props}、按类型强类型 Props + 多态转换器（未知类型原样保留）、Parts 列表。ParamSpec 声明式 Schema（Path/Label/Group/Tier/Editor/Min/Max/Step/VisibleWhen），由它驱动 Normalize 钳制。ConfigStore 原子写（tmp + File.Replace），解析失败改名为 config.corrupt-<时间>.json 并上报。

## Acceptance criteria

- [ ] 全部元素类型 JSON 往返；未知类型保留
- [ ] Normalize 按 Schema 钳制越界值、补默认、未知枚举回退
- [ ] 损坏 JSON 被备份且返回默认配置并给出错误信息
- [ ] 写入中断不会损坏原文件（tmp 文件策略）

## Blocked by

（无）
