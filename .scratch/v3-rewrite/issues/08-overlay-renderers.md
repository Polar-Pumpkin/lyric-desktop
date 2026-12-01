# 08 - 覆盖窗口与统一渲染器

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

App/Overlay：每目标显示器一个透明穿透窗口；IElementRenderer{View, Apply, Tick}，注册表按 Type 创建；7 个渲染器（封面、标题+作者、进度、多行歌词、卡拉 OK、音量、频谱）；OverlayClock 统一生成 FrameContext；频谱按需启停；编辑模式 30Hz 节流。

## Acceptance criteria

- [ ] 7 种元素与 v2 视觉一致（除已修复的扫色）
- [ ] 无可见频谱时 WASAPI 关闭

## Blocked by

06, 07
