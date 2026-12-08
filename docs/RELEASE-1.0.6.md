# TP-MCP 1.0.6 — Lighting workflow and authoring fixes

Improves lighting preparation, material editing, object inspection and bulk authoring.

## Highlights

- gameobject.static_set: choose exact target_path or id, static_add/static_remove (ContributeGI, BatchingStatic, ReflectionProbeStatic, OccluderStatic, OccludeeStatic), recursive, renderer_only, exclude_paths, validate_only, confirm. Preview first; explicitly exclude moving or interactive geometry. Preserves unrelated flags and uses Undo. Does not save or bake.
- material.set_emission: value is HDR RGB/RGBA, emission_gi is preserve/none/baked/realtime. Standard keywords follow nonblack emission RGB; existing edits also sync. Literal "null" clears texture properties only.
- gameobject.inspect response_detail=compact returns local transform and component identities without duplicate world transforms. Full default remains compatible; fields selects exact fields.
- author patterns accept rotations per copy or rotation_start/rotation_step. Cannot combine these with orient or item rotation. refs_format=arrays returns indexed IDs with null failures; flat is still default.
- ProBuilder integer range errors include allowed range.

Example static preview (choose verified path and exclusions):
```json
{"action":"static_set","target_path":"Observatory","recursive":true,"renderer_only":true,"static_add":["ContributeGI","BatchingStatic","ReflectionProbeStatic"],"validate_only":true}
```
Inspect affected scope, supply exact exclude_paths for moving subtrees, then set validate_only=false and confirm=true. Never assume all architectural descendants are stationary. Existing integrations.bakery_start with bake_mode=reflection_probes remains available under its saved-scene/confirmation guards. Double-sided angle smoothing, LODGroup authoring and a dedicated native bulk probe bake remain open.

## Upgrade and validation

Save and close Unity, update via VCC, reopen Unity and restart your MCP client. CI is source/portable validation, not live Unity execution. Verify the changes in a backed-up project before baking.
