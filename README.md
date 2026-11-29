# ADV Studio Native

> **完全原生的视觉小说开发应用**：WPF + .NET 8，自有剧本编译器，自有 ADV 渲染器。
> 不启动 VoidNovelEngine，不使用 Edge / WebView / 浏览器内核。

<p>
  <img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License">
  <img src="https://img.shields.io/badge/version-0.1.0-green.svg" alt="Version 0.1.0">
  <img src="https://img.shields.io/badge/platform-Windows-lightgrey.svg" alt="Windows">
  <img src="https://img.shields.io/badge/.NET-8-purple.svg" alt=".NET 8">
  <img src="https://github.com/passlife02/adv-studio/actions/workflows/build.yml/badge.svg" alt="Build">
  <img src="https://img.shields.io/github/v/release/passlife02/adv-studio" alt="Latest release">
</p>

**English:** ADV Studio Native is a Windows visual-novel IDE built with WPF and .NET 8. It combines a visual plot planner, story map, performance timeline, live debug preview, asset manager, AI-assisted writing and multimodal screenshot import. Projects compile to a JSON game format and run in the bundled native `ADVPlayer.exe`.

![工作台](docs/native-dashboard.png)

> 第一次使用？先看 [30 分钟做出第一部 ADV](docs/30分钟做出第一部ADV.md)。

---

## 1. 这次是什么

| | 旧版（`legacy_web/`） | 现在（原生） |
| --- | --- | --- |
| 界面 | HTML + Edge 应用窗口 | **WPF 原生窗口** |
| 游戏渲染 | HTML5 | **WPF Image/MediaPlayer/Storyboard** |
| 运行时 | 浏览器 | **`ADVPlayer.exe` 原生 exe** |
| 数据 | `game-data.js` | `game.json` |
| 依赖 | Edge | .NET 8 Desktop Runtime |

应用由三个原生项目组成：

```
native/
  AdvCore/     剧本编译器 + 项目/素材/构建/导出（无 UI）
  AdvRuntime/  原生 ADV 渲染控件（背景、立绘、对白、选项、音频）
  AdvStudio/   Studio 主程序（工作台/创作台/AI/外观插件）
  AdvPlayer/   导出的独立播放器
  themes/      内置外观插件
```

---

## 2. 安装与运行

### 从 Release 下载（推荐）

