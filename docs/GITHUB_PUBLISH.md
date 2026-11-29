# GitHub 发布清单

## 仓库信息

- Repository: `passlife02/adv-studio`
- Description: `Native WPF ADV Studio: visual plot planner, performance timeline, live preview, AI writing and screenshot import.`
- Topics: `wpf`, `dotnet`, `visual-novel`, `adv`, `game-development`, `ai`, `desktop-app`, `storytelling`
- Default branch: `main`

## 发布前检查

- [ ] `README.md` 的截图链接存在
- [ ] `LICENSE` / `CHANGELOG.md` / `CONTRIBUTING.md` / `SECURITY.md` / `CODE_OF_CONDUCT.md` 已提交
- [ ] `.gitignore` 排除了 `bin/`、`obj/`、`native/dist/`、`exports-native/`、`third_party/`、`saves/` 和安装包
- [ ] 没有 API Key、Token、私钥或用户存档
- [ ] GitHub Actions `build` 在 Windows runner 上通过
- [ ] `dotnet build native/AdvStudio/AdvStudio.csproj -c Release` 在干净环境通过

## Release 资产

在本地打包后上传到 GitHub Releases，不要提交进 Git：

| 资产 | 说明 |
| --- | --- |
| `ADVStudio-Setup.exe` | 单文件自解压程序，自带 .NET 8 运行时 |
| `ADVStudio-Portable.zip` | 免安装便携版，解压后运行 `启动 ADV Studio (免安装).bat` |

当前 release 建议标签：`v0.1.0`。

## Release 说明模板

```markdown
## ADV Studio Native v0.1.0

原生 WPF / .NET 8 ADV 创作工具。

### 下载
- `ADVStudio-Setup.exe`：单文件，自带运行时
- `ADVStudio-Portable.zip`：免安装便携版

### 亮点
- 可视化剧情规划与剧情地图
- 七轨演出时间轴（背景/角色/特效/音频/台词/镜头/透明）
- 从任意场景开始调试预览、行号、变量编辑
- AI 编剧、结构检查、识图并生成时间轴/规划/场景
- 素材管理：引用、缺失、重复、试听

### 要求
Windows 10/11 x64；源码构建需要 .NET 8 SDK。
```

## 维护

- 合并改动后更新 `CHANGELOG.md` 和 README 的版本徽章。
- 大版本发布前重新生成 Release 资产。
- 不把 `third_party/`、Cubism SDK、Spine 运行时或用户素材提交进公开仓库。
