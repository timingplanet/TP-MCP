# Changelog

## 1.1.0

Stable release promoted from native-qualified beta.8 without functional changes; final stable package smoke passed. Expanded world and avatar authoring, responsive recoverable editor workflows, safer prefab and Udon editing, and autonomous Light Volumes output observation. See [1.1.0 release notes](docs/RELEASE-1.1.0.md) for validation scope and remaining limitations.

## 1.1.0-beta.8

**Unpublished qualification candidate.** Fix Light Volumes settle/timeout ordering and background observation, report unchanged valid outputs without a recovery click, decouple terminal Bakery receipts from Light Volumes, and remove trusted C# permission from test receipt acknowledgement. Parse relevant timestamps using invariant culture. Retire obsolete one-off workflows and update release documentation. See [beta.8 notes](docs/RELEASE-1.1.0-beta.8.md).

## 1.1.0-beta.7

**Unpublished qualification candidate.** Remove mandatory human review dialogs from remote package/test recovery and normal direct Light Volumes output workflows. Observe persistent outputs automatically; support non-modal exact-job acknowledgement for uncertain lighting jobs. Retain permissions, input checks and no-replay semantics. See [beta.7 notes](docs/RELEASE-1.1.0-beta.7.md).

## 1.1.0-beta.6

**Unpublished qualification candidate.** Enable guarded direct Light Volumes atlas and shadow dispatch for 3.0.1, with a durable local completion-review lock. Retain beta.5 prefab, bake and callback fixes. Remove obsolete development handoff notes from the current tree. Native verification required. See [beta.6 notes](docs/RELEASE-1.1.0-beta.6.md).

## 1.1.0-beta.5

**Unpublished qualification candidate.** Extend narrow generated ProBuilder reference verification to ordinary reviewed prefab edits, record explicit bake cancellation evidence and isolate consecutive test callback jobs. See [beta.5 notes](docs/RELEASE-1.1.0-beta.5.md) for remaining native verification.

## 1.1.0-beta.4

**Unpublished feature-frozen candidate.** Detect unsaved expression revision conflicts, permit ordinary SDK parameter default edits while guarding customized representations, preserve omitted same-kind menu values, and clarify duplicate puppet axis errors. See [beta.4 notes](docs/RELEASE-1.1.0-beta.4.md) for native retest requirements.

## 1.1.0-beta.3

**Unpublished feature-frozen candidate.** Fix Udon variable getter overload resolution, reconcile terminal source compiler errors before reviewed repairs, and route explicit Udon compiler requests through bounded deferred dispatch with session receipts. See [beta.3 notes](docs/RELEASE-1.1.0-beta.3.md) for native retest requirements.

## 1.1.0-beta.2

**Unpublished feature-frozen candidate.** Fix translated world-space button label depth, inspect typed UnityEvent arguments, preserve lossless subasset IDs, skip generated text in collider audits and clarify scene blockers, capture scope and tool field guidance. See [beta.2 notes](docs/RELEASE-1.1.0-beta.2.md) for live retest requirements.

## 1.1.0-beta.1

**Unpublished feature-frozen testing candidate.** Updated read-only wire smoke and native avatar fixtures, guarded expression revision edits, corrected install guidance and comprehensive live QA runbook. See [beta.1 notes](docs/RELEASE-1.1.0-beta.1.md). No native validation claimed.

## 1.1.0-alpha.4

**Unpublished development candidate.** Recoverable request IDs and off-queue receipt lookups, compact project context and catalog index, bounded editor dispatch slices and wake coalescing, latency diagnostics, reflection search caching and stale reverse-scan evidence. See [alpha.4 notes](docs/RELEASE-1.1.0-alpha.4.md) for exact contracts and live QA.

## 1.1.0-alpha.3

**Unpublished development candidate.** SDK-aware expression costs and advanced-field preservation, PC/Quest parameter comparison, cycle-safe menu editing, typed animation transitions, clip binding audits, bulk blendshape editing and dynamics inventory. See [alpha.3 notes](docs/RELEASE-1.1.0-alpha.3.md) for compatibility limits and native QA.

## 1.1.0-alpha.2

**Unpublished development candidate.** Shared argument and batch preflight, asset/scene mutation safeguards, import and compile receipt hardening, and reviewed managed Udon cleanup. Explicit deletion confirmation and source-write permissions for project-wide compilation are intentional compatibility changes. See [release notes](docs/RELEASE-1.1.0-alpha.2.md) for safety limits and native QA.

## 1.1.0-alpha.1

**Unpublished development candidate.** Stable 1.0.16 remains the public supported release. This checkpoint addresses defects identified in live world creation and adversarial QA; native regression execution is required before declaring these fixes qualified.

### Prefab safety

- Collider audit emits explicit JSON null for eligible rows and groups only real skip reasons. Duplicate relative paths remain ineligible. Portable tests cover all eligible, all skipped, mixed and duplicate rows; native fixture exercises the response builder.
- ProBuilder audit reads authored positions and face triangle indices through optional public APIs, without rebuilding the saved asset. Eligible candidates report geometry SHA, vertex/triangle counts and require a persistent mesh export. Use `prefab.collider_mesh_preview {path,object_path,destination}` and `collider_mesh_create` with the exact token, GUID, revision and confirm. New unused Assets .asset path only. Then reacquire prefab identity/audit and call `collider_fix` with reviewed object_paths and collision_meshes mapping each ProBuilder path to its exported mesh asset. A separate child MeshCollider avoids ProBuilder-managed renderer/collider references; source geometry must match the clean persistent export exactly. Existing GUID and local IDs and observable references remain checked. Explicit PB repair compares authored geometry fingerprints for volatile generated render-mesh references; persistent and unrelated references remain strict. Refuses ambiguous names, unsupported geometry, existing collisions, nested instances and incompatible state. No automatic updates after future mesh edits: regenerate/review collision geometry manually. Native save/reopen/reinstantiate and reference checks required.
- Override listing distinguishes Unity default overrides and preliminary reviewable paths, not full applicability. Inspect the actual property before apply/revert.
- A second world descriptor is rejected before addition, including inactive descriptor owners in the active normal scene. Same-owner retry returns existing component. Existing invalid scenes must be repaired, not silently changed.

