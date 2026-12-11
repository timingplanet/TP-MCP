# TP-MCP technical documentation

For installation and setup, see [the installation guide](INSTALL.md). For current validation evidence, see [release gates](../RELEASE-GATES.md). For optional lighting integrations, see [lighting](LIGHTING.md). This guide describes the 0.21.0 source candidate, not a claim that all features have been qualified or published.

## Capabilities and limitations

- 35 grouped built-in tools: scene and object editing, materials, asset/importer workflows, animation, UdonSharp, VRChat descriptors, networking and UI, expressions, PhysBones/Contacts, runtime inspection, performance, and local heuristic preflight. SDK checks are not official build validation. Save explicitly; reacquire instance IDs after reload and scene switches.
- Optional ProBuilder native geometry, Poly Haven CC0 asset discovery/import, Sketchfab public or personal-token metadata discovery, and installed Modular Avatar, VRCFury, AudioLink and NDMF integrations. Sketchfab downloading and dedicated VRCFury feature authoring are not implemented. Multi-material automatic Poly Haven reconstruction is limited. No VRChat uploading.
- Modular Avatar append configuration and the generated descriptor FX controller were verified in 0.19.1; arbitrary SDK/emulator playable graphs and evaluated merged toggle behavior are not guaranteed accessible. `runtime_test.animator_info` and `playable_graph` only describe observable controllers. Never infer actual animation output from authored data.
- Lighting operations require confirmation, a saved clean normal scene and explicit acknowledgement of asset changes. Unity-classified previews are excluded from the bake gate; additional normal scenes are rejected, and since 0.20.1 an invalid scene handle is rejected with its own explanation instead of being miscounted as a normal scene. Existing lighting data is protected separately. Bake completion and detach are not fully live-qualified; detaching a newly created reference is not rollback and does not delete generated data.
- Asset cleanup is dependency-guarded and moves supported assets to OS trash. Unknown unsaved dependencies and dirty scenes can block cleanup. No broad automatic source/lighting asset deletion.

## Security model

In addition to the secret endpoint token, tool permissions are controlled locally: Tools > TP-MCP > Control Center > **Permissions**, operated by a person at the Unity editor. Scene writes, scoped/wide source writes and external providers have separate controls. Anyone or anything holding the private endpoint URL (it contains a secret token) can use every tool those permissions allow, so keep the endpoint local and rotate the token if it leaks.

**Confirmation flags are not approval.** Arguments such as `confirm:true`, `allow_lighting_changes`, `allow_existing_lighting`, `expected_sha256`, `expected_guid`, `expected_scene` and `expected_revision` are supplied by the MCP client — usually the AI model itself. They protect against *accidental, stale or mistargeted* mutations (wrong asset, outdated inspection, an unintended retry). They are not independent human approval, do not authenticate anyone, and do not stop a misled, prompt-injected or malicious client that already has the endpoint. MCP clients may offer their own per-call approval prompts; TP-MCP does not provide per-call human approval in 1.0 (planned as an optional post-1.0 feature).

**Trusted C# and installed extensions are full-privilege editor code.** `editor_code` and `ext_*` extension tools run inside the Unity Editor process with the same rights as Unity and your user account: they can read, change or delete files, access the network and read local credentials. They are **not sandboxed**, cannot be safely interrupted, and have no automatic rollback. Each requires scene and source write permission plus an explicit local opt-in that is revoked on every domain reload. Keep them disabled unless needed and never install untrusted extensions. `editor_code` compiles with Unity's `AssemblyBuilder`, which Unity has marked obsolete; it works on the supported 2022.3 line and must be re-qualified for any future Unity major version.

**Transport.** The listener binds 127.0.0.1 only. Requests from other machines, requests carrying a browser `Origin` header, and requests whose `Host` is not `127.0.0.1:<port>` or `localhost:<port>` are rejected with HTTP 403 and a JSON `reason` (`non_loopback_client`, `browser_origin`, `host_mismatch`) that never echoes request data. These checks are designed to mitigate browser-origin and DNS-rebinding attacks; they are not protection against an authorized local client. Use the endpoint exactly as copied (`http://127.0.0.1:<port>/mcp/<token>/`). A `localhost` URL is accepted by TP-MCP's own check, but Unity's HTTP stack may refuse it with HTTP 400 *Invalid host* before TP-MCP sees the request, and `localhost` may resolve to IPv6 `::1`, where TP-MCP does not listen; TP-MCP deliberately does not register a `localhost` listener (see CHANGELOG 0.20.1).

