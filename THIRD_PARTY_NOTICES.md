# 公开仓库第三方组件说明

本仓库默认**不包含** Spine Runtime、Live2D Cubism SDK 或 Live2D Core 二进制。

## Spine Runtimes

- 项目：https://github.com/EsotericSoftware/spine-runtimes
- 许可证：Spine Runtimes License
- 要点：
  - 可以将 Spine Runtimes 集成进软件，但软件用户需要持有自己的 Spine 许可证。
  - 如果要分发给没有 Spine 许可证的用户，集成方需要购买 Spine 许可证。
- 本仓库的处理方式：
  - 不提交 `spine-runtimes-4.3/`、Spine Runtime DLL 或官方示例。
  - 如需原生 Spine，请自行下载对应版本，并确认你的 Spine 许可证覆盖公开分发。
  - 没有许可证时，使用 PNG 序列 + `@show anim=` 的预渲染方案。

## Live2D Cubism SDK

- 下载：https://www.live2d.com/download/cubism-sdk/download-native/
- 文档：https://docs.live2d.com/zh-CHS/cubism-sdk-manual/cubism-core/
- 要点：
  - Cubism Core 不发布在 GitHub 上，需从 Live2D 官网下载。
  - SDK / Core / 模型受 Live2D 的 SDK 许可、出版许可约束。
  - 公开仓库不应提交 `CubismSdkForNative*/`、`Live2DCubismCore.dll`、`.moc3` 或商业模型。
- 本仓库的处理方式：
  - 只保留接入说明与本地路径约定，不提交 SDK 二进制。
  - 使用者需自行接受 Live2D 许可并下载 SDK。

## Live2D 模型资源

- `live2d-master` 这类“模型收集包”通常是**从互联网收集的第三方角色模型**，版权归原公司/个人所有。
- 很多包明确写“仅供学习、非营利，不得商用/二次分发”；这类模型**不能**提交到 public 仓库，也不能随应用分发。
- 本仓库只使用：
  - 你自己拥有版权/授权的模型；
  - 或 Live2D 官方 SDK 示例模型（按其示例许可使用，且不随应用公开分发）。
- Cubism 2 的 `.moc` 模型不能直接被 Cubism 5 Native Core 加载；需要 `.moc3` 且版本匹配。

## agent-sprite-forge

- 许可证：MIT
- 生成素材的授权取决于你使用的生图/图生视频服务与素材来源；
- 发布游戏前请自行确认角色与素材的商用/公开授权。

## UI-FeHelper

- 项目：https://github.com/zxlie/FeHelper
- 本项目只参考其工具清单，用 WPF 重新实现 JSON / 时间戳 / 颜色 / 编码工具；
- 未复制其浏览器扩展代码。
