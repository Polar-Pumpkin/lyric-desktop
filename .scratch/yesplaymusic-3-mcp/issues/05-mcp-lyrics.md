# 05 - MCP 歌词接入

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

新增 `YesPlayMusicMcpLyricsClient`：曲目 `Source` 为空时返回 `NotApplicable`；否则调用 `get_lyrics {source, id, format: "lrc"}`，解析 `lrc` 与 `translation`，空歌词视为 NoLyrics，所有失败归为 Failed。`ILyricsClient` 增加 `NotApplicable` 状态；`LyricsTrack` 增加 `Source` 与 `CacheKey`；`LyricsResolver` 接受可选的 MCP 客户端，顺序为手动/缓存 → MCP → 网易云（仅旧版曲目）→ LRCLIB，MCP 成功结果写入缓存。

## Acceptance criteria

- [ ] MCP 曲目优先使用播放器歌词，且不调用网易云客户端
- [ ] 旧版曲目跳过 MCP，`NotApplicable` 不计为失败，继续走原有链路
- [ ] 不同来源的同 ID 曲目不会命中同一缓存
- [ ] MCP 失败时仍可回退 LRCLIB
- [ ] 翻译歌词沿用现有显示开关
- [ ] `McpIntegrationTests` 歌词用例通过

## Blocked by

None - can start immediately