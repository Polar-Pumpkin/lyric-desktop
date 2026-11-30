# 02 - 播放源抽象与自动选择

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

引入 `IPlayerPollSource`（`GetPlayerAsync` / `Status` / `Scales`）与 `PlayerScales`，让旧版 `PlayerApiClient` 与新的 `McpPlayerPollSource` 都实现该接口。新增 `AutoPlayerPollSource`：优先旧版 API；旧版失败时探测 MCP `/health`（结果缓存 10 秒），可用则切到 MCP；MCP 连续 3 次读不到曲目则回退旧版并在当次重试。支持强制 `Legacy` / `Mcp` 模式；强制模式不接触另一来源。

## Acceptance criteria

- [x] 旧版可用时不探测健康、不调用 MCP
- [x] 旧版不可用时自动切到 MCP，并缓存健康探测结果
- [x] MCP 连续 3 次无曲目后回退旧版，且当次即重试旧版
- [x] 强制旧版/MCP 时跳过另一来源
- [x] `Status` 与 `Scales` 反映当前选中的来源
- [x] `McpPlayerSourceTests` 中自动选择与回退用例通过

## Blocked by

None - can start immediately

## Comments

- 实现：`src/LyricOverlay.Core/YesPlayMusic/IPlayerPollSource.cs`（接口 + `YesPlayMusicMode` / `PlayerSourceStatus` / `PlayerScales`）与 `src/LyricOverlay.Core/YesPlayMusic/AutoPlayerPollSource.cs`（`ProbeCacheMs = 10_000`、`McpFailureLimit = 3`）。`PlayerApiClient` 与 `McpPlayerPollSource` 各自实现 `IPlayerPollSource`，`PollOrchestrator` 只依赖接口，不再感知具体版本。
- 两处实现期修正：① 增加 `legacyTried`，旧版失败后同一轮不再重复请求（此前播放器关闭时每次轮询会连续两次 3 秒超时）；② 增加 `_lastMode`，连接方式切换时清空 `_selected`、`_mcpFailures`、`_probedAtMs`，强制 MCP 切回「自动」后立即重试旧版，而不是等三次 MCP 失败。
- 自动选择初始分支中 MCP 返回 null 现在也计入 `_mcpFailures`，回退阈值恢复为 3 次（此前首个失败未计数，实际要 4 次）。
- 测试：`tests/LyricOverlay.Core.Tests/McpPlayerSourceTests.cs` 覆盖旧版优先（0 次健康探测、0 次 MCP 调用）、旧版失败切 MCP、健康探测 10 秒缓存、强制模式跳过另一来源、三次无曲目回退、模式切换立即重试、Unauthorized 透传；`Auto_LegacyDown_FallsBackToMcp` 断言 `legacy.Calls == 1`。