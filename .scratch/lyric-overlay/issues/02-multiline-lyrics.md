# 02 - Apple Music 式多行歌词：LRC 解析 + 网易云精确获取 + 歌词元素

Status: `ready-for-agent`

## Parent

`.scratch/lyric-overlay/PRD.md`

## What to build

歌词的心脏，端到端：LRC 解析器（时间戳 `[mm:ss.xx]`、`[offset]` 修正、一行多时间戳、翻译按行对齐、空/畸形输入容错）；歌词解析链第一环——网易云按曲目 id 精确获取（经 `GET /api/lyric?id=<trackId>`，YPM 已反向代理），`lrc` 主歌词 + `tlyric` 翻译，按 trackId 缓存（二次播放零请求）；Apple Music 风格多行歌词元素：当前行居中放大高亮（默认 1.15x）、其余行缩小变暗、随播放平滑滚动，行距/对齐/最大宽度可配，翻译默认显示；匹配失败或歌词为空时隐藏全部歌词元素 + 托盘提示。

## Acceptance criteria

- [ ] LrcParser 单测全绿：多时间戳行展开、`[offset:+500]` 修正、翻译行与主歌词按序对齐、空文本/畸形行不崩溃
- [ ] 网易云歌词按 id 精确命中（当前播放曲目 → 正确 LRC）；翻译行解析并合并
- [ ] 歌词按 trackId 缓存：同曲目二次播放不发起请求；缓存文件可读
- [ ] 多行歌词元素：当前行居中放大高亮，其余行变暗缩小，随播放平滑滚动（无跳帧感）；暂停时滚动停止
- [ ] 行距/对齐/最大宽度为可配置属性，在编辑模式下修改即时生效并持久化
- [ ] 翻译默认显示（主歌词下弱化行）；元素级显隐可关
- [ ] 歌词为空/获取失败：歌词元素隐藏 + 托盘气泡提示；曲目信息元素不受影响
- [ ] 无歌词曲目（无人声/纯音乐）不反复请求

## Blocked by

- `.scratch/lyric-overlay/issues/01-walking-skeleton.md`
