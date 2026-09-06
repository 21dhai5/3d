# 星糖兔·可交付静态角色

这是一个可直接交给 glTF 运行时使用的静态二次元角色资产。它包含 50 个语义部件，保留了可编辑 Forma AI 场景源，同时提供带 PBR、烘焙光照元数据、光照贴图 UV 和距离 LOD 的运行时 GLB。

## 文件

- `star-candy-rabbit.production.glb`：LOD0，50 个部件，标准 glTF 2.0 二进制文件。材质使用 metallic-roughness PBR，包含 `TEXCOORD_1` 光照贴图 UV，并嵌入烘焙光照 PNG。
- `star-candy-rabbit.lod1.production.glb`：LOD1，32 个部件，建议相机距离 15 到 30 米使用，并带有自己的光照贴图 UV 和烘焙图。
- `star-candy-rabbit.lod2.production.glb`：LOD2，15 个部件，建议相机距离超过 30 米使用，并带有自己的光照贴图 UV 和烘焙图。
- `star-candy-rabbit.scene.json`：Forma AI 可重新打开的编辑源。
- `star-candy-rabbit.lightmap.png`：可单独查看的烘焙光照图集；运行时优先读取 `FORMA_lightmap` 元数据，兼容查看器可读取材质的 `occlusionTexture` 退化路径。
- `preview.png`：LOD0 的交付预览图。
- `manifest.json`：坐标系、PBR、烘焙光照、LOD、输入输出和依赖定义。

目录中的 `star-candy-rabbit.glb`、`star-candy-rabbit.lod1.glb` 和 `star-candy-rabbit.lod2.glb` 是 Forma AI 的原始导出源，用于重复执行增强脚本；交付到运行时应选择带 `.production.glb` 后缀的文件。

## 渲染约定

模型使用 Y 轴向上、-Z 朝前、米制近似单位。PBR 的基础色为 sRGB，金属度和粗糙度使用 0 到 1。`TEXCOORD_1` 按每个部件分配到独立图集格子，格子之间保留 8% 边距，因此部件之间不会互相覆盖。光照贴图使用固定方向光和环境遮蔽烘焙，动态光照仍可叠加。

`FORMA_lightmap` 是资产的增强元数据；不认识该扩展的 glTF 查看器仍能使用标准 metallic-roughness 材质和 occlusionTexture 打开模型。游戏或实时应用应根据 `manifest.json` 的距离阈值加载一个 LOD 文件，并在切换时复用同一材质和碰撞策略。

## 在 Forma AI 中编辑

启动发布版 Forma AI，打开 `star-candy-rabbit.scene.json`，即可继续通过 AI/MCP 修改 50 个部件。修改后需要重新导出 GLB，并重新运行仓库根目录的增强脚本，保证 `TEXCOORD_1`、烘焙光照和 manifest 与新模型同步。

```powershell
python tools\augment_glb.py `
  assets\models\star-candy-rabbit\star-candy-rabbit.glb `
  assets\models\star-candy-rabbit\star-candy-rabbit.production.glb `
  assets\models\star-candy-rabbit\star-candy-rabbit.lightmap.png
```

## 运行依赖

消费 GLB 只需要支持 glTF 2.0 metallic-roughness 的运行时。Forma AI 编辑需要 Windows 10 1809 或更高版本、发布目录中的 `FormaAI.exe`、随包 MCP Server 和 WebView2 Runtime。Python 增强脚本需要 Python 3.10 或更高版本与 Pillow：

```powershell
python -m pip install Pillow
```

GLB 文件的前四个字节应为 `glTF`，导入器应检查 manifest 中的 LOD 和 `TEXCOORD_1` 要求。`manifest.json` 是集成时的输入输出契约。
