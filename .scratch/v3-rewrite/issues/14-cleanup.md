# 14 - 清理、文档与验收

Status: `ready-for-human`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

删除 v2 代码；更新 README、CONTEXT、ADR；按 PRD「验证」一节手动验收。

## Acceptance criteria

- [x] 构建无警告新增；全部测试通过（0 警告 0 错误；Core 603、App 107 全部通过）
- [ ] 手动验收清单逐条完成

## Blocked by

全部

## Progress

- v2 代码已删除：App 根目录的 v2 窗口与 `*Visual`、Core 的 `Configuration/`、`ConfigJson`、`SnapMath` 及仅覆盖它们的测试。仍在用的类移入 `App/Editor`（ColorField）、`App/Overlay`（StrokedTextBlock）、`App/Platform`（音量、loopback 采集）。v2 配置类型保留在 `Core/Config/Legacy/`，只供迁移读取。
- README、CONTEXT、ADR 0004 已按 v3 更新。
- 迁移已用真实的 `config.v2.bak.json` 副本验证：无错误，生成备份，4 个元素全部迁移且锚点与偏移合理。
- 剩余：PRD「验证」一节的手动验收需要人在真实环境（YesPlayMusic 旧版与 3.0、多显示器、DPI 切换、全屏游戏）中逐条完成。