Sketchfab credentials are local (Windows Credential Manager, otherwise domain memory); do not share private endpoints or credentials. Full-privilege code is outside the credential isolation guarantees of ordinary tools.

## Responsiveness and recovery

Requests run on Unity's main thread. When a request is queued, TP-MCP posts one event-driven wake-up (a main-thread callback, plus a thread message on Windows) so it can run promptly while Unity is unfocused or throttled; `EditorApplication.update` remains the fallback. TP-MCP does not poll while idle, force repaints, or change Unity preferences. Pending script, explicit compile and Poly Haven jobs arm a coalesced 250 ms wake and request a player-loop update on the main thread. Verified staged Poly Haven downloads are temporarily stored under Library during domain reload and restored with size and SHA-256 verification; interrupted imports are not replayed. This is domain-reload recovery, not crash recovery. A request that has not started within 5 seconds is **canceled before execution** and is safe to retry; one that has started but remains unfinished after the additional 25-second wait reports **result unknown** and must be inspected, not retried. `project.health` (served off the main thread from a cached snapshot) reports `queue_wait_ms` by source, `editor_wake`, `canceled_before_start` and `result_unknown_after_start`.

`project.health` cannot identify the cause of a stall or work during transport shutdown. Never retry unknown mutations blindly. `project.compile` returns a latest-job ID; `project.compile_status` reports global compilation callback observations, errors, or an unobserved/interrupted terminal state, not a guarantee of reload or causal attribution.

## Extension discovery

The local HTTP transport is stateless POST/JSON, not a persistent SSE connection; it does not advertise `tools.listChanged`. `project.schema` with no tool returns the current catalog including enabled extensions, a SHA-256 fingerprint, and counts; with `tool` it returns that exact definition. `project.status` also reports available extension names and issues. If a client's catalog is stale, reconnect/re-add the endpoint and start a new session. Test `tools/list` and `tools/call` directly using `tests/Test-Extensions.ps1` before attributing a problem to the server. Never paste an endpoint into a chat or report.

An installed editor assembly may annotate a public static `string Method(string jsonArguments)` with `TimingPlanet.ProjectBridge.BridgeToolAttribute(name, description, inputSchema)`. Use unique `ext_` names (lowercase letters, digits, underscores) and an object schema with `properties`, `required` as applicable, and `additionalProperties:false`. Return a JSON object string. Duplicate names are excluded entirely (no declaration wins by load order), and the issue lists every declaring type and method. Every registration problem names the declaring type, method and requested tool name. The server checks required and unknown properties and basic declared types/enums; the extension author must validate all remaining schema constraints and semantics. No full JSON Schema engine. Reference `TimingPlanet.ProjectBridge.Editor` if using a custom editor asmdef. The sample in `examples/BridgeExample.cs.txt` is deliberately not auto-installed: copy it as `Assets/Editor/BridgeExample.cs` only in a trusted test project, then enable extensions again after reload.

If direct tools are not visible in a client, `project` with `action:"extension_call"`, `tool:"ext_example_unity_version"`, `arguments:{}`, and `confirm:true` invokes the same registered extension through the same permissions, validation and main-thread rules. This is not a bypass for disabled, missing or built-in tools, and is excluded from batch. It is a compatibility fallback, not a claim that client discovery is fixed.

## Development

The package is editor-only. Optional dependencies are detected rather than required; the only declared UPM dependency is Newtonsoft JSON 3.0.2. Run `python tests/validate_source.py`, `python -m unittest discover -s tests -p 'test_*.py'`, and `python tools/build_vpm.py --output dist` from the source root. See [testing](../TESTING.md) and [publishing](../PUBLISHING.md) for release-specific instructions. Static and packaging checks are not a Unity C# compile or live qualification. See current test instructions before release. The public source and preview releases are hosted on GitHub.

