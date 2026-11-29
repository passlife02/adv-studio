# ADV Studio Native 技术说明

## 1. 技术栈

| 层 | 技术 | 说明 |
| --- | --- | --- |
| UI | WPF / XAML + 代码构建 | 原生窗口，无 WebView、无浏览器 |
| 图形 | WPF `Image` + `Viewbox` | 1920×1080 设计画布等比缩放 |
| 动画 | `DoubleAnimation` / `Storyboard` | 淡入、移动、侧栏折叠 |
| 音频 | `MediaPlayer` | WAV/MP3；OGG 依赖系统解码器 |
| 数据 | `System.Text.Json` | `game.json` |
| 目标 | `net8.0-windows` | 需要 .NET 8 Desktop Runtime |

解决方案分为四个项目：

```
native/AdvCore      类库：模型、编译器、项目/素材/构建/导出
native/AdvRuntime   类库：PlayerControl（WPF 渲染器）
native/AdvStudio    WinExe：Studio 主程序
native/AdvPlayer    WinExe：导出播放器
```

## 2. 项目与构建

`ProjectStore`：

- 根目录：从 `AppContext.BaseDirectory` 向上找到同时包含 `projects/` 与 `native/` 的目录。
- 工程：`projects/<slug>/project.json` + `story.adv` + `assets/<kind>/`。
- 构建：`Compiler` 编译 `story.adv`，输出 `build-native/game.json`，并把用到的素材复制到 `build-native/assets/`。
- 导出：复制 `build-native` 到 `exports-native/<slug>/`，再复制 `native/dist/AdvPlayer/` 下的播放器文件。

`project.json`：

```json
{ "title": "房间里的第一句话", "width": 1920, "height": 1080, "updated": 1795778666 }
```

## 2.1 输入框与编辑器

- `InputBox` 统一 `MinHeight=36`、上下对称 padding、`VerticalContentAlignment=Center`，并设置品牌色选区、hover 边框和 `IsKeyboardFocusWithin` 主色描边。
- 自定义 TextBox 模板里的 `PART_ContentHost` 对单行输入设 `VerticalAlignment=Center`（`AcceptsReturn=False` 触发器）；多行输入保持 Stretch/Top，避免整段文字被垂直居中。
- 固定高度的单行输入（弹窗输入 46px、命令面板搜索 52px）使用 `Padding=...,0,...`，避免字体行高加 padding 超出可用高度导致文字被裁切。
- 剧本编辑器默认 `TextWrapping=NoWrap` 并启用水平滚动，保证行号与代码逐行对齐；顶部「自动换行」开关可切回换行模式。

## 3. 编译器

`native/AdvCore/Compiler.cs` 是 Python 版编译器的 C# 移植，输出：

```json
{
  "meta": { "title": "...", "width": 1920, "height": 1080 },
  "labels": { "start": 0, "warm": 12 },
  "nodes": [
    { "t": "bg", "src": "bg/room.png", "fade": 0.8 },
    { "t": "say", "who": "凛", "text": "你终于醒了。" },
    { "t": "choice", "options": [{ "text": "陪她", "target": 10 }] },
    { "t": "set", "var": "affection", "op": "+=", "value": 2 },
    { "t": "if", "cond": { "var": "affection", "op": ">=", "value": 2 }, "target": 20 },
    { "t": "end" }
  ],
  "cast": { "凛": "rin" }
}
```

关键点：

- 标签在解析时记录 `nodes.Count`，跳转/选项目标延后解析成索引。
- `@if` 生成 `if` 节点，`@else` 生成无条件的 `jump`，`@end` 回填目标；`Target = -1` 表示未设置。
- `@set` 的 `Value` 在内存中可能是 `int/bool/string`，JSON 往返后是 `JsonElement`，渲染器统一用 `Unwrap` 处理。
- 素材按 **stem** 匹配，先看完整相对路径，再看 `角色_表情` 变体。

## 4. 原生渲染器

`native/AdvRuntime/PlayerControl.xaml(.cs)`：

