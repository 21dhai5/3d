---
name: forma-export
description: Exports the live Forma AI model through MCP as GLB or editable scene JSON. Use when the user asks Codex to save, deliver, or export the model displayed in Forma AI.
---

# Forma Export

## Workflow

1. Call `scene_get` and confirm the live scene contains the intended model.
2. Resolve an absolute destination path inside the user-requested project or output folder.
3. Use `export_glb` for a portable glTF 2.0 binary model.
4. Use `export_scene_json` when the scene must remain editable in Forma AI.
5. Return the exact exported path.

Do not claim STEP, OBJ, STL, or Blender export. Those backends are not currently implemented. Never change a file extension to imitate another format.
