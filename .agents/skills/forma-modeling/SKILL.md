---
name: forma-modeling
description: Generates and edits 3D models in the running Forma AI Windows application through its MCP modeling tools. Use when the user asks Codex to create, assemble, resize, rotate, add, remove, or reshape a model shown in Forma AI.
---

# Forma Modeling

## Workflow

1. Call `scene_get` before changing an existing model.
2. Decompose the requested object into the supported primitives: `box`, `sphere`, `cylinder`, `cone`, and `torus`.
3. For a new multi-part model, call `modeling_build_scene` once with the complete part list. This keeps validation and undo atomic.
4. For focused edits, use `modeling_add_primitive`, `modeling_update`, or `modeling_remove` with IDs returned by `scene_get`.
5. Call `scene_fit_view` after structural changes.
6. Read `scene_get` again only when needed to verify exact IDs or final state.

## Geometry Rules

- Treat Y as up and keep the lowest visible surface at or above Y = 0.
- Use stable, descriptive ASCII IDs such as `base`, `left-leg`, or `shade-ring`.
- Use meter-like units and keep the model near the origin.
- Give thin parts enough thickness to remain visible from the overview camera.
- Prefer one atomic build over a long sequence of add calls.
- Report unsupported freeform surfaces honestly; approximate them only when that still meets the user's intent.
