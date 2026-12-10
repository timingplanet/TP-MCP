# TP-MCP 1.1.0-alpha.1 — VRChat maturity, initial reliability checkpoint

**Unpublished development candidate.** Stable 1.0.16 remains the public supported release. This checkpoint addresses defects identified in live world creation and adversarial QA; native regression execution is required before declaring these fixes qualified.

## Prefab safety

- Collider audit emits explicit JSON null for eligible rows and groups only real skip reasons. Duplicate relative paths remain ineligible. Portable tests cover all eligible, all skipped, mixed and duplicate rows; native fixture exercises the response builder.
- ProBuilder audit reads authored positions and face triangle indices through optional public APIs, without rebuilding the saved asset. Eligible candidates report geometry SHA, vertex/triangle counts and require a persistent mesh export. Use `prefab.collider_mesh_preview {path,object_path,destination}` and `collider_mesh_create` with the exact token, GUID, revision and confirm. New unused Assets .asset path only. Then reacquire prefab identity/audit and call `collider_fix` with reviewed object_paths and collision_meshes mapping each ProBuilder path to its exported mesh asset. A separate child MeshCollider avoids ProBuilder-managed renderer/collider references; source geometry must match the clean persistent export exactly. Existing GUID and local IDs and observable references remain checked. Explicit PB repair compares authored geometry fingerprints for volatile generated render-mesh references; persistent and unrelated references remain strict. Refuses ambiguous names, unsupported geometry, existing collisions, nested instances and incompatible state. No automatic updates after future mesh edits: regenerate/review collision geometry manually. Native save/reopen/reinstantiate and reference checks required.
- Override listing distinguishes Unity default overrides and preliminary reviewable paths, not full applicability. Inspect the actual property before apply/revert.
- A second world descriptor is rejected before addition, including inactive descriptor owners in the active normal scene. Same-owner retry returns existing component. Existing invalid scenes must be repaired, not silently changed.

## Runtime observation and recovery

- Direct ClientSim teleport requires confirm, expected_domain and expected_scene_token from current local_player_position. Scenarios inherit their reviewed domain and scene token, reject stale explicit overrides and never replay a dispatched teleport.
- runtime_test.observe and scenario observe/wait_until support audio_volume (AudioSource component id), audio_playing (same) and udon_variable (live UdonSharp proxy component id and name; public serialized Bool, Int32, Single or non-null String, actual backing GetProgramVariable). Numeric min/max inclusive or expected plus optional absolute tolerance; no assertions of audible output or network replication. Read-only observation.
- Scenario interruption receipts identify write permission, compilation, import or pause and whether dispatch was marked. Udon array conversion errors include indexed property and expected type.
- Unity/UdonSharp import/compile and Play Mode transition diagnostics explicitly warn that project-wide callbacks may serialize unrelated assets. A disposable scene is not a project isolation boundary. No attempt to disable SDK recompilation or claim all incidental writes are captured. Compiler QA belongs in a separate project or backed-up clone.

## Ambient zones v2

- `ambient_zones_v2` is the new generated template. zone_plan defaults to metres, body (midpoint of local feet and tracked head), with head or feet selectable. Missing coincident head falls back to 0.8 m (body) or 1.6 m (head) above feet.
- Each zone uses `edge_metres` (0.01–20, default .5), independent of box dimensions; static orthogonal markers only, uniform sphere scale. Excessive fade relative to half-size produces a warning. Existing priority, ties, default remainder and lifecycle remain.
- Legacy `ambient_zones` source and normalized fields remain unchanged; select template_version=legacy when planning existing scripts. Providing an old edge_width without template_version infers legacy. Do not mix normalized and metre units or apply v2 fields to legacy scripts. No automatic migration of authored source.
- Synthetic API tests compile both generated templates, exercising floor-aligned tall rooms, sampling modes and equivalent horizontal/vertical metre fades; these are not UdonSharp compilation.

## Six-face cubemaps and schema usability

- `presentation.cubemap_preview/create` accepts path (old single-image workflow) or six face objects with face (+X,-X,+Y,-Y,+Z,-Z), path, optional rotate (0/90/180/270 clockwise), flip_x/flip_y (output axes after rotation). Equal square power-of-two imported LDR PNG/JPEG source faces 32–4096, new PNG strip destination; planned size <=2048, hardware max texture dimension checked. Explicit nearest-center resampling when reducing size. No HDR six-face conversion, no original importer modification, no native cubemap extraction or automatic reference replacement. Plan binds source revisions, transforms and settings; import verifies actual cube size/type. Inspect actual face orientation/seams and target compression before replacement.
- Expanded presentation settings descriptions, structured zone/face schemas, nested argument validation and indexed errors. Schema fallback still required for stale clients; transport cannot force a client to rediscover. No promise of automatic refresh.

## Remaining maturity work

Unpublished alpha, not feature-complete 1.1.0. Safe linked Udon asset teardown and dirty-import-artifact cleanup diagnostics remain for the safety/recovery checkpoint; do not weaken the conservative dependency gate. Avatar SDK, actual Unity semantic compile of this alpha, native fixtures, Udon externs, cubemap face orientation, ProBuilder collider save/reopen/instance, standalone/headset performance, long soak, bake/provider imports remain live qualification tasks. No real multiplayer automation requirement. Keep all project-specific QA details private.