### Runtime observation and recovery

- Direct ClientSim teleport requires confirm, expected_domain and expected_scene_token from current local_player_position. Scenarios inherit their reviewed domain and scene token, reject stale explicit overrides and never replay a dispatched teleport.
- runtime_test.observe and scenario observe/wait_until support audio_volume (AudioSource component id), audio_playing (same) and udon_variable (live UdonSharp proxy component id and name; public serialized Bool, Int32, Single or non-null String, actual backing GetProgramVariable). Numeric min/max inclusive or expected plus optional absolute tolerance; no assertions of audible output or network replication. Read-only observation.
- Scenario interruption receipts identify write permission, compilation, import or pause and whether dispatch was marked. Udon array conversion errors include indexed property and expected type.
- Unity/UdonSharp import/compile and Play Mode transition diagnostics explicitly warn that project-wide callbacks may serialize unrelated assets. A disposable scene is not a project isolation boundary. No attempt to disable SDK recompilation or claim all incidental writes are captured. Compiler QA belongs in a separate project or backed-up clone.

### Ambient zones v2

- `ambient_zones_v2` is the new generated template. zone_plan defaults to metres, body (midpoint of local feet and tracked head), with head or feet selectable. Missing coincident head falls back to 0.8 m (body) or 1.6 m (head) above feet.
- Each zone uses `edge_metres` (0.01–20, default .5), independent of box dimensions; static orthogonal markers only, uniform sphere scale. Excessive fade relative to half-size produces a warning. Existing priority, ties, default remainder and lifecycle remain.
- Legacy `ambient_zones` source and normalized fields remain unchanged; select template_version=legacy when planning existing scripts. Providing an old edge_width without template_version infers legacy. Do not mix normalized and metre units or apply v2 fields to legacy scripts. No automatic migration of authored source.
- Synthetic API tests compile both generated templates, exercising floor-aligned tall rooms, sampling modes and equivalent horizontal/vertical metre fades; these are not UdonSharp compilation.

### Six-face cubemaps and schema usability

- `presentation.cubemap_preview/create` accepts path (old single-image workflow) or six face objects with face (+X,-X,+Y,-Y,+Z,-Z), path, optional rotate (0/90/180/270 clockwise), flip_x/flip_y (output axes after rotation). Equal square power-of-two imported LDR PNG/JPEG source faces 32–4096, new PNG strip destination; planned size <=2048, hardware max texture dimension checked. Explicit nearest-center resampling when reducing size. No HDR six-face conversion, no original importer modification, no native cubemap extraction or automatic reference replacement. Plan binds source revisions, transforms and settings; import verifies actual cube size/type. Inspect actual face orientation/seams and target compression before replacement.
- Expanded presentation settings descriptions, structured zone/face schemas, nested argument validation and indexed errors. Schema fallback still required for stale clients; transport cannot force a client to rediscover. No promise of automatic refresh.

### Remaining maturity work

Unpublished alpha, not feature-complete 1.1.0. Safe linked Udon asset teardown and dirty-import-artifact cleanup diagnostics remain for the safety/recovery checkpoint; do not weaken the conservative dependency gate. Avatar SDK, actual Unity semantic compile of this alpha, native fixtures, Udon externs, cubemap face orientation, ProBuilder collider save/reopen/instance, standalone/headset performance, long soak, bake/provider imports remain live qualification tasks. No real multiplayer automation requirement. Keep all project-specific QA details private.


## 1.0.16

### Local ambient zones

- New ambient_zones UdonSharp template, local only. Dedicated looping AudioSources, outdoor/default track, 1–32 normalized box or sphere markers, integer priorities, boundary weights, equal-priority weighted overlap and exponential crossfade.
- presentation.zone_plan validates active scene marker and source IDs, distinct sources, assigned clips, disabled play-on-awake and uniform sphere scale. Returns typed fields for the normal udonsharp.create → status → udon_behaviour.prepare/attach → set_fields flow. Re-resolve the plan after domain reload. activeZone and currentWeights are diagnostic fields; DebugZones logs the active index. No automatic attachment or network sync. All loops play locally even at zero weight; budget decoded audio and use dedicated sources. The controller validates wiring before starting, stops dedicated sources when disabled, and restarts them when re-enabled.
- Marker transform local volume is [-.5,.5] or radius .5, scale sets dimensions, rotation sets orientation. edge_width is normalized .001–.5, priority -10000–10000, gain 0–1, fade_seconds .02–30 is an exponential time constant, not an exact fade duration. Higher-priority zones suppress lower priorities; partial boundary weight fades to default.

### Presentation tool

- inspect reports camera, particle and reverb settings on a normal active-scene GameObject.
- camera_configure creates/configures a Camera: enabled, orthographic, field_of_view, orthographic_size, near, far, depth, culling_mask.
- reverb_configure creates/configures AudioReverbZone: enabled, preset, min_distance, max_distance; no custom User preset.
- particles_configure creates/configures a Shuriken ParticleSystem: duration, loop, play_on_awake, max_particles, lifetime, speed, size, color, rate, shape, radius, material_path. Explicit scalar changes replace corresponding curves; omitted modules remain intact.
- mixer_assign routes a specified AudioSource to an existing unique matching AudioMixerGroup (settings: source_id, mixer_path, group_path; or clear=true with source_id). Does not create/edit mixer assets.
- All scene mutations use confirm, current expected_domain and expected_scene_token, and Unity Undo; no prefab-instance editing through this tool. Reverb, mixer and camera behavior must be tested in the target VRChat client.

### Textures and animation

