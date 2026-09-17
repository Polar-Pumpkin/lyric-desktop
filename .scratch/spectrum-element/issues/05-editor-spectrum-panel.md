# 05 - 频谱元素：编辑器面板

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

编辑器类型专属面板节与列表接入：

- `EditorWindow.xaml` 新增可折叠「频谱面板节」：方向下拉（向上/向下/向左/向右）、镜像开关、条数滑杆（8~160）、间隙滑杆（0~16）、圆角滑杆（0~8）、最小高度滑杆（0~16）、颜色 `ColorField` ×2 + 渐变开关、平滑度滑杆（0~1）、灵敏度滑杆（0.25~4.0）、帧率下拉（24/30/60）。
- `EditorWindow.Panel.cs`：`UpdatePanel` 显隐接线（仅选中频谱实例时展开）、双向绑定实时生效（含防抖保存，先例既有面板节）。
- `BadgeFor` 频谱图标（Segoe MDL2 Assets Equalizer 字形，做法同音量）；「新元素」下拉经注册表自动获得「频谱」项。
- 与画布联调：面板改条数/方向/镜像时画布即时重建；改颜色/平滑即时反映。

## Acceptance criteria

- [ ] 添加「频谱」实例后可选中，面板节展开且仅对频谱显示
- [ ] 全部旋钮实时生效并持久化（重启应用后保留）
- [ ] 图层列表图标与名称显示正确（实例名称优先，回退「频谱 (id)」）
- [ ] 面板与其他类型实例的面板节互不串扰（切换选中显隐正确）
- [ ] 折叠态记忆行为与既有面板节一致

## Blocked by

- `.scratch/spectrum-element/issues/02-spectrum-config.md`
- `.scratch/spectrum-element/issues/04-spectrum-visual-overlay.md`

## Comments

- 已实现：频谱面板节（方向/镜像/条数/间隙/圆角/最小高度/颜色×2+渐变开关/平滑/灵敏度/帧率，全部实时生效并入撤销栈，滑杆拖动按 coalesce key 合并撤销）；BadgeFor「谱」徽标；新元素下拉经注册表自动获得「频谱」；数值框可键入（AttachValueBoxSync 注册）；渐变开关联动高频色行显隐。

- code-review 说明：徽标用汉字「谱」而非 PRD 提到的 Segoe MDL2 Equalizer 字形——实际图层列表惯例全部为汉字徽标（音量=「音」等），跟随先例；帧率选项直接复用 `SpectrumConfig.AllowedFps`（消除 {24,30,60} 双份定义）；灵敏度滑杆上下界改绑 `Min/MaxSensitivity` 常量。

- 用户真机回报进入编辑模式即崩（XamlParseException，行 378）——根因：条数滑杆 `Minimum="{x:Static core:SpectrumConfig.MinBarCount}"` 绑的是 **int** 常量，WPF XAML 的属性设置路径（DoubleConverter）不收 int 装箱值；同文件既有滑杆全部绑定 double 常量所以正常。修复：`MinBarCount/MaxBarCount` 改为 double 常量（与其余滑杆绑定常量惯例一致）。
- 验证：pwsh 的 LoadFrom 冒烟在 .NET 10 上无法复现原崩溃（裁决力不足，弃用）；最终用临时 dotnet 控制台工程直接引用 App 程序集、构造真 MainWindow 并调用 SetEditMode(true)（与托盘菜单完全相同的生产路径）——修复后输出 `EDIT_MODE_ENTERED`（XAML 加载成功、编辑器窗口显示），旧 int 常量版本在同一冒烟下即用户的 XamlParseException。
