# 04 - 配置升级与编辑器连接设置

Status: `ready-for-agent`

## Parent

`.scratch/yesplaymusic-3-mcp/PRD.md`

## What to build

`AppConfig` 版本升到 2，新增 `YesPlayMusicMode`（Auto/Legacy/Mcp，默认 Auto）、`YesPlayMusicMcpPort`（默认 18888）、`YesPlayMusicMcpToken`（默认空）。`ConfigStore.Normalize` 负责迁移与钳制：未知模式回退 Auto，端口不在 1~65535 回退 18888，null 令牌归为空串。编辑器「全局」页新增「YesPlayMusic 连接」区块：连接方式下拉、端口、令牌、「测试连接」与状态文本；改动走既有撤销与保存流程。测试连接先探测 `/health`，再调用 `get_now_playing`，按结果提示端口未开、非 YesPlayMusic、需要令牌、已连接或读取失败。

## Acceptance criteria

- [x] 旧版 config.json（版本 1）加载后自动补默认值，行为与外观不变
- [x] 非法端口/未知模式被钳制，自定义合法端口被保留
- [x] 编辑器可切换连接方式、修改端口与令牌并持久化，支持撤销
- [x] 测试连接能区分四种结果并给出可操作提示
- [x] 端口校验失败时恢复原值并显示错误
- [x] `ConfigStoreTests` / `McpIntegrationTests` 中配置用例通过

## Blocked by

None - can start immediately

## Comments

- 实现：`src/LyricOverlay.Core/Configuration/AppConfig.cs`（`CurrentVersion = 2`、`YesPlayMusicMode` / `YesPlayMusicMcpPort = 18888` / `YesPlayMusicMcpToken = ""`）与 `ConfigStore.Normalize`（未知模式 → Auto，端口超范围 → 18888，null 令牌 → 空串，并写回 `Version`）。注意 `YesPlayMusicMode` 属性与同名枚举冲突，初始化器需写成 `LyricOverlay.Core.YesPlayMusic.YesPlayMusicMode.Auto`。
- 编辑器：`src/LyricOverlay.App/EditorWindow.xaml` 在「音频动效」与「开机自启」之间新增「YesPlayMusic 连接」区块（`PlayerModeCombo` / `McpPortBox` / `McpTokenBox` / `TestPlayerConnectionButton` / `PlayerConnectionStatus`）；`EditorWindow.Panel.cs` 中 `PlayerModeCombo_SelectionChanged`、`CommitMcpSettings()`、`TestPlayerConnection_Click`，改动统一走 `PushUndoSnapshot` + `_host.SaveConfig()`。`EditorWindow.xaml.cs` 的 `LoadGlobalSettings()` 负责回填。
- 实现期修正：`CommitMcpSettings()` 现返回 `bool`，端口非法时恢复旧值并提示「MCP 端口必须是 1~65535 之间的数字」；`TestPlayerConnection_Click` 在其返回 false 时直接结束，避免错误提示被「正在检测…」覆盖。
- 测试连接文案：未监听 →「端口未监听：请启动 YesPlayMusic 3.0，并在 设置 → MCP 开启本地服务」；非 YesPlayMusic →「该端口有服务响应，但不是 YesPlayMusic 的 MCP 服务」；401 →「服务要求访问令牌：请在 YesPlayMusic 设置 → MCP 复制令牌填入上方」；成功 →「已连接：MCP 服务正常，可以读取播放状态」；`isError` → 附带上游错误文本。
- 配置测试在 `tests/LyricOverlay.Core.Tests/McpIntegrationTests.cs`：端口 0 → 18888、令牌 null → `""`、模式 99 → Auto、`Version` → 2，同时验证合法的 19000 与 Mcp 模式被保留。
- 实测发现：用户首次使用时报「找不到连接入口」，原因是运行的 exe 构建于功能合入之前；重新编译 Release 后界面正常，非代码问题。