# Optional lighting integration — 0.21.0 development

This is an independently implemented optional lighting adapter for the 0.21.0 preview candidate. Bakery is proprietary and user-installed; VRC Light Volumes and AudioLink are independently maintained optional packages. No third-party code or assets are redistributed.

## MCP actions

All new actions belong to the existing `integrations` group; total built-ins remains 35.

| Action | Inputs and behavior |
| --- | --- |
| lighting_status | Detect known component types and public Bakery entry points; report actual package versions and the volume output job. Acknowledge an uncertain job with acknowledge=true, confirm=true and exact expected_job_id. |
| lighting_components | List active-scene supported components, paged by limit/offset. |
| lighting_inspect | id: component ID, returns supported serialized settings and missing fields. |
| lighting_add | kind, id: existing non-prefab GameObject ID, expected_scene, confirm. Optional settings are applied during creation. copy_unity_light=true copies numeric color and intensity for matching Point/Directional Bakery lights; explicit settings override. Does not modify Unity Light. Add one volume_manager first; other VRC volume components require exactly one manager in the active scene. Package callbacks may have effects outside Undo. |
| lighting_add_many | Bakery point/direct/sky/mesh, target_ids (1–128 unique GameObject IDs), expected_scene, confirm; shared settings and optional copy_unity_light. Compact IDs, one Undo group. Existing components rejected. No automatic Light bake-mode changes. |
| lighting_configure | id: component ID, settings: object containing only returned allowlisted fields, expected_scene, confirm. All values staged and checked before applying. |
| lighting_bind_audiolink | id: LightVolumeAudioLink component, audio_source_id: AudioLink component, target_ids: volume component IDs, expected_scene, confirm. Replaces regular and point-volume target arrays, not renderer targets. |
| lighting_generate_atlas / lighting_bake_shadows | Direct public editor dispatch for Light Volumes 3.0.1, requiring manager component ID, clean saved scene, confirmation and both lighting overwrite flags. Poll lighting_status.volume_output_job for automatic output observation. |
| bakery_status | Observed busy state and tracked job, not proof of success. Acknowledge an uncertain job with acknowledge=true, confirm=true and exact expected_job_id. |
| bakery_start | bake_mode: lightmaps/light_probes/reflection_probes; expected_scene, confirm, allow_lighting_changes, allow_existing_lighting, expected_job_id (after first job). Requires exact single loaded clean saved scene and known idle backend. |

Kinds: bakery_direct, bakery_point, bakery_sky, bakery_mesh, bakery_volume, bakery_group_selector, bakery_settings, volume_manager, light_volume, point_light_volume, volume_audiolink.

Use ordinary TP-MCP gameobject operations to create and transform the container before adding a component. Existing IDs are scene-specific and may change after reload. VRC Light Volumes 3.x authoring field names were checked against public upstream source; older versions may expose fewer fields. For Bakery, only candidates that actually exist as compatible serialized fields are surfaced. Existing Bakery-owned ftLightmapsStorage can be inspected and configured for a narrow allowlist (bounces and compatible GI sample, texel density and denoising/seam fields). No storage is created or searched via vendor functions that may create it; no output path editing. No arbitrary reflection names, computed registry writes, texture/atlas writes, or proprietary binaries.

Volume inspection reports Udon backing IDs and existing Bakery volume textures or Light Volumes atlas and texture references. A null texture field means the installed component has no assigned texture. Texture memory is Unity's editor runtime size estimate. AudioBand, ColorMode and supported Bakery enums take an integer index into the returned enum_options array. Use scene_readiness for manager references and missing baked textures.

## Baking safety and limitations

