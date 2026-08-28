---
name: forma-materials
description: Applies colors and physically based material values to parts in the running Forma AI Windows application through MCP. Use when the user asks to recolor a 3D model or change its metal, matte, glossy, or rough appearance.
---

# Forma Materials

## Workflow

1. Call `scene_get` to obtain current part IDs and material values.
2. Select explicit part IDs unless the user clearly requests an overall material change; use `*` only for the whole model.
3. Call `material_apply` with a `#RRGGBB` color and values from 0 to 1 for metalness and roughness.
4. Preserve unspecified material fields.

## Material Guidance

- Painted plastic: low metalness, medium roughness.
- Brushed metal: high metalness, medium roughness.
- Polished metal: high metalness, low roughness.
- Fabric or rubber: low metalness, high roughness.
- Do not claim texture-map support; the current engine exposes color, metalness, and roughness.