- 根 `Viewbox` 包住 1920×1080 的 `Grid`，窗口变化时自动等比缩放。
- `BgLayer` 两个 `Image` 交叉淡入；`SpriteLayer` 存放立绘。
- `DialogBox` 是半透明 `Border`，`TextBlock` 逐字输出（`DispatcherTimer`，24ms/字）。
- 状态机：`RunAsync` 顺序执行节点，`say/choice/pause` 用 `TaskCompletionSource` 等待点击。
- 立绘位置：`(x,y)` 或 `left/center/right`，`y = 1080 - h*scale + 2%`。
- BGM：`MediaPlayer` + `MediaEnded` 循环；音效每次新建 `MediaPlayer` 并保存引用防 GC。
- **阅读设置**：`PlayerSettings` 持久化到 `saves/settings.json`，含文字速度、自动速度、主/BGM/音效/语音音量、`SkipUnread`、`WaitVoice`。
- **语音等待**：台词带 `@voice` 时，自动播放会停在当前句，等 `MediaPlayer.MediaEnded` 后再按句长延迟推进；`WaitVoice` 关闭则只看文字速度。
- **对话框主题**：`PlayerSettings.TextTheme` 取 `bottom / center / glass`，`ApplyTextTheme()` 修改 `DialogBox` 的对齐、宽度、间距、背景、圆角、阴影和 `DialogText` 的文字阴影；设置面板三个按钮即时切换并写回 `settings.json`。
- **字号/不透明度**：`TextFontSize`（22–44）和 `TextOpacity`（0.6–1.0）在 `ApplyTextTheme()` 里设置 `DialogText.FontSize/LineHeight`、`NameText.FontSize`，并用 `BoxBrush` 按设置缩放对话框背景的 alpha，文字本身保持不透明。
- **名字颜色**：`NameColors` 固定日向/悠真/凛，其他角色用名字哈希映射到 8 色 palette；`SayAsync` 设置 `NameText.Foreground`，回退/读档重播时保持同一色。
- **沉浸模式**：`AutoHideHud` 开启时，`RunAsync` 启动后 `ResetHudIdle()` 起一个 3 秒计时器，无鼠标移动就 `HideHud()` 淡出 HUD 和幕标签；`MouseMove` 或 `H` 调用 `ShowHud()` 恢复。设置/记录面板打开时计时器不隐藏，关闭面板后重新计时；隐藏时同时把鼠标指针设为 None。
- **CG 鉴赏解锁**：`SetBackground`、`ShowSpriteAsync`、`ApplyState` 都会调用 `UnlockImage`，把背景/立绘/CG 源写入 `saves/gallery.json`；`GalleryButton_Click` 以 `bg/show/cg` 节点源为准，提供「全部 / 背景 / 角色 / CG」筛选和已解锁计数，未解锁显示占位卡；大图 900×506，支持 `‹ ›` 按钮和 `← →` 在“当前筛选下已解锁”的图片间循环切换；点「全屏」打开 `GalleryFull` 覆盖层（纯黑背景、左右按钮、`Esc`/点空白关闭），关闭时把当前图片同步回面板预览。解锁只增不减，跨存档、跨周目保留。
- **跳过**：`saves/read.json` 记录已读节点；默认只跳已读（参考 Ren'Py `skip_unseen=False`），遇到未读/选项停止；按住 Ctrl 可临时快进。
- **自动**：延迟 = `(1.1 + 字数 × 0.035) × AutoSpeed`，文字完成后触发。
- **章节**：编译器把 `@act` 写进 `game.json` 的 `meta.acts`（`name / node / line`）。标题界面列出章节；点某章从 `node` 重新开始；运行中跨过 `node` 时显示幕间标题卡，并在左上角显示当前幕。
- **记录**：`_history` 与 `_historyVoices` 平行保存，记录面板里带语音的行可以重播。

## 5. Studio UI

`MainWindow` 是自绘标题栏 + 侧栏 + `ContentControl` 页面宿主：

- 侧栏 232px ↔ 64px，`DoubleAnimation(320ms, CubicEase)`，文字 `MaxWidth/Opacity` 动画。
- 页面用 C# 构建（`Pages/*.cs`），共享 `Ui` 工具：卡片、按钮、图标、光斑卡。
- **SpotlightCard**：`MouseMove` 时重建 `RadialGradientBrush`，中心跟随指针；`MouseEnter` 抬升 3px、边框提亮。
- 主题：`ThemeManager` 把 JSON 色值写入 `Application.Resources` 的 `DynamicResource`，窗口/卡片/按钮即时更新。
- 骨架加载：工作台启动显示 3 个脉冲占位块，420ms 后淡出、内容淡入。

## 6. 外观插件

目录：`native/themes/*.json`、`plugins/themes/*.json`。

加载后显示为卡片，应用时：

```
ThemeManager.Apply(theme)
  → Application.Resources["BgBrush"] = ...
  → Application.Resources["Radius"] = new CornerRadius(radius)
  → MainWindow.RefreshThemeVisuals() 应用 layout.sidebarWidth
```

主题可以带布局：

```json
"layout": { "sidebarWidth": 196, "sidebarCollapsed": 58 }
```

