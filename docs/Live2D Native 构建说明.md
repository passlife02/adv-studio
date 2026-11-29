# Live2D 原生渲染构建说明

## 目标

在 Windows 上构建 Cubism D3D11 渲染器，并接到 ADV Studio 的页面内 Live2D 舞台。
当前实现是**共享内存帧**：渲染器在屏幕外画，Studio 读 BGRA 帧直接显示在 WPF 里。

## 依赖

- Visual Studio 2022，包含 C++ 工具链
- Live2D Cubism SDK for Native 5-r.x（含 `Core/lib/windows/x86_64/143`）
- 本地模型：开发可用 SDK 自带 Haru；发布必须换成有授权的 `.moc3`

SDK 和模型都**不进入 public 仓库**，`.gitignore` 已覆盖：

```text
CubismSdkForNative*/
CubismNativeSamples*/
PPet*/
third_party/
*.moc
*.moc3
```

## 一键构建

```powershell
powershell -ExecutionPolicy Bypass -File native\build-live2d.ps1
```

脚本会：

1. 复制 SDK 到 `third_party/CubismSdkForNative`
2. 应用 `native/live2d_patch.py`
3. 用 VS 自带 CMake 配置
4. 用 MSBuild 构建：
   ```text
   /p:TrackFileAccess=false
   ```
5. 检查 `Demo.exe` 体积，避免再生成 24 KB 空壳

产物：

```text
third_party\CubismSdkForNative\Samples\D3D11\Demo\build2\bin\Demo\Release\Demo.exe
```

> 如果 SDK 目录已存在且已经补丁过，`live2d_patch.py` 的 `assert` 会失败；
> 这时直接对 `build2\Demo.vcxproj` 跑 MSBuild 即可。

## 关键补丁

### 1. 移除 DirectXTK

CMake 不再链接 `DirectXTK.lib`，纹理由 Windows WIC 加载。

### 2. WIC 需要 COM

替换纹理加载器后，进程必须在主线程初始化 COM，否则
`CoCreateInstance(CLSID_WICImagingFactory)` 返回 `CO_E_NOTINITIALIZED`（`0x800401F0`），
所有纹理变黑：

```cpp
#include <objbase.h>
const HRESULT comInit = CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
// ... Run()
if (SUCCEEDED(comInit)) CoUninitialize();
```

### 3. 强制 WinMain 参与链接

链接器 `/OPT:REF` 会把 `WinMain` 优化掉，生成 24 KB 空壳：

```cpp
#pragma comment(linker, "/include:WinMain")
```

### 4. 源码使用 UTF-8

SDK 源码带日文注释。Visual Studio 默认按代码页 936 读源文件，新增中文/日文注释后
会出现奇怪的 `C2144 / C2065`，行号还会错位。给工程加 `/utf-8`（`Demo.vcxproj`
的 `AdditionalOptions`，或 CMake 的 `target_compile_options`）。

### 5. 共享帧输出

`ADV_SHARED_FRAME=1` 时：

- 窗口改成 `WS_POPUP`，放到 `-32000,-32000`，`WS_EX_TOOLWINDOW`（不进 Alt+Tab）
- 只在 `EndFrame()` 拷贝一次 backbuffer，不额外渲染
- staging 纹理格式是 `R8G8B8A8_UNORM`，写共享内存时交换 R/B，输出 BGRA
- 16 字节头：`width, height, seq, flags`，`seq` 在像素写完后自增
- 共享内存名由 `ADV_SHARED_NAME` 指定（默认 `Local\AdvLive2DFrame`）
- `ADV_L2D_BG=transparent` 时清屏 alpha 为 0，并跳过背景/齿轮/关机按钮 sprite

配合的环境变量与 Studio 读取协议见根目录 README 的「Live2D 原生预览」一节。

### 6. MSBuild 文件跟踪问题

本机会出现：

```text
TRK0002 / CL.exe 退出代码 2
```

构建时加：

```text
/p:TrackFileAccess=false
```

并把 `TMP/TEMP` 指到工作区 `.tmpbuild`。

## 运行

直接运行 `Demo.exe` 第一次会编译大量 shader，可能等待 10–20 秒；之后会看到 Haru。

带共享帧运行（Studio 的做法）：

```powershell
$env:ADV_SHARED_FRAME = "1"
$env:ADV_SHARED_NAME = "Local\ADVTest"
$env:ADV_L2D_SIZE = "800x800"
$env:ADV_L2D_BG = "transparent"
.\Demo.exe
```

## 接入 Studio

Studio 侧边栏 → **Live2D** → 启动预览。

- 渲染器在屏幕外运行，Studio 每 30ms 读一次共享帧
- 模型列表来自 `Resources\<模型>\<模型>.model3.json`
- 透明背景用 `WriteableBitmap(Pbgra32)` 直接叠在舞台背景上
- 拖动/点击舞台通过 `WM_LBUTTONDOWN / WM_MOUSEMOVE / WM_LBUTTONUP` 转发给渲染器
- 全屏舞台复用同一份 bitmap，读取当前工程 `build-native/game.json` 的 `say` 节点

## 授权

- Spine Runtime 未包含；用户需要自己的 Spine 许可证
- Live2D Cubism Core 不在 GitHub 分发
- Haru 仅用于开发
- 发布前必须确认模型/角色的公开授权

详见仓库根目录 `THIRD_PARTY_NOTICES.md`。
