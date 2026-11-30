# PRD: YesPlayMusic 3.0 MCP 接入

Status: `ready-for-agent`

## Problem Statement

YesPlayMusic 3.0.0（Flutter 重写）删除了旧版 Electron 的本地 API，`http://127.0.0.1:27232/player` 不再存在。Lyric Overlay 目前唯一的播放状态来源就是这个接口，因此在 3.0 上会一直显示「YesPlayMusic 未运行」，所有歌词元素被隐藏，功能完全不可用。

3.0 唯一对外的本机接口是默认关闭的 MCP 服务（默认 `http://127.0.0.1:18888/mcp`）：用户需在 设置 → MCP 手动开启，可选访问令牌。它能提供播放状态（`get_now_playing`）与歌词（`get_lyrics`），但没有封面 URL。旧版 0.4.x/1.x 仍使用 27232，且仍有用户在用，不能直接删掉旧客户端。

## Solution

引入播放源抽象，同时支持旧版 HTTP API 与 3.0 MCP：

- 新增 `IPlayerPollSource`，`PlayerApiClient`（27232）与 `McpPlayerPollSource`（18888）各实现一份。
- `AutoPlayerPollSource` 默认自动选择：优先旧版 API；旧版无响应时探测 MCP `/health`，可用则切到 MCP；MCP 连续 3 次读不到播放状态就回退旧版。编辑器可强制「自动 / 旧版 API / MCP」。
- 新增 MCP 传输客户端：JSON-RPC over Streamable HTTP，初始化后复用 `Mcp-Session-Id`，会话失效（404/410）自动重建，401 归类为需要令牌。
- `PlayerPoll` 增加显式 `IsPlaying` 与 `Source`：3.0 直接给出播放/暂停，不再依赖位置停滞推断；曲目身份变为 `来源:ID`，避免不同音乐源的相同 ID 串歌词。
- 歌词链在 MCP 曲目上优先调用 `get_lyrics`，失败再回退网易云/LRCLIB；旧版曲目行为不变。
- 配置升级到版本 2，新增连接方式、MCP 端口（默认 18888）与可选令牌；编辑器「全局」页增加连接设置与「测试连接」。
- 3.0 的 MCP 不返回封面 URL，本版在 MCP 路径下隐藏封面元素，另向上游提交补充 `imageUrl` 的 PR。

## User Stories

1. 作为 YesPlayMusic 3.0 用户，我希望在 设置 → MCP 开启本地服务后，Lyric Overlay 能自动发现并读取播放状态，以便无需手动切换就能继续显示歌词。
2. 作为同时使用旧版与 3.0 的用户，我希望应用自动优先识别正在运行的旧版 API，否则再尝试 MCP，以便两个版本都不用改配置。
3. 作为高级用户，我希望在编辑器里强制选择「自动 / 旧版 API / MCP」，以便在自动探测不符合预期时手动指定。
4. 作为 3.0 用户，我希望暂停时歌词立即停止前进、继续播放时立即恢复，以便进度不再依赖经验性的停滞检测。
5. 作为 3.0 用户，我希望换歌时歌词跟着切换，并且不同音乐源的同名 ID 不会串用歌词缓存。
6. 作为 3.0 用户，我希望优先使用播放器自带的歌词（含翻译），没有时再走网易云/LRCLIB，以便歌词更贴合当前音源。
7. 作为 MCP 开启访问令牌的用户，我希望能在编辑器填入令牌，并在缺失/错误时看到明确提示，以便知道该去哪里复制。
8. 作为用户，我希望测试连接按钮能区分「端口没开」「端口不是 YesPlayMusic」「需要令牌」「已连接但读取失败」，以便快速定位问题。
9. 作为旧版用户，我希望升级后配置与行为完全不变，以便不重新设置。
10. 作为 3.0 用户，我理解封面暂时不显示；当上游 MCP 返回封面后，我希望无需额外配置就能恢复封面。