所有 XAML/代码控件使用 `{DynamicResource ...}` 或 `Ui.Brush(key)`，所以切换无需重启；侧栏宽度由 `MainWindow` 在应用主题时更新。

## 7. 发布

```powershell
dotnet publish native\AdvStudio\AdvStudio.csproj -c Release --no-self-contained -o native\dist\AdvStudio
dotnet publish native\AdvPlayer\AdvPlayer.csproj -c Release --no-self-contained -o native\dist\AdvPlayer
```

注意：`AdvStudio` / `AdvPlayer` 直接引用 `AdvCore.dll` / `AdvRuntime.dll`（`HintPath`），因为当前环境 NuGet 不可用、项目引用 restore 会失败。构建前先：

```powershell
dotnet build native\AdvCore\AdvCore.csproj -c Release
dotnet build native\AdvRuntime\AdvRuntime.csproj -c Release
```

发布产物是框架依赖的，需要 .NET 8 Desktop Runtime。

### 免安装便携版

`native/dist/ADVStudio-Portable` 自带 `shared/Microsoft.NETCore.App`、`shared/Microsoft.WindowsDesktop.App`、`host/fxr`，用 bat 设置 `DOTNET_ROOT` 后启动，不需要安装 .NET。

`ADVStudio-Setup.exe` 用 `csc`（.NET Framework）把 `ADVStudio-Portable.zip` 作为嵌入资源，启动时解压到 `%LOCALAPPDATA%\ADVStudio`，再带 `DOTNET_ROOT` 启动 `ADVStudio.exe`；这是当前可用的单文件分发方式。

纯 .NET self-contained 单文件需要 NuGet runtime pack；联网后运行 `native/build-selfcontained.ps1`。

## 8. 已知限制

- 播放器已支持存档/读档/记录/自动；暂无选项回看、CG 鉴赏。
- 音频 OGG 在部分 Windows 上无法用 `MediaPlayer` 解码；建议 WAV/MP3。
- DPI 缩放：应用声明了 `dpiAware=true/pm`，高分屏下按 125% 缩放，截图工具需 DPI-aware 才能完整捕获。
- MCP 已支持手动连接与工具调用；AI 自动编排工具（agent loop）尚未接入。
- 主题只覆盖颜色/圆角，不改变布局。

## 8.1 MCP 客户端

`McpClient.cs`：

- `ProcessStartInfo` 启动 `command + args`，重定向 stdin/stdout。
- 每行一个 JSON-RPC 消息；后台线程解析，`ConcurrentDictionary<int, TaskCompletionSource>` 匹配 id。
- `initialize` → `notifications/initialized` → `tools/list` → `tools/call`。
- 工具结果取 `content[]` 里的 `text` 拼接。
- 页面把服务配置保存到 `native/config.json`。
- **Agent 循环**：`AiClient.ChatWithToolsAsync` 把 MCP 工具转成 OpenAI `tools`，模型返回 `tool_calls` 后逐个调用并把结果作为 `role:tool` 回填，最多 6 轮；每一步执行记录显示在页面。

## 8.2 存读档与记录

`PlayerControl` 增加：

- `SaveState { Ip, Flags, Bg, Sprites, Bgm, History, HistoryVoices }`
- 存档：`saves/save{slot}.json`（3 个槽位），记录当前节点索引、变量、背景、立绘位置/尺寸、BGM、历史与语音。
- 存档缩略图：保存时把当前 WPF 画面（隐藏 HUD/面板）渲染成 `saves/save{slot}.png`；读档面板用 `BitmapImage` 加载，并显示最后一句历史。缩略图是可选文件，缺失时只显示占位框。
- 自动存档：`saves/autosave.json` + `autosave.png`，不占用 3 个手动槽位。触发点是进入选项节点（`ChoiceAsync` 开头）和每 8 句台词；标题「继续游戏」比较自动存档与手动槽位的修改时间，打开读档面板时自动存档作为第一张卡片，只能读不能写。
- 快速存档：`saves/quick.json` + `quick.png`，`F5` / `F9` 或存档/读档面板里的「快速存档」卡片；成功时顶部显示 1.3 秒 toast。标题「继续游戏」把自动存档、快速存档和 3 个手动槽一起比较时间。
- 读档：清场 → 重建背景/立绘/BGM → 从保存的节点继续。
- 记录 / 自动 / CG 鉴赏 / 二周目：`PanelOverlay` + `ng_plus` 变量。
- 逐句语音：编译器输出 `{t:"voice",src}`，播放器在下一句 `say` 前用 `MediaPlayer` 播放。
- 记录：`PanelOverlay` 中滚动展示最近 120 条。
- 自动：`DispatcherTimer` 在文字完成后 1.4s 推进。

