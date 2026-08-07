# 音量元素的数据源是系统音量

音量元素显示 Windows 默认输出设备（eRender/eConsole）的端点音量，而非播放器内部音量。播放器音量需要补丁 YesPlayMusic 的本地 API（`/player` 响应增加 volume 字段），因不愿依赖自定义构建的 YPM 而否决；系统 CoreAudio 零依赖且可取到静音态。若未来 Fork YPM 魔改，可重新评估切换数据源。
