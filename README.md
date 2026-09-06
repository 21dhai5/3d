# Forma AI

Forma AI 是一个面向 Windows 的 Agent 驱动 3D 建模工作台。用户只需要描述目标并查看整体模型；Codex 或应用内 Agent 通过标准 MCP 工具完成建模、材质、场景和导出操作。

## 架构

```mermaid
flowchart LR
    U[用户] <--> A[Codex / 应用内 Agent]
    A --> M[MCP Client]
    M <--> S[Forma AI stdio MCP Server]
    S --> T[建模 / 材质 / 场景 / 导出工具]
    T <--> W[WinUI 场景执行器]
    W --> R[Three.js 渲染与 GLB 导出]
```

这条链路在代码中是实际边界，不是概念映射：

1. `FormaAI`：WinUI 3 总览窗口、应用内 Agent、官方 MCP Client、场景执行和 Three.js 桥接。
2. `FormaAI.McpServer`：基于官方 C# SDK 的独立 stdio MCP Server，可由 Codex 或 WinUI 启动。
3. `FormaAI.Core`：共享场景模型、工具白名单、参数校验和事务历史。
4. `.agents/skills`：Codex 可发现的建模、材质、场景和导出 Agent Skills。
5. `.codex/config.toml`：项目级 `forma_ai` MCP Server 配置。

MCP Server 和 Windows 应用通过仅限当前 Windows 用户访问的命名管道连接。Codex 调用工具后，正在运行的模型窗口会实时更新。

## MCP 工具

建模：

- `modeling_build_scene`：一次原子构建完整组合模型。
- `modeling_generate_template`：生成椅子、桌子、台灯或机器人模板。
- `modeling_add_primitive`、`modeling_update`、`modeling_remove`。

材质：

- `material_apply`：设置颜色、金属度和粗糙度。

场景：

- `scene_get`、`scene_clear`、`scene_update`、`scene_fit_view`。

导出：

- `export_glb`：导出 glTF 2.0 二进制模型。
- `export_scene_json`：导出可继续编辑的 Forma AI 场景。

所有写操作都经过白名单、范围和完整场景校验。应用内一次 Agent 运行是一个事务，任何工具失败都会回滚，成功后只占一个撤销步骤。外部 Codex 构建复杂模型时应优先使用 `modeling_build_scene`，它也会整批校验并原子提交。

## 使用 Codex 建模

1. 启动 `FormaAI.exe` 并保持模型窗口打开。
2. 在本仓库中重新打开 Codex 任务，使项目级 MCP 和 Skills 生效。
3. 直接描述需求，例如：

```text
在 Forma AI 中做一盏工业风台灯。底座为深灰金属圆柱，灯杆向上，灯罩为黄色锥台感组合，完成后完整显示。
```

Codex 会先读取当前场景，再调用 `forma_ai` MCP 工具。首次写操作是否需要确认由 Codex 的 MCP 审批设置决定。

也可以直接在 Forma AI 左侧输入自然语言。离线模式使用本地 Agent，但仍通过 MCP Client/Server 执行；启用外部 AI 后，模型必须支持 Chat Completions 兼容的 function calling。

## 应用能力

- WinUI 3 原生桌面应用，支持深色、浅色、高对比度和宽窄窗口布局。
- Three.js 离线 3D 总览，可旋转、缩放和自动完整构图。
- 支持基础体组合、PBR 颜色/金属度/粗糙度、场景背景和网格。
- 撤销/重做、场景 JSON 打开/保存、GLB 导出。
- API Key 只保留在当前进程，不写入磁盘。
- x86、x64 和 ARM64 发布目标；MCP Server 随发布版自包含分发。

## 可直接使用的角色资产

仓库内的 [`assets/models/star-candy-rabbit`](assets/models/star-candy-rabbit) 是一套已固化的「星糖兔·可交付静态角色」资产，不依赖运行中的 Forma AI 内存状态。它包含可编辑的 Forma 场景源、LOD0/1/2 三个 GLB、嵌入式烘焙光照图集、预览图和完整的 [`manifest.json`](assets/models/star-candy-rabbit/manifest.json) 输入输出契约。

- PBR：GLB 使用标准 glTF 2.0 metallic-roughness 材质，基础色为 sRGB，金属度和粗糙度在 0 到 1 范围内。
- 烘焙光照：生产 GLB 内嵌 PNG 光照图集，同时写入 `FORMA_lightmap` 元数据和标准 `occlusionTexture` 兼容回退。
- 光照贴图 UV：每个网格均包含 `TEXCOORD_1`，按 8×7 图集格子分配并保留 8% 边距，部件之间没有 UV 重叠。
- LOD：LOD0 为 50 个部件，LOD1 为 32 个部件，LOD2 为 15 个部件；应用根据相机距离读取 manifest 中的阈值选择文件。

直接使用运行时模型时加载 `star-candy-rabbit.production.glb`；需要继续通过 AI/MCP 编辑时打开 `star-candy-rabbit.scene.json`。Forma 导出新的 GLB 后，可使用下面的脚本重新生成生产 GLB、光照图集和 UV1：

```powershell
python tools\augment_glb.py `
  assets\models\star-candy-rabbit\star-candy-rabbit.glb `
  assets\models\star-candy-rabbit\star-candy-rabbit.production.glb `
  assets\models\star-candy-rabbit\star-candy-rabbit.lightmap.png
```

该角色是静态组合模型，资产契约明确了当前交付边界：没有骨骼、蒙皮和动画数据。需要动画角色时，应在保持 manifest、PBR、UV 和 LOD 约定的基础上增加绑定与动画管线。

当前几何核心是 `box`、`sphere`、`cylinder`、`cone` 和 `torus` 的组合，不是 Blender 或 CAD/B-Rep 内核。自由曲面、雕刻、STEP、OBJ 和 STL 尚未实现，界面和 Skills 不会把这些能力伪装成已经可用。

## 构建与运行

需要 Windows 10 1809 或更高版本、.NET 9 SDK、WinUI C# 构建环境和 WebView2 Runtime。当前项目采用 unpackaged 模式，便于直接运行 `.exe`。

```powershell
dotnet build .\FormaAI\FormaAI.csproj -p:Platform=x64
& .\FormaAI\bin\x64\Debug\net9.0-windows10.0.19041.0\win-x64\FormaAI.exe
```

构建会把可运行 MCP Server 放入应用输出的 `McpServer` 子目录。

运行测试：

```powershell
dotnet test .\FormaAI.Tests\FormaAI.Tests.csproj -p:Platform=x64
```

生成自包含 x64 发布版：

```powershell
dotnet publish .\FormaAI\FormaAI.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
& .\FormaAI\bin\Release\net9.0-windows10.0.19041.0\win-x64\publish\FormaAI.exe
```

分发时保留整个 `publish` 目录。目标电脑仍需 WebView2 Runtime，Windows 10/11 通常已包含。

## 外部 AI 设置

在应用右上角打开“设置”，启用外部 AI 服务并填写：

- 支持 function calling 的 Chat Completions 兼容接口地址。
- 模型名称。
- API Key；仅本次运行使用，本地无需认证的服务可以留空。

也可以在启动前设置 `FORMA_AI_API_KEY`。接口地址、模型名称和启用状态保存在 `%LOCALAPPDATA%\FormaAI\settings.json`，其中不包含 API Key。