## 8.3 场景可视化

`native/AdvCore/ScriptStructure.cs` 是场景/舞台共用的只读解析器：

- `@act 第一幕 · 放学后` 开始新的一幕；`#label` 开始一个场景。
- `@bg` / `@show` / `@hide` / `@move` 维护“当前舞台状态”，新场景会继承上一场的背景和立绘（`SceneShow.Inherited`）。
- 逐场景收集：台词数与前 3 句预览、`- 选项 -> 标签`、`@jump`、`@ending`、`@bgm`、`@cast` 映射。

`StoryboardPage`：

- 顶部按幕生成标签页（没有 `@act` 的旧剧本归到一个「全剧」页）。
- 卡片显示背景缩略图、立绘、台词预览、分支/跳转（跨幕时标注目标幕名）、结局与行号。
- 点击卡片触发 `AppState.RequestJump(line)`，创作台把光标移动到对应行。
- 页面在 `Loaded` 时重新解析，切回本页就能看到最新剧本。

## 8.4 舞台站位

`StagePage` 复用 `ScriptStructure`：

- 顶部幕标签 + 左侧当前幕的场景列表，右侧 1920×1080 `Canvas` 放进 `Viewbox`。
- 渲染时包含继承立绘，标签会标「继承」；位置规则与播放器一致（`(x,y)` 或 `left/center/right`）。
- 拖动任意立绘（含继承）松手后，把该立绘**首次出现**的 `@show` 行改写 `pos=(x,y)` 并保存剧本。
- 坐标是设计画布坐标，不受窗口缩放影响（`GetPosition(Canvas)` 自动换算）。
- **新建幕**：幕标签右侧 `+` 打开 `PromptDialog`，默认“第三幕 · 新的一幕”；确认后向剧本末尾追加 `@act 幕名`、`#act3_start` 和一条占位台词，保存并选中新幕。
- **新建场景**：右上 `+ 新建场景` 插入 `#标签` 到当前幕末尾（下一幕 `@act` 之前），默认 `sceneN` 自动去重；空状态里也放了同一个主按钮。
- **编辑剧本**：`Navigate("workspace")` 后 `RequestJump(当前幕行号)`，编辑器用 `Dispatcher.BeginInvoke(Loaded)` 定位并滚动到该幕，避免页面刚创建时行号还没布局。
- **幕管理**：左侧「重命名 / 上移 / 下移 / 删除」只对显式 `@act` 幕启用；上移/下移交换两个 `[@act 行, 下一幕 @act 行)` 块；删除经 `ConfirmDialog` 二次确认，默认焦点在「取消」，整块移除；`序章`/`全剧` 这类隐式幕禁用这些操作。
- **撤销**：`SaveScript` 和拖拽立绘保存前都会把当前 `story.adv` 复制到同目录的 `story.adv.bak`（单级备份），「撤销」读取备份、写回剧本并重新解析；没有备份时按钮禁用。
- **场景管理**：左侧场景列表下方 `↑ / ↓ / 重命名场景 / 删除场景`；↑↓ 在同一幕内交换 `[场景行, 下一场景/幕行)` 块；重命名用正则同步 `#旧标签`、`-> 旧标签` 和 `@jump 旧标签`，删除前用 `CountSceneReferences` 统计选择/跳转引用数并在确认框提示。
- **新建幕自动接入**：当前场景有选项时，在最后一个 `@choice` 的 `@end` 前追加 `- 「前往新的一幕」 -> 新场景`；普通顺序场景则在末尾插入 `@jump 新场景`；结局或已有跳转的场景不显示自动接入选项，避免产生不可达代码。

## 8.5 帧动画 / 转场 / 多周目

- `@show <角色> anim=<clip> fps=12` 编译为 `{t:"show", anim:true, src:"chara/<asset>/<clip>"}`；播放器按文件名排序读取 `frame_*.png`，用 `DispatcherTimer` 循环切帧。
- `@flash` / `@fade` / `@shake` 分别驱动 `WhiteFlash`、`BlackFade` 的透明度关键帧和 `StageShake` 的随机位移。
- 每次 `@set` 同步写 `_persistentFlags`；END 时写入 `saves/ng_flags.json`；`StartNewGamePlus` 合并后设置 `ng_plus=true`。
- Spine / Live2D 的 PNG 预渲染序列可直接走帧动画；原生 `.json/.atlas` / Cubism 运行时未集成。

