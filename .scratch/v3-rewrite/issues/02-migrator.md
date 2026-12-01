# 02 - v2→v3 配置迁移

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

ConfigMigrator 纯函数：Version<=2 → v3。备份 config.v2.bak.json；Elements → 「默认」布局方案；像素坐标按 v2 画布尺寸换算为 9 宫格锚点 + 归一化偏移；Cover.Width → Frame；扁平 bool+Anchor → Parts；ShowTranslation → 副行模式；最常用的颜色/字体 → 「我的主题」。

## Acceptance criteria

- [ ] v2 样例配置快照测试（每种元素类型）
- [ ] 迁移后元素在同尺寸画布上的像素位置误差 ≤1px
- [ ] 备份文件存在且内容与原文件一致

## Blocked by

01
