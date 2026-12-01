# 04 - 罗马音、副行模式与卡拉 OK 扫色修复

Status: done

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

网易云请求加 romalrc，MCP get_lyrics 读取罗马音字段（若有）；LyricsDocument 增加 Romanization；副行模式 无/翻译/罗马音/翻译+罗马音；缓存版本升级。KaraokeSweep：FollowAlignment 一律 LeftToRight，CenterOut 仅显式选择；输出按墨迹宽度的绝对坐标渐变。

## Acceptance criteria

- [x] romalrc 解析与缓存往返测试
- [x] 居中对齐 + FollowAlignment 只从左侧开始填色（回归测试）
- [x] 各方向在 0/0.5/1 进度下的渐变停靠点测试

## Blocked by

03