**EditMode tests.** `Tests/Editor` holds behavioral NUnit tests for argument validation, version comparison, release parsing, asset path guards, extension registration, the Codex TOML patcher and transport admission. The assembly is constrained to `UNITY_INCLUDE_TESTS`, references only the editor package and the Unity Test Framework, is never auto-referenced, and adds no runtime or build dependency. The tests never write files, read user configuration or touch project assets. To run them, make sure `com.unity.test-framework` is installed, add `"testables": ["com.timingplanet.projectbridge"]` to `Packages/manifest.json` if the tests do not appear (needed for packages that are not embedded), then use Window > General > Test Runner > EditMode.

### Authoring workflow recovery and response detail

Use `udonsharp.reimport` with the existing source path to re-arm stale queued/awaiting import jobs after 30 seconds or a domain reload. Do not change the source just to restart a job. `compile_timeout` means no new domain was observed after 60 seconds of elapsed time when idle; it does not certify a compiled source revision. Explicitly inspect diagnostics before retrying. Component add/set and material assign default to compact identifiers and changed fields; pass `response_detail=full` for the previous detailed output, or inspect separately. `vrchat_world.set_spawns` and `world_network.set_spawns` accept the descriptor component or its unique owning GameObject, require `replace=true` for an existing list, and verify committed ordered Transform references. ProBuilder arch creation accepts `pivot_mode=arc_center` to put the profile center at the requested position; omitted or `bounds_center` retains the old behavior.

### Native terrain workflow (1.0.3)

Inspect TerrainData path/GUID first and back up shared assets. Create high-resolution TerrainData (513 or 1025 height samples for major mountains; 512 or 1024 alpha samples for detailed painting), or resize an existing heightmap with bilinear preservation. Resizing cannot restore missing geometric detail. `generate` replaces all heights: preset mountains uses seeded warped fractal/ridged noise; summit adds a circular flattened plateau in terrain-local normalized center coordinates with radius/blend in meters. Base height, relief and plateau height are normalized relative to TerrainData.size.y, not world altitude; keep the terrain object's world Y in mind. Optional erosion_iterations 0–4 is limited thermal talus relaxation, not hydraulic erosion. Sculpt uses normalized center, radius in meters and normalized strength per iteration (raise/lower directly modify height; flatten/smooth interpolate). RAW16 imports support square 2–2049 samples, little/big endian and optional Z flip; linear readable texture uses red channel, bottom row first. Both resample to current resolution. No importer settings are silently modified.

Create separate TerrainLayer assets using `create_layer` with diffuse_path, optional imported NormalMap normal_path, optional linear packed mask_path (R metallic, G AO, B height, A smoothness), tile_x/z in meters and material values. `set_layers` explicitly resets paint to layer 0, requires replace=true for existing layers, and supports at most 8 layers. `paint_rules` replaces the full alphamap; blend by normalized local elevation and physical slope degrees, use weighted overlapping rules, and select a fallback layer. Noise adds bounded variation to rule edges. Use `configure` with live Terrain ID and settings native_material=true to remove a custom stretched material, draw_instanced, pixel_error, basemap_distance, detail_distance, detail_density and tree_distance. Check the material/pipeline and actual VR performance visually. Full height edits max 1025, alpha edits max 1024 and 8 layers. Heavy actions must be called individually, not in batch. Writes require confirmation and exact TerrainData GUID (layer creation and renderer configuration use their own path/ID and confirmation); Undo is attempted for terrain data and paint textures but back up first, especially before changing layer layout or resolution. Save assets explicitly.

### Geometry, collision and runtime testing (1.0.11)

ProBuilder defaults to collision and reports actual collider presence. Closed lathe profiles are simple positive-radius polygons without a repeated endpoint. Angular UVs are normalized cylindrical/spherical projections about the bounds center; seam conflicts fail rather than silently corrupt shared vertices. Double-sided creation smooths each side separately. Collider audit can list prefab roots and read-only candidates; collider_fix never repairs prefab instances.