## 8.6 帧动画时间轴 / 工具箱

- `AnimationPage` 扫描 `assets/chara/<角色>/<动作>/*.png`，编辑顺序、FPS、循环区间，写 `clip.json`。
- `PlayerControl` 读取 `clip.json` 的 `frames` 顺序、`fps`、`loopStart/loopEnd`，按它切帧；没有 `clip.json` 时退回文件名排序。
- `ToolboxPage` 是原生 JSON / 时间戳 / 颜色 / Base64 工具，参考 FeHelper 的功能清单移植，不嵌入浏览器扩展。
- 工具箱按页面宽度在 1/2 列之间切换（阈值约 900 DIP），外层 `ScrollViewer` 保证分屏时下面的卡片也能滚到；单行输入用 `MinHeight` + `VerticalContentAlignment`，不再被固定 `Height` 裁掉半行字。

## 8.7 对白内联标签 / 条件选项

- `native/AdvCore/TextTags.cs` 把对白拆成 `TextSegment`：
  - `{b}{/b}`、`{i}{/i}`、`{color=#RRGGBB}{/color}`、`{size=32}{/size}`
  - `{ruby=ほしあかり}星灯{/ruby}`：`TextSegment.Ruby` 保存读音，播放器用 `InlineUIContainer` 叠两行；基线整体下移 0.24em，让汉字和周围正文对齐
  - `{speed=40}{/speed}`（字/秒）、`{w=0.6}`、`{p}`（等待点击）
  - 未知标签按字面文字保留；`TextTags.Strip` 供场景/舞台预览和 backlog 使用。
- `PlayerControl` 的类型机改成按段异步推进：每段按 `SpeedCps` 或设置里的 `TextSpeedMs` 逐字加入 `TextBlock.Inlines`；`{w}` 用 `Task.Delay`，`{p}` 用独立的 `TaskCompletionSource`，点击时继续；点击正文会直接补全整句，跳过会一次性渲染全部 Inlines。注音按一个整体落字，不逐字拆开。
- **条件选项**：`OptionRegex` 支持 `- 文本 -> 标签 if 条件 [lock="提示"]`，`ChoiceOption.Cond` / `LockHint` 随 `game.json` 导出；播放器用和 `@if` 相同的 `Evaluate` 过滤：
  - 条件为假且没有 `lock`：不生成按钮。
  - 条件为假且有 `lock`：生成不可点的灰色按钮，显示 `🔒 文本` 和提示。
  - 全部选项都不可用时追加「没有满足条件的选项 · 继续」，防止剧本卡死。
- 选项文本会先 `TextTags.Strip` 再去掉标签。

## 8.8 回退（rollback）

- 每条 `say` 开始时压入一个 `RollbackSnapshot`：`CaptureState(_currentNode)` 保存变量、背景、立绘位置、BGM、历史，另外单独保存 `_voiceSrc`。
- 回退时：
  - 普通台词：丢掉当前句的快照，目标改为上一句；
  - 选项界面：不丢快照，直接重播选项前的那句，让玩家重新选择。
- `ApplyState` 恢复场景、历史与 `_ip`，然后从目标 `say` 节点重新执行；`_suppressSnapshot` 防止重播时再压入重复快照。
- `RunAsync` 用 `_runGeneration` 代际号：回退/读档时旧循环在下一次检查时退出，避免两个协程同时推进剧情。
- 回退栈上限 80 条；开新游戏、读档、返回标题、END 时清空。
- 入口：HUD「回退」、`PageUp`、鼠标滚轮向上；设置/记录面板打开时滚轮不触发。回退会关闭自动和跳过。

## 8.9 全屏 CG

- 编译器把 `@cg cg/星空.png fade=0.8` 编译成 `cg` 节点（`Src` / `Fade`），`@cgoff fade=0.5` 编译成 `cgoff` 节点。
- 播放器在 `SpriteLayer` 之上、`DialogBox` 之下放 `CgLayer`：黑色底 + `Image Stretch=Uniform`，所以 CG 会盖住背景和立绘，但对话框仍显示在最上层。
- `ShowCg` 会 `UnlockImage`、淡入 CG；`HideCg` 淡出后清空并收起。`SaveState.Cg` 参与保存/读档/回退快照，读档时直接恢复当前 CG。
- 鉴赏的源列表包含 `cg` 节点；路径以 `cg/` 开头的进入「CG」分类，命名显示为「CG · 文件名」。

## 8.10 成就与收集