- texture_preview/create: reviewed new PNG gradient, radial, checker or solid texture, width/height power of two 32–2048, color_a/color_b, srgb, mipmaps. Uses compressed importer by default; optional compression=Uncompressed or CompressedHQ for precision or quality. Review masks and target format.
- cubemap_preview/create: original imported PNG/JPG/TGA/HDR/EXR image source and unused same-extension destination; copy source bytes, import as TextureCube with Unity automatic layout selection, max_size, srgb, mipmaps and compression. Verify imported type, review orientation, HDR and target compression before replacing references. Native .cubemap assets are never modified in place. Requires the original source image, not arbitrary native cubemap face extraction.
- animation.blend_tree_inspect/preview/create: exact layer and state name, existing Float parameter, unsynced layer, 2–16 standalone .anim clip paths, strictly ascending thresholds and optional time_scale. Add a new Simple1D state only, backed by a controller recovery copy and Undo; save explicitly. Preserve existing default state and verify child identity and state inventory. No existing state replacement, nested-tree authoring or transitions.

### Reliability and diagnostics

- Prefab collider audit enumerates actual mesh components, uses authored hierarchy activation and explicit per-object rejection reasons. include_skipped returns paged evidence including mesh path, enabled flag and activation. Repair still checks collision coverage, rigidbodies, LODs, nested sources, scale, mesh limits, identities and relevant dirty assets. Actual previously reported prefab cases require live retest.
- Benchmark render_coverage reports positive and zero draw counter samples, fraction, unavailable status and proximity to configured FPS target. These are counter samples, not exact rendered-frame counts. Positive-only draw statistics supplement the original metrics. No VSync or frame-cap change.
- Generated metallic/smoothness maps use compressed imports with a size cap based on generated dimensions. Native cubemap readiness rows explain source-based reconstruction.
- Health exposes cached catalog fingerprint and tool counts. Reconnect or review project.schema and use project.tool_call when client schemas remain stale; stateless HTTP cannot force a client refresh.

### Qualification

CI validates syntax, portable policies, source guards and packaging, not a full Unity or UdonSharp compile. Portable synthetic-API tests compile the actual generated ambient source as C# and exercise default, interior, priority, tie, edge, sphere, disabled-zone, lifecycle and invalid-wiring behavior. These do not establish UdonSharp extern support. Native Edit Mode fixtures cover prefab mesh audit on saved and isolated assets, draw coverage and template source shape. Verify actual Udon compilation, audio crossfades, particle visuals, reverb/mixer routing, texture orientation/compression and blend-tree round trips in Unity. VFX Graph, mixer graph creation, 2D/nested blend-tree creation and real multiplayer automation remain outside this release.

References: Unity 2022.3 TextureImporterGenerateCubemap and AnimatorController.CreateBlendTreeInController scripting APIs; VRChat UdonSharp performance guidance.


## 1.0.15

### Prefab and asset reliability

- Prefab hierarchy inspection safely handles objects without a LODGroup.
- Direct asset mutations require saved scenes and clean target/relevant authored dependencies, rather than a globally clean Assets inventory. Only narrowly identified importer-generated shader/font outputs are exempted as dependencies; dirty target assets and importer settings still block. Unrelated dirty assets are not saved or modified.
- Read-only collider audit inspects the saved prefab asset without loading editable contents or requiring writes or clean scenes; repair rechecks its mutation safeguards.
- Explicit allow_instance_override enables scene-only LODGroup changes on prefab instances with Undo and prefab override recording. No source prefab save.
- Prefab override actions accept exact target_path or target_global_id and source mismatch errors identify the actual source.
- New reverse_scan_start/status/cancel actions scan saved reverse dependencies in bounded editor-thread slices and report progress, partial results, timeout and cancellation. Old paged reverse_dependencies remains available. Results are domain-local and scans stop on project changes.

### Performance inventory

- Inspect unique mesh/texture editor-native memory, vertex/triangle counts, target texture importer configuration, material/shader groups, transparency and instancing indicators. Estimate current-format 2D/cubemap mip payload bytes separately; unsupported or oversized layouts report unavailable.
- Inspect LOD levels and their triangle instances, loaded lightmaps, non-baked and shadow-casting lights, static occlusion flags and camera settings. Flag increasing lower-detail geometry and unsupported editor shaders; report paths of non-baked lights.
- Read-only Play Mode benchmark: bounded sampling interval, CPU and GPU frame timing when available, main/render thread timing, frame intervals, FPS estimate, draw and batch counters, percentile summaries and editor memory. Stop on changed scene/domain, pause or exit. Unsupported counters report unavailable; counters initialize independently and failed frame timing does not invalidate frame interval samples. Report sample coverage, timing capability, graphics API, quality level, VSync and target frame rate. No settings changed.
- Preserve previous performance.audit and performance.texture behaviors.

### Upload readiness

- Combined active-scene report with local preflight, PC/Android review findings, saved dependency source file inventory and installed SDK public API availability.
- Inspect the byte size of an explicit existing project-local .vrcw/.vrca artifact. No SDK build, upload, platform switch, or scene mutation is performed.
- Android advice distinguishes world guidance from avatar component/shader restrictions, and links to current VRChat documentation.
- Source file totals are not compressed download estimates; editor memory and Play Mode timings are not headset results. Official SDK validation, bundle platform/scene provenance, compressed download estimates and headset testing remain separate requirements. Public SDK build APIs are detected, not invoked; the documented SDK workflow validates as part of a build, so TP-MCP does not substitute a speculative standalone validation call.

### Qualification

Portable tests cover dirty-scope policy and percentile calculations. Optional Unity Edit Mode fixtures cover absent LOD groups, unavailable timing summaries and known current-format texture payload sizes. Full Unity compilation and live workflow qualification are required before claiming native functionality is validated.

