# 03 - 播放状态映射、播放/暂停与曲目身份

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

`McpPlayerPollSource` 调用 `get_now_playing` 并映射为 `PlayerPoll`：`playing`、`position`、`duration` 直接按秒使用，曲目取 `title` / `artist` / `source` / `id`；无曲目时返回非空 poll（`TrackId == null`）。`PlayerPoll` 增加 `IsPlaying` 与 `Source`，以及 `TrackKey`（`来源:ID`，旧版保持裸 ID）。`ProgressTracker.Update` 接收显式 `isPlaying`：有值时优先并重置外推基线，`null` 时保留停滞推断。`PollOrchestrator` 改用 `TrackKey` 作为快照与歌词身份，并按 `Status` 输出可区分的未连接/令牌/读取失败提示。

## Acceptance criteria

- [x] MCP 曲目映射出正确的标题、作者、来源、ID 与秒单位位置/时长
- [x] 无曲目时仍报告已连接，且不隐藏为「未运行」
- [x] 显式暂停后位置停止外推；恢复播放后从新位置继续
- [x] 曲目身份为 `来源:ID`，旧版保持裸 ID
- [x] 未运行 / 需要令牌 / 已连接但读取失败三类提示文案正确
- [x] `McpPlayerSourceTests` 与 `McpIntegrationTests` 相关用例通过

## Blocked by

None - can start immediately

## Comments

- 实现：`src/LyricOverlay.Core/YesPlayMusic/McpPlayerPollSource.cs` 调用 `get_now_playing`，`playing` / `position` / `duration` 均按秒使用（`PlayerScales.Mcp = (1.0, 1.0)`）；`PlayerPoll` 新增 `IsPlaying`、`Source`、`TrackKey`；`ProgressTracker.Update(snapshot, bool?)` 显式值优先并重置外推基线，`null` 保留停滞推断；`PollOrchestrator` 改用 `TrackKey` 并在 `DescribeUnavailable()` 中区分三类提示。
- 实现期修正：YPM 3.0 即使没有曲目也会输出 `track`（空对象），因此空/空白 `id` 现按无曲目处理（`TrackId = null`），否则会拿空 ID 去查歌词；空白 `source` 归为 `null`。
- 实现期修正：`PollOrchestrator` 原先只在 `TrackId != null` 时保存 `_lastPoll`，导致 MCP 停止播放后旧曲目与封面残留；现改为无条件保存，`Orchestrator_NoTrackPoll_ClearsThePreviousTrack` 覆盖「有曲目 → 空曲目 → 界面清空且仍为已连接」。
- 预留：映射层读取 `track.imageUrl`（`JsonHelpers.GetString`）到 `PicUrl`，现有 3.0.0 不返回该字段所以仍为 null；测试 `GetPlayerAsync_UsesImageUrl_WhenUpstreamProvidesIt` 覆盖上游补字段后的行为。