在 [Releases](https://github.com/passlife02/adv-studio/releases/latest) 下载：

- **`ADVStudio-Setup.exe`**：单文件自解压程序，自带 .NET 8 运行时；
- **`ADVStudio-Portable.zip`**：免安装便携版，解压后运行 `启动 ADV Studio (免安装).bat`。

需要 Windows 10/11 x64。SmartScreen 提示“未知发布者”时，点「更多信息 → 仍要运行」。

### 从源码构建

源码仓库不提交 `ADVStudio.exe`、`ADVStudio-Setup.exe` 和便携包，避免把构建产物混进 Git。

需要 **.NET 8 SDK**：

```powershell
$env:DOTNET_CLI_HOME="$pwd\.dotnet"
$env:NUGET_PACKAGES="$pwd\.nuget"

dotnet build native\AdvCore\AdvCore.csproj -c Release
dotnet build native\AdvRuntime\AdvRuntime.csproj -c Release
dotnet build native\AdvStudio\AdvStudio.csproj -c Release
dotnet build native\AdvPlayer\AdvPlayer.csproj -c Release
```

构建输出：

```text
native/AdvStudio/bin/Release/net8.0-windows/ADVStudio.exe
native/AdvPlayer/bin/Release/net8.0-windows/ADVPlayer.exe
```

也可以运行 `native/build-singlefile.ps1` 重新生成本地 Portable ZIP 和 Setup EXE。完整打包步骤见 [第 6 节](#6-构建源码)。

### 旧版本地布局

如果使用开发者本地目录，而不是 GitHub 源码包：

- `ADVStudio.exe` 是 Studio 主程序；
- `ADVStudio-Setup.exe` 是单文件自解压程序；
- `native\dist\ADVStudio-Portable\` 是自带运行时的便携版；
- `projects/` 是工程，`exports-native/` 是导出成品。

单文件 Setup 首次运行解压到 `%LOCALAPPDATA%\ADVStudio`，之后双击仍可直接启动。

---

## 3. 界面

### 工作台

- 当前工程卡片、快速开始、最近项目
- 三张 **悬停光效卡片**（Spotlight Card）：指针在卡面移动时，一束品牌色光斑跟着指针走
- 侧边栏 232px ↔ 64px 折叠，`.32s` 缓动，文字淡出、图标保留
- **Ctrl+K 命令面板**：搜索并跳转工作台 / 创作台 / 场景 / 舞台 / 帧动画 / MCP / 工具箱 / 主题
- **Ctrl+1…9** 快速切换页面

### 创作台

![创作台](docs/native-workspace.png)

- 左侧素材库：缩略图、分类、点击插入 `@bg/@show/@bgm/@se`
- 中间剧本编辑器：等宽字体、自动保存；行号随编辑器滚动；默认不换行以保证行号严格对齐，可用顶部「自动换行」开关切换
- 顶部 5 步流程条：节点显示已完成/当前/待办，并实时显示素材数、行数、构建/预览/导出的完成状态，点节点可直接执行
- 表单输入框统一 36px 最小高度、文字垂直居中，聚焦时描边主色；多行输入保持顶部对齐
- 右侧项目设置 / 构建结果 / 语法速查
- **剧情地图** → 按幕展示场景卡片和选项/跳转连线，高亮当前场景，点卡片回到剧本对应行；支持缩放、适应窗口、拖动平移和悬停高亮相邻节点
- 右侧「结构诊断」：可达场景、死路、最长路线、结局；未连接 / 死路 / 长段落问题可直接点击跳到对应场景；「AI 检查结构」按当前结构给出 3 条修改建议（使用 AI 编剧页配置的接口）
- **剧情规划** → 事件 / 选项 / 结局 / 演出块可增删、拖动、连线；保存为 `plot-plan.json`，可生成 `plot-plan.adv` 草案（不改 `story.adv`）

![剧情地图](docs/native-story-map.png)

### 素材管理

![素材管理](docs/native-assets.png)

- 左侧缩略图列表：图片预览、音频图标、未引用/重复标记
- 搜索文件名/路径，按图片、音频、其他筛选
- 顶部统计：素材、图片、音频、已引用、未引用、缺失、重复组
- 右侧详情：图片/音频预览、类型、大小、引用状态
- 剧本引用：按 `@bg/@bgm/@se/@voice/@cg/@show/@cast` 上下文匹配，显示行号和原句
- 缺失资源来自编译器诊断；重复资源按文件大小 + SHA256 检测
- 支持复制相对路径、在资源管理器定位、音频试听

### 识图与场景解析

![识图](docs/native-vision.png)

- 选择图片或从项目图片素材载入
- **本地识图**：按尺寸、透明度、文件名判断背景 / 立绘 / CG，并自动复制到 `assets/<类型>/`
- **AI 解析**：使用 AI 编剧页配置的支持图片模型，读取画面中的角色、台词、特效、选项
- 解析结果用横向节点图显示：图片 → 识别类型 → 入库 → 时间轴/规划图
- **导入时间轴**：自动生成 `@bg`/`show`/`say` 事件，跳到演出页可视化调整
- **生成场景**：生成 `vision-scene.adv`（`@cast/@bg/@show`、台词、特效、选项结尾），可预览、复制或追加到 `story.adv`
- **生成规划图**：写入 `plot-plan.json` 并打开剧情规划窗口，生成一个带选项/结局的图形节点
- 没有配置视觉模型时，本地识图完全离线可用

### 剧情规划

![剧情规划](docs/native-plot-planner.png)

- 打开时自动从当前 `story.adv` 导入场景、分支和结局，形成可拖拽的块图
- 顶部可新增 **事件 / 选项 / 结局 / 演出** 块；选中块后可改类型、标题、说明
- 选中起点 → 点「连接」→ 点目标块：建立一条剧情路径；选项块可连多条
- 拖动块重新布局；删除块会同时清理指向它的连线
- 可开关 **20px 网格吸附**；点「整理」按依赖深度自动排布；支持 **Ctrl+Z / Ctrl+Y** 撤销重做
- 规划保存到 `projects/<项目>/plot-plan.json`
- 「生成草案」输出 `plot-plan.adv`，包含自动生成的 `#planN` 场景、`@choice`、`@jump`、`@ending`，不会覆盖 `story.adv`
- **构建** → 编译、复制素材、生成 `build-native/game.json`
- **预览** → 打开原生 WPF 播放窗口
- **从此处预览** → 从光标所在场景开始，带调试栏：场景下拉跳转、当前行/节点、变量监视与 `变量名=值` 即时编辑，F1 开关调试栏

![调试预览](docs/native-preview-debug.png)
- **导出** → 生成 `exports-native/<项目>/`，含 `ADVPlayer.exe`

### 演出时间轴

![演出时间轴](docs/native-performance.png)

- 顶部选场景 →「导入场景」：把 `@bg/@show/@hide/@move/@bgm/@se/@flash/@shake/@wait` 和台词/旁白自动转成事件，替换当前时间轴
- 七条轨道：背景 / 角色 / 特效 / 音频 / 台词 / 镜头 / 透明
- 工具条增加「+ 透明」：目标角色或 `world`、透明度 0–1、时长、缓动；导出 `@alpha <目标> <值> fade=... ease=...`
- 工具条增加「+ 镜头」：缩放、平移 X/Y、时长、缓动；导出 `@camera zoom=... x=... y=... dur=... ease=...`，运行时只变换背景/立绘/CG 世界层，不移动对话框和 HUD
- 台词事件在预览底部显示对话框，`{color}`、`{w}` 等标签会先剥离；生成时保留原始台词
- 角色 show/move 事件支持 `linear / easeIn / easeOut / easeInOut` 缓动：预览淡入/平滑移动，导出带 `ease=`，运行时按 QuadraticEase 播放
- 工具条添加背景、角色、隐藏、移动、音效、BGM、闪光、震动、等待
- 事件块可拖动改变发生时间；选中后在右侧改时间、时长、资源、角色、位置
- 右侧 16:9 实时预览：背景、立绘、闪光、震动；空格播放/暂停
- 「生成片段」输出 `projects/<项目>/performance.adv`，不会修改 `story.adv`

### 场景可视化

![场景可视化](docs/native-storyboard.png)

按 `@act` 分幕，每一幕是顶部的一个标签页：

- 场景卡片显示背景缩略图、立绘、前几句台词、分支目标、跳转、结局和行号
- 分支/跳转如果指向别的幕，会标注目标幕名
- 点击卡片跳到创作台对应行
- 顶部统计“2 幕 · 6 个场景 · 13 句台词 · 4 个分支 · 2 个结局”
- 剧本没有写 `@act` 时自动归到「全剧」一个标签页

### 外观插件

`native/themes/*.json` 与 `plugins/themes/*.json` 会被自动扫描，点“应用这套外观”即时换色、换圆角、换侧栏宽度。

内置：

- **Midnight Glass**：深空黑 + 紫光玻璃
- **Sakura Paper**：暖白纸感 + 樱粉
- **Neon Terminal**：青绿霓虹
- **Studio Compact**：196px 紧凑侧栏 + 小圆角
- **Cinema Wide**：272px 宽侧栏 + 18px 大圆角
- **Minimal Ink**：关闭光斑/毛玻璃/Hero 的极简组件包

主题插件格式：

```json
{
  "name": "My Theme",
  "author": "you",
  "description": "一句话说明",
  "radius": 14,
  "layout": { "sidebarWidth": 232, "sidebarCollapsed": 64 },
  "colors": {
    "bg": "#070A12",
    "surface": "#121830",
    "surfaceAlt": "#1A2240",
    "glass": "#14FFFFFF",
    "text": "#EEF1FF",
    "dim": "#8E9BC4",
    "brand": "#7C5CFF",
    "brand2": "#38BDF8",
    "ok": "#34D399",
    "warn": "#FBBF24",
    "bad": "#F87171",
    "border": "#26FFFFFF"
  }
}
```

颜色支持 `#RRGGBB` / `#AARRGGBB`。把文件丢进 `plugins/themes/`，在“外观插件”页点“刷新”。

### 插件市场式外观包

`plugins/packs/<id>/pack.json` 把主题、组件、布局打成一个独立包：

```json
{
  "name": "Aurora Forge",
  "author": "community",
  "version": "1.0.0",
  "theme": {
    "radius": 16,
    "layout": { "sidebarWidth": 244, "sidebarCollapsed": 66 },
    "components": { "spotlight": true, "glass": true, "hero": false },
    "colors": { "bg": "#06100F", "brand": "#4FE0B0" }
  }
}
```

把文件夹放进 `plugins/packs/` 后点刷新即可；内置示例 `plugins/packs/aurora/pack.json`。

### MCP 工具

![MCP 工具](docs/native-mcp.png)

原生 stdio JSON-RPC 客户端：

- 连接 `command + args` 启动的 MCP Server
- `initialize` → `tools/list` → `tools/call`
- 工具列表、参数 JSON、调用结果都在应用内
- **AI 自动任务**：给一个目标，模型自己决定调用哪些工具（最多 6 轮），显示每一步执行记录
- 默认配置连接 `native/mcp_demo.py`（echo / word_count / outline_helper）
- 服务配置直接在页面里编辑 JSON，保存到 `native/config.json`

### 舞台站位

![舞台站位](docs/native-stage.png)

- 顶部按幕切换标签页，左侧选择这一幕里的 `#标签` 场景
- 幕标签右侧的 **+** 新建幕：填幕名后自动写入 `@act` 和首个 `#场景`
- 右上 **+ 新建场景**：把新 `#标签` 追加到当前幕；**编辑剧本**直接跳到创作台并定位到当前幕
- 左侧 **重命名 / 上移 / 下移 / 删除** 管理当前幕；删除会二次确认
- 场景列表下方 **↑ / ↓ / 重命名场景 / 删除场景**：↑↓ 在同一幕内排序；改名会同步 `-> 标签` 和 `@jump` 引用；删除前会提示还有多少处引用
- 新建幕时自动接入：当前场景有选项时追加「前往新的一幕」选项；普通场景在末尾插入 `@jump`；结局或已有跳转的场景不提供自动接入
- 右上 **撤销**：恢复上一次结构修改或拖拽站位前的剧本（单级备份 `story.adv.bak`）
- 渲染背景 + 立绘；上一场的立绘会继承过来（和运行时一致）
- 直接拖动立绘调整位置，继承的立绘会写回它最初出现的那条 `@show`
- 松手自动写回 `pos=(x,y)`，并保存剧本
- 坐标为 1920×1080 设计画布坐标
- 没有场景时会显示空状态和「+ 新建场景」主按钮

![新建幕后自动出现第三幕](docs/native-stage-new-act.png)

### 帧动画时间轴

左侧选 `assets/chara/<角色>/<动作>/` 片段，右侧：

- 播放 / 暂停，FPS 可调
- 循环区间 `loopStart → loopEnd`
- 点击缩略图选帧，前移 / 后移 / 从序列移除
- 保存为 `clip.json`，播放器按它播放，而不是只按文件名排序

### 工具箱

从 FeHelper 的工具思路移植的原生面板：

- JSON 格式化 / 压缩
- Unix 秒 ↔ 日期互转
- HEX / RGB / HSL 颜色转换
- Base64 / URL 编码解码

全部本地处理，不经过浏览器或网络；窗口变窄/分屏时卡片自动改为单列，整页可滚动，输入框也不再裁字。

### 示例工程

仓库自带一个完整示例：

```text
projects/galdemo/
  story.adv      3 个场景、2 个分支、2 个结局
  assets/bg      school / room / night
  assets/chara   hina / hina_smile / yuma
  assets/bgm     daily / night
  assets/se      click
```

打开工作台 →「最近项目」里的「星灯下的约定」→ 创作台 → 构建 → 预览。

已经预先导出一份可直接玩的版本：

```text
exports-native/galdemo/ADVPlayer.exe
```

### 首次引导

第一次启动会显示 5 步新手引导：

- 工作台
- 创作台流程
- 场景 / 舞台 / 帧动画
- AI / MCP / Live2D
- 随时可跳过

之后按 `Ctrl+Shift+H` 可以重新打开。

### 工作台流程条

创作台顶部现在有可点击流程：

```text
1 导入 → 2 写台词 → 3 构建 → 4 预览 → 5 导出
```

### 工具箱

每个工具卡片都加了操作提示；帧动画页增加了「导入帧序列」按钮。

### AI 编剧

AI 页面调用任意 **OpenAI Chat Completions 兼容接口**：

- OpenAI：`https://api.openai.com/v1`
- DeepSeek：`https://api.deepseek.com/v1`
- Ollama：`http://127.0.0.1:11434/v1`（Key 留空）

填写梗概/角色/风格，生成后会写入 `story.adv` 并立即编译校验。API Key 保存在 `native/config.json`。

---

## 4. 剧本格式

`.adv` 纯文本，UTF-8。

```text
@title 房间里的第一句话
@size 1920 1080
@cast 凛 rin scale=0.95

@act 第一幕 · 放学后
#start
@bg room fade=0.8
@bgm room loop vol=0.45 fade=1.2
：午后的光从窗帘缝里漏进来。
@show 凛 pos=center fade=0.6
凛：{color=#FFCF87}你终于醒了。{/color}{w=0.4}要再睡一会儿吗？
凛：{ruby=ほしあかり}星灯{/ruby}还亮着，像在等你。
@choice
- 「我在呢。」 -> warm
- 「你是谁？」 -> cold
- 「推开天台的门」 -> warm if 好感 >= 3 lock="好感不足"
- 「（似曾相识）」 -> warm if ng_plus
@end

#warm
@se click
凛：{b}……那就好。{/b}{i}欢迎回来。{/i}
@jump ending

@act 第二幕 · 之后
#ending
@bg night fade=0.8
凛：晚安。{p}明天见。
@ending 星灯下的约定
```

支持：

- `@act 第一幕 · 放学后` 分幕；场景可视化 / 舞台按幕分标签页
- **对白内联标签**（类似 Ren'Py text tags）：
  - `{b}粗体{/b}`、`{i}斜体{/i}`、`{color=#FFCF87}颜色{/color}`、`{size=32}字号{/size}`
  - `{ruby=ほしあかり}星灯{/ruby}` 注音，读音显示在汉字上方
  - `{speed=40}每秒 40 字{/speed}`（不写则用设置里的文字速度）
  - `{w=0.6}` 停留 0.6 秒；`{p}` 等待点击
  - 未知标签按普通文字显示，不会吞掉整句
- **条件选项**：`- 「选项」 -> 标签 if 变量 >= 1`
  - 条件为假时该选项不显示；支持 `== != > < >= <=`，只写变量名表示判断真假
  - 加 `lock="提示"` 后条件为假时改为灰色锁定显示，并显示提示；适合“好感不足”这类目标
  - 条件变量和 `@if` 共用同一套运行时变量
- `@bg` / `@show` / `@hide` / `@move`
- **全屏 CG**：`@cg cg/星空.png fade=0.8` 显示，`@cgoff fade=0.5` 收起；CG 覆盖背景/立绘，并自动解锁到鉴赏的 CG 分类
- `@bgm` / `@se` / `@stopbgm`
- `@wait` / `@click` / `@video`
- `@set 变量 = 值`、`+=`、`-=`
- `@if` / `@elif` / `@else` / `@end`（`== != > < >= <=`）
- `@jump`、`@choice`、`@ending 结局名`；结局名称会记入成就页的「结局 X / Y」，不写名称时用当前 `#标签`
- `@flash 0.3`、`@shake 0.4 18`、`@fade 0.6` 转场特效
- `@voice 音频路径` 放在对白前，逐句语音
- 帧动画：`@show 凛 anim=idle fps=12`，读取 `assets/chara/rin/idle/frame_*.png`
- 对白 `角色：台词`，旁白 `：文本`
- 表情差分：`@show 凛 微笑` → `凛_微笑` / `凛/微笑` / `凛-微笑`

编译器在 `native/AdvCore/Compiler.cs`，`@act` 不产生运行时节点，只用于分幕；错误带行号。
文本标签由 `native/AdvCore/TextTags.cs` 解析，未知标签不会报错。

---

## 5. 原生播放器

![原生播放器](docs/native-player.png)

`ADVPlayer.exe` 是一个独立 WPF 程序：

- 1920×1080 设计画布，`Viewbox` 等比缩放
- 背景交叉淡入、立绘淡入/移动、逐字对白、选项按钮
- 标题界面：**开始游戏 / 继续游戏 / 章节选择 / 鉴赏 / 成就 / 路线 / 设置**
- 右上角 HUD：**回退 / 记录 / 存档 / 读档 / 跳过 / 自动 / 设置**
- **回退**：HUD「回退」、`PageUp` 或鼠标滚轮向上，回到上一句并恢复背景、立绘、BGM、变量；在选项界面回退会重播上一句，可以重新选择；最多保留 80 步，读档/开新游戏会清空
- **章节选择**：按 `@act` 分幕，可以从任意一幕开头开始；进入新的一幕会显示幕间标题卡
- **阅读设置**：文字速度、文字大小、对话框不透明度、自动速度、主/BGM/音效/语音音量、跳过未读、等语音播完再自动推进、自动隐藏 HUD、成就提示音、对话框样式（底部/居中/半透明），保存到 `saves/settings.json`
- **沉浸模式**：HUD 3 秒无操作自动淡出，移动鼠标或按 `H` 恢复；`H` 也可以手动隐藏/显示 HUD，隐藏时鼠标指针一并隐藏
- **跳过**：参考 Ren'Py 的 `skip_unseen=False`，默认只跳过读过的文本，遇到未读自动停下；按住 Ctrl 可临时快进；遇到选项会停
- **自动播放**：延迟按台词长度缩放，可在设置里整体加减速
- **记录**：最近 120 行，带 `@voice` 的台词可以点「▶ 语音」重播
- **条件选项**：条件不满足时默认隐藏；加 `lock="提示"` 则灰色锁定并给出原因，全部锁定时有「继续」兜底
- **注音**：`{ruby=ほしあかり}星灯{/ruby}` 把读音放在汉字上方
- **名字颜色**：日向/悠真/凛有固定色，其他角色按名字稳定取色，读档/回退后保持一致
- 已读记录写入 `saves/read.json`，换存档也共享
- 存档支持 **3 个槽位**，写入 `saves/save{1..3}.json`（含节点、变量、背景、立绘、BGM、历史与语音）
- **自动存档**：进入选项时、每 8 句台词写一次 `saves/autosave.json`，不覆盖手动槽位；读档面板第一项就是自动存档，标题「继续游戏」会在自动存档和 3 个槽位里选时间最新的
- **快速存档**：`F5` 快速保存、`F9` 快速读取，写入 `saves/quick.json` + `quick.png`；存档面板有「快速存档（F5）」卡片，读档面板有「快速存档（F9）」卡片；标题「继续」也会把快速存档一起比较
- 存档/读档界面显示 **缩略图 + 最后一句台词**，缩略图写入 `saves/save{1..3}.png` / `autosave.png`
- 标题界面 **鉴赏**：背景/立绘/CG 解锁持久化在 `saves/gallery.json`，支持「全部 / 背景 / 角色 / CG」分类和已解锁计数；未解锁显示占位卡，解锁后点开大图，大图可用 `‹ ›` 或 `← →` 翻页，点「全屏」进入无面板的全屏查看
- **事件 CG**：`@cg` 全屏显示并记录解锁，`@cgoff` 收起后恢复背景/立绘；存档、自动存档、回退都会保留当前 CG
- **成就与收集**：统计已读台词、鉴赏/CG 收集、通关次数、结局收集（`@ending 名称`）和 11 个成就（初读、抉择、章节旅人、鉴赏入门、全收集、第一次通关、多结局、全结局、轮回、手快的读者、回到过去），解锁时右上角弹出徽章（图标 + 名称 + 描述 + 剩余时间进度条 + 可选提示音），写入 `saves/stats.json`
- **分支路线**：按幕展示所有 `#标签` 场景，标出已到达/未到达、选项及目标、是否选过、跳转和结局收集状态；点击已到达的场景会先弹确认，再以新状态从该标签开始
- END 界面 **进入二周目**：`ng_plus` 变量置为 true，剧本可写 `@if ng_plus`
- 逐句语音：`@voice <音频>` 放在对白前，下一句台词自动播放
- 二周目继承：每次 `@set` 会写入 `saves/ng_flags.json`，进入二周目时自动合并；`ng_plus` 变量置为 true
- 读档恢复场景后从当前节点继续
- BGM/音效通过 `MediaPlayer`（WAV/MP3 稳定；OGG 取决于系统解码器）
- 标题画面、END 画面、Esc 退出、F11 切换窗口

阅读设置与章节选择：

![阅读设置](docs/native-player-settings.png)

![章节选择](docs/native-player-chapters.png)

对白内联标签（颜色 / 粗体 / 斜体 / 字号 / 停顿）：

![内联文本标签](docs/native-player-tags.png)

条件不足时灰色锁定，条件满足才可点：

![锁定选项](docs/native-player-locked.png)

注音（ruby）：

![注音](docs/native-player-ruby.png)

存档界面（缩略图 + 最后一句）：

![存档缩略图](docs/native-player-saves.png)

快速存档（F5 / F9）：

![快速存档](docs/native-player-quick.png)

对话框样式（设置里即时切换，选择会写进 `settings.json`）：

![居中对话框](docs/native-player-theme-center.png)

![半透明对话框](docs/native-player-theme-glass.png)

文字大小 / 对话框不透明度：

![文字大小与不透明度](docs/native-player-textsize.png)

角色名字色（日向金色、悠真蓝色）：

![角色名字色](docs/native-player-namecolor.png)

沉浸模式（HUD 自动淡出，移动鼠标或按 H 恢复）：

![沉浸模式](docs/native-player-immersive.png)

CG 鉴赏（全部/背景/角色/CG 分类，未解锁占位，已解锁可点开大图）：

![CG 鉴赏](docs/native-player-gallery.png)

![CG 鉴赏大图](docs/native-player-gallery-preview.png)

全屏查看（‹ › 或 ←/→ 切换）：

![CG 全屏](docs/native-player-gallery-full.png)

全屏事件 CG（`@cg` / `@cgoff`）：

![事件 CG](docs/native-player-cg.png)

![CG 分类](docs/native-player-gallery-cg.png)

成就与收集：

![成就与收集](docs/native-player-achievements.png)

成就解锁徽章（右上角弹出，排队显示）：

![成就解锁徽章](docs/native-player-achievement-popup.png)

分支路线（按幕列出场景、选择、跳转和结局）：

![分支路线](docs/native-player-route.png)

路线跳转确认：

![路线跳转确认](docs/native-player-route-confirm.png)

### Live2D 播放器模式

如果导出目录下有：

```text
live2d\Demo.exe
live2d\Resources\
live2d\FrameworkShaders\
live2d\SampleShaders\
```

`ADVPlayer.exe` 会自动进入 Live2D 双窗口模式：

- `Demo.exe` 全屏渲染人物，不可点击、不抢焦点
- `ADVPlayer` 的 WPF 透明窗口读取 `game.json`
- 支持 `say / choice / jump / if / set / pause / end`
- 点击「下一句」推进剧情；选项以按钮呈现
- 记录 / 存档 / 读档（`saves/live2d.json`）
- Esc 关闭并终止渲染器
- `ADVPlayer.exe --normal` 可强制跳过 Live2D，使用普通播放器

> Live2D 双窗口模式用的是独立精简播放器；文字速度/跳过/章节选择这些阅读设置只在
> 普通播放器里生效。当前它是本地开发/测试路径，导出正式游戏建议先走普通播放器。

注意：这是**本地开发/测试路径**。public 仓库不包含 SDK、Core 或 Haru，发布版必须使用有授权的 `.moc3` 和合法渲染器。

导出目录：

```
exports-native\demo\
  game.json
  assets\
  ADVPlayer.exe
  AdvCore.dll / AdvRuntime.dll / .deps.json / .runtimeconfig.json
  启动游戏.bat
```

> 播放器是**框架依赖**发布，需要 .NET 8 Desktop Runtime；没有运行时的机器请安装，或自行用 `dotnet publish --self-contained` 重新打包。

---

## 5.5 Spine / Live2D 与帧动画

### Live2D 原生预览（本地开发）

![Live2D 页面内预览](docs/native-live2d.png)

侧边栏 **Live2D** 页把 Cubism 渲染器真正叠进 WPF 页面：

- 渲染器在**屏幕外**（-32000,-32000）创建 800×800 的 D3D11 窗口，不显示到桌面
- 每帧把 BGRA 画面写进共享内存，Studio 用 `WriteableBitmap` 直接画在舞台里
- 不再用 owned window / `SetParent` 覆盖，所以滚动、裁剪、主题、DPI 都正常
- 模型切换（`LIVE2D_MODEL`）、随机表情 / 动作（`WM_APP+100/101`）、透明背景、清晰度 640/800/960
- **全屏舞台**复用同一份帧：读取 `build-native/game.json` 的 `say` 节点做对白 + 点击推进，
  不是第二个渲染进程

![Live2D 全屏舞台](docs/native-live2d-stage.png)

共享帧协议（16 字节头，BGRA 预乘 alpha）：

```text
offset 0:  int32  width
offset 4:  int32  height
offset 8:  uint32 seq        // 写完像素后自增，读取方可据此丢弃撕裂帧
offset 12: uint32 flags      // 1 = BGRA premultiplied
offset 16: 像素，stride = width * 4
```

渲染器环境变量（由 Studio 自动设置，也可手动运行 `Demo.exe` 测试）：

| 变量 | 说明 |
| --- | --- |
| `ADV_SHARED_FRAME=1` | 打开共享帧输出，窗口移到屏幕外 |
| `ADV_SHARED_NAME` | 共享内存名（Studio 每次启动传一个 GUID） |
| `ADV_L2D_SIZE=800x800` | 渲染分辨率 |
| `ADV_L2D_BG=transparent` | 透明背景（默认）；`scene` 使用 SDK 的教室背景 |
| `ADV_L2D_FPS=30` | 写共享帧的目标帧率 |
| `ADV_L2D_DRIVER=hardware` | 默认 WARP；有 GPU 时可切换硬件 |

性能：无 GPU 的虚拟机走 WARP，800×800 约 10–20 fps，这是软件光栅化的上限；
页面右上角显示实时 fps，卡顿时把清晰度降到 640。首次启动需要编译 shader，约 10–20 秒。
构建与补丁细节见 [Live2D Native 构建说明.md](docs/Live2D%20Native%20构建说明.md)。
SDK / Haru / `third_party` 已加入 `.gitignore`，不会进入 public 仓库。

### PNG 帧序列

当前原生运行时直接支持 **PNG 帧序列**：

```text
@show 凛 anim=idle fps=12
```

读取 `assets/chara/rin/idle/frame_000.png`、`frame_001.png`…，适合把 Q 版立绘、呼吸、眨眼、表情微动作预渲染成帧。

- **agent-sprite-forge**：用 `native/import-frames.ps1 -Project demo -Name rin -Clip idle -Source <导出目录>` 导入帧序列
- **Spine**：仓库里的 `spine-runtimes-4.3` 需要 Spine 许可证，且 WPF 需要自写渲染器；当前建议用 Spine 编辑器导出 PNG 序列后走帧动画
- **Live2D**：Studio 内已支持原生预览（见上一节）；**导出的游戏**目前仍走 PNG 帧序列
- **UI-FeHelper**：它是浏览器扩展工具箱，不是 WPF 组件库；没有直接嵌入，只参考了它的工具化思路

## 6. 构建源码

```powershell
$env:DOTNET_CLI_HOME="$pwd\.dotnet"
$env:NUGET_PACKAGES="$pwd\.nuget"

dotnet build native\AdvCore\AdvCore.csproj -c Release
dotnet build native\AdvRuntime\AdvRuntime.csproj -c Release
dotnet publish native\AdvStudio\AdvStudio.csproj -c Release --no-self-contained -o native\dist\AdvStudio
dotnet publish native\AdvPlayer\AdvPlayer.csproj -c Release --no-self-contained -o native\dist\AdvPlayer
```

把 `native\dist\AdvStudio\*` 复制到根目录即得到 `ADVStudio.exe`。
`native\dist\AdvPlayer` 是导出时复制的播放器。

**注意**：`AdvStudio` / `AdvPlayer` 通过 `HintPath` 引用 `AdvCore.dll` / `AdvRuntime.dll`，构建前先编译这两个库。

---

## 7. 设计取舍

- **为什么 WPF**：Windows 原生、无浏览器内核、自带 2D 渲染与音频；改 UI 不需要前端构建链。
- **为什么不用 WinUI/WebView**：WinUI 需要 NuGet/Windows App SDK（当前网络受限）；WebView 又会回到浏览器内核。
- **为什么玻璃是“伪玻璃”**：WPF 没有 `backdrop-filter`；用半透明表面 + 背景光斑 + 外发光模拟，性能更好。
- **为什么播放器不是单文件**：导出的 `ADVPlayer.exe` 仍框架依赖，体积小；Studio 侧提供 `ADVStudio-Setup.exe` 自解压单文件。

---

## 8. 当前状态 / 路线图

已完成：

- [x] 原生 Studio 壳（侧栏折叠、光斑卡、主题插件、骨架加载）
- [x] 项目/素材/剧本读写
- [x] C# 剧本编译器（标签、选项、变量、条件）
- [x] 原生预览 + 原生 `ADVPlayer.exe` + 从光标场景开始调试预览
- [x] **素材管理**（缩略图/搜索/筛选/引用位置/缺失/重复/试听）
- [x] **识图与场景解析**（本地分类入库、AI 视觉解析、自动导入时间轴/剧情规划、流程节点图、生成 vision-scene.adv）
- [x] 导出完整原生游戏目录
- [x] AI 编剧（OpenAI 兼容）
- [x] 3 套内置外观插件
- [x] **场景可视化**（按标签提取背景/立绘/分支，点击跳转）
- [x] **剧本分幕**（`@act`，场景/舞台按幕标签页，继承立绘）
- [x] **创作台 5 步流程条**（实时素材/行数/构建/预览/导出状态）
- [x] **剧情地图**（幕/场景/选项/跳转/结局，缩放/平移/悬停高亮，结构分析，点击跳回剧本）
- [x] **剧情规划**（事件/选项/结局/演出块，增删拖动连线，网格吸附/自动整理/撤销重做，plot-plan.json，生成 .adv 草案）
- [x] **演出时间轴**（背景/角色/特效/音频/台词/镜头/透明七轨，拖拽调时间，缓动导出，从场景导入，实时预览，生成 performance.adv）
- [x] **工具箱响应式布局**（分屏单列 + 滚动，输入框自动高度不再裁字）
- [x] **MCP stdio 客户端 + 工具调用面板**
- [x] **播放器存档/读档/记录/自动**
- [x] **阅读设置 / 跳过已读 / 自动变速 / 章节选择 / 幕间标题卡**
- [x] **对白内联标签（颜色/粗体/斜体/字号/停顿）与条件选项**
- [x] **注音 ruby 与灰色锁定选项（含原因提示）**
- [x] **回退（恢复场景/变量/立绘/BGM，可重新选择）**
- [x] **存档缩略图与最后一句预览 / 语音播完再自动推进**
- [x] **自动存档（选项与每 8 句）/ 标题继续取最新存档**
- [x] **快速存档 F5 / 快速读档 F9 / 保存提示 toast**
- [x] **对话框样式：底部横幅 / 居中 / 半透明**
- [x] **文字大小与对话框不透明度 / 角色名字色**
- [x] **沉浸模式：HUD 自动隐藏 / H 键切换**
- [x] **素材拖拽导入**（图片默认归到背景）
- [x] **舞台站位拖拽 + 幕/场景管理 + 新建幕自动接入 + 撤销**（写入 `@act` / `#标签`，可跳转编辑剧本）
- [x] **多存档槽（3 个）**
- [x] **主题布局插件**（侧栏宽度 / 折叠宽度 / 圆角）
- [x] **主题组件包**（Minimal Ink：关闭光斑/毛玻璃/Hero）
- [x] **MCP agent 循环**（AI 自动决定调用哪个工具，最多 6 轮）
- [x] **CG 鉴赏（解锁持久化 + 分类 + 大图翻页） / 二周目 / 逐句语音**
- [x] **全屏事件 CG（@cg / @cgoff）与 CG 解锁**
- [x] **成就与收集统计（11 个成就 + 结局收集 + 徽章弹窗 / 进度条 / 提示音）**
- [x] **分支路线图（场景 / 选择 / 跳转 / 结局状态 / 点击确认跳转）**
- [x] **免安装便携版**（自带 .NET 运行时）
- [x] **单文件自解压 exe**（`ADVStudio-Setup.exe`）
- [x] **帧动画时间轴编辑器**（`clip.json`）
- [x] **原生工具箱**（JSON / 时间戳 / 颜色 / 编码）
- [x] **Live2D 原生预览页**（本地 Cubism D3D11 + 共享内存帧）
- [x] **Live2D 页面内舞台**（透明背景、模型切换、表情/动作、清晰度切换）
- [x] **Live2D 全屏对白舞台**（复用共享帧 + `game.json` 台词）
- [x] **PNG 帧动画**（`@show anim=`，支持 Sprite Forge / Spine 预渲染序列）
- [x] **转场特效**（flash / shake / fade）
- [x] **二周目数值继承**（`saves/ng_flags.json`）
- [x] **插件市场式外观包**（`plugins/packs/*/pack.json`）

下一阶段：

- [ ] Spine 原生运行时（需要 Spine 许可证）
- [ ] Live2D 进入导出的 `ADVPlayer`（而不只是 Studio 预览）
- [ ] 纯 .NET 单文件（联网运行 `native/build-selfcontained.ps1`）
- [ ] 帧动画曲线 / 事件轨道

---

## 9. 目录

```
GALGAME\
  native\                    源码
  projects\galdemo\          示例工程
  docs\                      截图、技术说明、发布清单
  plugins\themes\            用户外观插件
  legacy_web\                旧版 Web/Edge 实现（存档）
  legacy_vne\                更早的 VoidNovelEngine 方案（存档）
```

> GitHub 源码仓库不包含根目录 `ADVStudio.exe`、`native/dist/`、`exports-native/`；这些是本机构建产物，请从 Release 下载或按第 2 节构建。

## 10. 文档

- [GitHub 发布清单](docs/GITHUB_PUBLISH.md)
- [30 分钟做出第一部 ADV](docs/30分钟做出第一部ADV.md)
- [ADV Studio 技术说明](docs/ADVStudio%20技术说明.md)

许可证：MIT。
