# 11 - 布局方案管理、导入导出与主题编辑

Status: done

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

布局方案新建/复制/重命名/删除/切换（工具条下拉 + 托盘子菜单）；导入导出 .lyriclayout.json（含主题）；主题编辑器（令牌取色、另存为）。

## Acceptance criteria

- [x] 方案切换即时生效并持久化
- [x] 导出再导入结果一致

## Notes

- 方案管理逻辑在 Core：`LayoutSchemes`（新建/复制/重命名/删除/激活；删除最后一个方案被拒绝，引用被删方案的可见性规则回退）、`LayoutExchange`（`.lyriclayout.json`，Format/Version + 布局 + 主题快照）、`ThemeEditing`（用户主题另存为/改令牌/重命名/删除）。
- App 侧 `LayoutActions` 把这些操作接到对话框（`ILayoutDialogs`）、保存与重绘；切换方案会清空撤销栈和选区，因为撤销记录只对应当前布局。
- 工具条新增“布局”“主题”下拉；托盘子菜单每次从配置重建，自动反映方案列表。
- 内置主题只读，编辑器中需“另存为”成用户主题后才能改令牌；删除用户主题时引用它的布局回退到默认主题。
- 导入时主题 id 冲突但令牌不同会分配新 id，令牌相同则复用已有主题。

## Blocked by

10
