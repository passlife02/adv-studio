# Live2D Native 调试记录

> **2026-11-28 更新**：渲染器已稳定。Studio 不再用双窗口覆盖层，
> 改成屏幕外渲染 + 共享内存帧（BGRA / 透明背景），页面内舞台可正常显示和交互。
> 之前记录的“SetupModel 后退出”问题已由 WIC 纹理加载替换和 COM 初始化修复。
> 当前构建说明见 [Live2D Native 构建说明.md](Live2D%20Native%20构建说明.md)。

## 当前状态

- 本地 SDK：`third_party/CubismSdkForNative`（已忽略，不提交）
- 已移除 DirectXTK，用 WIC 实现纹理加载
- D3D11 示例编译通过：`0 errors`
- 运行时：窗口创建成功，但 Haru/Hiyori 都在 `SetupModel` 返回后退出，未渲染

## 已修复

`LAppPal::LoadFileAsBytes` 原本被调试补丁改坏，`_wstat` 分支结构错误。已重写为：

```cpp
struct _stat statBuf;
if (_wstat(wideStr, &statBuf) != 0 || statBuf.st_size <= 0) return NULL;
*outSize = static_cast<csmSizeInt>(statBuf.st_size);
std::ifstream file(wideStr, std::ios::in | std::ios::binary);
...
file.read(buf, *outSize);
```

修复后日志可以走完：

```text
modelCount=8
LoadAssets dir=Resources/Haru/ file=Haru.model3.json
before CreateBuffer path=Resources/Haru/Haru.model3.json
buffer=... size=2083
setting created ...
SetupModel start
after LoadModel
after SetupModel
```

然后进程退出，没有 `after CreateRenderer` / `SetupTextures`。

## 下一步

1. 在 `after SetupModel` 与 `if (_model == NULL)` 之间只写一个 `fputs`，确认是否 `_model` 为空或崩溃
2. 在 `CreateRenderer` 入口记录 `_model` 指针、渲染器类型
3. 用 SEH/`SetUnhandledExceptionFilter` 把异常码写进 `live2d.log`
4. 若 `_model` 为空，检查 Haru `.moc3` 与 SDK 5 的兼容性
5. 渲染器稳定后再接：
   - Live2D 全屏、不可点击、不抢焦点
   - WPF 透明 UI 窗口负责点击/对话/选项

## 重要约束

- SDK、Haru、`live2d-master`、`.moc3`、`.moc` 都不进 public 仓库
- 发布模型必须是有授权的 `.moc3`
- DirectXTK 不再作为依赖