GameObject reference resolution is restricted to a unique compatible component on the same live object; explicit IDs remain supported. Session receipts survive normal domain reload, are bounded, and can be listed without an operation ID. They do not persist request arguments or establish transactional completion. Undispatched queued script imports can be reawakened; dispatched jobs are not replayed.

ClientSim teleportation requires confirmed writes and stable unpaused Play Mode, with exactly one active simulator and a verified local SDK player. The returned position is an immediate observation; inspect again after a frame and verify runtime effects. No scene asset is edited by this action.


# TP-MCP 1.0.12 — Developer workflow and reliability

- Script import jobs expose real pending counts, use a shared bridge domain, have bounded undispatched timeouts and explicit cancellation. New-source reconciliation requires matching bytes, a concrete imported class and successful later compilation across a domain change; updates still require their normal import/compile evidence.
- Advanced editor code and installed-extension opt-ins persist per project until explicitly disabled. Parent scene/source permissions continue to gate use. Old compiled code jobs are not replayed.
- Bakery light creation accepts exact scene paths or global IDs. Last bake receipt has a project-scoped fallback; interrupted bakes remain unknown and are not replayed.
- Batch rejection identifies the zero-based offending index and action.
- Native Unity package inventory and conservative official-registry version review/install/update/remove with explicit local permission, exact version, unchanged manifest/graph, compatibility checks and already-resolved exact dependencies. VPM inventory is read-only; use VCC for VPM changes. No arbitrary Git/URL installs or dependency auto-upgrades.
- Public loaded API signature discovery, a limited catalog-fingerprint-checked fallback for stale client discovery, prefab root orientation evidence and additive parent-local yaw, and runtime position/movement assertions.
- Editor busy errors request a fresh main-thread wake; inspect health and script import evidence before retrying.

Validation: source checks, portable tests and packaging CI are separate from actual Unity/SDK interoperability. Full Unity qualification is required. Package compatibility depends on installed Unity registry metadata; missing evidence fails closed. This stateless HTTP bridge cannot push tool-list refresh notifications; reconnect/reopen the client for fresh discovery. Package changes and trusted editor execution can have non-Undoable effects; back up the project first.


# TP-MCP 1.0.13 — Physics and automated testing

## Physics

- Native 3D raycasts and sphere, box and capsule casts return the closest hit in the active scene physics world.
- Sphere, box and capsule overlaps return bounded collider results with saturation indicators.
- Configurable upright player-clearance capsule estimates obstruction at a foot position; does not reproduce actual VRChat player physics.
- Read the current Unity 3D layer collision matrix.
- Create new physics materials and assign or clear shared collider materials.
- Inspect, add and configure fixed, hinge and spring joints; existing Rigidbody required, same-scene body references, confirmed scene edits use Undo.

## Automated testing

- Bounded Play Mode scenarios combine ClientSim teleportation, button invocation, observations and condition waits; stop on failed assertions, timeout, canceled job, revoked permission or changed scene/domain. Teleport is dispatched once and position can be observed over subsequent frames.
- Optional installed Unity Test Framework integration runs explicitly selected Edit Mode test names via its public API. Requires trusted editor access because tests execute code. Results report observed matching test names and statuses; mismatched global callbacks or interrupted jobs remain unknown. No package installation or automatic replay.
- All automated operations have bounded session receipts; no multiplayer verification claim.

## Reliability and recovery

- Incompatible queued import receipts from older versions are retired on migration rather than replayed. Source and program assets are not removed. Dispatched work with uncertain outcome is marked interrupted.
- Expire queued and asset-wait records independently of import dispatch, with pump attempts, dispatch counters and blocking reasons in health diagnostics.
- Control Center Activity exposes script import records, confirmed local cancellation and explicit reimport.
- Catalog-fingerprint-checked project.tool_call now supports ordinary built-in actions, excluding project, batch, editor_code and extensions; preserves strict nested schemas and local permissions.
- Optional lighting inspection and configuration resolve exact object paths or global IDs to a unique optional component; specify kind or component ID if ambiguous.
- Preserve existing package identities, opt-in settings and release history.

## Qualification

