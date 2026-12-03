# 04 - 系统状态元素：内置指标

Status: `resolved`

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

新增第九种元素类型「系统状态」，用 Windows 内置接口显示系统指标（见 `docs/adr/0007-system-status-builtin-and-hwinfo.md`）。Core：`ISystemMetricsSource`、`SystemMetrics`（各指标可空）、`SystemMetricsMonitor`（按间隔门控，默认 1000ms，范围 250~5000，后台采样、帧钩子取最新快照）、CPU/网络差分计算、`MetricFormatter`。App：`BuiltinSystemMetricsSource`（`GetSystemTimes`、`GlobalMemoryStatusEx`、PDH GPU 计数器、`NetworkInterface.GetIPStatistics`）。`SystemStatusProps`：指标条目有序列表（`MetricKind` = `Cpu`/`Memory`/`GpuLoad`/`GpuMemory`/`NetDown`/`NetUp`，默认全选）、横/竖排、是否显示标签、间距；条目可自定义标签。检查器复用 02 泛化后的有序列表编辑器。内容不依赖播放器。

## Acceptance criteria

- [x] 编辑模式可添加「系统状态」元素实例；注册表、工厂默认实例、图标、默认外框就绪
- [x] CPU 占用与任务管理器相差在 ±5% 内；内存显示已用/总量（GB，一位小数）与百分比
- [x] GPU 占用与显存在 NVIDIA/AMD/Intel 任一设备上有值；计数器不存在时显示「—」不崩溃
- [x] 网络上下行速率随下载变化，单位自适应 KB/s、MB/s
- [x] 采样不在 UI 线程；覆盖层帧率不因系统状态元素下降
- [x] 指标条目增删、排序、标签、横竖排实时生效
- [x] 未知 `MetricKind` 值加载时丢弃；配置 JSON 往返正确
- [x] Core 测试通过：`SystemMetricsMonitor`（假源+假钟：间隔门控、源抛异常→指标为空、恢复）、CPU 差分与网络差分（含计数回绕/网卡消失）、`MetricFormatter` 边界、配置往返、工厂默认值

## Blocked by

- `.scratch/overlay-widgets/issues/02-media-controls-element.md`（复用泛化后的有序列表编辑器）
