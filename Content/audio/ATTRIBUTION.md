# 原岛崛起 · BATON 06C 音频署名

以下条目取代《来源.md》05C 中同名文件的说明；其他文件沿用原记录。

## 三首原创配乐

`bgm/MAP_MARCH_1.wav`（78 BPM）、`CAMP_PLANNING_1.wav`（66 BPM）、`BATTLE_CLASH_1.wav`（126 BPM）：原岛崛起项目 06C，AI 辅助原创编曲与离线采样渲染。无第三方曲谱、成曲或游戏录音。原始单音：Versilian Studios LLC，VSCO 2 Community Edition，50 Orchestral Samples，CC0 1.0。

- 官方许可说明：https://versilian-studios.com/vsco-community/
- 实际采样包：https://s3.amazonaws.com/VersilianStudios/50OrchestralSamples.rar
- CC0：https://creativecommons.org/publicdomain/zero/1.0/
- 使用大提琴持续及跳弓、小提琴、长号持续及断奏、竖琴、长笛、定音鼓、小军鼓与吊镲。裁切起音、移调、分声部声像、早期反射、混音及动态整形。CC0 指单音，不代表整套成品以 CC0 发布。

## 配音与拟音

`vo_enemy/`：gnoll 10 条、iron_lord 10 条、rebel 6 条为项目原创中文台词，先写稿后离线合成，并非真人演出。使用 k2-fsa sherpa-onnx、csukuangfj/vits-zh-aishell3（声线 21、10、33），8 kHz 原声经裁静音、高通、变速变调、带限重采样与动态处理输出 44.1 kHz。仅分发渲染 WAV，不分发模型或语料。

- 推理库（Apache-2.0）：https://github.com/k2-fsa/sherpa-onnx
- 模型卡（Apache-2.0）：https://huggingface.co/csukuangfj/vits-zh-aishell3
- 使用包：https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-zh-aishell3.tar.bz2
- 训练语料：北京希尔贝壳科技有限公司（AISHELL Foundation），AISHELL-3，https://www.openslr.org/93/ ，Apache-2.0，https://www.apache.org/licenses/LICENSE-2.0
- `slime_*` 10 条：项目原创程序化气泡、滤波噪声与液滴衰减，无人声、无外部录音。

## 未替换的结算短音

`victory_fanfare_1.wav`、`defeat_toll_1.wav` 沿用 05C 原创钢琴编排。Alexander Holm，Salamander Grand Piano，CC BY 3.0。单音经裁切、移调、力度和混音处理。https://freepats.zenvoid.org/Piano/acoustic-grand-piano.html#SalamanderGrandPiano ，https://tonejs.github.io/audio/salamander/ ，https://creativecommons.org/licenses/by/3.0/ 。
