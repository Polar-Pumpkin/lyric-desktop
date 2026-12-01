# 03 - 播放源、歌词链与缓存移植

Status: `ready-for-agent`

## Parent

`.scratch/v3-rewrite/PRD.md`

## What to build

以现有测试为规格移植 PollOrchestrator、ProgressTracker、Auto/Legacy/MCP 播放源、LrcParser、LyricsResolver、LyricCache、封面缓存，整理命名空间到 Playback/Lyrics。LyricsLine 预留 Words[]。

## Acceptance criteria

- [ ] 现有对应测试全部迁移并通过

## Blocked by

（无）
