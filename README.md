# Lyric Overlay

全屏透明、鼠标穿透的桌面歌词覆盖层：在任意全屏场景（游戏、视频、演示）之上显示歌词与曲目信息，配合 [YesPlayMusic](https://github.com/qier222/yesplaymusic) 使用。

## 功能特性

- **全屏覆盖层**：无边框、全透明、置顶铺满所选显示器；非编辑模式下鼠标事件完全穿透（`WS_EX_TRANSPARENT`）、不抢焦点（`WS_EX_NOACTIVATE`）、不出现在任务栏与 Alt-Tab 列表（`WS_EX_TOOLWINDOW`），零打扰
- **托盘常驻**：编辑模式开关、开机自启（注册表 Run 键，默认关）、退出
- **编辑模式**：元素拖拽定位、角柄缩放、对齐吸附，画布实时预览（所见即所得）；Esc 退出
- **独立编辑器窗口**：属性面板是常规窗口而非固定侧栏——可移动、可缩放、记住位置大小，不再遮挡放在屏幕边缘的元素；行布局随窗口宽度自适应，高 DPI 缩放下拉大窗口即可获得更多空间
- **编辑器工作流**：方向键微调（Shift 加速）、Ctrl+点击 / 框选多选、批量对齐与分布、右键菜单、Ctrl+D 复制实例、Ctrl+Z 撤销、图层列表（徽标、重命名、拖动排序即层级）、布局导入导出与一键恢复默认；播放器离线时以示例内容与幽灵占位保证随时可编辑；颜色统一用取色面板（色板 + 不透明度 + HEX）
- **实时音频频谱**：WASAPI loopback 抓取默认输出设备的系统混音，实时 FFT 出频谱（纯音频驱动，见 `docs/adr/0002`）；采集管线全局单例、多实例共享，覆盖层隐藏或所有频谱不可见时自动停采省电；无声时条形自然衰减后淡出，设备恢复自动重现
- **7 种元素类型**，同类型支持多实例：

  | 元素 | 说明 |
  | --- | --- |
  | 封面 | 曲目封面，圆角图片 |
  | 标题+作者 | 两行文字，可切换上下次序 |
  | 进度 | 条形 / 环形 / 纯文本样式 + 四个可独立开关、锚定的时间片段（已播 / 剩余 / 总时长 / 百分比） |
  | 多行歌词 | Apple Music 风格：当前行居中放大高亮，其余行缩小变暗，平滑滚动 |
  | 卡拉 OK | 单行歌词随行内进度渐变扫过，扫过方向与换行过渡可配 |
  | 音量 | Windows 默认输出设备音量：五态图标 + 百分比文本 + 条 / 环显示 |
  | 频谱 | 系统音频实时律动的条形阵列：四向生长 + 镜像、条数 / 间隙 / 圆角 / 最小高度、双色渐变（沿频率方向）、平滑度与灵敏度可配，刷新帧率可选 |

- **显示定制**：每个元素独立显隐、位置、透明度、字号、字体、颜色；文字类元素共享字体族、中文兜底字体、字重与字样式；全局阴影与描边开关
- **歌词源链**：网易云精确命中 → LRCLIB 搜索兜底 → 手动粘贴 LRC；翻译歌词默认显示、可一键关闭；结果按曲目本地缓存（30 天 TTL），二次播放零等待；手动歌词永久保留
- **播放同步**：每秒轮询 YesPlayMusic 本地 API，两次轮询间进度平滑外推；自动检测暂停、跳转与换歌；换歌自动切换歌词；匹配失败时隐藏歌词元素并托盘提示
- **单实例运行**：重复启动唤醒已有实例
- **配置持久化**：`%AppData%\LyricOverlay\config.json`，带版本号、容忍未知字段

## 环境要求

- Windows 10/11（仅 Windows）
- .NET 10 SDK
- 正在运行的 [YesPlayMusic](https://github.com/qier222/yesplaymusic)（本地 API `http://127.0.0.1:27232/player`）

## 构建与运行

```bash
dotnet build LyricOverlay.sln
dotnet run --project src/LyricOverlay.App
```

运行测试（xUnit，覆盖 Core 逻辑层）：

```bash
dotnet test
```

## 使用方法

1. 启动 YesPlayMusic 并开始播放
2. 启动 Lyric Overlay，歌词层覆盖在所选显示器上
3. 通过托盘图标进入编辑模式：拖拽元素定位、角柄缩放、侧栏调整显示属性；Esc 退出
4. 托盘菜单可设置开机自启或退出

## 配置

- 布局与显示属性：`%AppData%\LyricOverlay\config.json`
- 歌词缓存目录：`%AppData%\LyricOverlay\lyric-cache`

## 项目结构

```
src/LyricOverlay.App         WPF 应用层（窗口、渲染、托盘、音频采集，薄壳）
src/LyricOverlay.Core        无 UI 依赖的逻辑层（配置、歌词、播放、音量、频谱 DSP、YPM 客户端）
tests/LyricOverlay.Core.Tests  xUnit 单元测试
docs/adr/                    架构决策记录
.scratch/                    PRD 与开发议题
```

## 文档

- `CONTEXT.md` — 领域术语表
- `docs/adr/` — 架构决策记录（ADR）
- `.scratch/` — PRD 与编号开发议题

## 相关项目

- [YesPlayMusic](https://github.com/qier222/yesplaymusic) — 曲目数据来源，通过其本地 API 轮询播放状态
- [LyricsX](https://github.com/ddddxxx/LyricsX) — 项目灵感来源（桌面歌词显示与布局定制）

## 致谢

本项目由 DeepSeek + OpenCode 协作完成。
