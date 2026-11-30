# 01 - MCP 传输客户端

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

新增 `YesPlayMusicMcpClient`，实现 YesPlayMusic 3.0 的 MCP Streamable HTTP 客户端：向 `POST /mcp` 发送 JSON-RPC，`initialize`（protocolVersion `2025-03-26`）后保存 `Mcp-Session-Id` 并在后续 `tools/call` 中复用；解包 `result.content[].text` 为 JSON；`isError` 归类 ToolError；401 归类 Unauthorized；404/410 重建会话并重试一次；请求不带 `Origin` 头，默认 3 秒超时，工具调用串行化；令牌非空时发送 `Authorization: Bearer`。另实现 `GET /health` 探测（900 毫秒），区分 Ok / NotYesPlayMusic / Unreachable。

## Acceptance criteria

- [ ] 首次调用触发一次 `initialize`，后续调用复用会话；请求体包含 `2025-03-26`
- [ ] 工具结果正确解包为 `JsonElement`；`isError` 返回 ToolError 且带错误文本
- [ ] 会话失效（404/410）时重建会话并只重试一次
- [ ] 401 返回 Unauthorized，`IsConnected` 为 false
- [ ] 健康探测区分正常 YesPlayMusic、其它服务与端口未监听
- [ ] 请求不携带 `Origin`；配置令牌时携带 Bearer 头
- [ ] `YesPlayMusicMcpClientTests` 覆盖以上行为并通过

## Blocked by

None - can start immediately