# 05 - 系统状态：可选 HWiNFO 数据源

Status: `resolved`（HWiNFO 实机验收暂缓）

## Parent

`.scratch/overlay-widgets/PRD.md`

## What to build

为系统状态元素增加可选 HWiNFO 共享内存数据源（见 `docs/adr/0007-system-status-builtin-and-hwinfo.md`）。全局页新增「系统状态」分组：`HwinfoEnabled`（默认关）。Core：HWiNFO 共享内存解析器（输入字节缓冲，校验签名与版本，读出传感器与读数：标签、单位、当前值），按标签子串（不区分大小写）匹配 `MetricKind.Hwinfo` 条目的 `HwinfoMatch`。App：`HwinfoSharedMemorySource` 以只读方式打开 `Global\HWiNFO_SENS_SM2`，失败视为不可用并按间隔重试。检查器：开启后条目可从当前可用读数下拉中选择；不可用时显示提示「请在 HWiNFO 设置中启用『共享内存支持』；免费版 12 小时后会自动关闭，需要重新开启」。

## Acceptance criteria

- [x] 开关默认关闭；关闭时不尝试打开共享内存
- [ ] HWiNFO 运行且开启共享内存时，可添加 CPU 温度、GPU 温度、风扇转速、功耗条目并实时显示（带单位）
- [ ] HWiNFO 未运行/共享内存关闭/12 小时到期时条目显示「—」，检查器给出上述提示；重新开启后自动恢复
- [x] 内置指标不受 HWiNFO 状态影响
- [x] Core 测试通过：解析器（签名错误、截断缓冲、多传感器多读数、标签匹配大小写与无匹配）、监视器在源不可用→可用之间切换

## Blocked by

- `.scratch/overlay-widgets/issues/04-system-status-builtin.md`

