# 04 - LRCLIB 兜底 + 手动粘贴 LRC

Status: `ready-for-agent`

## Parent

`.scratch/lyric-overlay/PRD.md`

## What to build

歌词解析链补完：网易云无结果时自动尝试 LRCLIB（`GET https://lrclib.net/api/get?artist_name=&track_name=`，精确匹配优先、规范化后模糊兜底，只接受与曲目可匹配的结果）；编辑模式侧栏提供手动粘贴 LRC 入口（按曲目生效，作为最终逃生舱）。解析链顺序固定：网易云精确 → LRCLIB → 手动粘贴。手动粘贴的歌词同样进入缓存。

## Acceptance criteria

- [ ] 网易云无歌词时自动请求 LRCLIB，精确命中直接使用
- [ ] 精确未命中时按规范化（去空白/大小写/括号内容）模糊匹配，拒绝明显不符的结果
- [ ] LRCLIB 也失败时：隐藏歌词元素 + 托盘提示
- [ ] 编辑模式侧栏可粘贴 LRC 文本并应用到当前曲目；应用后立即可见；该曲目后续播放直接命中手动歌词（不覆盖其他曲目）
- [ ] 手动粘贴结果持久化（重启后对同曲目仍生效）
- [ ] LyricsSourceChain 单测全绿：命中/模糊/双源失败/缓存命中不发请求/手动覆盖

## Blocked by

- `.scratch/lyric-overlay/issues/02-multiline-lyrics.md`
