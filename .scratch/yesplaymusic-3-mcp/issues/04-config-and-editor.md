# 04 - 配置升级与编辑器连接设置

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

`AppConfig` 版本升到 2，新增 `YesPlayMusicMode`（Auto/Legacy/Mcp，默认 Auto）、`YesPlayMusicMcpPort`（默认 18888）、`YesPlayMusicMcpToken`（默认空）。`ConfigStore.Normalize` 负责迁移与钳制：未知模式回退 Auto，端口不在 1~65535 回退 18888，null 令牌归为空串。编辑器「全局」页新增「YesPlayMusic 连接」区块：连接方式下拉、端口、令牌、「测试连接」与状态文本；改动走既有撤销与保存流程。测试连接先探测 `/health`，再调用 `get_now_playing`，按结果提示端口未开、非 YesPlayMusic、需要令牌、已连接或读取失败。

## Acceptance criteria

- [ ] 旧版 config.json（版本 1）加载后自动补默认值，行为与外观不变
- [ ] 非法端口/未知模式被钳制，自定义合法端口被保留
- [ ] 编辑器可切换连接方式、修改端口与令牌并持久化，支持撤销
- [ ] 测试连接能区分四种结果并给出可操作提示
- [ ] 端口校验失败时恢复原值并显示错误
- [ ] `ConfigStoreTests` / `McpIntegrationTests` 中配置用例通过

## Blocked by

None - can start immediately