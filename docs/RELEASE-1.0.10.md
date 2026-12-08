# TP-MCP 1.0.10 — Scene identity and collision workflow

Improves scene targeting and collision workflows, making it easier to identify components reliably, avoid stale scene edits and add missing mesh colliders safely.

## Highlights

- **Component targeting:** Inspect, set, enable or remove components: exact target_path or target_global_id plus component_type selects a unique component. add uses the owning object and type. Ambiguous types require fresh instance IDs. No old ID recovery is inferred.
- **Scene identity protection:** Built-in object results carry scene_token beside domain. Pass expected_scene_token on scene-authoring requests, including batch and integrations, to reject stale scene identity (STALE_SCENE, executed=false at top-level). Bakery acceptance invalidates the token conservatively, and scene open/close/active changes also invalidate it. Save changes, bake separately, wait for terminal status, resolve paths again. Existing clean-scene and write-blocking checks remain. Tokens do not reserve or lock arbitrary future scene edits.
- **Collider audit:** gameobject collider_audit: exact root target_path or id; min_size (longest world bounds side), exclude_paths (exact subtrees), limit/offset. Returns candidate paths and estimated triangles. It is not a guarantee a missing collider is a bug.
- **Collider repair:** gameobject collider_fix: same root and filters, target_paths explicitly selected from audit, expected_scene, current expected_scene_token, confirm=true. Up to 128 objects, 500000 total triangles, 100000 per mesh. Only enabled ordinary MeshRenderer/MeshFilter objects; skips prefab instances, rigidbodies, LODGroups and existing ancestor/descendant collider coverage. Uses non-convex MeshCollider and grouped Undo. Review intended solid stationary objects; never blindly select glass, triggers, moving or decorative parts. No automatic save. Actual collision requires live testing.
- **Spatial queries:** scene find_in_bounds: exclude_terrain=true or max_bounds_size (longest dimension, meters) excludes oversized matching bounds.
- **VizVid:** integrations vizvid_playlist_inspect/append: accept live component or GameObject ID or exact target_path; select nearest unambiguous frontend in hierarchy; fail if multiple.
- **ProBuilder:** Creation smoothing_angle=0 now means no smoothing; positive-angle double-sided smoothing remains unsupported.

## Upgrade and validation

Live testing of 1.0.9 confirmed bounds queries, component type summaries, VizVid inspection and ProBuilder prefab round trips. Playlist append, shared default filtering and Sketchfab reload recovery still need live qualification. This update does not automatically modify scenes, install packages or refresh client schemas. Closed lathe profiles and spherical/cylindrical UVs are intentionally deferred pending a focused geometry pass. CI does not execute Unity or VRChat.
