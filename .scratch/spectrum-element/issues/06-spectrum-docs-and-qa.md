# 06 - 频谱元素：文档与收尾 QA

Status: `ready-for-agent`

## Parent

`.scratch/spectrum-element/PRD.md`

## What to build

- README 元素类型介绍补充「频谱」条目。**注意：README 当前有未提交的本地改动，先读现文件在其基础上追加，勿覆盖。**
- CONTEXT.md 校对（术语已随 PRD 更新，检查与最终实现有无偏差并修正）。
- 全量测试跑通（Core xUnit）+ 手工 QA 清单：
  - 播放/暂停/静音/无声 → 衰减淡出与重现时机
  - 无音频设备 / 播放中拔掉 USB 声卡 / 切换默认设备 → 隐藏、退避重试、自动恢复
  - 多实例（不同条数/方向/镜像/颜色）共享单管线
  - 托盘隐藏覆盖层 → 停采；编辑模式示例律动
  - 高 DPI 与画布分辨率变化迁移（SizeHint）
  - 旧存档升级（无 spectrum 字段）无损
  - 帧率 24/30/60 观感与 CPU 占用抽测（任务管理器对比基线）
- `docs/agents/issue-tracker.md` 惯例：实现过程中的决策与偏差记入各 issue `## Comments`。

## Acceptance criteria

- [ ] README 含频谱条目且未覆盖用户本地改动
- [ ] 全部测试通过
- [ ] 手工 QA 清单逐项通过并留痕于本 issue
- [ ] CONTEXT.md 与实现一致

## Blocked by

- `.scratch/spectrum-element/issues/05-editor-spectrum-panel.md`

## Comments

- README 已在用户未提交改动之上追加：功能特性新增「实时音频频谱」条目、元素表加频谱行（6 种 → 7 种）、项目结构描述补音频采集/频谱 DSP。CONTEXT.md 术语在 grilling 阶段已更新，与最终实现核对一致（频谱元素/频带/生长方向/镜像频谱/采集管线；示例内容含频谱）。
- 全量测试 421 通过，解决方案 0 错误编译（2 个警告均为既有代码）。
- **手工 QA 清单待用户真机验证**（无音频设备的自动化环境无法覆盖）：播放/暂停衰减淡出、四向+镜像观感、渐变、多实例单管线、托盘/编辑模式停采、拔插设备恢复、高 DPI 迁移、旧存档无损、24/30/60 帧率与 CPU 占用对比。逐项结果请回填本评论。

- code-review 双轴完成并修复：Standards 轴主要发现 COM 释放时序（已修，见 03 评论）与若干零散气味（每帧签名串/重复数组——已修）；Spec 轴确认 PRD 承诺逐项落地，发现静默淡出时序与需求门控停摆风险（已修，见 04 评论）、静默判定含 DC bin（已修，见 01 评论）。规格偏差仅两处且均有意保留：Parseval→朴素 DFT 对拍（更强）、徽标汉字（跟随先例）。修复后全量 422 测试通过、0 编译错误。
