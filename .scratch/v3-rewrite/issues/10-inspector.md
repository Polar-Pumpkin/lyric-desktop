# 10 - Schema 驱动检查器与图层面板

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

InspectorBuilder 依据 ParamSpec 生成控件（Slider/Color/Font/Enum/Toggle/Parts），基础/高级分层、搜索、多选显示共有参数、连续拖动合并撤销；图层面板（排序、显隐、重命名）；未选中时显示画布/全局页（连接、歌词源、动感、通用）。

## Acceptance criteria

- [ ] 每种元素的所有参数都可编辑
- [ ] 基础区 4–6 个参数、高级区分组
- [ ] 修改可撤销

## Blocked by

09
