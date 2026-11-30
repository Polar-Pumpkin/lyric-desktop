# 07 - 上游封面字段 PR

Status: `ready-for-human`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

向 YesPlayMusic 提交 PR，让 MCP 的曲目序列化包含封面 URL，使第三方客户端（包括本应用）能显示封面。目标位置：`lib/mcp/tools_core.dart` 的 `serializeTrack` 与 `serializeModelTrack`，在输出中增加 `imageUrl`（专辑封面），并视情况补充 `get_album` 的 `imageUrl`。PR 描述需说明兼容性：新增字段不影响现有调用方；附一条 MCP 工具返回值示例。本仓库侧先保留 MCP 路径隐藏封面的行为，等上游合入后再单独做映射与测试。

## Acceptance criteria

- [x] PR 草案包含改动点、字段命名（`imageUrl`）、示例响应与兼容性说明
- [x] 明确上游合入后本仓库的后续改动：`McpPlayerPollSource` 已预留读取 `imageUrl` 并映射 `PicUrl`（含测试），合入后只需更新 README 说明
- [x] 在上游合入前，本应用不读取 `player.json` 等私有文件补封面
- [ ] 该 issue 记录 PR 链接与状态（打开/合入/关闭）

## Blocked by

None - can start immediately

## Comments

- 本仓库侧已就绪（无需再改代码）：`src/LyricOverlay.Core/YesPlayMusic/McpPlayerPollSource.cs` 已读取 `track.imageUrl` 映射到 `PlayerPoll.PicUrl`，测试 `GetPlayerAsync_UsesImageUrl_WhenUpstreamProvidesIt` 覆盖；上游补字段并发布后，本应用仅需更新 README 的「MCP 暂无封面」说明。
- 上游现状核对（v3.0.0）：`lib/mcp/tools_core.dart` 的 `serializeTrack` 输出 `title / artist / album / duration / source / id / albumId`，`lib/mcp/resources.dart` 的 `nowPlayingSnapshot` 直接复用该函数；`lib/mcp` 全目录无 `imageUrl` / `cover` / `artwork` 字段。`get_album` 同样不含封面。
- PR 草案要点：在 `serializeTrack`（以及 `serializeModelTrack`）中当 `album.imageUrl` 非空时输出 `imageUrl`；字段命名遵循现有 camelCase；示例响应基于真实 `get_now_playing` 输出；兼容性说明为「新增可选字段，现有调用方忽略即可」。
- 状态：**未提交**（尚未向上游开 PR，无链接）。优先级低，不阻塞本应用使用。