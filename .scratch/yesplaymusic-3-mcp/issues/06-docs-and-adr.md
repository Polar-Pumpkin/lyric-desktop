# 06 - 文档与 ADR 0003

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

更新 `README.md`：功能列表说明双版本支持与新的歌词来源链（MCP → 网易云 → LRCLIB → 手动），环境要求写明 YesPlayMusic 0.4.x 本地 API 或 3.0 的 MCP（设置 → MCP 开启，默认 18888），使用步骤与相关项目描述同步。`CONTEXT.md` 增加「播放源」「连接方式」「MCP 服务」等领域术语。新增 `docs/adr/0003-yesplaymusic-dual-api-and-mcp-sources.md`，记录为什么保留旧 API、为什么用 MCP、自动选择与回退策略、封面缺失的取舍。

## Acceptance criteria

- [ ] README 不再把 27232 描述为唯一接口，且明确 3.0 需手动开启 MCP
- [ ] README 的歌词链、播放同步与相关项目描述与新行为一致
- [ ] CONTEXT.md 术语与实现一致，不与既有术语冲突
- [ ] ADR 0003 说明背景、决策、备选方案与后果（含封面限制）
- [ ] 文档中的默认端口、协议版本与代码一致

## Blocked by

None - can start immediately