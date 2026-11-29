# vnforge · Galgame 自动开发工具

> 只准备 **图片、音乐和一份纯文本剧本**，自动生成一个可交互、可发布的 ADV 视觉小说。
> 运行时基于开源引擎 [VoidNovelEngine](https://github.com/VoidmatrixHeathcliff/VoidNovelEngine)（MIT）。

![运行截图](docs/demo.png)

---

## 0. 先回答：到底需要下载什么？

| 需要的东西 | 用途 | 是否必须 | 下载地址 |
| --- | --- | --- | --- |
| **VoidNovelEngine 0.1.0-dev.3 Windows 发布包**（约 46 MB） | 游戏运行时 + 关卡编辑器 + 默认 UI/字体/样式 | **必须** | [Releases](https://github.com/VoidmatrixHeathcliff/VoidNovelEngine/releases/tag/0.1.0.dev.3) |
| **Python 3.10+** | 运行本工具（零第三方依赖） | **必须** | [python.org](https://www.python.org/downloads/) |
| FFmpeg | 把 `.m4a/.aac/.opus` 转成 VNE 支持的音频格式 | 可选 | [直接下载 zip](https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip)（113 MB） |
| ImageMagick | `.bmp/.gif` 转 PNG；**引擎已自带**，无需另装 | 可选 | 引擎内 `application/external/ImageMagick/magick.exe` |
| Visual Studio 2022 + “使用 C++ 的桌面开发” | 只有修改引擎 C++ 源码时才需要 | 可选 | [VS Community](https://visualstudio.microsoft.com/vs/community/) |
| Enigma Virtual Box | 单文件 exe 封装；**不推荐**，SmartScreen/杀软容易误报 | 可选 | —— |
| Unity / Godot / Fungus / Asset Store 插件 | —— | **完全不需要** | —— |

### 关于你手上的 `VoidNovelEngine-main.zip`

这个仓库的 **main 分支只有文档和 README**，没有引擎代码；真正的 C++/Lua 源码在
[`dev` 分支](https://github.com/VoidmatrixHeathcliff/VoidNovelEngine/tree/dev)。
所以：

- **想直接做游戏** → 不要编译源码，下载上面的 **Releases 发布包**（里面已有 `RaycastEngine.exe`）。
- **想改引擎本体** → 再拉 `dev` 分支，用 VS2022 打开 `RaycastEngine.sln` 编译。

### 为什么不是“装一个 VNE 插件”？

VNE 的扩展体系有三层，但都不是“编辑器里的素材导入向导”：

| VNE 扩展方式 | 能做什么 | 不能做什么 |
| --- | --- | --- |
| 插件 `plugins/<id>/manifest.json + scene.lua` | 注册一个**运行时流程节点**，执行独立 Lua 场景 | 不能在编辑器加菜单/导入面板 |
| 自定义节点 `application/node/custom/*.lua` | 新增可拖拽节点、可在 `.vns` 里当命令调用 | 同样只影响运行时 |
| 自定义引脚 / 自定义场景 | 新数据类型、独立 update/render 循环 | 不提供编辑器 UI 扩展 API |

要给编辑器加“导入素材 → 自动排版”的界面，只能改 C++/ImGui 并重新编译，成本高、升级会痛。
因此本工具采用 **外挂编译器** 方案：Python 读取素材和文本，直接产出 VNE 原生工程文件
（`.vns` 剧本 + `project.vne` + `.meta`），**不 fork 引擎、不修改引擎**，生成物和手写工程 100% 兼容。

---

## 1. 这个工具已经做了什么

`vnforge` 是一条完整的“素材 + 文本 → 可玩工程”流水线：

```
你的工程/                          vnforge build                   生成的游戏/
├─ story.story        ──解析──┐
├─ assets/bg/*.png             │   1. 复制引擎（只复制一次）
├─ assets/chara/*.png          │   2. 归一化/转码素材 → application/resources/{texture,audio,...}
├─ assets/bgm/*.ogg            ├─→ 3. 生成 story.vns（VNE 原生剧本）
└─ assets/se/*.wav             │   4. 写 .meta / GUID / asset_registry
                               │   5. 改写 project.vne：release_mode + 入口剧本
                               └─→ dist/游戏名/  → 双击 RaycastEngine.exe 直接玩
```

- 背景、立绘、BGM、音效、视频、字体自动分类、重名/缺失检测、近似名建议
- 立绘按图片真实分辨率自动缩放、自动底部对齐、左/中/右/自定义坐标
- 对白、旁白、选项分支、标签跳转、章节切换、淡入淡出、等待点击
- 生成 **release 模式**工程：双击即玩；`--editor` 则生成可在 VNE 编辑器里继续修改的工程
- 增量构建：第二次起不重复复制 70 MB 引擎，只更新素材和剧本
- 构建报告、诊断行号、素材候选提示

当前版本 **0.1.0**，单文件剧本、最多 5 个选项/组、无变量系统（见路线图）。

---

## 2. 快速开始（5 步）

### 第 1 步：装 Python

安装 Python 3.10 或更高版本，安装时勾选 **Add Python to PATH**。验证：

```powershell
python --version
```

### 第 2 步：下载并解压 VNE 发布包

从 [Releases](https://github.com/VoidmatrixHeathcliff/VoidNovelEngine/releases/tag/0.1.0.dev.3)
下载 `VoidNovelEngine-0.1.0-dev.3.zip`，解压到任意目录，例如：

```
D:\Tools\VoidNovelEngine-0.1.0-dev.3\
  RaycastEngine.exe
  project.vne
  application\
```

> 本仓库已经把一份解压好的引擎放在 `engine\VoidNovelEngine-0.1.0-dev.3\`，
> 下面的命令可以省略 `--engine`。

### 第 2.5 步（可选）：FFmpeg / Enigma / VS2022 到底要不要装？

先跑一次环境检查：

```powershell
python -m vnforge doctor
```

它会告诉你引擎、ImageMagick、FFmpeg、Enigma 各自是否就绪。

- **FFmpeg：大多数情况不用装。** VNE 直接支持 WAV / MP3 / OGG / FLAC。只有当素材是
  `.m4a/.aac/.opus` 时才需要：
  1. 下载 [ffmpeg-release-essentials.zip](https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip)（113 MB，免安装）；
  2. 解压，把 `bin\ffmpeg.exe` 复制到
     `engine\VoidNovelEngine-0.1.0-dev.3\application\external\ffmpeg.exe`；
  3. 再跑 `python -m vnforge doctor` 应显示 ✓。
  （本工具也会在 PATH、`tools\ffmpeg\bin\`、工程根目录里找 ffmpeg。）
- **Enigma Virtual Box：不需要。** 它是“单文件 exe”打包器，SmartScreen 报危险是这类工具的常见误报，
  但没必要为此关防护。发布时直接把 `dist\游戏名\` 整个文件夹压缩发给玩家即可；
  以后真要做安装包，用免费的 [Inno Setup](https://jrsoftware.org/isinfo.php) 更稳妥。
- **Visual Studio 2022：不需要。** 你现在这个状态（没装 C++ 桌面开发）完全够用，因为工具使用的是
  官方编译好的 `RaycastEngine.exe`。只有当你以后要改 VNE 的 C++ 源码、给编辑器加面板时，才需要在
  Visual Studio Installer 里勾选 **“使用 C++ 的桌面开发”**（约 7–8 GB），然后打开 `RaycastEngine.sln` 编译。

### 第 3 步：创建工程

```powershell
cd C:\Users\36213\Desktop\GALGAME
python -m vnforge init my_game
```

会生成一个**自带占位美术、可直接运行**的示例：

```
my_game\
  story.story
  assets\bg\room.png
  assets\chara\rin.png
  assets\bgm\room.wav
  assets\se\click.wav
```

用记事本 / VS Code 打开 `story.story` 改成你的剧情；把同名文件替换成你的素材即可。

### 第 4 步：一键构建

```powershell
python -m vnforge build my_game --engine "D:\Tools\VoidNovelEngine-0.1.0-dev.3" -o dist\my_game
```

输出：

```
构建完成：房间里的第一句话
素材 4 个 · 标签 3 个 · 选项 2 个 · 用时 0.7s
输出目录：...\dist\my_game
```

> 输出目录里是“引擎 + 你的游戏”，约 70 MB（大部分是引擎自带的 ImageMagick）。
> 后续再次 build 不会重复复制，通常 1 秒内完成。

### 第 5 步：运行

```powershell
python -m vnforge play dist\my_game
```

或直接双击 `dist\my_game\RaycastEngine.exe`。

想继续用 VNE 编辑器调 UI/样式：

```powershell
python -m vnforge build my_game --engine "..." -o dist\my_game_editor --editor
```

编辑器会直接打开 `story.vns`，按 **F5** 从当前剧本调试。

---

## 3. 剧本语法（`story.story`）

纯文本，UTF-8。空行随意，`;` 或 `//` 开头是注释。

### 3.1 开头指令

```text
@title 房间里的第一句话
@size 1920x1080
@style main.style
@outline 第一章
@cast 凛 rin scale=0.95
```

| 指令 | 说明 |
| --- | --- |
| `@title` | 游戏标题（同时写入窗口标题） |
| `@size` | 画布/窗口分辨率，默认 `1920x1080` |
| `@style` | 使用的样式资源，默认 `main.style`；写 `none` 关闭 |
| `@outline` | 编辑器大纲标题，默认同标题 |
| `@cast` | 显示名 → 立绘素材名，可指定默认缩放。例：`@cast 凛 rin scale=0.95` |

### 3.2 对白与旁白

```text
凛：你终于醒了。
：午后的光从窗帘缝里漏进来。
```

- `角色名：台词` → 带角色名的对话框
- `：台词`（冒号开头）→ 旁白（角色名为空）
- 想精细控制字体/颜色/位置时，也可以直接写 VNE 命令风格（见 3.5）

### 3.3 标签、跳转、场景

```text
#start
...
@jump #warm

#warm
...
@scene flow/chapter_02.vns
```

- `#标签` 定义剧情段落；引擎优先从 `#start` 开始，没有则从第一条可执行语句开始
- `@jump #标签` 段内跳转
- `@scene flow/xxx.vns` 切换到另一个章节（多文件长篇用）

### 3.4 选项

```text
@choice
- 「我在呢。」 -> warm
- 「你是谁？」 -> cold
@end
```

每组 **2～5** 个选项，`->` 后是标签名（`#` 可省略）。

### 3.5 演出命令

| 命令 | 写法 | 说明 |
| --- | --- | --- |
| 背景 | `@bg 教室 fade=0.5` | `wait=true` 可等玩家点击 |
| 音乐 | `@bgm 日常 loop vol=0.45 fade=1.2` | 循环 BGM，构建时记住播放令牌 |
| 音效 | `@se 门铃 vol=0.9` | 单次播放 |
| 停止音乐 | `@stopbgm fade=0.6` | 停止 `@bgm` 播的那一条 |
| 停止全部 | `@stopall fade=0.6` | |
| 立绘登场 | `@show 凛 微笑 pos=center scale=0.95 fade=0.4` | `pos` 支持 `left/center/right`、`(x,y)`；第二个词是表情 |
| 立绘移动 | `@move 凛 right dur=0.3` | |
| 立绘退场 | `@hide 凛 fade=0.3` | |
| 等待 | `@wait 0.5` | 秒 |
| 等待点击 | `@click` | 等价 `@wait_interaction(true)` |
| 视频 | `@video op vol=1.0` | 全屏视频 |
| 字幕 | `@subtitle "三天后。"` | 居中字幕（不是对话框） |
| 黑边 | `@letterbox height=120 fade=0.5` / `@letterbox on=false` | 宽银幕遮幅 |
| 样式 | `@style main.style` / `@clearstyle` | 运行时切换样式 |
| 章节结束 | `@ending` | 停止音频 + 清样式 |

### 3.6 完整例子

```text
@title 房间里的第一句话
@size 1920x1080
@style main.style
@cast 凛 rin scale=0.95

#start
@bg room fade=0.8
@bgm room loop vol=0.45 fade=1.2
@wait 0.6
：午后的光从窗帘缝里漏进来。
@show 凛 pos=center fade=0.6
凛：你终于醒了。
凛：我做了一个很长的梦，梦里你不在。
@choice
- 「我在呢。」 -> warm
- 「你是谁？」 -> cold
@end

#warm
@se click
凛：……那就好。
凛：说好了，今天哪儿也别去。
@ending

#cold
@se click
凛：你连我都忘了？
凛：算了，从今天重新认识也可以。
@ending
```

---

## 4. 素材规则

### 4.1 目录

```
my_game\assets\
  bg\        背景图        → texture
  chara\     立绘          → texture
  bgm\       音乐          → audio
  se\        音效          → audio
  video\     视频          → video
  font\      字体          → font
```

也可以直接用引擎的目录名（`assets\texture\`、`assets\audio\`……），效果一样。

### 4.2 格式

| 类型 | 直接支持 | 需要转换 |
| --- | --- | --- |
| 图片 | PNG、JPG、JPEG、TIF、TIFF、WebP、AVIF | BMP/GIF 用引擎自带 ImageMagick 自动转 PNG |
| 音频 | WAV、MP3、OGG、FLAC | M4A/AAC/OPUS 需要 FFmpeg |
| 视频 | MP4、AVI、MKV、FLV、MOV、WebM | 其他先转 MP4 |
| 字体 | TTF、OTF | |

### 4.3 名字怎么匹配？

`@bg 教室` 会依次匹配：`bg/教室` → `教室` → 忽略大小写/空格/下划线/连字符。
找不到时会给出相近素材名。重名（如 `bg/school/教室.png` 和 `bg/home/教室.png`）会要求写完整相对路径。

立绘 `@show 凛 微笑` 会依次尝试 `凛_微笑`、`凛/微笑`、`凛-微笑`，最后回退到 `凛`。
所以表情差分推荐命名成 `rin_smile.png`、`rin_sad.png`，然后在 `@show 凛 smile` 使用。

---

## 5. 它是怎么跑起来的（原理）

1. `vnforge` 把 `story.story` 编译成 VNE 的 **`.vns` 文本剧本**（不是二进制，也不是节点 JSON）。
2. 为剧本和每个素材写入 `.meta`（GUID），并重建 `project.vne` 里的 `asset_registry`。
3. 把 `project.vne` 的 `release_mode` 设为 `true`，`entry_flow_guid` 指向 `story.vns`。
4. 引擎启动时读取入口流程，直接进入游戏，跳过编辑器 —— 所以双击 exe 就是成品。

选择 `.vns` 而不是直接拼 `.flow` 节点图，是因为：

- `.vns` 是引擎官方支持的文本剧本格式，可读、可 diff、可在编辑器里继续改；
- 节点 JSON 的 `max_uid/link_pool/pin` 结构复杂且随版本变化，容易踩坑；
- `.vns` 编译后就是节点图，运行时性能一致。

更细的格式说明、GUID 规则、扩展点见 [`docs/技术说明.md`](docs/技术说明.md)。

---

## 6. 常见问题

**Q：双击 `RaycastEngine.exe` 没反应 / 一闪而过？**
先看目录里有没有 `crash_report.log`、`terminate_report.log`、以及用命令行运行时的 stdout。常见原因：

- 引擎版本不是 0.1.0-dev.3（本项目按该版本验证）；
- Windows 的 **GameInput Service** 被禁用，SDL 初始化触觉失败（VNE dev.3 会直接 assert）。
  本工具**默认**会给输出工程打一个兼容补丁，把 SDL 初始化失败降级为警告（手柄震动不可用，剧情不受影响）；
  想保持引擎原样可加 `--no-sdl-compat`；
- 刚切换过全屏 / 更新过显卡驱动，OpenGL 上下文异常，报
  `Failed to initialize graphics device` —— **重启一次电脑**通常恢复；
- 工程被杀软拦截，或路径权限不足。

**Q：中文显示成方块？**
替换 `application/resources/font/font.otf` 为你自己的中文字体（思源黑体/霞鹜文楷等），
或在 `main.style` 里换字体引用。默认字体已包含常用中文。

**Q：选项超过 5 个？**
引擎内置选项按钮最多 5 个。拆成两级选择，或改用 `@choice` 嵌套。

**Q：想要好感度 / flag / 条件分支？**
`.vns` 支持 `@if(global.x == 1)`，但 dev.3 没有“设置全局变量”的文本命令。
两条路：
1. 在 `application/node/custom/` 写一个 `set_flag` 自定义节点（Lua，约 40 行），重启编辑器后即可 `@set_flag`;
2. 等本工具的“变量系统”扩展（路线图）。

**Q：怎么发布？**
`dist\游戏名\` 整个目录就是绿色版，压缩成 zip 发给玩家即可，不需要额外工具。
想要“安装包”再用免费的 Inno Setup；不建议为此安装 Enigma Virtual Box（易被 SmartScreen/杀软误报）。

**Q：能改 UI / 对话框样式吗？**
可以。构建后进入 VNE 编辑器（`--editor`），在“样式设计视图/界面设计视图”里改
`style/main.style`、`ui/*.ui`；下次 build 不会覆盖这些文件。
如果你希望每次构建都套用自己的模板，把模板 `style/`、`ui/`、`font/` 放进源工程的
`assets/` 对应目录（例如 `assets/style/main.style`）—— 导入器会按类型复制。

---

## 7. 路线图

- [ ] 变量/好感度/条件分支（自定义 `set_flag`/`add_var` 节点，自动注入工程）
- [ ] Excel / Word / Markdown 剧本导入（编剧不用学语法）
- [ ] 立绘表情差分自动识别、角色站位预设、转场预设
- [ ] 拖拽式 GUI（选素材文件夹 → 预览 → 一键构建）
- [ ] AI 辅助：根据大纲生成 `.story`、根据文本自动匹配素材
- [ ] 单文件发布 / 安装包 / 图标替换
- [ ] 多语言（简中/日文/英文）

---

## 8. 目录

```
GALGAME\
  vnforge\                    生成器（Python，无第三方依赖）
    cli.py  script.py  emitter.py  assets.py  builder.py  demo.py
  demo_game\                  示例输入工程（可运行）
  dist\demo_game\             已构建的成品（双击 RaycastEngine.exe）
  engine\VoidNovelEngine-0.1.0-dev.3\   官方发布包（测试用）
  docs\技术说明.md
  README.md
```

许可证：本工具 MIT；VoidNovelEngine 亦为 MIT，可商用。
