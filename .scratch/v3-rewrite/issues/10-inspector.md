# 10 - Schema 驱动检查器与图层面板

Status: done

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

InspectorBuilder 依据 ParamSpec 生成控件（Slider/Color/Font/Enum/Toggle/Parts），基础/高级分层、搜索、多选显示共有参数、连续拖动合并撤销；图层面板（排序、显隐、重命名）；未选中时显示画布/全局页（连接、歌词源、动感、通用）。

## Acceptance criteria

- [x] 每种元素的所有参数都可编辑
- [x] 基础区 4–6 个参数、高级区分组
- [x] 修改可撤销

## Notes

- 画布/全局页由 `GlobalSchema`（根为 `AppConfig` 的 `ParamSpec`）驱动，复用 `InspectorBuilder`：连接、歌词偏移、全局律动、通用（自启、阴影、描边）。
- 全局页的修改直接写入 `AppConfig` 并保存，不进入编辑撤销栈（撤销栈只记录当前布局的元素）。
- 快捷键、可见性规则、主题编辑属于 issue 11–13，不在本页。

## Blocked by

09
