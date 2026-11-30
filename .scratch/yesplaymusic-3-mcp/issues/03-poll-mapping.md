# 03 - 播放状态映射、播放/暂停与曲目身份

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

`McpPlayerPollSource` 调用 `get_now_playing` 并映射为 `PlayerPoll`：`playing`、`position`、`duration` 直接按秒使用，曲目取 `title` / `artist` / `source` / `id`；无曲目时返回非空 poll（`TrackId == null`）。`PlayerPoll` 增加 `IsPlaying` 与 `Source`，以及 `TrackKey`（`来源:ID`，旧版保持裸 ID）。`ProgressTracker.Update` 接收显式 `isPlaying`：有值时优先并重置外推基线，`null` 时保留停滞推断。`PollOrchestrator` 改用 `TrackKey` 作为快照与歌词身份，并按 `Status` 输出可区分的未连接/令牌/读取失败提示。

## Acceptance criteria

- [ ] MCP 曲目映射出正确的标题、作者、来源、ID 与秒单位位置/时长
- [ ] 无曲目时仍报告已连接，且不隐藏为「未运行」
- [ ] 显式暂停后位置停止外推；恢复播放后从新位置继续
- [ ] 曲目身份为 `来源:ID`，旧版保持裸 ID
- [ ] 未运行 / 需要令牌 / 已连接但读取失败三类提示文案正确
- [ ] `McpPlayerSourceTests` 与 `McpIntegrationTests` 相关用例通过

## Blocked by

None - can start immediately