- `PlayerStats` 持久化到 `saves/stats.json`：开始章节次数、通关次数、快速存档、回退、二周目、已解锁成就、做过的选择（`node:index`）、看过的结局名。
- `@ending 名称` 会把结局名写进 `end` 节点的 `Id`；不写名称时编译器使用当前 `#标签`。播放器在进入 END 时把名称加入 `EndingsSeen`，重复结局不重复计数。
- 成就条件由当前数据推导：`read.json` 的已读台词、`gallery.json` 的解锁比例、`stats.json` 的计数与结局列表；`CheckAchievements` 只在新增时写盘并弹出成就徽章，避免重复提示。「全结局」在 `end` 节点去重数量 > 1 且已看结局覆盖全部时解锁。
- 解锁徽章固定右上角：图标 + “成就解锁” + 名称 + 描述 + 2.8 秒剩余进度条，淡入滑入，多个成就排队显示，点击徽章可提前关闭；`PopupSound` 打开时用 `MessageBeep` 播放系统提示音。
- 标题「成就」面板展示 6 张统计卡（已读台词 / 鉴赏收集 / CG / 通关次数 / 结局 / 成就）和 11 个成就行，每行用对应图标（未解锁显示 🔒）；打开面板时用 `CheckAchievements(false)` 静默补解锁，避免弹窗盖住面板。

## 8.11 分支路线

- 标题「路线」按 `GameMeta.Acts` 分组，遍历 `game.json` 的 `Labels`（按节点排序）生成场景卡。
- 每个场景的 `[label, nextLabel)` 范围内：
  - 任一句节点在 `read.json` 中，或该范围内的选择出现在了 `stats.json` 的 `Choices`，则标「已到达」；
  - 显示第一句台词预览、该范围内所有 `choice` 的选项与目标标签（已选过的打 ✓，条件项标「条件」）、`jump` 目标；
  - `end` 节点显示结局名和「已看到/未看到」（来自 `EndingsSeen`）。
- 标题显示已到达场景数 / 总场景数；已到达的场景卡包在透明 Button 里，点击后先弹「确认跳转」（说明会以新状态开始、保留已读/鉴赏/成就），确认才 `StartAt`；未到达的场景只读。
- 场景多时由面板 ScrollViewer 滚动。

## 8.12 创作台流程条与剧情地图

- 顶部 5 步流程条用 9 列 Grid（5 个 star 步骤 + 4 条固定连接线）自适应创作台宽度；每步显示序号/勾、标题和实时状态（素材数、行数、构建/预览/导出），点击节点直接执行对应动作，`RefreshStepper` 在加载、编辑、构建、预览、导出后刷新。
- 「剧情地图」打开 `StoryMapWindow`：把 `ScriptStructure` 的幕作为列、场景作为卡片；选项连线用品牌色，`@jump` 用灰色虚线，顺序场景用灰色线。
- 同一幕内的分支边从卡片左侧走 gutter 折线，避免穿过中间卡片；跨幕边使用贝塞尔曲线。
- 当前光标行对应场景用品牌色描边高亮；点击卡片调用 `AppState.RequestJump(scene.Line)` 回到剧本对应行。
- 地图画布用 `LayoutTransform` 缩放（0.5–1.6），工具栏 `− / + / ⤢` 控制，`Ctrl+滚轮` 缩放，空白处拖动平移；悬停卡片时只高亮它和直接相邻节点/连线。
- 结构分析从 `start` 做 BFS 统计可达场景，DFS 统计最长路线，并检测无选项/跳转/结局的死路；结果显示在地图标题下。
- 右侧「结构诊断」面板显示可达/死路/最长路线/结局指标，并列出未连接、死路、长段落问题；每条问题可点击跳回剧本。面板可收起，收起后自动重新适配画布。
- 面板底部「AI 检查结构」把幕/场景/选项/结局摘要和诊断结果交给 `AiClient.ChatAsync`，要求模型输出 3 条可执行建议；未配置接口时在面板内提示到「AI 编剧」页配置。

## 8.13 剧情规划

