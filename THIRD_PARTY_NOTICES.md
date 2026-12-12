# 音乐来源与许可

游戏内音乐为 Korobeiniki 的独立电子编曲，原文件 korobeiniki-boombap-loop.mp3，由 uncle-sheepsky / DURU-AI 以 CC0 1.0 发布。作者明确将此录音与编曲按 CC0 提供，可复制、修改及用于游戏和商业项目。

来源仓库为 https://github.com/uncle-sheepsky/duru-ai-cc0-bgm

对应版本为 21f08fd3e3e63454e6993666ae48a45ab7db60cc

原始音轨为 https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/21f08fd3e3e63454e6993666ae48a45ab7db60cc/mp3/korobeiniki-boombap-loop.mp3

许可原文为 https://github.com/uncle-sheepsky/duru-ai-cc0-bgm/blob/21f08fd3e3e63454e6993666ae48a45ab7db60cc/LICENSE

许可文件随项目提供于 Tetris.App/Assets/CC0-1.0.txt，CC0 介绍见 https://creativecommons.org/publicdomain/zero/1.0/

本项目制作了柔和版本 korobeiniki-soft-8bit.wav，保留原曲速度，低通滤波至 3800 Hz，音量乘以 0.65，将 35% 的 8 位量化信号与 65% 的未量化信号混合，转换为 22050 Hz 双声道 16 位 PCM，去除输入元数据。播放时另外控制本音乐流音量，不改变系统音量。原录音约 48 秒，循环播放。音乐数据嵌入游戏程序集，运行时无需联网，也不需要 Python 或音频转换工具。

本项目仅使用上述 CC0 录音，未使用 Nintendo 游戏录音或官方音乐编曲。

## 游戏音效

Kenney 发布的两套素材均使用 CC0 1.0 许可，原始来源如下。

- [Impact Sounds 1.0](https://kenney.nl/assets/impact-sounds) 提供木块、木板和冲击声。
- [Interface Sounds 1.0](https://kenney.nl/assets/interface-sounds) 提供滚动、开关、返回和拨弦声。

本项目对采样进行了剪裁、变调、滤波、分层混合与音量调整。处理后的 19 个单声道 WAV 文件位于 Tetris.App/Assets/Sfx，随程序集嵌入。许可原文与背景音乐共用 CC0-1.0.txt。
