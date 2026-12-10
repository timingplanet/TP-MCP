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
