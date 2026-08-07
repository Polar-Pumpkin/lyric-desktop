# 01 - 比例显示样式共享基类抽取

Status: `ready-for-agent`

## Parent

`.scratch/volume-element/PRD.md`

## What to build

把进度元素的比例显示参数抽成共享基类：样式枚举（条形/环形/无/Wavy）与几何参数（条宽、环径、环厚、文本间距）从进度专属提升为比例显示样式共享概念，进度配置继承之；缩放策略的按样式分支（无样式不缩放、环形改直径、条形改条宽）合并到共享基类上。纯重构：进度元素外观与行为零变化，JSON 字段名与值完全不变。

## Acceptance criteria

- [ ] 进度配置继承新的共享基类，`Style`/`BarWidth`/`RingDiameter`/`RingThickness`/`TextSpacing` 属性名与 JSON 字段名不变
- [ ] 样式枚举泛化为比例显示样式（值：条形/环形/无/Wavy，JSON 值不变），进度代码行为不变
- [ ] 既有进度存档（含自定义条宽、环形直径/厚度、None 样式）JSON 逐字段不变（ConfigStore 回归测试锁定）
- [ ] 缩放策略按共享基类分支：无样式不缩放、环形改直径、条形改条宽，进度行为与重构前一致
- [ ] 全部既有 Core 测试（含 ProgressLayoutTests、ConfigStoreTests、ElementResizePolicyTests）通过

## Blocked by

None - can start immediately