Source/portable tests and packaging CI are distinct from live Unity 2022.3 and SDK testing. Test Framework integration is optional, currently Edit Mode only, and depends on installed public API and managed callback support. Global test callbacks cannot establish unique run attribution if other test runs overlap; do not run other tests concurrently. Physics queries include additive scenes sharing a physics world and do not simulate frames. Direct VPM changes remain manual. Back up projects and save work before updating.


# TP-MCP 1.0.14 — Prefab and asset workflows

## Prefabs

- Inspect authored Assets prefabs, relative hierarchy paths, nested prefab roots, source links and LOD groups.
- Preview and save bounded local transform, active-state and LOD edits using isolated prefab contents, exact asset identity, a reviewed plan and explicit confirmation.
- Preview and create linked prefab variants at a reviewed destination without modifying the base or active scene.
- Inspect property overrides and review the exact current value via override_inspect; apply or revert an individual supported property on a selected instance using the matching plan token. Structural overrides, ambiguous targets and unsupported property types remain manual.
- Audit and repair eligible mesh colliders inside prefab assets. Skip nested prefab sources, existing collision coverage, Rigidbody/LOD ancestors and oversized meshes.
- Preserve source identity and report verification of pre-existing GUID/file-ID pairs and observed serialized component object references after saves. Reject ambiguous names and duplicate component types before direct asset edits. Keep local recovery copies; no silent rollback.

## Assets

- Inspect saved dependencies and paged reverse dependencies.
- List subasset GUIDs and local file IDs.
- Preview and perform confirmed native AssetDatabase moves/renames with GUID and loaded subasset identity verification; duplicate supported assets to a new path and GUID. move_preview returns operation- and destination-bound tokens.
- Require clean saved scenes and assets for direct asset operations, exact revision and GUID, safe Assets-relative paths, same extension and unused destination. Keep verified local recovery copies with a recovery.json receipt. Stream file checksums rather than allocating full asset files. Scripts, assemblies, Udon program assets, scenes and folders are excluded from move/copy.
- Asset operations are not scene Undo; path-based/dynamic references and deep-copying dependencies are outside their guarantees.

## LOD authoring

- New lod tool inspects and configures scene LODGroups; creates a group when absent.
- Validate strictly descending transition heights, unique renderer references and subtree ownership; recalculate bounds.
- Configure prefab LODGroups through reviewed prefab edits using prefab-relative renderer paths.
- LOD authoring does not generate simplified meshes.

## Runtime scenarios and diagnostics

- Interact calls the installed SDK's public UdonBehaviour.Interact() on an active enabled backing component in stable Play Mode. Custom Udon events are also supported as scenario steps, with exported-event verification when available and explicit unverified status otherwise.
- Scenario confirmation is inherited by teleport steps; explicit false is rejected.
- Schema fallback mismatch errors identify known_catalog_sha256 and the current catalog fingerprint.
- Direct dispatch is not actual player input or proof of gameplay effects; follow interactions with assertions.

## Qualification and limitations

CI checks source syntax, portable policies, packaging and integrity; Unity compilation, native prefab round trips, SDK interaction dispatch and real headset behavior require live qualification. Reverse dependency pages are saved AssetDatabase observations, not a transactional whole-project snapshot. Direct edits reject ambiguous prefab identities, including duplicate object names/component types and unverifiable serialized references; nested prefab source mutation is not implicit. Reference inspection is bounded and does not prove arbitrary runtime or string-based reference correctness. Optional Unity Edit Mode fixtures cover native prefab round trips, LODs, interaction argument mapping and confirmation; run them in a disposable saved project. Portable tests exercise plan identity, override paths and LOD range policy. VPM mutations and real multiplayer automation remain outside this release. Back up projects and close Unity before updating.


# TP-MCP 1.0.15 — Performance and upload readiness

## Prefab and asset reliability

