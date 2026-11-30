# 05 - MCP 歌词接入

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

新增 `YesPlayMusicMcpLyricsClient`：曲目 `Source` 为空时返回 `NotApplicable`；否则调用 `get_lyrics {source, id, format: "lrc"}`，解析 `lrc` 与 `translation`，空歌词视为 NoLyrics，所有失败归为 Failed。`ILyricsClient` 增加 `NotApplicable` 状态；`LyricsTrack` 增加 `Source` 与 `CacheKey`；`LyricsResolver` 接受可选的 MCP 客户端，顺序为手动/缓存 → MCP → 网易云（仅旧版曲目）→ LRCLIB，MCP 成功结果写入缓存。

## Acceptance criteria

- [x] MCP 曲目优先使用播放器歌词，且不调用网易云客户端
- [x] 旧版曲目跳过 MCP，`NotApplicable` 不计为失败，继续走原有链路
- [x] 不同来源的同 ID 曲目不会命中同一缓存
- [x] MCP 失败时仍可回退 LRCLIB
- [x] 翻译歌词沿用现有显示开关
- [x] `McpIntegrationTests` 歌词用例通过

## Blocked by

None - can start immediately

## Comments

- 实现：`src/LyricOverlay.Core/Lyrics/YesPlayMusicMcpLyricsClient.cs`（`Source` 为空 → `NotApplicable`；否则 `get_lyrics {source, id, format:"lrc"}`，空 `lrc` → NoLyrics，其余失败 → Failed）、`ILyricsClient` 新增 `NotApplicable`、`LyricsTrack.Source` + `CacheKey`、`LyricsResolver` 可选第 4 个参数按「手动/缓存 → MCP → 网易云（仅旧版曲目）→ LRCLIB」解析。
- 上游核对（v3.0.0 `lib/mcp/tools_source.dart`）：`format:"lrc"` 的返回是 `{source, id, lrc[, translation]}`，**没有 `ok` 字段**。原实现用 `JsonHelpers.GetBool(payload, "ok") is false` 判断失败，而 `GetBool` 缺字段时返回 false，会把所有真实响应当成 NoLyrics；现改为只在字段显式存在且为 `false` 时才视为失败。
- 无歌词缓存条目的来源标记按 `track.Source is null ? "netease" : "mcp"` 写入，避免 MCP 曲目的空结果污染网易云缓存。
- 测试：新增 `tests/LyricOverlay.Core.Tests/McpLyricsClientTests.cs`（真实返回结构无 `ok` → Found 且带翻译、空 `lrc` → NoLyrics、显式 `ok:false` → NoLyrics、旧版曲目 → NotApplicable 且零请求）；`McpIntegrationTests.cs` 覆盖 MCP 优先且零网易云调用、同 ID 不同来源两次请求、旧版跳过 MCP、MCP 失败仍回退 LRCLIB。