- 数据模型：`PlotPlan { Title, Blocks }`，`PlotBlock { Id, Type, Title, Note, X, Y, Targets }`；保存到项目目录的 `plot-plan.json`。
- 打开规划器时若没有规划文件，`PlotPlanStore.Import` 会把 `ScriptStructure` 的场景转成块：有选项 → `choice`，有结局 → `ending`，其余 → `event`；选项/跳转/顺序后继写入 `Targets`。
- 画布块支持拖动（更新 X/Y 并保存）、选中后右侧编辑类型/标题/说明；新增块时若已选中起点且起点不是结局，会自动从起点连一条路径。
- 「连接」进入连接模式：先选起点，点工具条连接，再点目标块写入 `Targets`；删除块会清理其他块对它的引用。
- 「生成草案」按入度为 0 的起点生成 `start`，其余块生成 `planN`，输出 `@act 规划草案`、`#planN`、`@choice`/`@jump`/`@ending` 到 `plot-plan.adv`；不会修改 `story.adv`。
- 拖动默认吸附 20px 网格，画布背景同步绘制网格；「整理」按入边深度分层重排，循环也会被层数上限收敛。
- 撤销/重做保存 `PlotPlan` 的 JSON 快照（最多 80 步），覆盖新增、删除、连接、拖动、类型和标题/备注编辑；`Ctrl+Z` / `Ctrl+Y` 或工具栏按钮操作。

## 8.14 调试预览

- `PreviewWindow` 可选 `startLabel` 和 `showDebug`；加载后若标签存在，调用 `PlayerControl.StartAt(labelNode)` 从该场景开始，而不是标题界面。
- `PlayerControl` 暴露 `CurrentNode`、`CurrentLine`、`CurrentScene`、`DebugFlags`，并提供 `SetDebugVariable(name, raw)` 供预览调试栏读取/编辑。
- `GameNode.Line` 现在序列化进 `game.json`，调试栏可显示真实的 `.adv` 行号；旧缓存重新构建后自动更新。
- 调试栏：场景下拉 + 跳转按钮（调用 `StartAt`）、当前场景/行/节点、变量列表；第二行输入 `变量名=值` 后点「应用」直接改变量，用于测试条件分支；`F1` 开关，`Esc` 关闭。
- 创作台「从此处预览」按光标行找最近场景标签，编译后带 `showDebug=true` 打开。

## 8.15 演出时间轴

- 数据模型：`PerformanceTimeline { Length, Events }`，`PerformanceEvent { Kind, Time, Duration, Asset, Character, Position }`；保存到项目目录 `performance.json`。
- 轨道映射：`bg` → 背景，`show/hide/move` → 角色，`bgm/se` → 音频，`flash/shake/wait` → 特效，`say` → 台词，`camera` → 镜头，`alpha` → 透明。
- 透明事件：`Character`（角色 Id 或 `world`/`stage`/`bg`）、`Opacity`、`Duration`、`Easing`；预览对角色图片或预览世界层叠加透明度；导出 `@alpha <目标> <值> fade=... ease=...`。
- 镜头事件：`Zoom / PanX / PanY / Duration / Easing`；预览对背景+立绘所在的预览世界层做 `ScaleTransform + TranslateTransform`，对话框不缩放；导出 `@camera zoom=... x=... y=... dur=... ease=...`。
- 时间线按 64px/秒绘制标尺和事件块；事件块可拖动改 Time；点击空白处移动播放头；右侧 Slider 同步。
- 实时预览：根据播放头时间求当前背景、角色显隐/位置，叠加 flash 透明度和 shake 位移；有活动 `say` 事件时在底部显示对话框（`TextTags.Strip` 去掉颜色/等待标签）；音频事件只显示不播放。
- 角色插值：`show` 按 Duration 和 `Easing` 淡入；`move` 记录前一个位置，按 Duration 从旧位置插值到新位置。支持 `linear / easeIn / easeOut / easeInOut`；绝对坐标 `(x,y)` 按 1920 宽归一化。
- 运行时缓动：`GameNode.Ease` 由编译器从 `ease=` 读取；`PlayerControl.EaseFunction` 映射到 WPF `QuadraticEase`，用于 show/hide 的透明度动画和 move 的 Canvas.Left/Top 动画；`move` 的时长参数是 `dur=`，不是 `fade=`。
- 「导入场景」按场景行号范围扫描指令：`@bg/@show/@hide/@move/@bgm/@se/@flash/@shake/@wait` 转成事件，台词/旁白也转成 `say` 事件（选项行 `- ...` 跳过）；角色表情优先匹配 `<cast>_<expr>`，缺省回退到角色素材。导入会覆盖当前 `performance.json`，有事件时先确认。
- 「生成片段」按时间排序，用 `@wait` 补齐间隔，输出 `@bg/@show/@hide/@move/@bgm/@se/@flash/@shake/@wait` 和台词行到 `performance.adv`；`@show` 只输出角色名，让编译器按 `@cast` 解析素材，避免 `hina hina` 和错误素材名；`@move` 用 `dur=`。

## 8.16 运行时镜头