Bakery calls the documented renderer instance, settings load and render entry points. Dialogs are suppressed only for these explicit, acknowledged requests. No package is installed, no scene closed, no assets deleted. Back up the scene/project and use disposable lighting fixtures. The adapter rejects all additive scene setups, including NDMF, for Bakery dispatch. It reports observed events and idle states rather than claiming success; callbacks may be unrelated, and a dispatched operation can fail after side effects. No automatic cancellation or resume. Dispatch is deferred to one editor callback and expires after 30 seconds without vendor invocation; permissions, exact scene identity and both backend idle states are rechecked before vendor invocation. Uncertain outcomes block further writes until the local dashboard review is explicitly acknowledged while both backends report idle. This is not a success assertion. TP-MCP writes are rejected during tracked Bakery activity or a reported Bakery busy state. Native and Bakery dispatch are interlocked; external tools and manually initiated operations are not controlled by TP-MCP.

Live Unity Progressive baking with Light Volumes 3.0.1 produced six volume textures and an 8 x 8 x 27 atlas; the Udon backing intensity matched the authored value. The vendor shadow API generated a spot shadow. Direct MCP atlas/shadow wrappers passed positive beta.7 native output and persistence checks; beta.8 timing fixes require targeted native verification. Standalone volume baking and Bakery-backed Light Volumes remain unqualified. AudioLink 3.1.2 authoring, binding, Treble selection, smoothing, response range and invalid-band rejection passed with a backing UdonBehaviour; audio-reactive runtime output was not verified. Bakery 1.98 lightmaps and reflections generated assigned assets with completion events. Probe-only baking generated four probes but did not emit the tracked completion event. The vendor documents OnFinishedProbes for Legacy probes. Inspect and acknowledge uncertain results using the MCP status API; do not infer success from idle state or changed assets.

## Sources

- Bakery vendor scripting API: https://geom.io/bakery/wiki/index.php?title=Manual#Scripting_API
- VRC Light Volumes: https://github.com/REDSIM/VRCLightVolumes/blob/main/Documentation/UnityEditorAPI.md
- VRC Light Volumes authoring and runtime API: https://github.com/REDSIM/VRCLightVolumes/blob/main/Documentation/ScriptingAPI.md
- NDMF preview identity: https://github.com/bdunderscore/ndmf/blob/1.15.1/Editor/PreviewSystem/Rendering/NDMFPreviewSceneManager.cs

## Next qualification

Run portable validation and packaging on the branch. Compile without optional packages and with each available package. Exercise safe disposable-scene authoring, invalid inputs, duplicate managers, AudioLink reference binding, native/external bake conflicts and actual generated lighting evidence. Add real behavior tests before public release. Do not claim a qualified Bakery or Light Volumes bake pipeline merely from successful reflection or dispatch.


### Direct output operations (1.1.0-beta.8)

Use lighting_status to detect the exact public API. Supply the volume manager component id, expected_scene, confirm=true, allow_lighting_changes=true and allow_existing_lighting=true. If a previous volume_output_job exists, supply its exact expected_job_id. Both operations can overwrite generated assets and are not Undoable. The shared deferred pump revalidates scene, permissions and inputs.

Poll lighting_status.volume_output_job. The adapter samples persistent texture references and dependency identities and releases the normal operation lock after stable output evidence. Atlas packing is asynchronous; no documented completion callback is assumed. Output observation does not certify vendor completion, saved scene references or texture contents. Changed outputs settle for three seconds. Valid unchanged atlas outputs settle for fifteen seconds and report outputs_observed_unchanged without acknowledgement; this does not certify new generation. Missing outputs can time out to output_unverified. Valid outputs get their full settling period even after a long import. A 600-second ceiling from the first valid observation bounds unstable evidence; stable evidence takes precedence. Status polling and the deferred wake pump both advance observation; no automatic replay.

An interrupted or unverified direct job does not block unrelated edits. Inspect its status and actual output, then use lighting_status with acknowledge=true, confirm=true and its exact expected_job_id before starting another direct operation. For an uncertain Bakery job use bakery_status with the same arguments. No mandatory human dialog. Optional local review buttons remain available. The existing packages.acknowledge and test_runner.acknowledge actions are also non-modal. The API never acknowledges a still-observed active operation. Other Light Volumes versions remain unqualified for direct calls.