- Prefab hierarchy inspection safely handles objects without a LODGroup.
- Direct asset mutations require saved scenes and clean target/relevant authored dependencies, rather than a globally clean Assets inventory. Only narrowly identified importer-generated shader/font outputs are exempted as dependencies; dirty target assets and importer settings still block. Unrelated dirty assets are not saved or modified.
- Read-only collider audit inspects the saved prefab asset without loading editable contents or requiring writes or clean scenes; repair rechecks its mutation safeguards.
- Explicit allow_instance_override enables scene-only LODGroup changes on prefab instances with Undo and prefab override recording. No source prefab save.
- Prefab override actions accept exact target_path or target_global_id and source mismatch errors identify the actual source.
- New reverse_scan_start/status/cancel actions scan saved reverse dependencies in bounded editor-thread slices and report progress, partial results, timeout and cancellation. Old paged reverse_dependencies remains available. Results are domain-local and scans stop on project changes.

## Performance inventory

- Inspect unique mesh/texture editor-native memory, vertex/triangle counts, target texture importer configuration, material/shader groups, transparency and instancing indicators. Estimate current-format 2D/cubemap mip payload bytes separately; unsupported or oversized layouts report unavailable.
- Inspect LOD levels and their triangle instances, loaded lightmaps, non-baked and shadow-casting lights, static occlusion flags and camera settings. Flag increasing lower-detail geometry and unsupported editor shaders; report paths of non-baked lights.
- Read-only Play Mode benchmark: bounded sampling interval, CPU and GPU frame timing when available, main/render thread timing, frame intervals, FPS estimate, draw and batch counters, percentile summaries and editor memory. Stop on changed scene/domain, pause or exit. Unsupported counters report unavailable; counters initialize independently and failed frame timing does not invalidate frame interval samples. Report sample coverage, timing capability, graphics API, quality level, VSync and target frame rate. No settings changed.
- Preserve previous performance.audit and performance.texture behaviors.

## Upload readiness

- Combined active-scene report with local preflight, PC/Android review findings, saved dependency source file inventory and installed SDK public API availability.
- Inspect the byte size of an explicit existing project-local .vrcw/.vrca artifact. No SDK build, upload, platform switch, or scene mutation is performed.
- Android advice distinguishes world guidance from avatar component/shader restrictions, and links to current VRChat documentation.
- Source file totals are not compressed download estimates; editor memory and Play Mode timings are not headset results. Official SDK validation, bundle platform/scene provenance, compressed download estimates and headset testing remain separate requirements. Public SDK build APIs are detected, not invoked; the documented SDK workflow validates as part of a build, so TP-MCP does not substitute a speculative standalone validation call.

## Qualification

Portable tests cover dirty-scope policy and percentile calculations. Optional Unity Edit Mode fixtures cover absent LOD groups, unavailable timing summaries and known current-format texture payload sizes. Full Unity compilation and live workflow qualification are required before claiming native functionality is validated.