## Implementation Decisions

- **播放源抽象**：`IPlayerPollSource` 暴露 `GetPlayerAsync`、`Status`（Connected / NotRunning / Unauthorized / Error）与 `Scales`（位置/时长的秒换算）。`PlayerApiClient` 实现旧版（1.0 / 0.001），`McpPlayerPollSource` 实现 MCP（1.0 / 1.0）。
- **自动选择**：`AutoPlayerPollSource` 每次轮询先试旧版；失败则用 `/health` 探测 MCP，结果缓存 10 秒，避免每秒探测。MCP 连续 3 次读不到曲目视为失效，当次即回退并重试旧版。强制模式跳过另一来源。
- **MCP 传输**：`YesPlayMusicMcpClient` 只负责协议：`initialize`（protocolVersion `2025-03-26`，clientInfo LyricOverlay）→ 保存 `Mcp-Session-Id` → `tools/call`；结果取 `result.content[].text` 再解析为 JSON；`isError` 归类 ToolError；404/410 重建会话并重试一次；401 归类 Unauthorized；请求不带 `Origin` 头（服务端拒绝 `Origin: null` 与非本机 Origin）；单请求 3 秒超时，工具调用串行化。
- **健康探测**：`GET /health`，900 毫秒超时，要求 `ok == true` 且 `app == "yesplaymusic"`；用于区分「端口没开」与「端口被别的服务占用」。
- **状态映射**：`get_now_playing` 的 `playing`、`position`、`duration` 直接使用（均为秒）；`track` 提供 `title`、`artist`、`source`、`id`；无曲目时返回非空 poll（`TrackId == null`），以便保留「已连接」状态。
- **播放/暂停**：`ProgressTracker.Update(snapshot, bool? isPlaying)`；显式值优先并重置外推基线，`null` 时保留旧版的停滞推断。
- **曲目身份**：`PlayerPoll.TrackKey` 在 `Source` 非空时为 `来源:ID`，旧版保持裸 ID（旧歌词缓存继续命中）。歌词解析、手动歌词与竞态保护统一使用该键。
- **歌词**：`YesPlayMusicMcpLyricsClient` 调用 `get_lyrics {source, id, format: "lrc"}`，解析 `lrc` / `translation`；`ILyricsClient` 增加 `NotApplicable`，使旧版曲目跳过 MCP 且不计为失败。解析顺序：手动/缓存 → MCP → 网易云（仅旧版曲目）→ LRCLIB。
- **失败提示**：按 `Status` 区分文案——未运行（含 3.0 开启 MCP 的指引）、需要令牌、已连接但读取失败；恢复连接时继续提示「YesPlayMusic 已连接」。
- **配置**：`AppConfig` 版本 2，新增 `YesPlayMusicMode`、`YesPlayMusicMcpPort`（1~65535，非法回退 18888）、`YesPlayMusicMcpToken`（空字符串表示无令牌）。`Normalize` 负责迁移与钳制，旧配置无需手工修改。
- **编辑器**：「全局」页新增「YesPlayMusic 连接」：连接方式下拉、端口、令牌、「测试连接」与状态文本；改动走既有撤销/保存流程。测试连接先探测健康，再调用 `get_now_playing`，按结果给出可操作提示。
- **封面**：MCP 不提供封面 URL，`PicUrl` 保持 `null`，封面元素按既有「无封面」逻辑隐藏；不读取 `player.json` 等私有文件。映射层已预留读取 `track.imageUrl`，向上游提交为 `serializeTrack` / `serializeModelTrack` 增加 `imageUrl` 的 PR，合入后本应用无需再改代码。

## Testing Decisions

