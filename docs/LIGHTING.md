# Optional lighting integration — 0.21.0 development

This is an independently implemented, source-only experimental adapter. Bakery is proprietary and user-installed; VRC Light Volumes and AudioLink are independently maintained optional packages. No third-party code or assets are redistributed.

## MCP actions

All new actions belong to the existing `integrations` group; total built-ins remains 35.

| Action | Inputs and behavior |
| --- | --- |
| lighting_status | Detect known component types and public Bakery entry points; report actual VRC Light Volumes and AudioLink package versions. Bakery assembly version is not a vendor version. |
| lighting_components | List active-scene supported components, paged by limit/offset. |
| lighting_inspect | id: component ID, returns supported serialized settings and missing fields. |
| lighting_add | kind, id: existing non-prefab GameObject ID, expected_scene, confirm. Does not generate geometry. Add one volume_manager first; other VRC volume components require exactly one manager in the active scene. New regular/point volume components receive the manager reference. Package callbacks may have effects outside Undo. |
| lighting_configure | id: component ID, settings: object containing only returned allowlisted fields, expected_scene, confirm. All values staged and checked before applying. |
| lighting_bind_audiolink | id: LightVolumeAudioLink component, audio_source_id: AudioLink component, target_ids: volume component IDs, expected_scene, confirm. Replaces regular and point-volume target arrays, not renderer targets. |
| lighting_generate_atlas / lighting_bake_shadows | Existing active manager ID, exact expected_scene, confirm, and both lighting acknowledgements. Requires one saved clean scene. Returns assigned output assets and before/after dependency hashes. |
| bakery_status | Observed busy state and tracked job, not proof of success. |
| bakery_start | bake_mode: lightmaps/light_probes/reflection_probes; expected_scene, confirm, allow_lighting_changes, allow_existing_lighting, expected_job_id (after first job). Requires exact single loaded clean saved scene and known idle backend. |

Kinds: bakery_direct, bakery_point, bakery_sky, bakery_mesh, bakery_volume, bakery_group_selector, bakery_settings, volume_manager, light_volume, point_light_volume, volume_audiolink.

Use ordinary TP-MCP gameobject operations to create and transform the container before adding a component. Existing IDs are scene-specific and may change after reload. VRC Light Volumes 3.x authoring field names were checked against public upstream source; older versions may expose fewer fields. For Bakery, only candidates that actually exist as compatible serialized fields are surfaced. Existing Bakery-owned ftLightmapsStorage can be inspected and configured for a narrow allowlist (bounces and compatible GI sample, texel density and denoising/seam fields). No storage is created or searched via vendor functions that may create it; no output path editing. No arbitrary reflection names, computed registry writes, texture/atlas writes, or proprietary binaries.

Volume inspection reports Udon backing IDs and existing Bakery volume textures or Light Volumes atlas and texture references. A null texture field means the installed component has no assigned texture. Texture memory is Unity's editor runtime size estimate. AudioBand, ColorMode and supported Bakery enums take an integer index into the returned enum_options array. Use scene_readiness for manager references and missing baked textures.

## Baking safety and limitations

Bakery calls the documented renderer instance, settings load and render entry points. Dialogs are suppressed only for these explicit, acknowledged requests. No package is installed, no scene closed, no assets deleted. Back up the scene/project and use disposable lighting fixtures. The adapter rejects all additive scene setups, including NDMF, for Bakery dispatch. It reports observed events and idle states rather than claiming success; callbacks may be unrelated, and a dispatched operation can fail after side effects. No automatic cancellation or resume. Dispatch is deferred to one editor callback and expires after 30 seconds without vendor invocation; permissions, exact scene identity and both backend idle states are rechecked before vendor invocation. Uncertain outcomes block further writes until the local dashboard review is explicitly acknowledged while both backends report idle. This is not a success assertion. TP-MCP writes are rejected during tracked Bakery activity or a reported Bakery busy state. Native and Bakery dispatch are interlocked; external tools and manually initiated operations are not controlled by TP-MCP.

Unity Progressive baking drives the installed Light Volumes 3.0.1 volume pipeline. Explicit atlas and shadow requests use the public editor facade and report observed outputs. A returned call can be a no-op. Standalone volume baking and Bakery-backed VRC Light Volumes remain unqualified. AudioLink and volume values are authored serialized values, not proof of effective Udon behavior, correct shader support or a valid bake. No runtime or build verification has been performed.

## Sources

- Bakery vendor scripting API: https://geom.io/bakery/wiki/index.php?title=Manual#Scripting_API
- VRC Light Volumes: https://github.com/REDSIM/VRCLightVolumes/blob/main/Documentation/UnityEditorAPI.md
- VRC Light Volumes authoring and runtime API: https://github.com/REDSIM/VRCLightVolumes/blob/main/Documentation/ScriptingAPI.md
- NDMF preview identity: https://github.com/bdunderscore/ndmf/blob/1.15.1/Editor/PreviewSystem/Rendering/NDMFPreviewSceneManager.cs

## Next qualification

Run portable validation and packaging on the branch. Compile without optional packages and with each available package. Exercise safe disposable-scene authoring, invalid inputs, duplicate managers, AudioLink reference binding, native/external bake conflicts and actual generated lighting evidence. Add real behavior tests before public release. Do not claim a qualified Bakery or Light Volumes bake pipeline merely from successful reflection or dispatch.