References: Unity 2022.3 FrameTiming API (https://docs.unity3d.com/2022.3/Documentation/ScriptReference/FrameTiming.html), VRChat Android optimization (https://creators.vrchat.com/platforms/android/quest-content-optimization/), Android limitations (https://creators.vrchat.com/platforms/android/quest-content-limitations/) and public SDK API (https://creators.vrchat.com/sdk/public-sdk-api/).


# TP-MCP 1.0.16 — World presentation

## Local ambient zones

- New ambient_zones UdonSharp template, local only. Dedicated looping AudioSources, outdoor/default track, 1–32 normalized box or sphere markers, integer priorities, boundary weights, equal-priority weighted overlap and exponential crossfade.
- presentation.zone_plan validates active scene marker and source IDs, distinct sources, assigned clips, disabled play-on-awake and uniform sphere scale. Returns typed fields for the normal udonsharp.create → status → udon_behaviour.prepare/attach → set_fields flow. Re-resolve the plan after domain reload. activeZone and currentWeights are diagnostic fields; DebugZones logs the active index. No automatic attachment or network sync. All loops play locally even at zero weight; budget decoded audio and use dedicated sources. The controller validates wiring before starting, stops dedicated sources when disabled, and restarts them when re-enabled.
- Marker transform local volume is [-.5,.5] or radius .5, scale sets dimensions, rotation sets orientation. edge_width is normalized .001–.5, priority -10000–10000, gain 0–1, fade_seconds .02–30 is an exponential time constant, not an exact fade duration. Higher-priority zones suppress lower priorities; partial boundary weight fades to default.

## Presentation tool

- inspect reports camera, particle and reverb settings on a normal active-scene GameObject.
- camera_configure creates/configures a Camera: enabled, orthographic, field_of_view, orthographic_size, near, far, depth, culling_mask.
- reverb_configure creates/configures AudioReverbZone: enabled, preset, min_distance, max_distance; no custom User preset.
- particles_configure creates/configures a Shuriken ParticleSystem: duration, loop, play_on_awake, max_particles, lifetime, speed, size, color, rate, shape, radius, material_path. Explicit scalar changes replace corresponding curves; omitted modules remain intact.
- mixer_assign routes a specified AudioSource to an existing unique matching AudioMixerGroup (settings: source_id, mixer_path, group_path; or clear=true with source_id). Does not create/edit mixer assets.
- All scene mutations use confirm, current expected_domain and expected_scene_token, and Unity Undo; no prefab-instance editing through this tool. Reverb, mixer and camera behavior must be tested in the target VRChat client.

## Textures and animation

- texture_preview/create: reviewed new PNG gradient, radial, checker or solid texture, width/height power of two 32–2048, color_a/color_b, srgb, mipmaps. Uses compressed importer by default; optional compression=Uncompressed or CompressedHQ for precision or quality. Review masks and target format.
- cubemap_preview/create: original imported PNG/JPG/TGA/HDR/EXR image source and unused same-extension destination; copy source bytes, import as TextureCube with Unity automatic layout selection, max_size, srgb, mipmaps and compression. Verify imported type, review orientation, HDR and target compression before replacing references. Native .cubemap assets are never modified in place. Requires the original source image, not arbitrary native cubemap face extraction.
- animation.blend_tree_inspect/preview/create: exact layer and state name, existing Float parameter, unsynced layer, 2–16 standalone .anim clip paths, strictly ascending thresholds and optional time_scale. Add a new Simple1D state only, backed by a controller recovery copy and Undo; save explicitly. Preserve existing default state and verify child identity and state inventory. No existing state replacement, nested-tree authoring or transitions.

## Reliability and diagnostics

- Prefab collider audit enumerates actual mesh components, uses authored hierarchy activation and explicit per-object rejection reasons. include_skipped returns paged evidence including mesh path, enabled flag and activation. Repair still checks collision coverage, rigidbodies, LODs, nested sources, scale, mesh limits, identities and relevant dirty assets. Actual previously reported prefab cases require live retest.
- Benchmark render_coverage reports positive and zero draw counter samples, fraction, unavailable status and proximity to configured FPS target. These are counter samples, not exact rendered-frame counts. Positive-only draw statistics supplement the original metrics. No VSync or frame-cap change.
- Generated metallic/smoothness maps use compressed imports with a size cap based on generated dimensions. Native cubemap readiness rows explain source-based reconstruction.
- Health exposes cached catalog fingerprint and tool counts. Reconnect or review project.schema and use project.tool_call when client schemas remain stale; stateless HTTP cannot force a client refresh.

## Qualification

CI validates syntax, portable policies, source guards and packaging, not a full Unity or UdonSharp compile. Portable synthetic-API tests compile the actual generated ambient source as C# and exercise default, interior, priority, tie, edge, sphere, disabled-zone, lifecycle and invalid-wiring behavior. These do not establish UdonSharp extern support. Native Edit Mode fixtures cover prefab mesh audit on saved and isolated assets, draw coverage and template source shape. Verify actual Udon compilation, audio crossfades, particle visuals, reverb/mixer routing, texture orientation/compression and blend-tree round trips in Unity. VFX Graph, mixer graph creation, 2D/nested blend-tree creation and real multiplayer automation remain outside this release.

References: Unity 2022.3 TextureImporterGenerateCubemap and AnimatorController.CreateBlendTreeInController scripting APIs; VRChat UdonSharp performance guidance.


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


### Alpha.2 mutation and discovery contracts

Use project.schema to inspect action_requirements (pipe-separated alternatives; a question mark allows explicit JSON null). Batch preflight rejects missing or malformed arguments before dispatching any item; runtime failures are still not transactional. Confirm scene object deletion explicitly. Project-wide explicit compilation requires source-write permission. Managed Udon cleanup is a reviewed, dependency-aware operation with verified backups; do not treat a clean dependency scan as proof of no dynamic or code references. See [alpha.2 notes](RELEASE-1.1.0-alpha.2.md).


### Alpha.3 avatar tooling

See [alpha.3 notes](RELEASE-1.1.0-alpha.3.md) for expression asset comparison, SDK cost fallback, conservative advanced field handling, animation binding audits and typed transitions, bulk blendshapes and dynamics inventory. These are local authored-state checks, not processed SDK validation.


### Alpha.4 recovery and discovery

Use a unique request_id on direct built-in mutations and query project.operation_status with that ID when outcomes are uncertain. Retained receipts are bounded observations, not an exactly-once guarantee. project.context is a compact live scene/permission/job snapshot; project.schema index_only is a compact discovery inventory. Queue wait and dispatch duration are separate bounded observations; single native calls remain synchronous. See [alpha.4 notes](RELEASE-1.1.0-alpha.4.md).


### 1.1.0 beta qualification

The [live QA runbook](BETA-1.1.0-LIVE-QA.md) defines native testing and evidence. Use a disposable Worlds project and separate Avatars project; portable CI is not native Unity compilation or SDK validation.


### Beta.2 regression contract

See [beta.2 notes](RELEASE-1.1.0-beta.2.md). Use local_file_id_exact with GUID for lossless subasset identity; world_ui.inspect distinguishes persistent listener mode and typed argument. Capture spans visible loaded scenes; clean-scene gates remain conservative.


### Beta.3 regression contract

See [beta.3 notes](RELEASE-1.1.0-beta.3.md). project.context includes udon_compile_job; dispatch return is not proof of successful SDK compilation. Matching terminal source compilation errors permit reviewed hash-guarded repair without waiting for receipt expiry. Unity 6 and Soba remain future qualification targets, not current compatibility claims.


### Beta.4 regression contract

See [beta.4 notes](RELEASE-1.1.0-beta.4.md). Expression revisions now combine live serialized state and physical asset revision; treat them as opaque and refresh after mutations, saves or reloads. Existing stock parameters accept valid legacy default edits; customized representations remain Inspector-only. Same-kind controls preserve omitted values.


### Beta.5 recovery evidence

See [beta.5 notes](RELEASE-1.1.0-beta.5.md). Generated ProBuilder render references remain narrowly scoped and fingerprinted; persistent references remain strict. Native bake cancellation may end in cancel_outcome_unknown if event evidence cannot resolve cancellation versus completion. Output identities are not hashes. Test callbacks are scoped to their original job; global attribution ambiguity still requires review.


### Direct Light Volumes output tracking

Beta.6 enables guarded dispatch for installed Light Volumes 3.0.1. The existing lighting_status action reports the separate durable volume_output_job receipt. Vendor void calls do not certify completion. The former mandatory review lock was superseded in beta.7; no automatic replay or success inference. See [lighting documentation](LIGHTING.md).


### Non-modal operation recovery

Beta.7 observes persistent Light Volumes outputs automatically, releases the normal operation lock on stable evidence and preserves honest unknown outcomes. Use integrations lighting_status or bakery_status with acknowledge=true, confirm=true and exact expected_job_id for uncertain jobs. Package and test acknowledgement no longer display a modal dialog. No automatic replay; actual observed active operations and local permissions still gate writes. See [lighting documentation](LIGHTING.md).

Beta.8 advances volume observation through status polling and the deferred wake pump. Valid outputs receive their full settling period even when the missing-output timeout has elapsed. Identical persistent outputs settle as `outputs_observed_unchanged`, not proof of new generation. An uncertain, non-running Bakery receipt does not block Light Volumes. Acknowledging an unknown test run requires scene write permission and idle Edit Mode, not trusted C# execution. Receipt timestamp parsing uses invariant culture in import, compile and heartbeat paths.
