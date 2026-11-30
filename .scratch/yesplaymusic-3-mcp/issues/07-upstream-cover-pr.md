# 07 - 上游封面字段 PR

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

向 YesPlayMusic 提交 PR，让 MCP 的曲目序列化包含封面 URL，使第三方客户端（包括本应用）能显示封面。目标位置：`lib/mcp/tools_core.dart` 的 `serializeTrack` 与 `serializeModelTrack`，在输出中增加 `imageUrl`（专辑封面），并视情况补充 `get_album` 的 `imageUrl`。PR 描述需说明兼容性：新增字段不影响现有调用方；附一条 MCP 工具返回值示例。本仓库侧先保留 MCP 路径隐藏封面的行为，等上游合入后再单独做映射与测试。

## Acceptance criteria

- [ ] PR 草案包含改动点、字段命名（`imageUrl`）、示例响应与兼容性说明
- [ ] 明确上游合入后本仓库的后续改动：`McpPlayerPollSource` 已预留读取 `imageUrl` 并映射 `PicUrl`（含测试），合入后只需更新 README 说明
- [ ] 在上游合入前，本应用不读取 `player.json` 等私有文件补封面
- [ ] 该 issue 记录 PR 链接与状态（打开/合入/关闭）

## Blocked by

None - can start immediately