References: Unity 2022.3 FrameTiming API (https://docs.unity3d.com/2022.3/Documentation/ScriptReference/FrameTiming.html), VRChat Android optimization (https://creators.vrchat.com/platforms/android/quest-content-optimization/), Android limitations (https://creators.vrchat.com/platforms/android/quest-content-limitations/) and public SDK API (https://creators.vrchat.com/sdk/public-sdk-api/).


## 1.0.14

### Prefabs

- Inspect authored Assets prefabs, relative hierarchy paths, nested prefab roots, source links and LOD groups.
- Preview and save bounded local transform, active-state and LOD edits using isolated prefab contents, exact asset identity, a reviewed plan and explicit confirmation.
- Preview and create linked prefab variants at a reviewed destination without modifying the base or active scene.
- Inspect property overrides and review the exact current value via override_inspect; apply or revert an individual supported property on a selected instance using the matching plan token. Structural overrides, ambiguous targets and unsupported property types remain manual.
- Audit and repair eligible mesh colliders inside prefab assets. Skip nested prefab sources, existing collision coverage, Rigidbody/LOD ancestors and oversized meshes.
- Preserve source identity and report verification of pre-existing GUID/file-ID pairs and observed serialized component object references after saves. Reject ambiguous names and duplicate component types before direct asset edits. Keep local recovery copies; no silent rollback.

### Assets

- Inspect saved dependencies and paged reverse dependencies.
- List subasset GUIDs and local file IDs.
- Preview and perform confirmed native AssetDatabase moves/renames with GUID and loaded subasset identity verification; duplicate supported assets to a new path and GUID. move_preview returns operation- and destination-bound tokens.
- Require clean saved scenes and assets for direct asset operations, exact revision and GUID, safe Assets-relative paths, same extension and unused destination. Keep verified local recovery copies with a recovery.json receipt. Stream file checksums rather than allocating full asset files. Scripts, assemblies, Udon program assets, scenes and folders are excluded from move/copy.
- Asset operations are not scene Undo; path-based/dynamic references and deep-copying dependencies are outside their guarantees.

### LOD authoring

- New lod tool inspects and configures scene LODGroups; creates a group when absent.
- Validate strictly descending transition heights, unique renderer references and subtree ownership; recalculate bounds.
- Configure prefab LODGroups through reviewed prefab edits using prefab-relative renderer paths.
- LOD authoring does not generate simplified meshes.

### Runtime scenarios and diagnostics

- Interact calls the installed SDK's public UdonBehaviour.Interact() on an active enabled backing component in stable Play Mode. Custom Udon events are also supported as scenario steps, with exported-event verification when available and explicit unverified status otherwise.
- Scenario confirmation is inherited by teleport steps; explicit false is rejected.
- Schema fallback mismatch errors identify known_catalog_sha256 and the current catalog fingerprint.
- Direct dispatch is not actual player input or proof of gameplay effects; follow interactions with assertions.

### Qualification and limitations

CI checks source syntax, portable policies, packaging and integrity; Unity compilation, native prefab round trips, SDK interaction dispatch and real headset behavior require live qualification. Reverse dependency pages are saved AssetDatabase observations, not a transactional whole-project snapshot. Direct edits reject ambiguous prefab identities, including duplicate object names/component types and unverifiable serialized references; nested prefab source mutation is not implicit. Reference inspection is bounded and does not prove arbitrary runtime or string-based reference correctness. Optional Unity Edit Mode fixtures cover native prefab round trips, LODs, interaction argument mapping and confirmation; run them in a disposable saved project. Portable tests exercise plan identity, override paths and LOD range policy. VPM mutations and real multiplayer automation remain outside this release. Back up projects and close Unity before updating.


## 1.0.13

### Physics

- Native 3D raycasts and sphere, box and capsule casts return the closest hit in the active scene physics world.
- Sphere, box and capsule overlaps return bounded collider results with saturation indicators.
- Configurable upright player-clearance capsule estimates obstruction at a foot position; does not reproduce actual VRChat player physics.
- Read the current Unity 3D layer collision matrix.
- Create new physics materials and assign or clear shared collider materials.
- Inspect, add and configure fixed, hinge and spring joints; existing Rigidbody required, same-scene body references, confirmed scene edits use Undo.

### Automated testing

- Bounded Play Mode scenarios combine ClientSim teleportation, button invocation, observations and condition waits; stop on failed assertions, timeout, canceled job, revoked permission or changed scene/domain. Teleport is dispatched once and position can be observed over subsequent frames.
- Optional installed Unity Test Framework integration runs explicitly selected Edit Mode test names via its public API. Requires trusted editor access because tests execute code. Results report observed matching test names and statuses; mismatched global callbacks or interrupted jobs remain unknown. No package installation or automatic replay.
- All automated operations have bounded session receipts; no multiplayer verification claim.

### Reliability and recovery

- Incompatible queued import receipts from older versions are retired on migration rather than replayed. Source and program assets are not removed. Dispatched work with uncertain outcome is marked interrupted.
- Expire queued and asset-wait records independently of import dispatch, with pump attempts, dispatch counters and blocking reasons in health diagnostics.
- Control Center Activity exposes script import records, confirmed local cancellation and explicit reimport.
- Catalog-fingerprint-checked project.tool_call now supports ordinary built-in actions, excluding project, batch, editor_code and extensions; preserves strict nested schemas and local permissions.
- Optional lighting inspection and configuration resolve exact object paths or global IDs to a unique optional component; specify kind or component ID if ambiguous.
- Preserve existing package identities, opt-in settings and release history.

### Qualification

Source/portable tests and packaging CI are distinct from live Unity 2022.3 and SDK testing. Test Framework integration is optional, currently Edit Mode only, and depends on installed public API and managed callback support. Global test callbacks cannot establish unique run attribution if other test runs overlap; do not run other tests concurrently. Physics queries include additive scenes sharing a physics world and do not simulate frames. Direct VPM changes remain manual. Back up projects and save work before updating.


## 1.0.12

- Script import jobs expose real pending counts, use a shared bridge domain, have bounded undispatched timeouts and explicit cancellation. New-source reconciliation requires matching bytes, a concrete imported class and successful later compilation across a domain change; updates still require their normal import/compile evidence.
- Advanced editor code and installed-extension opt-ins persist per project until explicitly disabled. Parent scene/source permissions continue to gate use. Old compiled code jobs are not replayed.
- Bakery light creation accepts exact scene paths or global IDs. Last bake receipt has a project-scoped fallback; interrupted bakes remain unknown and are not replayed.
- Batch rejection identifies the zero-based offending index and action.
- Native Unity package inventory and conservative official-registry version review/install/update/remove with explicit local permission, exact version, unchanged manifest/graph, compatibility checks and already-resolved exact dependencies. VPM inventory is read-only; use VCC for VPM changes. No arbitrary Git/URL installs or dependency auto-upgrades.
- Public loaded API signature discovery, a limited catalog-fingerprint-checked fallback for stale client discovery, prefab root orientation evidence and additive parent-local yaw, and runtime position/movement assertions.
- Editor busy errors request a fresh main-thread wake; inspect health and script import evidence before retrying.

## 1.0.11 — Geometry, references and runtime testing

- Ensure default ProBuilder collision and report actual collider presence; preserve collider=none.
- Clarify collider repair root requirements and report skipped prefab roots and optional read-only candidates.
- Add closed lathe profiles, normalized angular UV projections and separate double-sided smoothing groups.
- Resolve uniquely compatible component references from live GameObjects, including arrays.
- Reawaken undispatched script imports and expand session receipt coverage and discovery; never automatically replay interrupted mutations.
- Add confirmed ClientSim local player teleport and position observation. Live Unity qualification pending.

## 1.0.10 — Scene identity and collision workflow

- Resolve component actions using exact owning GameObject path/global ID and unique component type. No stale ID auto-replay.
- Add scene_token and optional expected_scene_token guards; invalidate on scene reopen/close/change and accepted Bakery bake. Keep clean-scene and pending-write guards.
- Add conservative collider audit and confirmed selected-path mesh collider repair, with exclusions, scope and mesh budgets, grouped Undo.
- Add exclude_terrain and max_bounds_size for spatial bounds queries.
- Resolve a unique VizVid FrontendHandler from a scene object in its hierarchy; ambiguous targets fail.
- Creation smoothing_angle=0 is treated as no smoothing, including double-sided shapes. Positive-angle double-sided smoothing remains unsupported.

## 1.0.9 — Scene queries and VizVid authoring

- Add VizVid playlist inspection and confirmed append-only authoring for verified package proxies, validating offsets, parallel arrays, URLs and player indexes; preserve existing playlists and default playback. No generic protected-field bypass.
- Add active-scene renderer/collider world-AABB queries and lightweight component_types projection.
- Filter known incompatible shared author defaults per tool and report skipped defaults; invalid explicit fields still fail.
- Permit the two scoped VizVid playlist actions through batch, at most one append. Retain existing Bakery restrictions.
- New features require live Unity and VizVid testing. Client schema refresh and Sketchfab persistence qualification remain open.

## 1.0.8 — Package prefab and reload workflow

- Discover, inspect and instantiate prefab sources from registered installed packages without writing package assets. Package placement requires confirmation; save stays Assets-only.
- Preserve one verified completed Sketchfab GLB and its job ID across normal Unity domain reload in the same editor process. Recheck size, SHA-256, GLB format and license/provenance. No automatic network or import replay.
- Permit a restricted set of optional lighting operations through batch, with a 128-target limit, for stale client schema compatibility. Bake and other integration operations remain blocked.
- Live Unity testing confirmed 1.0.7 background Bakery dispatch, settings on add and bulk creation. New 1.0.8 functionality needs live Unity validation.

## 1.0.7 — Bakery workflow repair

- Route queued Bakery work through the existing main-thread deferred wake pump, with queue timing and vendor invocation evidence. Retain expiration and no automatic replay.
- Apply supplied settings when adding optional lighting components. Copy matching Unity Point/Directional light color and intensity on request, with explicit overrides.
- Add bounded lighting_add_many for Bakery lights with one Undo group and compact results. Existing Unity lights remain untouched.
- Live Bakery dispatch and brightness validation remain pending.

## 1.0.6 — Lighting workflow and authoring fixes

- Add scoped, Undoable static flag changes with preview and exclusions.
- Synchronize Standard emission directly from its RGB color, preserving GI mode; add explicit set_emission with GI selection.
- Compact GameObject inspect, string-null texture clearing, per-copy pattern rotations, optional packed reference arrays and actionable integer range errors.
- Existing Bakery reflection probe dispatcher remains available; no new unverified Unity all-probe bake API. Live Unity qualification pending.

## 1.0.5 — Unity compilation hotfix

- Correct the JObject conversion in Poly Haven job responses (CS0266).
- Rename the nested component inspection variable to avoid a C# local scope conflict (CS0136).
- Retain all 1.0.4 authoring features and package identity. Live Unity recompilation remains to be confirmed.

## 1.0.4 — AI-first authoring

- Promote the audited dev.2 source with stable version metadata and an immutable package timestamp.
- Native bulk authoring and patterns, compact/paged responses, material fixes, procedural geometry, lighting/probes, signage, reload receipts and stable references, asset acquisition and experimental hydraulic erosion.
- Sketchfab personal-token downloads and optional glTF importer support are implemented; live provider qualification remains pending.
- Stable-channel release; live Unity and MCP client testing remain separate validation steps. See docs/RELEASE-1.0.4.md for details.

## 1.0.4-dev.2 — AI authoring qualification candidate

- Fix scalar text scale in bulk preflight, bound dense mesh work across a build, return compact mesh-collider results, and create transient capture cameras with hide flags at construction.
- Add regression coverage for text scale, aggregate mesh limits and emission keywords. Unity compilation and live qualification remain required; no stable release/listing update.

## 1.0.4-dev.1 — AI-first authoring (unpublished development checkpoint)

- Add author.build/validate: shared defaults, symbolic parents, linear/radial/grid/point patterns, grouped Undo and compact results for up to 256 scene objects. Existing batch supports validation and continuation.
- Compact mutation and paged inspection responses, selective fields, packed terrain heights, stable exact paths and verified GlobalObjectIds, domain checks and catalog fingerprint summaries.
- Fix Standard material keywords, rendering modes and texture clearing/tiling. Add property-map editing, duplication, inline primitive assignment and bulk renderer assignment.
- Add editable hemispheres, revolved profiles, profile sweeps and lofts, bevel-on-create, smoothing by angle, metric UV projection and optional collider suppression.
- Add native light and reflection-probe creation, confirmed custom probe bake, TMP 3D signage, posed captures, component enable/remove and explicit asset refresh. Reuse existing optional Bakery bake dispatcher.
- Add one-step Poly Haven acquisition, restricted authorized Sketchfab GLB download/import with attribution, personal API token authentication by default with optional OAuth, and experimental hydraulic terrain erosion/ridge masks. Live Sketchfab qualification remains pending.
- See docs/1.0.4-AI-AUTHORING.md for API examples, limitations and live release gates. This development checkpoint is not published and has not passed Unity/Claude qualification.

## 1.0.3 — Native terrain authoring

- Add native TerrainLayer creation and assignment with tiled diffuse, normal and optional packed mask textures.
- Add bounded whole-terrain slope/elevation/noise painting, deterministic ridged terrain generation, circular summit plateaus, limited thermal talus relaxation, regional sculpting, heightmap resampling, RAW16/readable texture imports and renderer controls.
- Keep the existing height patch workflow and all 35 tool groups. Heavy terrain operations return summaries and are excluded from batch calls.
- Terrain rendering, texture blending, Undo and world-scale visual quality require live Unity qualification. This is not a full hydraulic erosion simulator.

## 1.0.2 — Upgrade, deferred jobs and client configuration

- Replace identical historical ZIP modification dates with unique, committed per-release timestamps while preserving deterministic rebuilds and previous published packages.
- Add regression coverage for equal-sized source changes and Windows .NET ZIP extraction metadata.
- Add pending-job-only editor wakes for script imports, explicit compilation and Poly Haven network/import jobs, without idle polling or changing editor preferences.
- Preserve verified Poly Haven downloads and queued import IDs across domain reload; recheck permissions before dispatch and never replay an interrupted import.
- Detect migrated Claude Desktop Windows data directories before legacy MSIX and roaming paths; preserve explicit file selection.
- Recover stale same-source script jobs on explicit reimport; expose a bounded compile timeout instead of an indefinite pending state. Fairly dispatch pending deferred job groups.
- Add opt-in ProBuilder arch arc-center placement, retaining default bounds-center placement.
- Add verified, Undoable spawn-list replacement with descriptor or owning GameObject IDs and a vrchat_world alias; generic array protection remains.
- Return compact component add/set and material assign results by default; response_detail=full restores the previous field detail.
- All 35 tools remain available. Live unfocused Unity, reload, SDK spawn replacement, ProBuilder placement and VCC upgrade qualification pending.

## 1.0.1 — Client compatibility update (published)

- Give Claude Desktop (Windows), Claude Code, Cursor, VS Code and Copilot dedicated configuration cards and backed-up JSON setup alongside Codex.
- Bundle a local Windows PowerShell stdio-to-HTTP adapter for Claude Desktop with no third-party dependencies or public listener.
- Preserve unrelated settings; refuse ambiguous/custom entries; allow alternate config paths. Document client-specific transport and restart behavior.
- Preserve all 35 tools, permission boundaries and existing package identity. Live client qualification pending.

## 1.0.0 — Stable promotion candidate

- Promote the qualified RC with the corrected Bakery queue-expiry test. Runtime code is identical except for the version constant.
- Document disk-to-VCC migration and stale Unity cache recovery.
- Preserve the legacy package ID and all 35 built-ins. Stable package and VCC verification pending publication.

## 1.0.0-rc.1 — Release candidate (published)

- Promote the 0.22.4 test compatibility fix into the first stable candidate, with the accepted 0.22.3 Control Center and all 35 MCP groups.
- Add approved public package author contact and correct VCC repository labels.
- Prepare an exact-CI prerelease draft for final VCC and Unity testing; stable promotion follows successful qualification.

## 0.22.4 — Unity test compatibility (unpublished)

- Replace three unsupported NUnit async assertions with bounded synchronous assertions over the same production reader; preserve exception types and cleanup of the pending read.
- Rename the stalled stream member to avoid hiding MemoryStream.Read.
- No runtime changes except the package/server version. Live VCC compile and EditMode tests pending.

## 0.22.3 — Native input styling (published preview)

- Match existing dropdown and text/number field input surfaces to the blue-gray dashboard palette, with teal focus outlines and consistent labels.
- Keep Unity-native control behavior and the screenshot-confirmed Overview layout. Place the Poly Haven website action below search.
- Live control styling and remaining page checks pending; no MCP tool or permission changes.

## 0.22.2 — Single Control Center and restored palette (unpublished)

- Restore blue-gray surfaces and teal accents with the compact 0.22.1 layout unchanged.
- Remove the obsolete IMGUI Classic Control Center and its footer button. Both current and legacy menu paths open the same UI Toolkit dashboard.
- Preserve package identity, dashboard GUID, permissions and all 35 tools. Live palette and full UI review pending.

## 0.22.1 — Screenshot-driven UI correction (unpublished)

- Keep grouped sidebar at normal docked widths, including the reported 579-pixel window; compact selector only below 400 logical pixels.
- Use neutral dark/light palette, outlined cards, compact header/footer, simpler navigation and overview. Keep server controls in summary instead of a duplicated full-width panel.
- Preserve 0.22.0 functionality. Live visual acceptance pending.

## 0.22.0 — RC usability source candidate (unpublished)

- Grouped responsive dashboard navigation, dedicated Lighting page, provider switcher for Poly Haven and Sketchfab, persistent notices, stacked form labels, clearer setup and advanced configuration controls.
- Follow-up: preserve Sketchfab cursor filters and selectable discovery history; gate Poly Haven buttons against existing permissions, prevent intermediate/invalid port writes, and preserve foldouts across refresh.
- No new tools or permission changes. Final Unity compile and visual qualification pending; see [RC UI checklist](docs/RC-UI-CHECKLIST.md).

## 0.21.0 — lighting expansion (preview candidate, unpublished)

- Optional Bakery component discovery, guarded authoring and experimental tracked lightmap/probe/reflection-probe dispatch using vendor public APIs.
- Optional VRC Light Volumes component authoring, supported serialized configuration and AudioLink target binding. Unity Progressive volume output was verified with Light Volumes 3.0.1. Direct MCP atlas and shadow automation is disabled pending reliable asynchronous lifecycle tracking; use the vendor Inspector.
- Lighting capability diagnostics in the existing Integrations dashboard and 35-tool catalog; no new required package dependencies.
- Includes qualification follow-up for CoreModule reference candidates, NDMF preview diagnostics and explicit UTF-8 validation. NDMF additive preview remains a bake blocker, not a proven isolation fix.

- Matched Bakery volume settings to the installed serialized API and exposed AudioLink enum options. Optional UdonSharp lighting writes use the SDK proxy and backing behaviour.
- Added scene readiness and generated texture diagnostics. Addressed duplicate UnityEngine type definitions seen in live trusted C# compilation by selecting modular references.

- Bound the deferred Bakery dispatch window so a stale queued job cannot start when Unity regains focus.

- Live qualification: Bakery 1.98 authoring/lightmaps/reflections and mutual exclusion, Light Volumes 3.0.1 Progressive texture/atlas generation and Udon backing values, AudioLink 3.1.2 authoring and invalid-band rejection, and trusted C# static-flags execution passed. Probe-only completion and runtime audio remain unqualified.

- Release hardening: bounded HTTP handler admission and total request-body deadline, strict JSON media type and UTF-8 validation, and portable C# behavioral tests linked to production sources on Windows/Linux CI. Unity transport smoke remains outstanding.

## 0.20.1 — hardening patch (published preview)

Scope approved by the maintainer: background responsiveness, localhost/Host diagnostics, EditMode tests, documentation and description fixes, plus two small corrections (invalid scene handle in the bake gate, extension registration diagnostics). No new tools, actions or permissions. All 35 built-in tools, the package ID `com.timingplanet.projectbridge`, MCP server name `project-bridge`, assembly name, every existing Unity `.meta` GUID, EditorPrefs keys, token, port and Codex config format are unchanged. Licence remains MIT.

### Changed

**Background responsiveness** (`BridgeServer.cs`, new `EditorWake.cs`)
- After a request is queued, the HTTP worker calls `EditorWake.Request()`, which (a) posts one coalesced callback to Unity's main-thread `SynchronizationContext` that drains the queue, and (b) on Windows posts a `WM_NULL` thread message to the editor's main thread to end an idle message wait. No Unity API is called off the main thread.
- Queue draining moved into `DrainQueue(source)`, shared by `EditorApplication.update` (unchanged fallback) and the wake callback, with a reentrancy guard. There is still exactly one execution path (`Rpc.Handle`) and the same per-tick limit of 4.
- `project.health` now reports `queue_wait_ms` (last/median/max, over-1-second count, per source `update` vs `wake`, 64-sample window), `editor_wake` (which mechanisms are active, callback and message counters), `canceled_before_start` and `result_unknown_after_start`.
- Unchanged: the 5-second "canceled before execution" window, the 25-second "result unknown" window, `Work.Begin/Cancel` compare-and-swap, epoch checks, the busy/compiling guard and the queue limit of 64.

**Transport admission** (new `RequestGuard.cs`, `BridgeServer.cs`)
- Loopback, Origin and Host checks moved into a pure, unit-tested `RequestGuard` (no Unity API). Check order is unchanged: non-loopback, then browser Origin, then Host.
- `Host: localhost:<port>` (case-insensitive) is now accepted alongside `127.0.0.1:<port>`. Every other host, including rebinding-style names (`localhost.attacker.example`, `127.0.0.1.nip.io`), is still rejected.
- 403 responses now carry a JSON body `{error, reason, hint}` with `reason` ∈ `non_loopback_client`, `browser_origin`, `host_mismatch`. The body never echoes request headers, the path or the token. Previously the body was empty.

**Bake gate** (`EnvironmentOps.cs`)
- `start_bake` now rejects an invalid scene handle explicitly ("Scene setup contains an invalid scene handle…") instead of counting it as a normal scene. 0.20.0 also rejected this case, but with the misleading "open only one … normal scene" message. Net behavior is unchanged: still rejected, but now with an accurate reason.

**Extension registration** (`BridgeExtensions.cs`)
- Declaration validation extracted into `Definition(method, attribute)`, registration policy into `Register(...)`, argument checks into `ValidateArguments(...)`. Validation rules and invocation are unchanged.
- Problems now read `Namespace.Type.Method [ext_name]: reason` instead of only the method name.
- Duplicate names: still excluded entirely, but the issue now lists every declaring `Type.Method` and no longer depends on discovery order to report them.

**Descriptions and instructions** (`ToolCatalog.cs`, `Rpc.cs`)
- `lighting` no longer says "no bake automation". It now states that it does not bake and points to `environment.start_bake/bake_status/cancel_bake`.
- Server `instructions` now state that confirm flags and expected hashes/GUIDs are not human approval, and to use host `127.0.0.1`.

**Documentation**
- README (both copies): new *Security model* section (the local Permissions page is the only authorization boundary; confirmation flags, expected hashes and asset identities guard against accidents and are not approval; trusted C# and extensions run with full Editor privileges and are not sandboxed; per-domain revocation; the `AssemblyBuilder` obsolescence note; transport rules), a *Responsiveness and recovery* section, EditMode test instructions, duplicate-extension wording, and `127.0.0.1` connection guidance.
- TESTING.md replaced with the 0.20.1 live plan; the 0.20.0 plan was moved to `docs/archive/0.20.0-TESTING.md`. RELEASE-GATES.md and CLAUDE-HANDOFF.md updated.

### Added
- `com.timingplanet.projectbridge/Tests/Editor/`: the `TimingPlanet.ProjectBridge.Editor.Tests` assembly (Editor only, `UNITY_INCLUDE_TESTS`, `autoReferenced:false`) with 90 NUnit cases across `ArgumentValidationTests`, `CatalogTests`, `ClientConfigTests`, `ExtensionRegistrationTests`, `PathGuardTests`, `ReleaseVersionTests` and `TransportGuardTests`.
- `Editor/AssemblyInfo.cs`: `InternalsVisibleTo` for that test assembly only.
- `tests/Test-Responsiveness.ps1`: a read-only live probe for the four editor window states, plus the Origin and localhost probes.
- 0.20.1 section in `tests/validate_source.py`; `tests/Test-Bridge.ps1` and `Test-Extensions.ps1` now expect version 0.20.1.

### Design decisions and tradeoffs

1. **Why not `EditorApplication.QueuePlayerLoopUpdate`.** I investigated it as proposed and left it out. It is a Unity API, so it cannot be called from the HTTP worker, which is the only place that knows a request arrived. Calling it from the main thread is pointless, because that code is already awake. It also requests a player-loop/scene update, which can cost Scene and Game view work, rather than ending the editor's idle wait. The wake path therefore uses mechanisms that are safe to call from a worker thread: a `SynchronizationContext.Post` and, on Windows, `PostThreadMessage`.
2. **The wake-up is a hypothesis with built-in evidence, not a proven fix.** If Unity drains its main-thread context only once per editor tick, the callback alone cuts latency by at most one tick. The Windows thread message is the part that can end a throttled idle wait, but whether Unity's idle wait is message-interruptible is not documented, so it must be measured. That is why `queue_wait_ms.by_source` and the cancellation counters exist: Codex's four-state runs will show whether requests are served by `wake` or by `update`, and whether cancellations disappear. On macOS and Linux only the callback is active.
3. **No CPU cost when idle.** Nothing polls or repaints. Work happens only when a request arrives: one coalesced callback (an atomic flag prevents piling up) and one thread message. No Unity preferences are read or changed. Interaction Mode changes in the live test are made manually by the tester and restored afterwards.
4. **`localhost`: accept the Host header, but no `localhost` listener.** Earlier I proposed "accept `localhost`". Reading the HTTP stack showed that is not enough on its own. Unity's Mono `HttpListener` matches the Host header against its registered prefixes and, as far as I can tell from Mono's source, answers HTTP 400 "Invalid host" itself, before TP-MCP runs, when only `127.0.0.1` is registered. Registering an `http://localhost:<port>/` prefix would fix that, but Mono resolves that name when binding and can fall back to `IPAddress.Any` if resolution fails. That would expose the port to the network and trigger firewall prompts, and `localhost` may also resolve to `::1`. I judged that unacceptable for a security-sensitive local endpoint. So TP-MCP's own check now accepts `localhost` (harmless for DNS rebinding and consistent if the stack ever passes it through), the docs and diagnostics steer users to `127.0.0.1`, and the live probe records what Unity actually returns. If you want real `localhost` support later, the safe design is a second, separately supervised listener bound only after verifying that the name resolves exclusively to loopback addresses. I'd suggest that for after 1.0.
5. **Pure classes for testability.** `RequestGuard` and `LatencyWindow` contain no Unity calls, and extension validation became static functions over `MethodInfo` plus the attribute. Tests build attribute instances directly and never apply `[BridgeTool]`, so test fixtures cannot appear as live tools.
6. **Test assembly isolation.** The `UNITY_INCLUDE_TESTS` constraint, `autoReferenced:false` and an Editor-only platform mean ordinary users get no runtime or build dependency, and the test framework is not added to `package.json`. Whether a VCC (embedded) install compiles the tests without `testables` is recorded in the live test. Either outcome is harmless. Tests call only pure functions or validation paths that throw before dispatch. They never write files or call `ClientConfig.Apply`, and the path tests use `create:false` with a non-existent folder.
7. **Conservative scene handling.** An invalid scene handle is rejected rather than ignored, to preserve 0.20.0's fail-closed bake gate.
8. **Not changed on purpose:** the 5-second pre-execution window (wait for the queue-wait data first), per-call human approval (deferred to post-1.0 by agreement), the deprecated `AssemblyBuilder` (documented, not replaced), and dense single-line formatting in untouched files (a mechanical reformat is best done after 1.0 as an isolated commit).

### Verification performed for this patch (outside Unity)
- `tests/validate_source.py`: all historical guards plus the new 0.20.1 guards pass. Three historical guards were updated to follow refactored code: `Entries.Remove(attr.Name)` → `entries.Remove(group.Key)`, the Editor file count 35 → 38, and the version strings.
- `python -m unittest` (`test_release.py`, `test_vpm.py`): 4 tests pass. `tools/build_vpm.py` produces a byte-identical ZIP on rebuild.
- EditMode tests compiled with Mono `mcs` against Newtonsoft.Json 13.0.3 and NUnit 3.14.0, run with NUnitLite on Mono: **87/87 pass**. The harness compiles the real `RequestGuard.cs`, `EditorWake.cs`, `ClientConfig.cs`, `ReleaseUpdates.cs` and `BridgeExtensions.cs`, plus `ToolCatalog.ValidateArgument`, `ToolCatalog.Required` and `EditorOps.AssetPath` extracted verbatim, against minimal Unity stubs. `CatalogTests` (3 cases) needs the real catalog and was not run.
- Mutation check: six deliberately injected bugs (Origin check removed, any host accepted, duplicates allowed, multiline TOML accepted, prerelease ordering broken, latency window miscounted) were each caught by at least one test.
- All modified and new C# files parse with `mcs --parse`. The baseline files that fail `mcs` parsing (newer C# syntax) fail identically in 0.20.0 and were not touched.
- Not performed: a Unity compile, a Unity Test Runner run, any live MCP or editor test, and PowerShell execution (no PowerShell available in this environment).
