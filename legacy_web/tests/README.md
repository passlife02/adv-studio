# 开发测试

这些是基于 [jsdom](https://github.com/jsdom/jsdom) 的无头测试，用来验证运行时和 Studio 前端的状态机。

```powershell
npm install jsdom
# 先启动服务
python -m advstudio --no-window --port 8765
# 另开一个终端
node tests\runtime_test.mjs
node tests\studio_test.mjs
```

- `runtime_test.mjs`：打开预览、点击推进、立绘出现、选项分支
- `studio_test.mjs`：项目加载、素材数量、构建、诊断、MCP 工具列表
