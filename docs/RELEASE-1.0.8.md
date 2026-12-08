# TP-MCP 1.0.8 — Package prefab and reload workflow

Adds package prefab placement, Sketchfab download recovery and lighting batch support. Live Unity testing of 1.0.7 confirmed deferred Bakery dispatch with Unity unfocused, settings on creation and bulk light creation.

## Package prefab sources

Use prefab package_list with path="Packages" and name="VVMW" to discover registered package prefab paths, or restrict path to Packages/<package-id>[/folder]. Use exact returned paths with prefab inspect or prefab instantiate (confirm=true). Normal Assets prefabs and imported models retain their existing behavior. Package sources are read-only; prefab.save still requires a new Assets path. Author prefab items accept the same source and confirmation.

Example (discover first; never guess a package path):
```json
{"action":"package_list","path":"Packages","name":"VVMW","limit":50}
```

## Sketchfab

A verified completed download and its job ID can be restored following normal domain reload in the same Unity process, e.g. installing a glTF importer. The GLB is staged under Library and revalidated (bounded size, SHA-256, GLB format, provenance/license) before restoring. Search and info jobs remain domain-local. No credentials or signed URLs are persisted. No in-flight download or partial import is automatically replayed. Editor restart/crash recovery is not promised; previously lost jobs cannot be recovered by updating. Install a compatible glTF importer locally, then inspect sketchfab.jobs before import.

## Stale client schema workaround

The existing batch tool admits only integrations lighting_add, lighting_add_many, lighting_configure and lighting_inspect, under their normal scene/confirmation/write guards, up to 128 lighting targets per batch. Bake and other integration actions remain excluded. This permits the new copy_unity_light argument to pass through an existing generic arguments object if the client accepts batch. It does not change the client's cached schema; reconnect your MCP client after an upgrade. No transport-level schema notification support is claimed.

## Upgrade and validation

Save the scene before updating through VCC. Live Unity/package prefab placement and reload recovery must be confirmed. This update does not automatically modify scenes or install packages. Spotlight conversion and LODGroup authoring are not included.
