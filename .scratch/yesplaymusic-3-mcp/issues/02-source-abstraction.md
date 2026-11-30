# 02 - 播放源抽象与自动选择

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

引入 `IPlayerPollSource`（`GetPlayerAsync` / `Status` / `Scales`）与 `PlayerScales`，让旧版 `PlayerApiClient` 与新的 `McpPlayerPollSource` 都实现该接口。新增 `AutoPlayerPollSource`：优先旧版 API；旧版失败时探测 MCP `/health`（结果缓存 10 秒），可用则切到 MCP；MCP 连续 3 次读不到曲目则回退旧版并在当次重试。支持强制 `Legacy` / `Mcp` 模式；强制模式不接触另一来源。

## Acceptance criteria

- [ ] 旧版可用时不探测健康、不调用 MCP
- [ ] 旧版不可用时自动切到 MCP，并缓存健康探测结果
- [ ] MCP 连续 3 次无曲目后回退旧版，且当次即重试旧版
- [ ] 强制旧版/MCP 时跳过另一来源
- [ ] `Status` 与 `Scales` 反映当前选中的来源
- [ ] `McpPlayerSourceTests` 中自动选择与回退用例通过

## Blocked by

None - can start immediately