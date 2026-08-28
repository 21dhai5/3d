---
name: forma-scenes
description: Reads and organizes the live scene in the Forma AI Windows application through MCP. Use when the user asks to inspect the current 3D scene, rename it, clear it, change its background or grid, or fit the model in view.
---

# Forma Scenes

## Workflow

1. Use `scene_get` as the source of truth for the live model shown in Forma AI.
2. Use `scene_update` for scene name, background (`studio`, `light`, or `dark`), and grid visibility.
3. Use `scene_clear` only when the request explicitly requires removing all parts or starting over.
4. Use `scene_fit_view` to restore the overview after model layout changes.

The running Forma AI window is required. If a tool reports that it cannot connect, ask the user to start `FormaAI.exe` and keep the model window open.
