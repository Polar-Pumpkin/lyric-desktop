# 系统状态：默认内置 API，可选 HWiNFO 共享内存

系统状态元素默认只用 Windows 内置接口：CPU 占用率由 `GetSystemTimes` 两次采样差分计算，内存由 `GlobalMemoryStatusEx`，GPU 占用与显存由 PDH 计数器（`\GPU Engine(*)\Utilization Percentage`、`\GPU Adapter Memory(*)\Dedicated Usage`，任意厂商），网络速率由 `NetworkInterface.GetIPStatistics` 差分。全部为 P/Invoke 或 BCL，不引入 NuGet 包，保持项目零第三方依赖。采样在后台线程按间隔（默认 1 秒）进行，帧循环只读取最新快照，避免 PDH 通配查询拖慢渲染。

温度、风扇、功耗没有可靠的内置用户态接口，因此作为可选数据源读取 HWiNFO 的共享内存 `Global\HWiNFO_SENS_SM2`（接口自 HWiNFO 7.0 起官方公开），全局页开关默认关闭。备选方案的否决理由：LibreHardwareMonitor 需要内核驱动与管理员权限，且增加大型依赖；WMI `MSAcpi_ThermalZoneTemperature` 需要管理员且多数主板返回无效值；厂商 SDK（NVML/ADL）只覆盖单一厂商。

接受的代价：HWiNFO 免费版共享内存在运行 12 小时后自动关闭、需用户手动重新开启，且 7.0 起该选项默认关闭，本应用无法替用户开启——只能在共享内存不可用时显示「—」并在检查器给出指引；HWiNFO 的传感器与读数名称随硬件和语言变化，指标条目按读数标签子串匹配而非固定 ID，换硬件或改 HWiNFO 语言后需重新选择；内置 GPU 计数器在部分旧驱动或虚拟机上不存在，此时 GPU 指标显示「—」。