- `PlayerControl.xaml` 把 `BgLayer / SpriteLayer / CgLayer` 包进 `WorldLayer`，世界层使用 `TransformGroup(ScaleTransform CameraScale + TranslateTransform CameraTranslate)`，`RenderTransformOrigin=0.5,0.5`；对话框、选项、HUD、标题页不在世界层内，不受镜头影响。
- 编译器 `@camera zoom=1.2 x=40 y=-20 dur=0.9 ease=easeInOut` 生成 `T="camera"` 节点，`Scale=zoom`、`Pos="x,y"`、`Dur`、`Ease`。
- 运行时 `ApplyCamera` 对 `CameraScale.ScaleX/Y` 和 `CameraTranslate.X/Y` 做带缓动的 `DoubleAnimation`；`ResetScene` 调用 `ResetCamera` 把缩放回到 1、平移回到 0。

## 8.17 运行时透明度

- 编译器 `@alpha <目标> <0..1> fade=... ease=...` 生成 `T="alpha"` 节点，`Id` 是目标，`Value` 保存数值，`Fade`/`Ease` 控制动画。
- 运行时 `ApplyAlpha` 支持 `world/stage`（整个世界层）、`bg`（背景层）和角色 Id（单张立绘）；从 `JsonElement` 读取数值，按 `fade` 和 `ease` 做透明度动画。
- `ResetScene` 复位世界层和背景层透明度；角色立绘由 `SpriteLayer.Clear` 清空。

## 8.18 素材管理

- `AssetsPage` 用 `ProjectStore.ListAssets` 列出项目全部素材；用 `Compiler` 在内存中编译当前脚本，拿 `UsedAssets` 和 `Issues`，不写 `build-native`。
- 分类：按扩展名/顶层目录把素材归为图片、音频、其他；图片用 `BitmapImage.DecodePixelWidth=96` 生成列表缩略图。
- 引用：按 `Kind` 匹配对应指令（`@bg/@bgm/@se/@voice/@cg/@show/@hide/@move/@alpha/@cast`），角色素材还会把 `@cast` 的角色名一起匹配，避免 `bg/night` 和 `bgm/night` 串引用。
- 缺失：取编译错误中含“找不到/缺失”的 Issue；重复：同大小文件再做 SHA256，命中多文件时标记并在统计里显示重复组数。
- 右侧详情支持图片/音频预览、音频 `MediaPlayer` 试听、复制相对路径、在资源管理器定位。

## 8.19 识图与场景解析

- 本地识图：读取图片尺寸、抽样 alpha 比例和文件名；带项目素材来源时优先使用其 Kind，否则横向大图判背景、竖图或 alpha>20% 判立绘、文件名含 cg 判 CG；图片复制到 `assets/<kind>/`，同名自动加后缀。
- AI 识图：`AiClient.ChatWithImageAsync` 把图片编码为 `data:image/...;base64`，按 OpenAI 兼容的多模态 content 数组发送；要求模型返回 `{title,characters,lines,effects,choices}` JSON。模型不支持图片时局部失败并提示配置。
- 流程节点图：`VisionPage.DrawFlow` 在 Canvas 上绘制横向卡片和箭头，显示图片、分类、入库、时间轴/规划图。
- 导入时间轴：按识图结果生成 `PerformanceEvent`：背景/CG 入背景轨，立绘入角色轨，`lines` 入台词轨，`effects` 映射 flash/shake；没有台词时生成标题占位台词；写入 `performance.json` 后跳到演出页。
- 生成规划：向 `PlotPlan` 追加事件块（有选项时再加选择块和结局块并连线），保存 `plot-plan.json` 后打开 `PlotPlannerWindow`。
- 生成场景：`BuildSceneScript` 生成唯一 `#vision_scene` 标签、`@act`、`@cast`、`@bg/@show`、台词、`@flash/@shake`；有选项时生成 `@choice` 和多个 `#..._end_N/@ending`。先写 `vision-scene.adv`，再用 `VisionScriptWindow` 预览；「追加到 story.adv」会确认后追加到末尾并触发 `ScriptChanged`，不会自动连线。

## 9. 扩展点

- 新节点：`Compiler.Command` 增加分支 + `GameNode` 字段 + `PlayerControl.RunAsync` 处理。
- 新页面：实现 `UserControl`，加到 `MainWindow.Navigate` 与侧栏。
- 新主题：丢一个 JSON 到 `plugins/themes/`。
- 存档：在 `PlayerControl` 里序列化 `{_ip, _flags, 当前背景, 立绘列表, BGM}`，读档时重建场景。
- MCP：新建 `McpClient.cs`（stdio JSON-RPC），在 AI 页增加工具调用面板。
