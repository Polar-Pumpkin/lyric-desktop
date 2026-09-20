# 06 - 音频反应式动态：文档与 QA

Status: `ready-for-agent`

## Parent

`.scratch/audio-reactive/PRD.md`

## What to build

- CONTEXT.md 术语补充：音频特征（AudioFeatures）、动效、呼吸层/脉冲层、三态开关；元素类型总数不变（无新元素），相关条目核对。
- README：效果介绍处补一段音频反应式动态的说明（全局动感主控 + 每元素三态；注意 README 当前可能有未提交本地改动，需在其基础上追加）。
- docs/adr/：不新增 ADR，但核对 ADR 0002 无需修订（特征泛化不改变数据源决策）。
- 全套测试回归 + 手工 QA 清单执行：
  - 有声呼吸/节拍 pop/卡拉OK与进度色彩流动的观感
  - 暂停 ~1 s 缓回静止；系统无声（非暂停）同样缓回
  - 编辑模式冻结且无采集；托盘隐藏停采（需求归零）
  - 无输出设备时元素静止不报错（沿用退避重试语义）
  - 多显示器/高 DPI 下中心缩放锚点正确
  - 旧配置升级、布局导出导入往返
  - 长时间播放（>30 min）内存/句柄稳定（effect 复用无泄漏）

## Acceptance criteria

- [ ] CONTEXT.md / README 更新完成且与实现一致
- [ ] QA 清单全部通过并记录结果
- [ ] 全套测试通过

## Blocked by

04, 05
