# IronCrown 战斗音效素材与许可（0.327，2027-01-02）

本目录的 8 个短音效均为 **CC0 1.0（公有领域）** 录音，经裁剪、单声道化、重采样和淡出处理后放入工程。
CC0 不要求署名；这里保留来源，方便以后替换或复核。**UI/建造/训练/警报等音效仍是 `SfxManager` 运行时合成的，不在本目录。**

| 工程文件 | 来源 | 许可 | 处理 |
|---|---|---|---|
| `sword_clash_1.wav` … `sword_clash_5.wav` | [Fantasy Sound Effects (Tinysized SFX)](https://opengameart.org/content/fantasy-sound-effects-tinysized-sfx)，作者 Vehicle / Jan Schupke；包内 `sfx-cc0/sword-clash-01..05.wav` | CC0 1.0；页面与包内 `readme.txt` 均声明 CC0 | 原 WAV 为 44.1 kHz 立体声；裁到约 0.48–0.76 秒、转单声道、尾部 0.15 秒淡出 |
| `horse_neigh_1.wav` | [BigSoundBank — Horse whinny (sound 0460)](https://bigsoundbank.com/hennissement-d-un-cheval-s0460.html)，作者 Joseph SARDIN | CC0 / 公有领域（页面 License 栏） | 原 OGG 48 kHz 单声道；去掉前后静音，裁到约 1.50 秒，尾部淡出 |
| `horse_neigh_2.wav` | [BigSoundBank — Horse neighing 4 (sound 1541)](https://bigsoundbank.com/sound-1541-horse-neighing-4.html)，作者 Joseph SARDIN | CC0 / 公有领域 | 原 OGG 48 kHz 单声道；裁到约 1.03 秒，尾部淡出 |
| `arrow_whoosh.wav` | [BigSoundBank — Archery (sound 0549)](https://bigsoundbank.com/tir-d-arc-s0549.html)，作者 Joseph SARDIN | CC0 / 公有领域 | 原 OGG 含两声箭响；只取第一声，约 0.38 秒，单声道 |

- 许可说明：<https://creativecommons.org/publicdomain/zero/1.0/>
- BigSoundBank 许可说明：<https://bigsoundbank.com/licenses.html>
- OpenGameArt 包内 `readme.txt`：*Distributed under Creative Commons Zero*。
- 0 A.D. 的音频资产是 **CC BY-SA 3.0**（不是 CC0），本项目**没有复用**它的音频或代码；只参考了 SoundGroup 变体/空间化/状态化音乐的设计，详见 `docs/音频设计调研-2027-01-02.md`。
- 裁剪/转换用 Blender 4.5.17 与 ffmpeg（一次性离线处理）；原始下载包不放进工程。  
- 战斗音效的播放/冷却/回退在 `Assets/Scripts/Game/SfxManager.cs`；资源存在性与单声道检查在 `Assets/Editor/AudioCheck.cs`。
