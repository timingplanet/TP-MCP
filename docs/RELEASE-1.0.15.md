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
