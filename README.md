# Forma AI

Forma AI 是一个面向 Windows 的 AI 3D 建模工作台。用户只需要查看整体模型并用自然语言描述修改，其余几何、材质、场景和导出操作由 AI 规划为受约束的工具命令后执行。

## 已实现能力

- WinUI 3 原生桌面应用，支持深色、浅色、高对比度和宽窄窗口布局。
- Three.js 离线 3D 总览，可旋转、缩放、双击或点击“完整显示”重新构图。
- 中文本地规划器，无网络和 API Key 时也可生成椅子、桌子、台灯、机器人和基础几何体。
- 可连接 OpenAI Chat Completions 兼容接口，让外部模型规划更复杂的生成与编辑命令。
- 所有 AI 命令先在场景副本中校验，整批成功后才替换当前模型，避免部分修改。
- 支持 AI 修改历史的撤销与重做、场景 JSON 打开/保存以及 glTF 2.0 GLB 导出。
- API Key 只保留在当前进程，不写入磁盘。

## 架构映射

参考图中的各层在项目内对应为：

1. 用户交互层：`Views/MainPage.xaml`，负责模型总览、自然语言输入和结果反馈。
2. AI 编排层：`LocalPromptPlanner` 与 `CompatibleAiPlanner`，负责把意图转换为结构化工具命令。
3. 工具通信层：`SceneToolGateway`，提供建模、材质和场景工具的白名单、参数校验和事务执行。
4. 执行与渲染层：`SceneWorkspace`、`RendererBridge` 和本地 Three.js 渲染器。

AI 不会直接执行脚本或任意文件操作。允许的工具只有 `scene.replace_template`、`scene.clear`、`scene.update`、`model.add`、`model.update`、`model.remove` 和 `material.apply`。

## 构建与运行

需要 Windows 10 1809 或更高版本、.NET 9 SDK、Visual Studio 的 WinUI C# 工作负载和 WebView2 Runtime。

```powershell
dotnet build .\FormaAI\FormaAI.csproj -p:Platform=x64
& .\FormaAI\bin\x64\Debug\net9.0-windows10.0.19041.0\win-x64\FormaAI.exe
```

运行测试：

```powershell
dotnet test .\FormaAI.Tests\FormaAI.Tests.csproj -p:Platform=x64
```

生成并运行不依赖本机 .NET 安装的 x64 发布版：

```powershell
dotnet publish .\FormaAI\FormaAI.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
& .\FormaAI\bin\Release\net9.0-windows10.0.19041.0\win-x64\publish\FormaAI.exe
```

分发时需要保留 `publish` 目录内的全部文件。目标电脑仍需安装 WebView2 Runtime；Windows 10/11 通常已经包含。

## 连接外部 AI

在应用右上角打开“设置”，启用外部 AI 服务并填写：

- 兼容接口地址，例如 `http://localhost:11434/v1/chat/completions`。
- 模型名称，例如本地服务中的模型标识。
- API Key。仅本次运行使用，本地无需认证的服务可以留空。

也可以在启动应用前设置 `FORMA_AI_API_KEY` 环境变量。接口地址、模型名称和启用状态保存在 `%LOCALAPPDATA%\FormaAI\settings.json`，其中不包含 API Key。

## 使用方式

直接输入类似指令：

- `生成一盏现代工作台灯`
- `把整体材质改成哑光黑色`
- `生成一个机器人，整体放大一点，隐藏网格`
- `添加一个金属球体`

本地规划器适合常见明确指令；连接外部 AI 后可处理更自由的组合描述。当前几何核心以可组合基础体为主，复杂曲面与工程级 B-Rep/STEP 可在现有工具协议上继续扩展。