- **只测外部行为**：通过公开接口与伪造 HTTP 响应驱动，不断言私有字段。
- **测试模块**（xUnit，Core 层）：
  - `YesPlayMusicMcpClient`：初始化一次并复用会话、结果解包、404 重建并重试一次、401 归类、`isError`、健康探测三态、无 `Origin` 头、令牌头。
  - `McpPlayerPollSource` / `AutoPlayerPollSource`：字段映射与秒单位、无曲目、状态透传、旧版优先、健康探测缓存、MCP 三次失败回退、强制模式跳过另一来源。
  - `PollOrchestrator` / `ProgressTracker`：显式暂停停止外推、`TrackKey` 组合、歌词来源选择与缓存键、MCP 失败仍可回退 LRCLIB。
  - `ConfigStore.Normalize`：新字段默认值、端口钳制、未知枚举回退、版本升级。
- **手工验证**：真实 YesPlayMusic 3.0 开启 MCP 后的自动连接、连接方式强制切换、令牌错误提示、测试连接四种结果；旧版 0.4.x 回归。
- **先例**：`PlayerApiClientTests`、`PollOrchestratorTests`、`ConfigStoreTests`；新增测试沿用 `FakeHttpMessageHandler` / `HttpTestHelpers`。

## Out of Scope

- 通过 MCP 控制播放（播放/暂停/切歌/搜索）——本应用只读。
- 从 `player.json`、系统 SMTC 或其它私有渠道补封面。
- 令牌加密存储（与现有配置一致，明文保存在 `%AppData%\LyricOverlay\config.json`）。
- MCP 推送/订阅；仍按 1 秒轮询。
- 3.0 在线音源插件本身的配置与登录。
- 旧版 API 的删除或弃用。

## Further Notes

- 上游封面 PR 的目标：`lib/mcp/tools_core.dart` 的 `serializeTrack` / `serializeModelTrack`（以及 `get_album` 若适用）输出 `imageUrl`；本仓库侧只需在 `McpPlayerPollSource` 映射到 `PicUrl`，并补一条映射测试。
- MCP 会话默认空闲 30 分钟过期，因此 404 重建是常态路径而不是异常路径，必须有测试覆盖。
- 3.0 的 MCP 默认关闭且默认懒加载工具列表；直接 `tools/call` 可用，不必先 `tools/list`。
- `get_lyrics` 在懒加载模式下同样可直接调用；返回的 `translation` 已在现有翻译开关控制下显示。

## Comments

- **已实现并提交**：`1c414fa feat: YesPlayMusic 3.0 MCP - dual-source polling with automatic fallback`（34 文件，+2111/−57）。issues 01–06 全部落地，07（上游封面 PR）仍待提交。
- **测试**：`dotnet test --nologo` = Core 514 + App 4 = 518 通过，0 失败；构建仅剩原有 `CS8602`（`src/LyricOverlay.App/MainWindow.xaml.cs:309`）。
- **真实环境验证**（本机 YPM 3.0，`C:\Program Files\YesPlayMusic-3\YesPlayMusic.exe`，监听 127.0.0.1:18888）：`GET /health` → `{"ok":true,"app":"yesplaymusic","protocolVersion":"2025-03-26"}`；`initialize` 返回 `ypm_` 前缀会话；`tools/call get_now_playing` 返回 `playing:false, position:99.31, duration:211` 与 `track {title,artist,album,duration,source:"netease",id,albumId}`。应用重新编译后编辑器出现「YesPlayMusic 连接」区块，界面显示经用户确认正常。
- **与原计划一致的部分**：双源自动选择、显式 `playing`、`来源:ID` 曲目身份、MCP 优先歌词、配置 v2。
- **新增的加固**（计划外，均已覆盖测试）：空 `track` 对象视为无曲目；编辑器改端口/令牌后 MCP 客户端自动重建会话；强制模式切换立即生效；旧版失败同轮不重复请求；预留 `track.imageUrl` → `PicUrl` 映射，上游补字段后无需改代码。
- **仍未闭环**：封面在 MCP 路径下隐藏（等 issue 07 上游 PR）；真实 3.0 下的播放/暂停、换歌、歌词端到端体验仍需用户在开机自启环境再走一遍。