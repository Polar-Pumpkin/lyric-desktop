# 01 - MCP 传输客户端

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

新增 `YesPlayMusicMcpClient`，实现 YesPlayMusic 3.0 的 MCP Streamable HTTP 客户端：向 `POST /mcp` 发送 JSON-RPC，`initialize`（protocolVersion `2025-03-26`）后保存 `Mcp-Session-Id` 并在后续 `tools/call` 中复用；解包 `result.content[].text` 为 JSON；`isError` 归类 ToolError；401 归类 Unauthorized；404/410 重建会话并重试一次；请求不带 `Origin` 头，默认 3 秒超时，工具调用串行化；令牌非空时发送 `Authorization: Bearer`。另实现 `GET /health` 探测（900 毫秒），区分 Ok / NotYesPlayMusic / Unreachable。

## Acceptance criteria

- [x] 首次调用触发一次 `initialize`，后续调用复用会话；请求体包含 `2025-03-26`
- [x] 工具结果正确解包为 `JsonElement`；`isError` 返回 ToolError 且带错误文本
- [x] 会话失效（404/410）时重建会话并只重试一次
- [x] 401 返回 Unauthorized，`IsConnected` 为 false
- [x] 健康探测区分正常 YesPlayMusic、其它服务与端口未监听
- [x] 请求不携带 `Origin`；配置令牌时携带 Bearer 头
- [x] `YesPlayMusicMcpClientTests` 覆盖以上行为并通过

## Blocked by

None - can start immediately

## Comments

- 实现：`src/LyricOverlay.Core/YesPlayMusic/Mcp/YesPlayMusicMcpClient.cs`。`McpConnectionSettings`（Port 默认 18888 / Token）、`McpToolResult`（Outcome + Payload + Error）、`McpHealth` 三态；`initialize` 的 `protocolVersion` 为 `2025-03-26`，`clientInfo.name = "LyricOverlay"`；`tools/call` 用 `SemaphoreSlim` 串行；`result.content[].text` 二次解析为 JSON；`isError` → ToolError；401 → Unauthorized；404/410 → 清会话、重初始化、只重试一次。
- 上游核对（v3.0.0 `lib/mcp/mcp_server.dart`）：无 session 头的 `initialize` 会新建并注册会话且响应带 `Mcp-Session-Id`；非 initialize 且无 session 头走临时未注册会话；POST 必须 `Content-Type: application/json` 否则 415；未知会话返回 JSON-RPC `-32600 "Session not found"`；会话 ID 为 `ypm_` + 16 字节 hex；空闲 30 分钟回收。客户端行为与之一致。
- 加固：编辑器热改端口/令牌时，`CallToolAsync` 在锁内比较 `_initializedWith` 与当前设置，不同则 `ResetSession()` 重新初始化，无需重启应用。测试 `CallToolAsync_SettingsChanged_ReinitializesOnNewEndpoint` 断言 2 次 initialize、端口 `[18888, 19000]`、会话 `["sess-1", "sess-2"]`。
- 测试文件 `tests/LyricOverlay.Core.Tests/YesPlayMusicMcpClientTests.cs`，7 个用例（初始化复用与解包、404 重试、401、isError 文本、健康三态、无 `Origin` + Bearer、设置变更重连），全部通过。
- 实测：PowerShell `Invoke-WebRequest` 未正确透传 `Mcp-Session-Id` 时会得到 `-32600 Session not found`，`curl.exe -H "Mcp-Session-Id: $sid"` 正常——属调用方式问题，不是客户端缺陷。