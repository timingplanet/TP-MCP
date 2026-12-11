using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class ToolCatalog
    {
        private static JObject Prop(string type, string description) { var prop=new JObject { ["type"] = type, ["description"] = description }; if(type=="array")prop["items"]=new JObject();if(type=="integer"){prop["minimum"]=int.MinValue;prop["maximum"]=int.MaxValue;}return prop; }
        private static JObject FieldList(string description)=>new JObject{["type"]="array",["items"]=Prop("string","Field name"),["minItems"]=1,["maxItems"]=32,["description"]=description};
        private static JObject Action(params string[] values) => new JObject { ["type"] = "string", ["enum"] = new JArray(values) };
        private static JObject Tool(string name, string desc, JObject props, params string[] required)
        {
            props["request_id"]=Prop("string","Optional 32 lowercase hexadecimal client operation ID for direct MCP calls. Retained receipts reject duplicates; do not reuse IDs or replay unknown outcomes. For project context/status/health/schema/operation_status omit this field.");
            if(new[]{"author","batch","gameobject","component","scene","probuilder","material","prefab","lighting","capture","project","world_ui"}.Contains(name))
                props["expected_domain"]=Prop("string","Optional domain token from prior result; reject stale requests after reload");
            if(new[]{"author","batch","gameobject","component","scene","probuilder","material","prefab","lighting","capture","project","world_ui","integrations"}.Contains(name))
                props["expected_scene_token"]=Prop("string","Optional scene identity token from prior result; rejects stale requests after scene reopen or accepted Bakery bake");
            if(name=="integrations")props["expected_domain"]=Prop("string","Optional domain token; rejects stale editor domain");
            if(new[]{"gameobject","component","probuilder","lighting","material","prefab","integrations"}.Contains(name))
            {
                props["target_path"]=Prop("string","Exact active-scene hierarchy path instead of id for object-targeted actions");
                props["target_global_id"]=Prop("string","Verified saved-scene GlobalObjectId instead of id");
            }
            if(new[]{"gameobject","probuilder","lighting","prefab","world_ui"}.Contains(name))
                props["parent_path"]=Prop("string","Exact active-scene hierarchy path instead of parent_id");
            return new JObject { ["name"] = name, ["description"] = desc, ["inputSchema"] = new JObject { ["type"] = "object", ["properties"] = props, ["required"] = new JArray(required), ["additionalProperties"] = false } };
        }
        internal sealed class DomainMismatchException : InvalidOperationException
        {
            internal DomainMismatchException():base("STALE_DOMAIN: Unity editor domain changed. Resolve object paths again and inspect state before retrying; prior mutation outcomes are not implied."){}
        }
        internal static void RequireDomain(string expected,string current)
        {
            if(expected!=null&&!string.Equals(expected,current,StringComparison.Ordinal))throw new DomainMismatchException();
        }
        internal sealed class SceneTokenMismatchException : InvalidOperationException
        {
            internal SceneTokenMismatchException():base("STALE_SCENE: scene identity changed or Bakery bake accepted; resolve exact paths and inspect before retrying. Prior mutation outcomes are not implied."){}
        }
        internal static void RequireSceneToken(string expected,string current)
        {
            if(expected!=null&&!string.Equals(expected,current,StringComparison.Ordinal))throw new SceneTokenMismatchException();
        }
        private static JObject Id => Prop("integer", "Live Unity instance ID, valid in this editor session only.");
        private static JObject Vec => new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "number" }, ["minItems"] = 3, ["maxItems"] = 3 };
        private static readonly JArray Tools = new JArray(
            Tool("scenario","Execute a bounded sequence of existing runtime_test actions in stable unpaused Play Mode. Steps: teleport_local_player, click_button, interact (Udon proxy/backing component id), udon_event (id and event), observe, wait_until (poll runtime observe until assertion passes). Each step has action, arguments without nested action, optional timeout_seconds. Scenario confirmation and current domain/scene tokens are inherited by teleport; explicit false or stale tokens are rejected. Numeric audio/Udon assertions accept expected or inclusive min/max. Custom Udon steps request export validation; unavailable export metadata is reported as unverified. Udon dispatch does not prove gameplay effects; follow it with an assertion. Requires current domain and scene token and confirm=true. Poll status; cancel stops remaining steps without undo. No multiplayer guarantee.",new JObject{["action"]=Action("start","status","cancel"),["steps"]=Prop("array","1–32 step objects"),["job_id"]=Prop("string","Exact active job ID"),["confirm"]=Prop("boolean","Confirm start or cancellation"),["expected_domain"]=Prop("string","Current editor domain"),["expected_scene_token"]=Prop("string","Current scene identity")},"action"),
            Tool("test_runner","Run selected exact full Unity Test Framework Edit Mode test names via installed public TestRunnerApi. Optional package; trusted C# opt-in and confirmation required because tests execute project code. Poll status for matching observed results; API acknowledgement for unknown outcome; no manual dialog. No automatic replay or test package installation.",new JObject{["action"]=Action("run","status","acknowledge"),["test_names"]=Prop("array","1–32 exact full test names, including arguments for parameterized tests"),["job_id"]=Prop("string","Exact unknown job for acknowledgement"),["confirm"]=Prop("boolean","Confirm selected tests or review")},"action"),
            Tool("presentation","World presentation: zone_plan validates local ambient UdonSharp wiring, inspect/configure camera, reverb and particles, assign existing audio mixer group, create procedural textures and source-based cubemaps. Scene edits require confirm and current domain/scene token; asset creations use reviewed plans. No automatic script attachment, SDK upload or VFX Graph.",new JObject{["action"]=Action("inspect","zone_plan","camera_configure","reverb_configure","particles_configure","mixer_assign","texture_preview","texture_create","cubemap_preview","cubemap_create"),["id"]=Id,["default_source_id"]=Id,["default_gain"]=Prop("number","Default source gain"),["template_version"]=Action("metres","legacy"),["sampling"]=Action("body","head","feet"),["zones"]=new JObject{["type"]="array",["minItems"]=1,["maxItems"]=32,["description"]="Metres default uses edge_metres (0.01–20); legacy uses edge_width (0.001–0.5). If template_version omitted and any edge_width supplied, legacy inferred; choose legacy explicitly for existing generated scripts. Follow returned template.",["items"]=new JObject{["type"]="object",["properties"]=new JObject{["marker_id"]=Id,["source_id"]=Id,["shape"]=Action("box","sphere"),["priority"]=Prop("integer","-10000 to 10000"),["edge_metres"]=Prop("number","Metre fade width; default .5"),["edge_width"]=Prop("number","Legacy normalized fade width; default .15"),["gain"]=Prop("number","0–1 gain")},["required"]=new JArray("marker_id","source_id","shape"),["additionalProperties"]=false}},["fade_seconds"]=Prop("number","Crossfade time constant"),["settings"]=Prop("object","Camera: enabled, orthographic, field_of_view, orthographic_size, near, far, depth, culling_mask. Reverb: enabled, preset (AudioReverbPreset except User), min_distance, max_distance. Particles: duration, loop, play_on_awake, max_particles, lifetime, speed, size, color, rate, shape, radius, material_path. Mixer: source_id and mixer_path/group_path or clear=true. Texture: width, height, pattern, color_a, color_b, srgb, mipmaps, compression. Cubemap: max_size, srgb, mipmaps, compression."),["path"]=Prop("string","Single original image for cubemap; mutually exclusive with faces"),["faces"]=new JObject{["type"]="array",["minItems"]=6,["maxItems"]=6,["description"]="Six named LDR PNG/JPEG faces of equal square power-of-two size; output PNG strip. Rotation clockwise then flip output axes.",["items"]=new JObject{["type"]="object",["properties"]=new JObject{["face"]=Action("+X","-X","+Y","-Y","+Z","-Z"),["path"]=Prop("string","Original imported face image"),["rotate"]=new JObject{["type"]="integer",["enum"]=new JArray(0,90,180,270)},["flip_x"]=Prop("boolean","Flip output horizontally"),["flip_y"]=Prop("boolean","Flip output vertically")},["required"]=new JArray("face","path"),["additionalProperties"]=false}},["destination"]=Prop("string","New Assets output path"),["plan_token"]=Prop("string","Exact preview token"),["confirm"]=Prop("boolean","Confirm changes"),["expected_domain"]=Prop("string","Current editor domain"),["expected_scene_token"]=Prop("string","Current scene token")},"action"),
            Tool("lod","Inspect and configure a scene LODGroup; configure creates it when absent. Each level has strictly decreasing transition_height, optional fade_width, and distinct child Renderer component IDs. No mesh simplification. Configure requires current domain, scene token and confirm; allow_instance_override=true enables a scene-only prefab instance override; prefab assets use prefab.edit.",new JObject{["action"]=Action("inspect","configure"),["id"]=Id,["levels"]=Prop("array","1–8 levels with transition_height and renderers"),["fade_mode"]=Action("None","CrossFade","SpeedTree"),["animate_cross_fading"]=Prop("boolean","Animate cross fade"),["allow_instance_override"]=Prop("boolean","Explicit scene-only prefab instance override"),["confirm"]=Prop("boolean","Confirm configure"),["expected_domain"]=Prop("string","Current editor domain"),["expected_scene_token"]=Prop("string","Current scene token")},"action"),
            Tool("physics","Native Unity 3D physics queries in the active scene physics world; raycast and shape casts return closest hit, overlaps use a bounded buffer and report saturation. player_clearance is an upright configurable capsule approximation, not VRChat runtime player collision. Layer matrix is read-only. Create new physic materials, assign shared materials, inspect/add/configure fixed, hinge or spring joints with confirmation and Undo for scene edits. No simulation or global physics setting edits. Execute separately from batch.",new JObject{["action"]=Action("raycast","sphere_cast","box_cast","capsule_cast","overlap_sphere","overlap_box","overlap_capsule","player_clearance","layer_matrix","material_create","material_inspect","material_assign","joint_inspect","joint_add","joint_configure"),["origin"]=Vec,["direction"]=Vec,["point_a"]=Vec,["point_b"]=Vec,["half_extents"]=Vec,["rotation"]=Vec,["distance"]=Prop("number","Cast distance in meters"),["radius"]=Prop("number","Sphere/capsule radius, default .2"),["height"]=Prop("number","Player capsule height, default 1.7"),["floor_clearance"]=Prop("number","Player capsule offset above foot position, default .02"),["layer_mask"]=Prop("integer","Unity layer bitmask; default Physics.DefaultRaycastLayers"),["include_triggers"]=Prop("boolean","Include trigger colliders; default false"),["limit"]=Prop("integer","Overlap result limit, max 256"),["id"]=Id,["path"]=Prop("string","Assets-relative .physicMaterial path"),["clear_material"]=Prop("boolean","Clear shared collider material"),["dynamic_friction"]=Prop("number","0–1"),["static_friction"]=Prop("number","0–1"),["bounciness"]=Prop("number","0–1"),["friction_combine"]=Action("Average","Minimum","Multiply","Maximum"),["bounce_combine"]=Action("Average","Minimum","Multiply","Maximum"),["joint_type"]=Action("fixed","hinge","spring"),["connected_body_id"]=Prop("integer","Same-scene Rigidbody component ID; 0 disconnects to world"),["anchor"]=Vec,["axis"]=Vec,["connected_anchor"]=Vec,["auto_configure_connected_anchor"]=Prop("boolean","Automatic connected anchor"),["enable_collision"]=Prop("boolean","Joint connected bodies may collide"),["enable_preprocessing"]=Prop("boolean","Unity joint preprocessing"),["break_force"]=Prop("number","Positive finite break force"),["break_torque"]=Prop("number","Positive finite break torque"),["confirm"]=Prop("boolean","Confirm asset creation or joint/material mutation"),["expected_domain"]=Prop("string","Current editor domain"),["expected_scene_token"]=Prop("string","Current scene identity")},"action"),
            Tool("packages","Inspect installed UPM and VPM-managed package identities. Review exact official Unity registry package versions, then confirmed install/update/remove with local package permission. Dependencies must already be installed at the requested exact version; protected VPM/SDK packages and arbitrary URLs are refused. Async job status survives domain reload; interrupted requests are never replayed. Not allowed in batch.",new JObject{["action"]=Action("list","search","plan_remove","install","update","remove","status","acknowledge"),["package"]=Prop("string","Exact package name"),["version"]=Prop("string","Exact stable version"),["job_id"]=Prop("string","Reviewed plan or interrupted job ID"),["confirm"]=Prop("boolean","Confirm exact reviewed operation"),["limit"]=Prop("integer","Page size"),["offset"]=Prop("integer","Page offset")},"action"),
            Tool("api","Read-only reflection of loaded public API types and member signatures; does not instantiate or invoke. Search by name or inspect exact full type name; ambiguous types require assembly name.",new JObject{["action"]=Action("search","inspect_type"),["query"]=Prop("string","Type name substring"),["type"]=Prop("string","Exact full name"),["assembly"]=Prop("string","Exact assembly simple name"),["limit"]=Prop("integer","Page size"),["offset"]=Prop("integer","Page offset")},"action"),
            Tool("environment", "Inspect or explicitly configure active scene RenderSettings, skybox, ambient, fog and sun. Mutations require confirm and expected_scene. Not Undoable. Tracked native bake jobs with progress and completion-event evidence; not an Undoable operation. Use disposable scenes or backups; detach_bake_data only clears a verified newly added lighting-data reference. Single clean saved normal scene and OnDemand bake mode required; Unity-classified previews are excluded. Not allowed in batch.", new JObject { ["action"] = Action("inspect","configure","start_bake","cancel_bake","bake_status","detach_bake_data"), ["allow_lighting_changes"] = Prop("boolean","Explicit acknowledgment that baking changes scene and assets"), ["allow_existing_lighting"] = Prop("boolean","Explicit opt-in to potentially overwrite prior lighting data; back it up first"), ["job_id"] = Prop("string","Exact terminal bake job ID for detach"), ["expected_guid"] = Prop("string","Exact current lighting data GUID for detach"), ["confirm"] = Prop("boolean","Confirm non-Undoable change"), ["expected_scene"] = Prop("string","Exact saved active scene path"), ["skybox_path"] = Prop("string","Built-in Skybox shader material Assets path"), ["clear_skybox"] = Prop("boolean","Clear skybox"), ["sun_id"] = Id, ["clear_sun"] = Prop("boolean","Clear sun"), ["ambient_mode"] = Action("Skybox","Trilight","Flat","Custom"), ["ambient_light"] = Prop("array","RGB/RGBA flat ambient"), ["ambient_sky"] = Prop("array","RGB/RGBA sky ambient"), ["ambient_equator"] = Prop("array","RGB/RGBA equator"), ["ambient_ground"] = Prop("array","RGB/RGBA ground"), ["ambient_intensity"] = Prop("number","0–8"), ["reflection_intensity"] = Prop("number","0–1"), ["fog"] = Prop("boolean","Enable fog"), ["fog_mode"] = Action("Linear","Exponential","ExponentialSquared"), ["fog_color"] = Prop("array","RGB/RGBA fog"), ["fog_density"] = Prop("number","0–1"), ["fog_start"] = Prop("number","Linear fog start"), ["fog_end"] = Prop("number","Linear fog end") }, "action"),
            Tool("model_materials", "Inspect imported model renderer slots; create built-in Standard PBR materials with metallic/smoothness map packing and create new prefab variants with explicit slot overrides. Confirm writes; exact model GUID, renderer indices/paths and slots required for variant. Existing assets not overwritten. Normal maps must be imported as NormalMap, scalar maps linear. Not Undoable, not allowed in batch.", new JObject { ["action"] = Action("inspect_model","create_pbr","create_model_prefab"), ["path"] = Prop("string","New .mat or .prefab Assets path"), ["model_path"] = Prop("string","Imported model Assets path"), ["expected_guid"] = Prop("string","Exact observed model GUID"), ["assignments"] = new JObject{["type"]="array",["description"]="Both renderer index and exact renderer_path from inspect_model are required as an identity check; empty path identifies model root.",["minItems"]=1,["maxItems"]=256,["items"]=new JObject{["type"]="object",["properties"]=new JObject{["renderer"]=Prop("integer","Renderer index"),["renderer_path"]=Prop("string","Exact relative renderer path"),["slot"]=Prop("integer","Material slot index"),["material_path"]=Prop("string","Existing Assets material")},["required"]=new JArray("renderer","renderer_path","slot","material_path"),["additionalProperties"]=false}}, ["diffuse_path"] = Prop("string","Diffuse texture"), ["normal_path"] = Prop("string","Normal texture"), ["occlusion_path"] = Prop("string","Linear AO texture"), ["roughness_path"] = Prop("string","Linear roughness texture"), ["metallic_path"] = Prop("string","Linear metallic texture"), ["metallic"] = Prop("number","Fallback metallic 0–1"), ["smoothness"] = Prop("number","Fallback smoothness 0–1"), ["confirm"] = Prop("boolean","Confirm new assets") }, "action"),
            Tool("vrchat_preflight", "Read-only local heuristic scene checks for missing scripts, descriptors, spawn references, compiler errors, material slots and basic Udon/physics references. NOT authoritative SDK validation; never builds, uploads or changes anything.", new JObject { ["kind"] = Action("world","avatar"), ["offset"] = Prop("integer","Issue page offset"), ["limit"] = Prop("integer","Issue page size") }),
            Tool("sketchfab", "Models provided by Sketchfab. Optional public or personal-token authenticated model discovery and license/creator metadata. Search and info return asynchronous domain-local jobs; poll job. User must enable network access locally. Configure credentials only in the local dashboard; auth_test verifies the Data API; download_auth_test checks the selected credential against account metadata, not download entitlement. Download defaults to the existing personal API token; optional OAuth via auth_mode. Requires reviewed info job, matching license URL and confirm=true. No automatic credential fallback on denial. Only self-contained GLB with verified CC BY or CC0 metadata; 96 MiB maximum. Import staged GLB into a new Assets folder using an installed glTF importer, confirm=true. Attribution/provenance retained; user must include required credits in the published work. A completed staged download survives a normal domain reload in the same editor process; running downloads and imports are never replayed. Search/info jobs are domain-local. Not allowed in batch.", new JObject { ["action"] = Action("status","search","info","job","jobs","auth_test","download_auth_test","download","import","discard"), ["downloadable"] = Prop("boolean","Only downloadable models (default true); false includes other models"), ["query"] = Prop("string","Search query"), ["uid"] = Prop("string","32 character model UID"), ["cursor"] = Prop("string","Opaque next_cursor from recent search in same domain; identical query, limit and downloadable filter required"), ["job_id"] = Prop("string","Reviewed info job for download, ready download job for import/discard"), ["auth_mode"]=Action("auto","personal_token","oauth"), ["expected_license_url"]=Prop("string","Exact reviewed license URL from info"), ["confirm"]=Prop("boolean","Confirm reviewed license, download or import"), ["limit"] = Prop("integer","Page size 1–24") }, "action"),
            Tool("integrations", "Optional installed VRChat package inventory, package prefab discovery and confirmed scene placement, and append-only Modular Avatar Merge Animator authoring. Does not install packages or invoke build hooks. ma_merge_animator requires avatar object ID and existing controller path, confirm=true; refuses existing merge component. VRCFury/NDMF inspection only except native package prefab placement. Optional Bakery and VRC Light Volumes actions (direct atlas and shadows require supported 3.0.1 public API, manager id, clean saved scene, both lighting overwrite flags; poll lighting_status.volume_output_job for automatic output observations. For uncertain jobs only, lighting_status or bakery_status accepts acknowledge=true, confirm=true and exact expected_job_id; no local dialog): vizvid_playlist_inspect, vizvid_playlist_append, lighting_status, lighting_components, lighting_inspect, lighting_add, lighting_add_many, lighting_configure, lighting_bind_audiolink, lighting_generate_atlas, lighting_bake_shadows, bakery_status and bakery_start. Lighting mutations require exact expected_scene and confirmation; Bakery requires a single loaded saved clean scene and explicit asset overwrite acknowledgement. Run separately from scene edits, poll completion, then reacquire IDs: accepting a bake invalidates scene_token even if domain is unchanged. lighting_add accepts exact target_path or target_global_id for the owning object. lighting_inspect/configure resolve a unique component on that object; specify kind if ambiguous. lighting_add_many adds and configures multiple Bakery lights in one Undo group. VizVid playlist inspect/append accepts FrontendHandler ID or a unique handler resolved from a scene GameObject ID or exact target_path; append requires unique name, entries, exact expected_scene and confirm=true. Only the listed lighting and VizVid playlist actions allowed in batch; normal confirmation and scene checks remain.", new JObject { ["action"] = Action("status","components","prefabs","place_prefab","ma_merge_animator","vizvid_playlist_inspect","vizvid_playlist_append","lighting_status","lighting_components","lighting_inspect","lighting_add","lighting_add_many","lighting_configure","lighting_bind_audiolink","lighting_generate_atlas","lighting_bake_shadows","bakery_status","bakery_start"), ["integration"] = Action("modular_avatar","vrcfury","audiolink","ndmf","light_volumes","vizvid"), ["kind"] = Action("bakery_direct","bakery_point","bakery_sky","bakery_mesh","bakery_volume","bakery_group_selector","bakery_settings","volume_manager","light_volume","point_light_volume","volume_audiolink"), ["entries"]=new JObject{["type"]="array",["minItems"]=1,["maxItems"]=128,["description"]="VizVid append entries: title, url, optional quest_url and ios_url, required one-based player_index from inspect",["items"]=new JObject{["type"]="object",["properties"]=new JObject{["title"]=Prop("string","Video title"),["url"]=Prop("string","PC HTTP(S) media URL"),["quest_url"]=Prop("string","Optional mobile URL"),["ios_url"]=Prop("string","Optional iOS URL when supported"),["player_index"]=Prop("integer","One-based installed player index")},["required"]=new JArray("title","url","player_index"),["additionalProperties"]=false}}, ["settings"] = Prop("object","Allowlisted serialized values returned by lighting_inspect; applied on add or configure"), ["copy_unity_light"]=Prop("boolean","Copy matching Unity Point/Directional color and intensity into a new Bakery point/direct light; explicit settings override; Unity Light is unchanged"), ["expected_scene"] = Prop("string","Exact saved active scene path for lighting mutations"), ["audio_source_id"] = Id, ["target_ids"] = Prop("array","lighting_add_many: 1–128 unique GameObject IDs; lighting_bind_audiolink: volume component IDs replacing previous targets"), ["bake_mode"] = Action("lightmaps","light_probes","reflection_probes"), ["expected_job_id"] = Prop("string","Previous job ID from bakery_status or lighting_status.volume_output_job"), ["acknowledge"]=Prop("boolean","Only with lighting_status or bakery_status: acknowledge the exact uncertain job after inspecting output and logs; no success inferred"), ["allow_lighting_changes"] = Prop("boolean","Explicit acknowledgement of non-Undoable lighting asset mutations"), ["allow_existing_lighting"] = Prop("boolean","Back up first; optional lighting operations may overwrite existing outputs"), ["id"] = Id, ["path"] = Prop("string","Exact package prefab path or Assets animator controller path"), ["parent_id"] = Id, ["name"] = Prop("string","Instance name"), ["unique_name"] = Prop("boolean","Unique sibling name"), ["position"] = Vec, ["rotation"] = Vec, ["scale"] = Vec, ["space"] = Action("local","world"), ["layer"] = Action("Base","Additive","Gesture","Action","FX"), ["path_mode"] = Action("Relative","Absolute"), ["confirm"] = Prop("boolean","Confirm creation"), ["limit"] = Prop("integer","Page size"), ["offset"] = Prop("integer","Page offset") }, "action"),
            Tool("lighting", "Inspect scene lighting and environment settings; create or configure a Light with Undo; mutations return compact IDs unless response_detail=full. Reflection probes: probe_create/configure/inspect/list, and probe_bake_custom to a new .exr asset for a custom-mode probe. This tool does not bake lightmaps; use environment.start_bake or integrations.bakery_start. Custom bake is synchronous, non-Undoable, requires saved clean scene and confirmation.", new JObject { ["action"] = Action("list","environment","inspect","configure","create","probe_create","probe_configure","probe_inspect","probe_list","probe_bake_custom"), ["id"] = Id, ["name"]=Prop("string","New light name"), ["parent_id"]=Id, ["position"]=Vec, ["rotation"]=Vec, ["space"]=Action("local","world"), ["response_detail"]=Action("compact","full"), ["type"] = Prop("string","Unity LightType name"), ["color"] = Prop("array","RGB or RGBA"), ["size"]=Vec, ["center"]=Vec, ["resolution"]=Prop("integer","Probe resolution power of two 16–512"), ["importance"]=Prop("integer","Probe importance 0–1000"), ["box_projection"]=Prop("boolean","Box projection"), ["blend_distance"]=Prop("number","Probe blend distance"), ["hdr"]=Prop("boolean","Probe HDR"), ["mode"]=Action("Baked","Realtime","Custom"), ["near_clip"]=Prop("number","Probe near clip"), ["far_clip"]=Prop("number","Probe far clip"), ["path"]=Prop("string","New Assets .exr for custom probe bake"), ["expected_scene"]=Prop("string","Exact active saved scene for bake"), ["confirm"]=Prop("boolean","Confirm non-Undoable bake"), ["intensity"] = Prop("number","intensity"), ["range"] = Prop("number","range"), ["spot_angle"] = Prop("number","spot angle"), ["shadows"] = Prop("string","None, Hard, Soft"), ["shadow_strength"] = Prop("number","shadow strength"), ["bake_type"] = Prop("string","Realtime, Mixed, Baked"), ["enabled"] = Prop("boolean","enabled"), ["culling_mask"] = Prop("integer","culling mask"), ["offset"] = Prop("integer","offset"), ["limit"] = Prop("integer","limit") }, "action"),
            Tool("audio", "Inspect audio sources and clips; configure existing AudioSource with Undo. List and configure return compact object identity; response_detail=full restores detail. Does not generate audio.", new JObject { ["action"] = Action("list","inspect","clip_info","configure"), ["id"] = Id, ["response_detail"]=Action("compact","full"), ["path"] = Prop("string","AudioClip Assets path"), ["clip_path"] = Prop("string","clip path"), ["clear_clip"] = Prop("boolean","clear clip"), ["volume"] = Prop("number","volume"), ["pitch"] = Prop("number","pitch"), ["spatial_blend"] = Prop("number","spatial blend"), ["min_distance"] = Prop("number","min distance"), ["max_distance"] = Prop("number","max distance"), ["rolloff"] = Prop("string","rolloff"), ["priority"] = Prop("integer","priority"), ["enabled"] = Prop("boolean","enabled"), ["loop"] = Prop("boolean","loop"), ["mute"] = Prop("boolean","mute"), ["play_on_awake"] = Prop("boolean","play on awake"), ["offset"] = Prop("integer","offset"), ["limit"] = Prop("integer","limit") }, "action"),
            Tool("terrain", "Create/place/inspect native terrain; compact placement and inventory; response_detail=full includes full object data; bounded height patches, whole-terrain generation/sculpt/resample/import, native TerrainLayers, slope/elevation painting and renderer configuration. TerrainData writes affect all users; confirm and exact GUID required. Whole-terrain writes support up to 1025 height samples and paint up to 1024 alpha samples and 8 layers. Back up before large edits; asset creation is not Undoable. generate settings: preset mountains/summit, seed, wavelength (meters), octaves, base_height, relief, ridge_strength, plateau_height, plateau_radius/blend (meters), center_x/z (normalized), erosion_iterations (0–4 thermal), talus_degrees, hydraulic_droplets (0–100000), hydraulic_strength (0–1), ridge_mask (0–1, sharper connected ridges). Defaults retain legacy terrain. sculpt settings: mode raise/lower/flatten/smooth, normalized center_x/z, radius meters, strength normalized 0–1, target_height normalized, iterations (1–4). Heights normalized 0–1; rows are Z. create_layer settings: diffuse_path, normal_path, mask_path, tile_x/z meters, normal_scale, metallic, smoothness. set_layers resets paint; replace=true required for existing layers. paint_rules uses ordered layer indices and blends normalized height and slope degrees. configure targets live Terrain ID; native_material=true resets custom material to native default. Import RAW16 or readable linear texture, resampled to target. Heavy actions not allowed in batch.", new JObject { ["action"] = Action("list","create_data","place","inspect","read_heights","set_heights","create_layer","inspect_layer","set_layers","paint_rules","generate","sculpt","resize_heightmap","import_heightmap","configure"), ["path"] = Prop("string","TerrainData or TerrainLayer Assets path"), ["id"]=Id, ["response_detail"]=Action("compact","full"), ["settings"]=Prop("object","Action-specific settings described in terrain tool"), ["layer_paths"]=Prop("array","1–8 ordered TerrainLayer asset paths"), ["replace"]=Prop("boolean","Explicitly replace existing layers and reset paint"), ["rules"]=new JObject{["type"]="array",["description"]="Each rule: layer (integer), optional min_height/max_height (0–1), min_slope/max_slope (0–90 degrees), height_blend, slope_blend, weight.",["minItems"]=1,["maxItems"]=8,["items"]=new JObject{["type"]="object",["properties"]=new JObject{["layer"]=Prop("integer","Layer index"),["min_height"]=Prop("number","0–1"),["max_height"]=Prop("number","0–1"),["min_slope"]=Prop("number","Degrees"),["max_slope"]=Prop("number","Degrees"),["height_blend"]=Prop("number","Normalized elevation fade"),["slope_blend"]=Prop("number","Degrees of slope fade"),["weight"]=Prop("number","Relative weight")},["required"]=new JArray("layer"),["additionalProperties"]=false}}, ["fallback_layer"]=Prop("integer","Layer index for unmatched paint"), ["noise_strength"]=Prop("number","0–1 edge variation"), ["noise_wavelength"]=Prop("number","Paint noise wavelength in meters"), ["seed"]=Prop("integer","Paint noise seed"), ["alphamap_resolution"]=Prop("integer","128, 256, 512 or 1024 on create_data"), ["heightmap_path"]=Prop("string","Existing Assets-relative .raw or readable linear Texture2D"), ["source_resolution"]=Prop("integer","RAW square sample count, 2–2049"), ["byte_order"]=Action("little","big"), ["flip_z"]=Prop("boolean","Reverse source row order"), ["name"] = Prop("string","name"), ["unique_name"] = Prop("boolean","unique name"), ["size"] = Vec, ["position"] = Vec, ["resolution"] = Prop("integer","resolution"), ["x"] = Prop("integer","x"), ["y"] = Prop("integer","y"), ["width"] = Prop("integer","width"), ["height"] = Prop("integer","height"), ["heights"] = Prop("array","set_heights: height rows (Z), each with width normalized X samples 0–1; Unity quantizes stored heights. Not a flattened array."), ["height_format"]=Action("json","float32_le_base64"), ["expected_guid"] = Prop("string","expected guid"), ["confirm"] = Prop("boolean","confirm"), ["offset"] = Prop("integer","offset"), ["limit"] = Prop("integer","limit") }, "action"),
            Tool("asset_importer", "Inspect or configure texture, model and audio import settings in Assets only. Configure requires confirmation and exact GUID; reimport is not Undoable. Settings keys are returned by inspect; platform overrides not edited. Not allowed in batch.", new JObject { ["action"] = Action("inspect","configure"), ["path"] = Prop("string","path"), ["settings"] = Prop("object","Texture: texture_type, srgb, max_size, mipmaps, readable, compression. Model: global_scale, readable, import_animation, import_cameras, import_lights. Audio: load_type, compression_format, quality, force_mono."), ["expected_guid"] = Prop("string","expected guid"), ["confirm"] = Prop("boolean","confirm") }, "action"),
            Tool("mesh", "Read-only mesh inventory, submesh topology and local vertex pages. Specify scene object ID or Assets path; use mesh_name for unique imported mesh. Vertex reads require a readable mesh.", new JObject { ["action"] = Action("list","inspect","vertices"), ["id"] = Id, ["path"] = Prop("string","path"), ["mesh_name"] = Prop("string","mesh name"), ["offset"] = Prop("integer","offset"), ["limit"] = Prop("integer","limit") }, "action"),
            Tool("polyhaven", "Powered by Poly Haven. Discover CC0 materials, HDRIs and FBX models. Enable network access locally. Search/info/plan/download return domain-local asynchronous jobs; poll job or jobs. Review plan then download with confirm=true; queue import of the ready download job with confirm=true in idle Edit Mode, then poll job. acquire combines planning, verified download and queued import for a confirmed asset ID/type/resolution; no overwrite or scene placement. One staged download, 96 MiB maximum, 1k/2k only. Metadata-only status works offline. job returns compact download metadata; jobs lists compact summaries. response_detail=full restores all fields. Plans and individual search results retain their details. Not allowed in batch.", new JObject { ["action"] = Action("status","search","info","plan","download","job","jobs","import","discard","acquire"), ["response_detail"]=Action("compact","full"), ["asset_type"] = Action("textures","hdris","models"), ["query"] = Prop("string","Case-insensitive keyword search"), ["asset_id"] = Prop("string","Poly Haven asset slug"), ["resolution"] = Action("1k","2k"), ["job_id"] = Prop("string","Job ID returned by queued request"), ["confirm"] = Prop("boolean","Confirm reviewed download or import"), ["limit"] = Prop("integer","Search page size, max 100"), ["offset"] = Prop("integer","Search page offset") }, "action"),
            Tool("probuilder", "Optional native ProBuilder 5.2 geometry authoring. status works without the package. Create editable shapes (including open hemispheres revolved profiles, profile sweeps and lofts) and confirmed create_room with interior size, thickness, optional door_wall and ceiling; inspect paged compact faces/vertices/edges with fields or full detail (faces: index, vertices, triangles, center_local, normal_local, material_slot, smoothing_group, manual_uv; vertices: index, local, world; edges: index, vertices, faces, shared_vertices, endpoints_local, boundary, length_local), and edit geometry using expected_revision from inspection. All face and vertex indices are zero-based and may change after edits. Creation uses a supported default material if none supplied; compact result by default, full detail opt-in. mesh_collider does not require a revision unless one is provided. Shape dimensions are local mesh dimensions. Hemisphere: radius, segments around Y, rings from equator to apex; origin at equator, open base. Lathe: profile of [radius,y] points ordered from bottom to top, open ends unless profile meets axis. faces=outward/inward/both for revolved shapes. Sweep: closed 2D profile [x,y] points without duplicate endpoint, path_points (2–64 local XYZ), optional up vector; straight extrusion uses two path points. Loft: sections (2–64 matching planar closed XYZ profiles, consistently wound toward next section). caps defaults true. Profiles and paths must be simple, nondegenerate; sharp corners use averaged tangents, not exact CAD miters. smoothing_angle groups adjacent faces. bevel_width is a single native bevel pass on manifold edges. uv_tile_m gives planar metric UVs; uv_projection=cylindrical/spherical gives normalized angular UVs (omit uv_tile_m), uv_space selects local/world projection. closed_profile=true closes a simple positive-radius lathe cross-section. Creation ensures a collider unless collider=none; result reports actual collider presence. Arch uses radius/angle for XY and size.z for depth; pivot_mode=arc_center places the radial center at position, bounds_center preserves the default; radial cylinder/cone/pipe use radius and size.y; icosphere uses radius; plane uses size.x/z. Other axes ignored. Revision covers topology, positions, face metadata, readable mesh colors/UV0 and material assignments, not all editor state. Placement uses local/world transform convention. Edits require write permission and Edit Mode. Persistent/shared meshes and prefab instances are not edited.", new JObject { ["action"] = Action("status","list","create","inspect","faces","vertices","extrude","delete_faces","reverse_faces","triangulate","detach_faces","set_face_material","set_face_color","set_smoothing","auto_uv","move_vertices","select_faces","select_vertices","clear_selection","rebuild","mesh_collider","edges","bevel_edges","bridge_edges","connect_edges","connect_faces","select_edges","create_room"), ["door_wall"] = Action("none","north","south","east","west"), ["door_width"] = Prop("number","Room doorway width"), ["door_height"] = Prop("number","Room doorway height"), ["floor_material_path"] = Prop("string","Optional room floor material"), ["ceiling"] = Prop("boolean","Add ceiling"), ["colliders"] = Prop("boolean","Room collision (default true)"), ["id"] = Id, ["parent_id"] = Id, ["name"] = Prop("string","Object name"), ["unique_name"] = Prop("boolean","Unique sibling name (default true)"), ["shape"] = Action("cube","prism","stairs","plane","cylinder","cone","pipe","arch","icosphere","hemisphere","lathe","sweep","loft"), ["pivot_mode"]=Action("bounds_center","arc_center"), ["profile"]=Prop("array","Lathe [radius,y] or sweep closed [x,y] profile"), ["path_points"]=Prop("array","Sweep local XYZ stations, 2–64"), ["up"]=Vec, ["sections"]=Prop("array","Loft: 2–64 matching arrays of closed XYZ profiles, 3–64 vertices per section"), ["caps"]=Prop("boolean","Cap sweep/loft ends (default true)"), ["rings"]=Prop("integer","Hemisphere latitude rings 2–32"), ["faces"]=Action("outward","inward","both"), ["smoothing_angle"]=Prop("number","Automatic smoothing angle in degrees 0–180"), ["bevel_width"]=Prop("number","Single native bevel pass on manifold edges, mesh-local width"), ["uv_tile_m"]=Prop("number","Meters per UV tile, planar projection"), ["uv_space"]=Action("local","world"), ["uv_projection"]=Action("planar","cylindrical","spherical"), ["closed_profile"]=Prop("boolean","Close a simple positive-radius lathe profile"), ["collider"]=Action("default","none"), ["response_detail"]=Action("compact","full"), ["fields"]=FieldList("Page item fields; index and top-level revision retained"), ["size"] = Vec, ["position"] = Vec, ["rotation"] = Vec, ["scale"] = Vec, ["space"] = Action("local","world"), ["radius"] = Prop("number","Radius for radial shapes"), ["thickness"] = Prop("number","Pipe thickness or arch width"), ["angle"] = Prop("number","Arch angle in degrees"), ["segments"] = Prop("integer","Radial divisions or stair count"), ["cuts"] = Prop("integer","Plane/cylinder/pipe cuts or icosphere subdivisions"), ["material_path"] = Prop("string","Existing Assets material"), ["face_indices"] = Prop("array","Zero-based face indices from faces"), ["vertex_indices"] = Prop("array","Zero-based vertex indices; move expands shared vertices"), ["edge_indices"] = Prop("array","Zero-based shared edge indices from edges, same revision; bridge selects two nondegenerate boundary edges on distinct faces facing a gap"), ["expected_revision"] = Prop("string","Required mesh revision from inspect/faces/vertices for edits"), ["distance"] = Prop("number","Face-normal extrusion distance in mesh-local units"), ["delta"] = Vec, ["color"] = Prop("array","RGB or RGBA vertex color"), ["smoothing_group"] = Prop("integer","Smoothing group, 0 for hard faces"), ["convex"] = Prop("boolean","MeshCollider convex flag, default false"), ["confirm"] = Prop("boolean","Required for deleting faces and new topology edits"), ["limit"] = Prop("integer","Page size"), ["offset"] = Prop("integer","Page offset") }, "action"),
            Tool("project", "Inspect Unity and VRChat SDK/project readiness and permissions; context combines scene identity, permissions, catalog fingerprint and active job indicators without full integration discovery; start/stop Play Mode, or request compilation. Play/stop return a transition job; poll project.status or runtime_test.status for completion. Unity/UdonSharp compilation and Play entry can serialize unrelated assets; a disposable scene does not isolate project-wide callbacks. health is an off-thread cached snapshot available while the editor queue is blocked. schema returns live catalog, a named definition, compact index_only tool/action inventory, or summary_only catalog fingerprint. Compare known_catalog_sha256 to detect stale discovery. extension_call is a confirmed fallback for a registered extension if client discovery is stale. compile_status tracks the latest explicit compile request. refresh imports already-existing Assets files or refreshes the database with confirm=true. tool_call invokes built-in tools except project, batch and editor_code through normal guards with matching known_catalog_sha256 and confirm=true when client discovery is stale. operation_status checks a receipt across domain reload, or lists bounded recent receipts when operation_id is omitted; absence or returned_error never proves no mutation.", new JObject { ["action"] = Action("status", "play", "stop", "compile", "health", "schema", "extension_call", "compile_status", "refresh", "operation_status","tool_call","context"), ["operation_id"]=Prop("string","Receipt ID from a prior operation or transport error"), ["tool"] = Prop("string","Exact tool name for schema or extension_call; omit for full catalog"), ["summary_only"]=Prop("boolean","Return only catalog fingerprint and counts"), ["index_only"]=Prop("boolean","Return compact tool/action inventory instead of full schemas"), ["known_catalog_sha256"]=Prop("string","Previous catalog digest; report whether changed"), ["arguments"] = Prop("object","Exact arguments for extension_call or nonrecursive built-in tool_call"), ["confirm"] = Prop("boolean","Confirm trusted extension or catalog fallback invocation"), ["job_id"] = Prop("string","Optional exact latest compile job ID"), ["paths"]=new JObject{["type"]="array",["items"]=Prop("string","Existing Assets-relative file"),["minItems"]=1,["maxItems"]=64} }, "action"),
            Tool("scene", "Inspect active scene hierarchy, find by name/path/component type, find_in_bounds using active enabled renderer/collider world AABBs, resolve exact paths or persisted global IDs, inspect selection, or save. Lists are compact by default; response_detail=full or fields selects details. resolve includes global_id in full detail when round-trip verified. save_as saves a new path, create_isolated creates an empty saved scene, open switches to an existing scene. status inventories the loaded scene setup and blockers. save_as can save one selected normal scene by handle; switching requires all normal scenes saved and clean, exact expected_scene and confirmation. For multiple scenes, supply every expected_scene_handles value from status. restore_setup reopens an explicitly supplied saved scene setup. No scene switch in batch.", new JObject { ["action"] = Action("list", "save", "find", "find_in_bounds", "resolve", "selection", "status", "save_as", "create_isolated", "open", "restore_setup"), ["path"] = Prop("string","Assets-relative .unity path; new for save_as/create_isolated, existing for open"), ["expected_scene"] = Prop("string","Exact active or selected save_as scene path; empty string for untitled"), ["scene_handle"] = Prop("integer","Optional normal loaded scene handle for save or save_as; targeted save requires confirmation and exact path"), ["expected_scene_handles"] = new JObject{["type"]="array",["items"]=Prop("integer","Exact scene handle from status"),["description"]="Required for switching a multi-scene setup; include all normal scene handles"}, ["setup"] = new JObject{["type"]="array",["description"]="Saved setup for restore_setup: explicit path, loaded and active fields; one loaded active scene",["items"]=new JObject{["type"]="object",["properties"]=new JObject{["path"]=Prop("string","Existing Assets-relative scene path"),["loaded"]=Prop("boolean","Load scene contents"),["active"]=Prop("boolean","Make active scene")},["required"]=new JArray("path","loaded","active"),["additionalProperties"]=false}}, ["confirm"] = Prop("boolean","Confirm scene save-as or switch"), ["center"]=Vec, ["size"]=Vec, ["bounds_kind"]=Action("renderer","collider","either"), ["exclude_terrain"]=Prop("boolean","Exclude Terrain and TerrainCollider objects from bounds queries"), ["max_bounds_size"]=Prop("number","Optional maximum world AABB longest dimension for a matching renderer or collider, in meters"), ["query"] = Prop("string", "Case-insensitive object name or exact hierarchy path"), ["paths"]=new JObject{["type"]="array",["items"]=Prop("string","Exact active-scene hierarchy path"),["minItems"]=1,["maxItems"]=256}, ["global_ids"]=new JObject{["type"]="array",["items"]=Prop("string","Saved scene GlobalObjectId string"),["minItems"]=1,["maxItems"]=256}, ["exact"]=Prop("boolean","Match exact hierarchy path only"), ["offset"]=Prop("integer","Page offset"), ["fields"]=FieldList("Scene object fields including component_types (strings only); id, name and hierarchy_path retained"), ["component_type"]=Prop("string","Exact component full type name"), ["response_detail"]=Action("compact","full"), ["limit"] = Prop("integer", "Maximum objects, default 200, max 1000") }, "action"),
            Tool("gameobject", "Create, inspect, transform, rename, activate, reparent or delete a scene object. All mutations use Undo. Creation/update return compact IDs; inspect defaults to full for compatibility, compact omits duplicate world transforms, fields selects exact fields. static_set adds/removes specific Unity flags; recursive scope requires confirmation or validate_only, supports renderer_only and exclude_paths subtrees. collider_audit previews missing static mesh colliders under exact root; collider_fix requires selected target_paths from audit, exact expected_scene, expected_scene_token and confirm. Skips generated text meshes, existing collider coverage, prefab instances, rigidbodies, LODGroups and excluded subtrees. Audit reports skipped prefab roots; include_prefab_instances=true inspects them read-only, never enables repair. Primitive creation accepts material_path and collider=none. Specify parent_id=0 for root. Position, rotation and scale default to parent-local; space=world selects world coordinates and nonnegative world axis lengths for scale. Creation defaults to zero position/rotation and unit scale in the selected space. Updates preserve omitted fields (reparenting preserves world pose before explicit edits).", new JObject { ["action"] = Action("inspect", "create", "update", "delete","static_set","collider_audit","collider_fix"), ["id"] = Id, ["fields"]=FieldList("Object inspection fields"), ["static_add"]=FieldList("Flags to enable: ContributeGI, BatchingStatic, ReflectionProbeStatic, OccluderStatic, OccludeeStatic"), ["static_remove"]=FieldList("Flags to disable"), ["recursive"]=Prop("boolean","Include descendants; default false"), ["renderer_only"]=Prop("boolean","Only objects with Renderer or Terrain; default false"), ["exclude_paths"]=new JObject{["type"]="array",["items"]=Prop("string","Exact hierarchy subtree to exclude"),["maxItems"]=128}, ["validate_only"]=Prop("boolean","Preview static changes; no writes"), ["expected_scene"]=Prop("string","Exact saved active scene path for collider_fix"), ["target_paths"]=new JObject{["type"]="array",["items"]=Prop("string","Exact audited mesh object path"),["minItems"]=1,["maxItems"]=128}, ["min_size"]=Prop("number","Minimum longest dimension of renderer world bounds in meters, default 0"), ["include_prefab_instances"]=Prop("boolean","Read-only audit of prefab instance meshes; not valid for collider_fix"), ["prefab_offset"]=Prop("integer","Skipped prefab root summary offset"), ["offset"]=Prop("integer","Collider audit page offset"), ["limit"]=Prop("integer","Collider audit page size, max 200"), ["confirm"]=Prop("boolean","Required for deletion or recursive static writes"), ["parent_id"] = Id, ["name"] = Prop("string", "Object name"), ["unique_name"]=Prop("boolean","Make creation name unique among siblings when true"), ["primitive"] = Action("empty", "cube", "sphere", "plane", "quad", "capsule", "cylinder"), ["position"] = Vec, ["space"] = Action("local","world"), ["rotation"] = Vec, ["scale"] = Vec, ["active"] = Prop("boolean", "Active state"), ["response_detail"]=Action("compact","full"), ["material_path"]=Prop("string","Existing Assets material for primitive creation"), ["collider"]=Action("default","none") }, "action"),
            Tool("component", "Inspect, add or set standard Unity components. Use exact target_path/target_global_id plus component_type for a unique component instead of its live ID; add targets the owning GameObject. remove supports Collider, Light, Camera, AudioSource and ReflectionProbe only, with confirm=true; Transform, custom scripts and protected VRChat components are not removable. enable sets enabled for supported standard Behaviour, Collider or Renderer. Add/set return compact IDs and changed field by default; response_detail=full returns all inspected fields. Inspect defaults to full; property_names selects exact serialized property paths; response_detail=compact returns identity. Udon behaviours are not added via this tool.", new JObject { ["action"] = Action("inspect", "add", "set","remove","enable"), ["response_detail"]=Action("compact","full"), ["property_names"]=FieldList("Exact serialized property paths for inspect"), ["id"] = Id, ["type"] = Prop("string", "Exact fully qualified Unity component type for add"), ["component_type"]=Prop("string","Exact fully qualified component type for path-based inspect/set/remove/enable; unique match required"), ["property"] = Prop("string", "Serialized property path"), ["confirm"]=Prop("boolean","Confirm component removal"), ["enabled"]=Prop("boolean","New enabled state"), ["value"] = new JObject { ["description"] = "Scalar, 3-number vector, object instance ID, asset path, or null for a reference" } }, "action"),
            Tool("assets", "Search or inspect project assets. Search uses Unity AssetDatabase filters such as t:Material or t:AnimatorController. Use dirty to list unsaved assets; trash_preview checks individual materials, prefabs, animation clips, Animator controllers, VRChat expression assets, TerrainData and physically empty folders; then trash with exact GUID and explicit confirmation. Optional allow_unrelated_dirty permits scoped cleanup only when bounded live dependency checks find no relation; dirty targets, unverified objects, dirty scenes and saved references still block. Inspect saved dependencies, paged reverse references and subasset GUID/file IDs; use local_file_id_exact decimal string to avoid JSON integer rounding. For large reverse scans use reverse_scan_start then reverse_scan_status with job_id, and reverse_scan_cancel to stop; bounded main-thread time slices, read-only. move_preview returns expected_guid and revision; move and duplicate require exact destination, expected_guid, expected_revision, matching move_plan_token or duplicate_plan_token passed as plan_token, and confirmation. Use separate calls outside batch. There is no delete action. Trash and filesystem asset operations are not Undoable.", new JObject { ["action"] = Action("find", "inspect", "create_folder", "save", "trash_preview", "trash", "dirty","dependencies","reverse_dependencies","reverse_scan_start","reverse_scan_status","reverse_scan_cancel","subassets","move_preview","move","duplicate"), ["query"] = Prop("string", "AssetDatabase filter"), ["path"] = Prop("string", "Asset path"), ["limit"] = Prop("integer", "Maximum matches"), ["expected_guid"] = Prop("string","Exact GUID returned by preview or inspect"), ["expected_revision"]=Prop("string","Current asset revision from move_preview, subassets or trash_preview; recommended for trash"), ["plan_token"]=Prop("string","Matching move_plan_token or duplicate_plan_token from move_preview"), ["destination"]=Prop("string","New Assets file path, same extension"), ["offset"]=Prop("integer","Page offset or reverse scan offset"), ["recursive"]=Prop("boolean","Transitive saved dependencies"), ["scan_token"]=Prop("string","Reverse scan inventory token from first page"), ["job_id"]=Prop("string","Exact reverse dependency scan job ID"), ["allow_unrelated_dirty"] = Prop("boolean","Explicit opt-in to scoped dirty asset dependency scan; default false"), ["confirm"] = Prop("boolean","Explicitly move the asset to OS trash") }, "action"),
            Tool("console", "Read recent Unity log messages captured since bridge load. Last compilation diagnostics persist across domain reload.", new JObject { ["limit"] = Prop("integer", "Maximum recent entries, default 50") }),
            Tool("vrchat_world", "Inspect VRChat scene descriptors, mirrors, pickups and Udon behaviours; create a spawn point or mirror, or replace the spawn list via set_spawns in the active scene. Position, rotation and mirror scale default to parent-local; space=world selects world coordinates and nonnegative world axis lengths. Spawn scale is fixed to unit local scale. New names are unique among siblings by default. Does not upload worlds.", new JObject { ["action"] = Action("inspect", "add_spawn", "create_mirror","set_spawns"), ["spawn_ids"]=Prop("array","Ordered active-scene spawn GameObject IDs for set_spawns"), ["replace"]=Prop("boolean","Explicitly replace existing spawn list"), ["id"] = Id, ["name"] = Prop("string", "New object name"), ["unique_name"] = Prop("boolean","Choose unused sibling name (default true); false permits duplicates. Does not deduplicate requests"), ["position"] = Vec, ["space"] = Action("local","world"), ["rotation"] = Vec, ["parent_id"] = Id, ["scale"] = Vec, ["material_path"] = Prop("string","Existing VRChat mirror material asset (Assets or Packages)") }, "action"),
            Tool("world_network", "Audit pickups, Object Sync and Udon program links; configure pickup physics and networking, or explicitly replace the world spawn list using the descriptor component or its owning GameObject ID. Static checks only.", new JObject { ["action"] = Action("audit","inspect_pickup","configure_pickup","set_spawns"), ["id"] = Id, ["networked"] = Prop("boolean","Ensure Object Sync (default true); false does not remove existing sync"), ["mass"] = Prop("number","Positive Rigidbody mass"), ["gravity"] = Prop("boolean","Rigidbody gravity"), ["kinematic"] = Prop("boolean","Rigidbody kinematic state"), ["spawn_ids"] = Prop("array","Ordered spawn GameObject IDs"), ["replace"] = Prop("boolean","Explicitly replace existing spawn list"), ["limit"] = Prop("integer","Audit page size"), ["offset"] = Prop("integer","Audit page offset") }, "action"),
            Tool("vrchat_avatar", "Inspect avatars, inventory renderer/material/blendshape targets, audit setup, set blendshape weights, or assign a playable layer. set_blendshapes applies validated weights to one renderer in a single Undo operation; dynamics inventories available PhysBone/contact fields. playable_controllers inspects current descriptor controller assets and parameter/layer inventories, including generated references when present. Use descriptor component ID for focused actions.", new JObject { ["action"] = Action("inspect","inventory","blendshapes","audit","set_blendshape","assign_layer","playable_controllers","set_blendshapes","dynamics"), ["weights"]=new JObject{["type"]="array",["minItems"]=1,["maxItems"]=128,["items"]=new JObject{["type"]="object",["properties"]=new JObject{["name"]=Prop("string","Exact blendshape name"),["index"]=Id,["value"]=Prop("number","Weight 0–100")},["required"]=new JArray("value"),["additionalProperties"]=false}}, ["id"] = Id, ["target_id"] = Prop("integer","SkinnedMeshRenderer ID or GameObject with exactly one SkinnedMeshRenderer"), ["name"] = Prop("string","Blendshape name; optional with index"), ["index"] = Prop("integer","Blendshape index from inventory; if name supplied both must match"), ["parameter"] = Prop("string","Exact optional filter for playable_controllers"), ["value"] = Prop("number","Blendshape weight 0-100"), ["layer"] = Prop("string","Exact playable layer name from inventory"), ["path"] = Prop("string","AnimatorController asset"), ["replace"] = Prop("boolean","Allow replacement of existing playable controller"), ["limit"] = Prop("integer","Renderer or blendshape page size"), ["offset"] = Prop("integer","Renderer or blendshape page offset") }, "action"),
            Tool("material", "Create, duplicate, inspect, assign or edit materials. assign_many uses ids or root_id (all descendants); slot selects one slot, all_slots replaces all. set_many or create properties accepts an object of shader-property values, including texture paths/null and _ST vectors. Standard shader map keywords and render modes synchronize on edit. set_emission sets HDR RGB(A) value, optional emission_gi=none/baked/realtime/preserve, and synchronizes emission keyword. Assign/inspect_slot accept renderer or unambiguous GameObject ID. Inspect accepts property_names for exact shader properties. Mutations return compact results; response_detail=full restores details.", new JObject { ["action"] = Action("inspect","create","assign","set","inspect_slot","duplicate","set_mode","assign_many","set_many","set_emission"), ["response_detail"]=Action("compact","full"), ["property_names"]=FieldList("Exact shader property names for inspect or inspect_slot"), ["path"] = Prop("string","Assets material path; not needed for inspect_slot"), ["shader"] = Prop("string","Shader name"), ["source_path"]=Prop("string","Existing material for duplicate"), ["emission_gi"]=Action("none","baked","realtime","preserve"), ["mode"]=Action("opaque","cutout","fade","transparent"), ["sync_keywords"]=Prop("boolean","Synchronize known Standard shader state; default true"), ["tiling"]=new JObject{["type"]="array",["items"]=Prop("number","Texture scale"),["minItems"]=2,["maxItems"]=2}, ["offset"]=new JObject{["type"]="array",["items"]=Prop("number","Texture offset"),["minItems"]=2,["maxItems"]=2}, ["id"] = Id, ["ids"]=new JObject{["type"]="array",["items"]=Id,["minItems"]=1,["maxItems"]=256}, ["root_id"]=Id, ["all_slots"]=Prop("boolean","Assign every existing renderer slot"), ["properties"]=Prop("object","Shader property map, max 64 entries"), ["slot"] = Prop("integer","Renderer material slot"), ["property"] = Prop("string","Shader property name"), ["value"] = new JObject{["description"]="Shader property value; null, literal string null or empty string clears texture. May omit when editing texture tiling/offset only."} }, "action"),
            Tool("prefab", "Inspect or instantiate a prefab in Assets or an installed registered package; package_list discovers .prefab paths using path=Packages or Packages/<id>[/folder] and optional name filter. Package placement requires confirm=true; save remains Assets-only. Inspect hierarchy is paged, compact by default; specify fields or response_detail=full for detail. Instantiate returns compact IDs. Preserves prefab local rotation, scale and position unless overridden. Position, rotation and explicit scale default to parent-local; space=world selects world coordinates and nonnegative world axis lengths for explicit scale. Omitted prefab fields preserve authored local values. asset_inspect exposes stable prefab-relative paths (root is .) and revision; edit_preview/edit use isolated prefab contents and exact reviewed plan; variant_preview/variant_create create a reviewed new linked asset; overrides list and override_inspect returns value-bound tokens for single property apply/revert on exact outer instance; collider_audit/fix use reviewed prefab object_paths. ProBuilder candidates need collider_mesh_preview/create (object_path, new .asset destination, then matching plan_token/GUID/revision/confirm), followed by collider_fix with collision_meshes mapping path to the exported Mesh asset. Adds separate child collider, no automatic regeneration. Asset mutations require saved scenes, clean relevant assets, exact GUID/revision, confirm, and separate calls. Collider audit is read-only; unrelated importer-generated dirty objects do not block edits. Ambiguous prefab names/component types fail closed.", new JObject { ["action"] = Action("inspect","instantiate","save","package_list","asset_inspect","edit_preview","edit","variant_preview","variant_create","overrides","override_inspect","override_revert","override_apply","collider_audit","collider_fix","collider_mesh_preview","collider_mesh_create"), ["path"] = Prop("string","Exact Assets/ or Packages/ prefab path; package_list accepts Packages or Packages/<id>[/folder]"), ["confirm"]=Prop("boolean","Confirm registered package placement or reviewed asset mutation"), ["expected_guid"]=Prop("string","Exact inspected prefab asset GUID"), ["expected_revision"]=Prop("string","Exact prefab asset revision"), ["plan_token"]=Prop("string","Reviewed edit_preview, variant_preview or matching apply/revert token from override_inspect"), ["destination"]=Prop("string","New Assets .prefab variant or .asset collision mesh path"),["object_path"]=Prop("string","Exact prefab-relative ProBuilder object path (root is .)"),["collision_meshes"]=Prop("object","Map reviewed ProBuilder object_paths to exact exported collision Mesh .asset paths"), ["edits"]=Prop("array","1–64 objects with object_path and local position/rotation/scale, active or lod; lod contains levels with prefab-relative renderer paths"), ["object_paths"]=Prop("array","Reviewed unique prefab-relative collider paths"), ["include_skipped"]=Prop("boolean","Include paged per-object collider audit evidence and rejection reasons"), ["component_id"]=Id, ["property_path"]=Prop("string","Exact serialized property path for targeted override"), ["id"] = Id, ["response_detail"]=Action("compact","full"), ["limit"]=Prop("integer","Hierarchy page size, default 100, max 500"), ["offset"]=Prop("integer","Hierarchy offset"), ["fields"]=FieldList("Hierarchy object fields including component_types (strings only); id, name and hierarchy_path retained"), ["parent_id"] = Id, ["name"]=Prop("string","Optional instance name"), ["unique_name"]=Prop("boolean","Make requested name unique among siblings, default true"), ["position"] = Vec, ["space"] = Action("local","world"), ["rotation"] = Vec, ["yaw"]=Prop("number","Additional parent-local yaw preserving prefab root correction; mutually exclusive with rotation and world space"), ["scale"] = Vec }, "action","path"),
            Tool("editor_code", "Trusted editor-only C# escape hatch. Explicit local Permissions opt-in required for compile/execute/discard. Compile complete source defining public static string BridgeSnippet.Run(), poll status, then execute once using job ID, expected source SHA256 and confirm=true. Not sandboxed; no automatic rollback or timeout cancellation. Prefer dedicated tools. Never retry unknown effects.", new JObject { ["action"] = Action("list","status","compile","execute","discard"), ["source"] = Prop("string","Complete C# source; max 65536 UTF-8 bytes"), ["job_id"] = Prop("string","Job ID returned by compile"), ["expected_sha256"] = Prop("string","Exact source_sha256 returned by status"), ["confirm"] = Prop("boolean","Explicit execute acknowledgement") }, "action"),
            Tool("runtime_test", "Inspect Play Mode and ClientSim; mark and read bounded console logs; pause, resume, step, invoke a UI button, or assert a runtime observation. Paused button invocation requires allow_paused=true. animator_info inventories the live initialized Animator; set_animator_bool directly changes a Bool only in Play Mode with confirmation. playable_graph inspects public Animator graph nodes; set_playable_bool requires a current graph_token, node_path, parameter and confirmation. ClientSim-only local_player_position reads the SDK position; teleport_local_player requires confirm=true, current expected_domain and expected_scene_token, unpaused stable Play Mode and position XYZ. observe audio_volume/audio_playing use AudioSource component ID; udon_variable uses proxy component ID and name of public scalar field; numeric range min/max or expected with tolerance. Does not simulate VR input or real multiplayer.", new JObject { ["action"] = Action("status","mark_logs","logs_since","pause","resume","step","click_button","observe","animator_info","set_animator_bool","playable_graph","set_playable_bool","local_player_position","teleport_local_player"), ["position"]=Vec, ["id"] = Id, ["kind"] = Action("active","light_enabled","renderer_enabled","animator_bool","material_slot","animator_state","position","local_position","moved","audio_volume","audio_playing","udon_variable"), ["baseline"]=Vec, ["min_distance"]=Prop("number","Minimum movement from baseline in world meters"), ["tolerance"]=Prop("number","Position tolerance in meters or numeric observation absolute tolerance"), ["expected_domain"]=Prop("string","Current domain from position observation or runtime status"), ["expected_scene_token"]=Prop("string","Current scene token required for direct teleport"),["name"]=Prop("string","Public scalar UdonSharp field name"),["min"]=Prop("number","Inclusive numeric observation lower bound"),["max"]=Prop("number","Inclusive numeric observation upper bound"), ["parameter"] = Prop("string","Animator Bool name"), ["bool_value"] = Prop("boolean","Direct runtime Bool value"), ["graph_token"] = Prop("string","Latest playable_graph snapshot token"), ["node_path"] = Prop("string","Exact controller node path from playable_graph"), ["confirm"] = Prop("boolean","Confirm Play Mode Animator mutation"), ["offset"] = Prop("integer","Animator parameter page offset"), ["allow_paused"] = Prop("boolean","Explicitly invoke button listeners while paused; does not advance frames"), ["slot"] = Prop("integer","Material slot index"), ["layer"] = Prop("integer","Animator layer index"), ["expected"] = new JObject{["description"]="Expected boolean, numeric scalar, string, position XYZ or Animator state hash/name; numeric observations also accept min/max instead"}, ["generation"] = Prop("string","Log marker generation"), ["sequence"]=new JObject{["type"]="integer",["minimum"]=0L,["maximum"]=long.MaxValue,["description"]="Exact long log sequence from mark_logs or logs_since"}, ["limit"] = Prop("integer","Log result limit") }, "action"),
            Tool("performance", "Read-only scene/subtree geometry and asset inventory, lighting/LOD/shader diagnostics and target-specific readiness estimates. benchmark_start/status/cancel measures sampled Unity Play Mode timings, not VRChat headset performance. artifact_size measures an explicit existing local build file; no build/upload. Not official SDK validation.", new JObject { ["action"] = Action("audit","texture","inventory","readiness","artifact_size","benchmark_start","benchmark_status","benchmark_cancel"), ["id"] = Id, ["platform"]=Action("pc","android"), ["kind"]=Action("world","avatar"), ["duration_seconds"]=Prop("integer","2–60 second Play Mode benchmark plus warmup"), ["job_id"]=Prop("string","Exact benchmark job ID"), ["expected_domain"]=Prop("string","Current editor domain for benchmark"), ["expected_scene_token"]=Prop("string","Current scene identity for benchmark"), ["artifact_path"]=Prop("string","Existing project-relative Library/ or Temp/ .vrcw/.vrca file"), ["active_only"] = Prop("boolean","Only active objects and enabled renderers/lights; mirrors require an enabled renderer when present"), ["limit"] = Prop("integer","Top results per category, max 100"), ["path"] = Prop("string","Texture asset path") }, "action"),
            Tool("diagnostics", "Estimate active scene geometry, renderers, materials, lights and missing scripts. Not VRChat SDK validation.", new JObject()),
            Tool("vrchat_component", "List or attach common VRChat SDK world/avatar components. Add requires GameObject id. Only one world descriptor in the active normal scene; repeated add to the same owner is idempotent. Pickup can add Object Sync.", new JObject { ["action"] = Action("list","add"), ["kind"] = Action("world_descriptor","pickup","object_sync","station","mirror","portal","avatar_descriptor","physbone","physbone_collider","contact_sender","contact_receiver","ui_shape"), ["id"] = Id, ["networked"] = Prop("boolean","Add Object Sync to new pickup") }, "action","kind"),
            Tool("expressions", "Create, inspect, assign and edit VRChat avatar expression menus and parameter assets. Assignment reports unresolved menu references as advisory warnings because build-time packages can inject parameters. Puppet controls use sub_parameters; inspect SDK cost when available, compare PC/Quest authored parameter layouts, and preserve existing advanced SDK settings. Removal requires confirmation.", new JObject { ["action"] = Action("inspect","create_menu","create_parameters","upsert_control","upsert_parameter","remove","assign","compare_parameters"), ["other_path"]=Prop("string","Second expression parameters asset for ordered comparison"), ["entry_index"]=Prop("integer","Exact index when names are ambiguous"), ["expected_revision"]=Prop("string","Optional opaque revision from expression inspect; includes unsaved serialized state and disk state; reject stale edits"), ["confirm"]=Prop("boolean","Confirm removal"), ["replace"]=Prop("boolean","Allow replacing assigned expression assets"), ["clear_icon"]=Prop("boolean","Clear existing control icon"), ["offset"]=Prop("integer","Comparison page offset"), ["limit"]=Prop("integer","Comparison page size"), ["path"] = Prop("string","Expression asset path"), ["id"] = Id, ["name"] = Prop("string","Entry name"), ["kind"] = Prop("string","Toggle/Button/SubMenu/RadialPuppet/TwoAxisPuppet/FourAxisPuppet or Bool/Int/Float"), ["sub_parameters"] = new JObject{["type"]="array",["items"]=Prop("string","Float axis parameter name"),["description"]="Distinct nonempty axis names. Radial: 1; TwoAxis: horizontal, vertical; FourAxis: up, right, down, left"}, ["icon_path"] = Prop("string","Optional Assets texture icon"), ["parameter"] = Prop("string","Control parameter"), ["value"] = Prop("number","Parameter default or menu control value; omitted preserves existing same-kind value; new controls or changed control kinds default to 1"), ["saved"] = Prop("boolean","Persist parameter"), ["synced"] = Prop("boolean","Network sync"), ["menu_path"] = Prop("string","Menu or submenu asset"), ["parameters_path"] = Prop("string","Parameters asset") }, "action"),
            Tool("animation", "Create and inspect clips/controllers; author target-based active, blendshape, material or renderer curves; edit parameters, states and typed transitions; audit clip bindings against a scene hierarchy; inspect and create reviewed 1D blend-tree states; assign controllers.", new JObject { ["action"] = Action("inspect","create_controller","create_clip","set_curve","assign","assign_avatar_fx","add_parameter","add_layer","add_state","add_transition","set_target_curve","set_parameter_default","blend_tree_inspect","blend_tree_preview","blend_tree_create","binding_audit"), ["condition_mode"]=Action("If","IfNot","Greater","Less","Equals","NotEqual"), ["threshold"]=Prop("number","Numeric condition threshold; omit for Bool/Trigger"), ["offset"]=Prop("integer","Binding audit offset"), ["limit"]=Prop("integer","Binding audit page size"), ["path"] = Prop("string","Animator controller or clip asset path"), ["id"] = Id, ["name"] = Prop("string","Layer/parameter/state name"), ["type"] = Prop("string","Parameter type or full animation binding type"), ["property"] = Prop("string","Animation property"), ["relative_path"] = Prop("string","Path below Animator root"), ["keys"] = Prop("array","[time,value] pairs; material target curves take asset paths as values"), ["constant"] = Prop("boolean","Step curve"), ["layer"] = Prop("integer","Layer index"), ["weight"] = Prop("number","New animator layer weight"), ["clip_path"] = Prop("string","AnimationClip asset"), ["write_defaults"] = Prop("boolean","State write defaults"), ["default_state"] = Prop("boolean","Make default state"), ["destination"] = Prop("string","Target state"), ["parameter"] = Prop("string","Parameter name for transition or set_parameter_default (name remains an alias)"), ["when"] = Prop("boolean","Condition value"), ["root_id"] = Id, ["target_id"] = Prop("integer","GameObject ID for active; renderer component ID or GameObject with one eligible renderer for other kinds"), ["replace"] = Prop("boolean","Allow replacing an existing FX controller"), ["kind"] = Action("active","blendshape","material","renderer_enabled"), ["slot"] = Prop("integer","Material slot"), ["value"] = new JObject{["description"]="Parameter default (boolean or number)"}, ["children"]=Prop("array","Blend tree children: clip_path, threshold, optional time_scale"), ["plan_token"]=Prop("string","Exact blend_tree_preview token"), ["confirm"]=Prop("boolean","Confirm reviewed blend-tree creation") }, "action","path"),
            Tool("batch", "Execute up to 25 existing calls. Stop by default or continue on item errors. All calls must pass schema validation before any execution; validate_only checks schemas, not runtime state. Rejected batch calls identify their zero-based index, tool and action. Prior successful changes remain. Use author.build for repeated scene creation. integrations lighting_add, lighting_add_many, lighting_configure and lighting_inspect are admitted with normal guards and max 128 lighting targets per batch; confirmed VizVid playlist append and inspection are also admitted (one append per batch); bake and other integration operations remain excluded.", new JObject { ["calls"]=new JObject{["type"]="array",["minItems"]=1,["maxItems"]=25,["items"]=new JObject{["type"]="object",["properties"]=new JObject{["tool"]=Prop("string","Built-in tool name"),["arguments"]=Prop("object","Arguments for that tool")},["required"]=new JArray("tool","arguments"),["additionalProperties"]=false}}, ["validate_only"]=Prop("boolean","Check built-in schemas without executing"), ["on_error"]=Action("stop","continue") }, "calls"),
            Tool("author", "Build many scene objects in one request: shared defaults, item overrides, earlier symbolic parent references and server-computed linear/radial/points patterns. Kinds: primitive, empty, probuilder, prefab, light, reflection_probe, text. Use native creation fields (material_path, shape, primitive, path, etc.). parent is an exact active-scene path, ID or $ref (pattern refs use $ref[0]). Pattern names use {i} or {i:02}; patterns accept rotations (one XYZ per copy) or rotation_start/rotation_step (Euler increments), without orient or item rotation. refs_format=arrays groups patterned IDs by index with null for failed copies; default flat remains compatible. No asset writes or arbitrary tool calls. validate checks schemas and existing parent references, not all runtime geometry constraints. on_error=stop or continue; successful scene changes remain in one Undo group. Maximum 128 items, 256 expanded objects, and a conservative 500000-unit generated-mesh work budget per build; split very complex geometry. Grid counts are [x,y,z]; radial is XZ, 0 degrees is +X, full circles exclude the duplicate endpoint. Use parent-local positions unless space=world.", new JObject{["action"]=Action("build","validate"),["defaults"]=Prop("object","Shared native creation arguments and kind/parent; item fields override. Known defaults unsupported by a kind are skipped and reported; unknown or explicit invalid fields still fail"),["items"]=new JObject{["type"]="array",["minItems"]=1,["maxItems"]=128,["items"]=new JObject{["type"]="object"}},["validate_only"]=Prop("boolean","Preflight only"),["on_error"]=Action("stop","continue"),["undo_group"]=Prop("string","Optional Undo label"),["refs_format"]=Action("flat","arrays"),["response_detail"]=Action("compact","ids","full")}, "action","items"),
            Tool("capture", "Render a camera or the last Scene view to a JPEG MCP image. Optional position/rotation or look_at in world coordinates, and field_of_view. Uses a transient camera for pose overrides, not a saved scene mutation. Renders visible loaded scenes, not only the active scene; scene tokens do not filter render scope. Not an actual VRChat client screenshot.", new JObject { ["id"] = Id, ["position"]=Vec, ["rotation"]=Vec, ["look_at"]=Vec, ["field_of_view"]=Prop("number","Perspective vertical field of view 1–179"), ["width"] = Prop("integer","128 to 1600"), ["height"] = Prop("integer","128 to 1200") }),
            Tool("world_ui", "Create world-space canvases, TMP text, images and buttons. Image creates a tinted panel; assign a Sprite using Unity Inspector if desired. text_3d creates native TextMeshPro signage without a canvas; position/rotation and uniform scale use selected space, optional font_path and alignment. Canvas position, rotation and uniform scale default to local; space=world opts into world coordinates and world axis lengths. Child UI positions are anchored offsets. Inspect and wire accept button component or owning GameObject IDs. Use inspect for persistent button listeners with typed arguments and ensure_interaction to add UI Shape and raycaster to an existing world canvas.", new JObject { ["action"] = Action("canvas","text","image","button","wire_button","inspect","ensure_interaction","text_3d"), ["rotation"] = Vec, ["interactive"] = Prop("boolean","For canvas: add raycaster and VRChat UI Shape in same operation"), ["name"] = Prop("string","Object name"), ["parent_id"] = Id, ["position"] = Vec, ["space"] = Action("local","world"), ["size"] = Prop("array","Width and height"), ["scale"] = Prop("number","Canvas scale in selected space"), ["text"] = Prop("string","Text content"), ["font_size"] = Prop("number","TMP font size"), ["font_path"]=Prop("string","Existing TMP font asset"), ["alignment"]=Action("Left","Center","Right","TopLeft","Top","TopRight","BottomLeft","Bottom","BottomRight"), ["response_detail"]=Action("compact","full"), ["id"] = Id, ["target_id"] = Id, ["event"] = Prop("string","Exported Udon event name"), ["color"] = Prop("array","RGB or RGBA") }, "action"),
            Tool("udon_behaviour", "Prepare Udon program asset, attach with SDK undo API, inspect proxy or wire serialized fields. Interact invokes public SDK Interact() on an active backing behaviour in Play Mode; direct dispatch is not actual player input. If program_created, wait for editor compile and retry attach.", new JObject { ["action"] = Action("prepare","attach","inspect","set_fields","compile","send_event","interact"), ["path"] = Prop("string","Compiled UdonSharp .cs asset"), ["id"] = Id, ["fields"] = Prop("object","Field names to values; references use component/object IDs"), ["event"] = Prop("string","Public Udon event name for Play Mode"), ["verify_export"]=Prop("boolean","Check exported event when SDK program inspection is available; false or omitted preserves ordinary send_event behavior") }, "action"),
            Tool("udonsharp", "Compilation can rewrite unrelated Udon program assets; use a separate project for compiler QA. Find UdonSharp source and scene behaviours, read source, or create/update a script under Assets/ProjectBridge (or broader Assets with explicit permission). Writes existing files only with matching SHA256; compilation is asynchronous. Use jobs to list import records and status to inspect disk/import/class/reload evidence; reimport schedules an existing script without overwriting it. Does not attach or invoke programs. cleanup_preview reviews a managed Assets/ProjectBridge script and exact linked program assets; cleanup requires source permission, confirmation, current plan token and explicit review of C# and dynamic references. Clean saved scenes and verified dependency checks required; moves to OS trash with backups, not Undo.", new JObject { ["action"] = Action("inspect", "read", "create", "update", "status", "reimport", "jobs", "templates","cancel_job","cleanup_preview","cleanup"), ["plan_token"]=Prop("string","Exact cleanup preview token"), ["reviewed_code_references"]=Prop("boolean","Explicit acknowledgement of manual C# and dynamic reference review"), ["allow_unrelated_dirty"]=Prop("boolean","Permit only verified unrelated dirty objects"), ["job_id"]=Prop("string","Exact undispatched queued job to cancel"), ["confirm"]=Prop("boolean","Confirm cancellation or reviewed cleanup"), ["path"] = Prop("string", "Assets-relative .cs path"), ["class_name"] = Prop("string", "Class name for default template"), ["template"] = Action("interact","local_toggle","synced_toggle","teleport","light_toggle","synced_light","synced_animator","local_group_toggle","pickup_reset","ambient_zones","ambient_zones_v2"), ["source"] = Prop("string", "Complete C# source"), ["expected_sha256"] = Prop("string", "Required SHA256 for update") }, "action")
        );
        static JObject catalogSummaryCache;
        static int catalogSummaryGeneration=-1;
        static bool catalogSummaryExtensions;
        internal static JObject CatalogSummary()
        {
            bool enabled=BridgeExtensions.Available;int generation=BridgeExtensions.Generation;
            if(catalogSummaryCache==null||catalogSummaryExtensions!=enabled||catalogSummaryGeneration!=generation)
            {
                var tools=Describe();catalogSummaryCache=new JObject{["catalog_sha256"]=UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(tools.ToString(Newtonsoft.Json.Formatting.None))),["built_in_count"]=Tools.Count,["extension_count"]=BridgeExtensions.Count,["refresh_note"]="Compare the client fingerprint; reconnect or inspect project.schema and use project.tool_call after reviewing the live schema. Stateless HTTP cannot push tool changes."};
                catalogSummaryExtensions=enabled;catalogSummaryGeneration=generation;
            }
            return (JObject)catalogSummaryCache.DeepClone();
        }
        internal static JArray Describe() { var tools=(JArray)Tools.DeepClone(); foreach(var t in tools.OfType<JObject>()){string name=t.Value<string>("name");if(new[]{"console","diagnostics","vrchat_preflight"}.Contains(name)||name=="mesh"||name=="api")t["annotations"]=new JObject{["readOnlyHint"]=true,["destructiveHint"]=false,["idempotentHint"]=true,["openWorldHint"]=false};}foreach(var ext in BridgeExtensions.Describe())tools.Add(ext);return tools; }
        internal static bool IsBuiltIn(string name) => Tools.Any(t => t.Value<string>("name") == name);
        internal static bool Exists(string name) => IsBuiltIn(name) || BridgeExtensions.Exists(name);
        internal static bool HasToolArgument(string name,string key)
        {
            var tool=Tools.FirstOrDefault(t=>t.Value<string>("name")==name);
            return tool?["inputSchema"]?["properties"]?[key]!=null;
        }
        internal static void ValidateBuiltInCall(string name,JObject a)
        {
            if(!IsBuiltIn(name))throw new ArgumentException("Unknown built-in tool: "+name);
            if(a["request_id"]!=null)throw new ArgumentException("request_id is a direct MCP request field, not a nested tool argument; use the outer request ID");
            var schema = (JObject)Tools.First(t => t.Value<string>("name") == name)["inputSchema"];
            foreach (var key in ((JArray)schema["required"]).Values<string>()) if (a[key] == null || a[key].Type == JTokenType.Null) throw new ArgumentException("Missing argument: " + key);
            foreach (var field in a.Properties())
            {
                var spec = schema["properties"][field.Name] as JObject;
                if (spec == null) throw new ArgumentException("Unknown argument: " + field.Name);
                ValidateArgument(field.Value, spec, field.Name);
            }
            RequireDomain(a.Value<string>("expected_domain"),BridgeServer.Domain);
            RequireSceneToken(a.Value<string>("expected_scene_token"),BridgeServer.SceneToken);
            string action = a.Value<string>("action");
            var choices = schema["properties"]["action"]?["enum"] as JArray;
            if (choices != null && !choices.Values<string>().Contains(action)) throw new ArgumentException("Invalid action: " + action);
            var missing=DeveloperWorkflowPolicy.MissingActionArguments(name,action,a);
            if(missing.Length>0)throw new ArgumentException("Missing action arguments for "+name+"."+action+": "+string.Join(", ",missing));
        }
        internal static JToken Call(string name,JObject a)
        {
            if (!IsBuiltIn(name)) return BridgeExtensions.Call(name, a);
            ValidateBuiltInCall(name,a);
            string action=a.Value<string>("action");
            a=ResolveAuthoringReferences(name,action,a);
            switch (name)
            {
                case "environment": return EnvironmentOps.Run(action,a);
                case "model_materials": return MaterialReconstruction.Run(action,a);
                case "vrchat_preflight": return PreflightOps.Run(a);
                case "sketchfab": return SketchfabOps.Run(action,a);
                case "integrations": return IntegrationOps.Run(action,a);
                case "lighting": return AuthoringOps.Lighting(action,a);
                case "audio": return AuthoringOps.Audio(action,a);
                case "terrain": return AuthoringOps.TerrainTool(action,a);
                case "asset_importer": return AuthoringOps.Importer(action,a);
                case "mesh": return AuthoringOps.MeshTool(action,a);
                case "scenario": return ScenarioOps.Run(action,a);
                case "test_runner": return TestRunnerOps.Run(action,a);
                case "presentation": return PresentationOps.Run(action,a);
                case "lod": return LodWorkflow.Run(action,a);
                case "physics": return PhysicsOps.Run(action,a);
                case "packages": return DeveloperPackages.Run(action,a);
                case "api": return DeveloperApi.Run(action,a);
                case "project": return action=="tool_call"?DeveloperApi.Fallback(a):action=="schema"?LiveSchema(a):action=="extension_call"?ExtensionCall(a):action=="compile_status"?BridgeLogs.ExplicitStatus(a.Value<string>("job_id")):action=="refresh"?RefreshAssets(a):action=="operation_status"?BridgeServer.OperationStatus(a.Value<string>("operation_id")):Project(action);
                case "probuilder": return ProBuilderOps.Run(action,a);
                case "polyhaven": return PolyHavenOps.Run(action,a);
                case "scene": return Scene(action, a);
                case "gameobject": return GameObjectTool(action, a);
                case "component": return ComponentTool(action, a);
                case "assets": return Assets(action, a);
                case "console": return new JObject { ["logs"] = BridgeLogs.Read(Limit(a, 50, 200)), ["compilation"] = BridgeLogs.Compilation() };
                case "vrchat_world": return VrchatTools.World(action, a);
                case "world_network": return WorldOps.Run(action,a);
                case "vrchat_avatar": return AvatarOps.Run(action,a);
                case "material": return EditorOps.MaterialTool(action,a);
                case "prefab": return EditorOps.PrefabTool(action,a);
                case "runtime_test": return RuntimeOps.Run(action,a);
                case "editor_code": return AdvancedCode.Run(action,a);
                case "performance": return PerformanceOps.Run(action,a);
                case "diagnostics": return EditorOps.Diagnostics(a);
                case "vrchat_component": return VrcCreation.Run(action,a);
                case "expressions": return VrcCreation.Expressions(action,a);
                case "animation": return AnimationOps.Run(action,a);
                case "batch": return WorkflowOps.Batch(a);
                case "author": return WorkflowOps.Author(a);
                case "capture": return WorkflowOps.Capture(a);
                case "world_ui": return WorkflowOps.Ui(action,a);
                case "udon_behaviour": return UdonIntegration.Run(action,a);
                case "udonsharp": return UdonTools.Run(action, a);
                default: throw new ArgumentException("Unknown tool");
            }
        }
        static GameObject ExactPath(string path)
        {
            var matches=Objects().Where(go=>HierarchyPath(go)==path).Take(2).ToArray();
            if(matches.Length!=1)throw new ArgumentException(matches.Length==0?"Object path not found: "+path:"Ambiguous object path: "+path);
            return matches[0];
        }
        static GameObject GlobalObject(string value)
        {
            if(!GlobalObjectId.TryParse(value,out var id))throw new ArgumentException("Invalid GlobalObjectId");
            var go=GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as GameObject;
            if(go==null||EditorUtility.IsPersistent(go)||go.scene!=SceneManager.GetActiveScene()||!go.scene.isLoaded)throw new ArgumentException("GlobalObjectId does not resolve to an active-scene GameObject");
            return go;
        }
        static string VerifiedGlobalId(GameObject go)
        {
            if(EditorUtility.IsPersistent(go)||string.IsNullOrEmpty(go.scene.path))return null;
            var id=GlobalObjectId.GetGlobalObjectIdSlow(go);
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id)==go?id.ToString():null;
        }
        static JObject ResolveAuthoringReferences(string name,string action,JObject input)
        {
            if(input["target_path"]==null&&input["target_global_id"]==null&&input["parent_path"]==null)return input;
            var a=(JObject)input.DeepClone();
            if(a["target_path"]!=null||a["target_global_id"]!=null)
            {
                bool supported=(name=="gameobject"&&action!="create")||(name=="probuilder"&&!new[]{"status","list","create","create_room"}.Contains(action))||(name=="lighting"&&new[]{"inspect","configure","probe_inspect","probe_configure","probe_bake_custom"}.Contains(action))||(name=="material"&&new[]{"assign","inspect_slot"}.Contains(action))||(name=="prefab"&&new[]{"save","overrides","override_inspect","override_apply","override_revert"}.Contains(action))||name=="component"||(name=="integrations"&&new[]{"vizvid_playlist_inspect","vizvid_playlist_append","lighting_add","lighting_inspect","lighting_configure"}.Contains(action));
                if(!supported||a["id"]!=null||(a["target_path"]!=null&&a["target_global_id"]!=null))throw new ArgumentException("Choose one target reference for a supported object action");
                var go=a["target_path"]!=null?ExactPath(Required(a,"target_path")):GlobalObject(Required(a,"target_global_id"));
                if(name=="component"&&action!="add")
                {
                    string type=Required(a,"component_type");
                    var matches=go.GetComponents<Component>().Where(c=>c!=null&&c.GetType().FullName==type).Take(2).ToArray();
                    if(matches.Length!=1)throw new ArgumentException("Expected exactly one "+type+" on "+HierarchyPath(go)+"; found "+matches.Length+(matches.Length==2?" or more":"")+". Inspect components and use an explicit live ID if ambiguous.");
                    a["id"]=matches[0].GetInstanceID();
                }
                else if(name=="integrations"&&(action=="lighting_inspect"||action=="lighting_configure"))a["id"]=OptionalLightingOps.ResolveObjectComponent(go,a.Value<string>("kind"));
                else a["id"]=go.GetInstanceID();
                a.Remove("target_path");a.Remove("target_global_id");
            }
            if(a["parent_path"]!=null)
            {
                bool supported=(name=="gameobject"&&new[]{"create","update"}.Contains(action))||(name=="probuilder"&&new[]{"create","create_room"}.Contains(action))||(name=="lighting"&&new[]{"create","probe_create"}.Contains(action))||(name=="prefab"&&action=="instantiate")||(name=="world_ui"&&new[]{"canvas","text_3d","text","image","button"}.Contains(action));
                if(!supported||a["parent_id"]!=null)throw new ArgumentException("Choose parent_path or parent_id for a supported placement action");
                a["parent_id"]=ExactPath(Required(a,"parent_path")).GetInstanceID();a.Remove("parent_path");
            }
            return a;
        }
        // Validate advertised JSON types before dispatch, without coercing strings to IDs or booleans.
        internal static void ValidateArgument(JToken value, JObject spec, string name)
        {
            string type = spec.Value<string>("type");
            bool valid = type == null || (type == "string" && value.Type == JTokenType.String)
                || (type == "integer" && value.Type == JTokenType.Integer)
                || (type == "number" && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float))
                || (type == "boolean" && value.Type == JTokenType.Boolean)
                || (type == "object" && value is JObject) || (type == "array" && value is JArray);
            if (!valid) throw new ArgumentException("Invalid argument type: " + name + " (expected " + type + ")");
            if (spec["enum"] is JArray choices && !choices.Any(x => JToken.DeepEquals(x, value))) throw new ArgumentException("Invalid option: " + name);
            if (type=="integer"&&(spec["minimum"]!=null||spec["maximum"]!=null))
            {
                decimal n;
                try{n=value.Value<decimal>();}catch(Exception e){throw new ArgumentException("Integer outside supported range: "+name,e);}
                if((spec["minimum"]!=null&&n<spec.Value<decimal>("minimum"))||
                    (spec["maximum"]!=null&&n>spec.Value<decimal>("maximum")))throw new ArgumentException("Integer outside declared range: "+name);
            }
            if (type == "number" && (double.IsNaN(value.Value<double>()) || double.IsInfinity(value.Value<double>()))) throw new ArgumentException("Non-finite number: " + name);
            if (value is JArray array)
            {
                if (array.Count < (spec.Value<int?>("minItems") ?? 0) || array.Count > (spec.Value<int?>("maxItems") ?? int.MaxValue)) throw new ArgumentException("Invalid array length: " + name);
                if (spec["items"] is JObject item) for(int i=0;i<array.Count;i++)ValidateArgument(array[i],item,name+"["+i+"]");
            }
            if(value is JObject obj&&spec["properties"] is JObject properties)
            {
                if(spec["required"] is JArray required)foreach(string key in required.Values<string>())if(obj[key]==null||obj[key].Type==JTokenType.Null)throw new ArgumentException("Missing argument: "+name+"."+key);
                foreach(var p in obj.Properties()){if(properties[p.Name] is JObject child)ValidateArgument(p.Value,child,name+"."+p.Name);else if(spec.Value<bool?>("additionalProperties")==false)throw new ArgumentException("Unknown argument: "+name+"."+p.Name);}
            }
        }
        internal static void Write(bool allowPlay = false)
        {
            if (!BridgeServer.AllowWrites) throw new InvalidOperationException("Writes disabled in Project Bridge window.");
            if (!allowPlay && (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isPlaying || PlayTransitions.Pending)) throw new InvalidOperationException("Exit Play Mode before editing.");
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) throw new InvalidOperationException("Editor busy.");
            if (!allowPlay && PrefabStageUtility.GetCurrentPrefabStage()!=null)throw new InvalidOperationException("Exit Prefab Mode before remote edits");
            var activeScene=SceneManager.GetActiveScene();if(activeScene.IsValid()&&(EditorSceneManager.IsPreviewScene(activeScene)||IsNdmfPreviewScene(activeScene)))throw new InvalidOperationException("Remote writes are disabled in preview scenes");
            if (DeveloperPackages.BlocksWrites) throw new InvalidOperationException("Package change active or outcome unknown; inspect packages.status and review before edits.");
            if (OptionalLightingOps.BlocksWrites()) throw new InvalidOperationException("Optional lighting operation pending or running; poll bakery_status or lighting_status.");
        }
        internal static int Limit(JObject a, int fallback, int max) => Mathf.Clamp(a.Value<int?>("limit") ?? fallback, 1, max);
        internal static int RequiredId(JObject a, string field) => a.Value<int?>(field) ?? throw new ArgumentException("Missing " + field);
        internal static string Required(JObject a, string field) => !string.IsNullOrWhiteSpace(a.Value<string>(field)) ? a.Value<string>(field) : throw new ArgumentException("Missing " + field);
        internal static Vector3 Vector(JToken t)
        {
            if (!(t is JArray v) || v.Count != 3 || v.Any(x => x.Type != JTokenType.Float && x.Type != JTokenType.Integer)) throw new ArgumentException("Expected three numbers");
            var r = new Vector3(v[0].Value<float>(), v[1].Value<float>(), v[2].Value<float>());
            if (float.IsNaN(r.x) || float.IsInfinity(r.x) || float.IsNaN(r.y) || float.IsInfinity(r.y) || float.IsNaN(r.z) || float.IsInfinity(r.z)) throw new ArgumentException("Non-finite vector"); return r;
        }
        internal static JArray V(Vector3 v) => new JArray(v.x, v.y, v.z);
        internal static GameObject FindObject(int id)
        {
            var go = EditorUtility.InstanceIDToObject(id) as GameObject;
            if (go == null || EditorUtility.IsPersistent(go) || !go.scene.IsValid() || !go.scene.isLoaded || EditorSceneManager.IsPreviewScene(go.scene) || IsNdmfPreviewScene(go.scene)) throw new ArgumentException("Scene GameObject not found: " + id + ". Instance IDs can change after reload; use scene.resolve with exact hierarchy paths, then inspect before retrying."); return go;
        }
        internal static Component FindComponent(int id)
        {
            var c = EditorUtility.InstanceIDToObject(id) as Component;
            if (c == null || EditorUtility.IsPersistent(c) || !c.gameObject.scene.IsValid() || !c.gameObject.scene.isLoaded || EditorSceneManager.IsPreviewScene(c.gameObject.scene) || IsNdmfPreviewScene(c.gameObject.scene)) throw new ArgumentException("Scene component not found: " + id + ". Instance IDs can change after reload; resolve the owning object with scene.resolve and inspect its components."); return c;
        }
        internal static IEnumerable<GameObject> Objects()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene) || IsNdmfPreviewScene(scene)) yield break;
            foreach (var root in scene.GetRootGameObjects()) foreach (var t in root.GetComponentsInChildren<Transform>(true)) yield return t.gameObject;
        }
        internal static string HierarchyPath(GameObject go) { var names=new Stack<string>(); for(var t=go.transform;t!=null;t=t.parent)names.Push(t.name);return string.Join("/",names); }
        internal static string CreationName(string requested,Transform parent,JObject a)
        {
            if(a.Value<bool?>("unique_name")==false)return requested;
            var names=new HashSet<string>(parent==null?SceneManager.GetActiveScene().GetRootGameObjects().Select(g=>g.name):Enumerable.Range(0,parent.childCount).Select(i=>parent.GetChild(i).name),StringComparer.Ordinal);
            if(!names.Contains(requested))return requested;
            for(int i=1;i<int.MaxValue;i++){string candidate=requested+" ("+i+")";if(!names.Contains(candidate))return candidate;}
            throw new InvalidOperationException("Unable to allocate sibling name");
        }
        internal static bool WorldSpace(JObject a) => a.Value<string>("space") == "world";
        internal static void Place(Transform t, Vector3? pos, Vector3? rot, JObject a)
        {
            if (WorldSpace(a)) { if(pos.HasValue)t.position=pos.Value; if(rot.HasValue)t.rotation=Quaternion.Euler(rot.Value); }
            else { if(pos.HasValue)t.localPosition=pos.Value; if(rot.HasValue)t.localRotation=Quaternion.Euler(rot.Value); }
        }
        // World scale is the length of each transformed local basis axis, not a promise
        // that an arbitrarily rotated child under nonuniform scale is shear-free.
        internal static Vector3 WorldAxisScale(Transform t) => new Vector3(t.TransformVector(Vector3.right).magnitude,t.TransformVector(Vector3.up).magnitude,t.TransformVector(Vector3.forward).magnitude);
        internal static void ApplyScale(Transform t, Vector3 scale, JObject a)
        {
            if (!WorldSpace(a)) { t.localScale=scale; return; }
            if (scale.x<0 || scale.y<0 || scale.z<0) throw new ArgumentException("World scale uses nonnegative axis lengths; use local space for signed scale");
            var parent=t.parent;
            if(parent==null){t.localScale=scale;return;}
            var r=t.localRotation;
            var factors=new Vector3(parent.TransformVector(r*Vector3.right).magnitude,parent.TransformVector(r*Vector3.up).magnitude,parent.TransformVector(r*Vector3.forward).magnitude);
            if(factors.x<1e-7f||factors.y<1e-7f||factors.z<1e-7f)throw new ArgumentException("Cannot set world scale under a degenerate parent axis");
            var local=new Vector3(scale.x/factors.x,scale.y/factors.y,scale.z/factors.z);
            if(float.IsInfinity(local.x)||float.IsInfinity(local.y)||float.IsInfinity(local.z)||float.IsNaN(local.x)||float.IsNaN(local.y)||float.IsNaN(local.z))throw new ArgumentException("World scale is not representable");
            t.localScale=local;
        }
        internal static T ResolveComponent<T>(int id) where T : Component
        {
            var obj=EditorUtility.InstanceIDToObject(id);
            if(obj is T c && c!=null)return (T)FindComponent(id);
            var go=FindObject(id);var matches=go.GetComponents<T>();
            if(matches.Length!=1)throw new ArgumentException("Provide a "+typeof(T).Name+" component ID or GameObject with exactly one matching component");
            return matches[0];
        }
        internal static GameObject UiObject(int id)
        {
            var obj=EditorUtility.InstanceIDToObject(id);
            if(obj is Component c && c!=null) return FindObject(c.gameObject.GetInstanceID());
            return FindObject(id);
        }
        internal static Component UiButton(int id)
        {
            var obj=EditorUtility.InstanceIDToObject(id);
            if(obj is Component c && c!=null && c.GetType().FullName=="UnityEngine.UI.Button")return FindComponent(id);
            var go=FindObject(id); var buttons=go.GetComponents<Component>().Where(b=>b!=null&&b.GetType().FullName=="UnityEngine.UI.Button").ToArray();
            if(buttons.Length!=1)throw new ArgumentException("Provide a Button component ID or its owning GameObject with exactly one Button");
            return buttons[0];
        }
        internal static JObject ObjectInfo(GameObject go) => new JObject { ["id"] = go.GetInstanceID(), ["name"] = go.name, ["hierarchy_path"] = HierarchyPath(go), ["parent_id"] = go.transform.parent == null ? 0 : go.transform.parent.gameObject.GetInstanceID(), ["active"] = go.activeSelf, ["static_flags"]=GameObjectUtility.GetStaticEditorFlags(go).ToString(), ["position"] = V(go.transform.localPosition), ["rotation"] = V(go.transform.localEulerAngles), ["space"] = "local", ["world_position"] = V(go.transform.position), ["world_rotation"] = V(go.transform.eulerAngles), ["anchored_position"] = go.transform is RectTransform rect ? (JToken)V(rect.anchoredPosition3D) : JValue.CreateNull(), ["scale"] = V(go.transform.localScale), ["world_scale"] = V(WorldAxisScale(go.transform)), ["world_scale_semantics"] = "local axis lengths in world units; shear may remain", ["components"] = new JArray(go.GetComponents<Component>().Select(c => c == null ? new JObject { ["type"] = "Missing script" } : new JObject { ["id"] = c.GetInstanceID(), ["type"] = c.GetType().FullName })) };
        private static JObject LiveSchema(JObject a)
        {
            string name=a.Value<string>("tool");bool summary=a.Value<bool?>("summary_only")==true,index=a.Value<bool?>("index_only")==true;
            if((summary&&index)||(name!=null&&(summary||index)))throw new ArgumentException("Choose summary_only, index_only, or one named tool");
            var result=CatalogSummary();result["version"]=BridgeServer.Version;result["note"]="Live catalog fingerprint. HTTP is stateless and cannot push catalog changes. Reconnect or re-add the client connection after upgrades or extension permission changes.";
            if(a["known_catalog_sha256"]!=null)result["catalog_changed"]=a.Value<string>("known_catalog_sha256")!=result.Value<string>("catalog_sha256");
            if(summary)return result;
            var tools=Describe();
            if(index){result["index"]=new JArray(tools.OfType<JObject>().Select(t=>new JObject{["name"]=t["name"].DeepClone(),["actions"]=t["inputSchema"]?["properties"]?["action"]?["enum"]?.DeepClone()??new JArray(),["required"]=t["inputSchema"]?["required"]?.DeepClone()??new JArray()}));result["note"]="Compact inventory only; inspect a named schema before invoking unfamiliar actions.";return result;}
            if(name==null){result["tools"]=tools;result["action_requirements"]=DeveloperWorkflowPolicy.ActionRequirements();return result;}
            var schema=tools.FirstOrDefault(t=>t.Value<string>("name")==name);
            if(schema==null)throw new ArgumentException("Unknown or disabled tool: "+name);
            result["schema"]=schema.DeepClone();result["action_requirements"]=DeveloperWorkflowPolicy.ActionRequirements(name);return result;
        }
        private static JObject ExtensionCall(JObject a)
        {
            string name=Required(a,"tool");
            if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required for trusted extension invocation");
            if(IsBuiltIn(name)||!BridgeExtensions.Exists(name))throw new InvalidOperationException("Only an enabled registered extension can be invoked here; inspect project.schema");
            if(!(a["arguments"] is JObject args))throw new ArgumentException("Extension arguments object required");
            return new JObject{["extension"]=name,["result"]=BridgeExtensions.Call(name,args)};
        }
        static JObject RefreshAssets(JObject a)
        {
            Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required: importing existing files can trigger script compilation or domain reload");
            if(a["paths"]==null)
            {
                if(!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Full refresh can invoke project-wide compilation; enable source edits first");
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return new JObject{["refreshed"]=true,["scope"]="Assets database",["reload_possible"]=true};
            }
            var paths=((JArray)a["paths"]).Values<string>().Distinct(StringComparer.Ordinal).ToArray();
            foreach(string path in paths){EditorOps.AssetPath(new JObject{["path"]=path},"path",null);if(!File.Exists(path)||path.EndsWith(".meta",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Existing Assets file required: "+path);}
            if(paths.Any(path=>new[]{".cs",".asmdef",".asmref",".dll",".rsp"}.Contains(Path.GetExtension(path).ToLowerInvariant()))&&!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Code or assembly import requires source permission");
            var imported=new JArray();foreach(string path in paths)
            {
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                string guid=AssetDatabase.AssetPathToGUID(path);
                imported.Add(new JObject{["path"]=path,["guid"]=guid,["registered"]=!string.IsNullOrEmpty(guid)});
            }
            return new JObject{["imported"]=imported,["reload_possible"]=true};
        }
        internal static JObject Project(string action)
        {
            if(action=="health")return BridgeServer.HealthSnapshot();
            if(action=="context")return ProjectContext();
            if (action != "status")
            {
                Write(true);
                if (action == "compile") { Write(); if(!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable source edits for explicit project-wide compilation");if(PlayTransitions.Pending)throw new InvalidOperationException("Wait for Play Mode transition before compiling"); return BridgeLogs.RequestExplicitCompile(); }
                return PlayTransitions.Request(action == "play");
            }
            return new JObject { ["sdk_packages"] = new JArray(UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Where(p => p.name.StartsWith("com.vrchat.", StringComparison.Ordinal) || p.name.IndexOf("udonsharp", StringComparison.OrdinalIgnoreCase) >= 0).Select(p => new JObject { ["name"] = p.name, ["version"] = p.version })), ["probuilder"] = ProBuilderOps.Status(), ["polyhaven"] = PolyHavenOps.Summary(), ["sketchfab"] = SketchfabOps.Summary(), ["integrations"] = IntegrationOps.Status(), ["product_name"] = "TP-MCP", ["bridge_version"] = BridgeServer.Version, ["asset_actions"] = Tools.First(t => t.Value<string>("name") == "assets")["inputSchema"]["properties"]["action"]["enum"].DeepClone(), ["extensions_enabled"] = BridgeExtensions.Available, ["extension_tools"] = BridgeExtensions.Count, ["extension_names"] = new JArray(BridgeExtensions.Names), ["extension_issues"] = new JArray(BridgeExtensions.Issues), ["compile_job"] = BridgeLogs.ExplicitStatus(null), ["project_folder"] = BridgeServer.ProjectFolder, ["listener_port"] = BridgeServer.Port, ["unity"] = Application.unityVersion, ["project"] = Application.productName, ["scene"] = SceneManager.GetActiveScene().path, ["playing"] = EditorApplication.isPlaying, ["play_transition"] = PlayTransitions.Status(), ["compiling"] = EditorApplication.isCompiling, ["writes_enabled"] = BridgeServer.AllowWrites, ["source_writes_enabled"] = BridgeServer.AllowSourceWrites, ["wide_source_writes_enabled"] = BridgeServer.AllowExistingProjectScripts, ["editor_code"] = AdvancedCode.Summary(), ["compilation"] = BridgeLogs.Compilation(), ["auto_restart"] = BridgeServer.AutoStart, ["server_recovery"] = BridgeServer.Recovery(), ["world_sdk"] = VrchatTools.FindType("VRC.SDK3.Components.VRCSceneDescriptor", "VRC.SDKBase.VRC_SceneDescriptor") != null, ["avatar_sdk"] = VrchatTools.FindType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor") != null, ["udonsharp"] = VrchatTools.FindType("UdonSharp.UdonSharpBehaviour") != null };
        }
        // A compact live read for client startup and post-reload reconciliation. Do not
        // infer safe-to-mutate solely from this snapshot; handlers recheck guards.
        static JObject ProjectContext()
        {
            return new JObject{["version"]=BridgeServer.Version,["unity"]=Application.unityVersion,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,
                ["scene_setup"]=SceneStatus(),["catalog"]=CatalogSummary(),["playing"]=EditorApplication.isPlaying,["paused"]=EditorApplication.isPaused,
                ["compiling"]=EditorApplication.isCompiling,["importing"]=EditorApplication.isUpdating,["play_transition"]=PlayTransitions.Status(),
                ["permissions"]=new JObject{["writes"]=BridgeServer.AllowWrites,["source"]=BridgeServer.AllowSourceWrites,["wide_source"]=BridgeServer.AllowExistingProjectScripts,["packages"]=BridgeServer.AllowPackageChanges,["extensions"]=BridgeExtensions.Available},
                ["jobs"]=new JObject{["script_imports"]=ScriptImports.Diagnostics(),["explicit_compile_pending"]=BridgeLogs.NeedsPump,["udon_compile_scheduled"]=UdonIntegration.CompileScheduled,["udon_compile_job"]=UdonIntegration.CompileStatus(),["dependency_scan_active"]=DependencyScan.Active,["runtime_benchmark_active"]=RuntimeBenchmark.Active,["test_runner_blocks_remote"]=TestRunnerOps.BlocksRemote,["package_blocks_writes"]=DeveloperPackages.BlocksWrites,["native_bake_pending"]=EnvironmentOps.NativeBakePending},
                ["note"]="Live editor observation, not a lease or approval. Reacquire object IDs after domain/scene changes. Use project.health or operation_status for cached diagnostics if the editor queue is blocked."};
        }
        private static JObject Scene(string action, JObject a)
        {
            var scene = SceneManager.GetActiveScene(); if (!scene.IsValid()) throw new InvalidOperationException("No active scene");
            if(action=="status")return SceneStatus();
            if(action=="save_as"||action=="create_isolated"||action=="open"||action=="restore_setup"||(action=="save"&&a["scene_handle"]!=null))return SceneLifecycle(action,a,scene);
            if (action == "save") { Write(); if (string.IsNullOrEmpty(scene.path)) throw new InvalidOperationException("Save untitled scene manually first."); if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Scene save failed"); return new JObject { ["saved"] = scene.path }; }
            if(action=="resolve")
            {
                if((a["paths"]==null)==(a["global_ids"]==null))throw new ArgumentException("Choose paths or global_ids");
                var rows=new JArray();bool full=a.Value<string>("response_detail")=="full";
                if(a["paths"] is JArray paths)
                {
                    var index=Objects().ToLookup(HierarchyPath,StringComparer.Ordinal);
                    foreach(string path in paths.Values<string>())
                    {
                        var matches=index[path].Take(2).ToArray();
                        if(matches.Length!=1){rows.Add(new JObject{["path"]=path,["error"]=matches.Length==0?"NOT_FOUND":"AMBIGUOUS_PATH"});continue;}
                        var row=new JObject{["path"]=path,["id"]=matches[0].GetInstanceID()};
                        if(full)row["global_id"]=VerifiedGlobalId(matches[0]);rows.Add(row);
                    }
                }
                else foreach(string global in ((JArray)a["global_ids"]).Values<string>())
                {
                    try{var go=GlobalObject(global);rows.Add(new JObject{["global_id"]=global,["path"]=HierarchyPath(go),["id"]=go.GetInstanceID()});}
                    catch(ArgumentException){rows.Add(new JObject{["global_id"]=global,["error"]="NOT_FOUND_OR_UNAVAILABLE"});}
                }
                return new JObject{["scene"]=scene.path,["results"]=rows};
            }
            int limit=Limit(a,200,1000);IEnumerable<GameObject> candidates=Objects();
            if(action=="find"){string query=Required(a,"query");bool exact=a.Value<bool?>("exact")==true;candidates=candidates.Where(go=>string.Equals(HierarchyPath(go),query,StringComparison.Ordinal)||(!exact&&go.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0));}
            else if(action=="find_in_bounds")
            {
                var center=Vector(a["center"]);var size=Vector(a["size"]);
                if(size.x<=0||size.y<=0||size.z<=0||size.x>200000||size.y>200000||size.z>200000)throw new ArgumentException("Bounds size must be positive, at most 200000 on each axis");
                var bounds=new Bounds(center,size);string kind=a.Value<string>("bounds_kind")??"either";
                bool excludeTerrain=a.Value<bool?>("exclude_terrain")==true;
                float maxSize=a["max_bounds_size"]==null?float.PositiveInfinity:EditorOps.Number(a["max_bounds_size"]);
                if(maxSize<=0)throw new ArgumentException("max_bounds_size must be positive");
                candidates=candidates.Where(go=>(!excludeTerrain||(go.GetComponent<Terrain>()==null&&go.GetComponent<TerrainCollider>()==null))&&OverlapsBounds(go,bounds,kind,maxSize));
            }
            else if(action=="selection")candidates=Selection.gameObjects.Where(go=>go!=null&&go.scene==scene&&!EditorUtility.IsPersistent(go));
            if(a["component_type"]!=null){string type=Required(a,"component_type");candidates=candidates.Where(go=>go.GetComponents<Component>().Any(c=>c!=null&&c.GetType().FullName==type));}
            int offset=Math.Max(0,a.Value<int?>("offset")??0);var objects=candidates.Skip(offset).Take(limit+1).ToArray();
            return new JObject{["name"]=scene.name,["path"]=scene.path,["dirty"]=scene.isDirty,["offset"]=offset,["truncated"]=objects.Length>limit,["objects"]=new JArray(objects.Take(limit).Select(go=>ObjectListRow(go,a)))};
        }
        static float LongestSide(Vector3 size)=>Mathf.Max(size.x,Mathf.Max(size.y,size.z));
        internal static bool OverlapsBounds(GameObject go,Bounds bounds,string kind,float maxSize=float.PositiveInfinity)
        {
            if(!go.activeInHierarchy)return false;
            if(kind!="collider"&&go.GetComponents<Renderer>().Any(r=>r.enabled&&LongestSide(r.bounds.size)<=maxSize&&r.bounds.Intersects(bounds)))return true;
            return kind!="renderer"&&go.GetComponents<Collider>().Any(c=>c.enabled&&LongestSide(c.bounds.size)<=maxSize&&c.bounds.Intersects(bounds));
        }
        internal static UnityEngine.SceneManagement.Scene[] EditorScenes()=>Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i)).ToArray();
        // Read-only optional integration: NDMF 1.15.1 exposes this public identity predicate.
        // Do not call GetPreviewScene (it can create/open a scene), and never trust a name alone.
        internal static bool IsNdmfPreviewScene(UnityEngine.SceneManagement.Scene scene)
        {
            if(!scene.IsValid())return false;
            try
            {
                var type=VrchatTools.FindType("nadena.dev.ndmf.preview.NDMFPreviewSceneManager");
                var method=type?.GetMethod("IsPreviewScene",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static,null,new[]{typeof(UnityEngine.SceneManagement.Scene)},null);
                return method!=null&&method.ReturnType==typeof(bool)&&(bool)method.Invoke(null,new object[]{scene});
            }
            catch(Exception){return false;} // unknown integration state retains the ordinary conservative guard
        }
        internal static JObject SceneStatus()
        {
            var scenes=EditorScenes();var active=SceneManager.GetActiveScene();var blockers=new JArray();
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null)blockers.Add("prefab_mode");if(Lightmapping.isRunning)blockers.Add("lighting_bake_running");if(EditorApplication.isPlayingOrWillChangePlaymode)blockers.Add("play_mode_or_transition");
            foreach(var s in scenes){if(!s.IsValid()||EditorSceneManager.IsPreviewScene(s))blockers.Add("non_normal_scene:"+s.handle);else if(s.isDirty||string.IsNullOrEmpty(s.path))blockers.Add("dirty_or_unsaved_scene:"+s.handle);}
            return new JObject{["active_handle"]=active.handle,["active_path"]=active.path,["scene_count"]=scenes.Length,["preview_scene_count"]=EditorSceneManager.previewSceneCount,["scenes"]=new JArray(scenes.Select(s=>new JObject{["handle"]=s.handle,["path"]=s.path,["name"]=s.name,["loaded"]=s.isLoaded,["dirty"]=s.isDirty,["valid"]=s.IsValid(),["preview"]=s.IsValid()&&EditorSceneManager.IsPreviewScene(s),["ndmf_preview"]=IsNdmfPreviewScene(s),["active"]=s==active})),["switch_blockers"]=blockers,["multi_scene_confirmation_required"]=scenes.Length>1,["note"]="Preview scene count is diagnostic; package previews are never explicitly closed. Save individual normal scenes or resolve listed blockers before switching."};
        }
        private static JObject SceneLifecycle(string action,JObject a,UnityEngine.SceneManagement.Scene scene)
        {
            Write();
            var scenes=EditorScenes();var status=SceneStatus();
            if(a["scene_handle"]!=null){if(action!="save_as"&&action!="save")throw new ArgumentException("scene_handle is only accepted for save or save_as");int handle=RequiredId(a,"scene_handle");var matches=scenes.Where(s=>s.handle==handle).ToArray();if(matches.Length!=1)throw new ArgumentException("Scene handle not found; inspect scene.status");scene=matches[0];}
            if(a.Value<bool?>("confirm")!=true || a["expected_scene"]==null || a.Value<string>("expected_scene")!=scene.path)throw new ArgumentException("confirm=true and exact expected_scene required (empty string for untitled scene)");
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null||Lightmapping.isRunning||!scene.IsValid()||!scene.isLoaded||EditorSceneManager.IsPreviewScene(scene))throw new InvalidOperationException("Scene operation blocked: "+status.ToString(Newtonsoft.Json.Formatting.None));
            string previous=scene.path;
            if(action=="save"){if(string.IsNullOrEmpty(previous))throw new ArgumentException("Untitled scene requires save_as");if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Scene save failed");return new JObject{["saved"]=scene.path,["scene_handle"]=scene.handle,["dirty"]=scene.isDirty};}
            if(action=="save_as"){
                string target=EditorOps.AssetPath(a,"path",".unity",true);
                if(!EditorSceneManager.SaveScene(scene,target))throw new InvalidOperationException("Scene save-as failed");
                return new JObject{["path"]=scene.path,["previous_scene"]=previous,["dirty"]=scene.isDirty,["saved"]=true};
            }
            if(scenes.Any(s=>!s.IsValid()||EditorSceneManager.IsPreviewScene(s)||s.isDirty||string.IsNullOrEmpty(s.path)))throw new InvalidOperationException("Save current scene explicitly before switching; all normal scenes must be saved and clean, no changes discarded. "+status.ToString(Newtonsoft.Json.Formatting.None));
            if(scenes.Length>1||a["expected_scene_handles"]!=null){var expected=a["expected_scene_handles"] as JArray;if(expected==null||!expected.Select(x=>x.Value<int>()).OrderBy(x=>x).SequenceEqual(scenes.Select(s=>s.handle).OrderBy(x=>x)))throw new ArgumentException("Multi-scene switch requires exact expected_scene_handles from scene.status; no scene closed");}
            var previousSetup=status["scenes"].DeepClone();
            if(action=="restore_setup"){
                if(!(a["setup"] is JArray requested)||requested.Count<1||requested.Count>32)throw new ArgumentException("Provide 1–32 saved scene setup entries");
                var setup=new List<SceneSetup>();var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var item in requested){if(!(item is JObject row)||row.Count!=3||row["path"]?.Type!=JTokenType.String||row["loaded"]?.Type!=JTokenType.Boolean||row["active"]?.Type!=JTokenType.Boolean)throw new ArgumentException("Each setup entry requires exactly path, loaded and active");string savedPath=EditorOps.AssetPath(row,"path",".unity");if(!paths.Add(savedPath)||AssetDatabase.LoadAssetAtPath<SceneAsset>(savedPath)==null)throw new ArgumentException("Duplicate or missing scene: "+savedPath);setup.Add(new SceneSetup{path=savedPath,isLoaded=row.Value<bool>("loaded"),isActive=row.Value<bool>("active")});}
                if(setup.Count(x=>x.isActive)!=1||setup.Any(x=>x.isActive&&!x.isLoaded))throw new ArgumentException("Exactly one active loaded scene required");
                EditorSceneManager.RestoreSceneManagerSetup(setup.ToArray());return new JObject{["previous_scene_setup"]=previousSetup,["current_setup"]=SceneStatus(),["note"]="Restored explicit saved scene setup. Reacquire instance IDs."};
            }
            string path=EditorOps.AssetPath(a,"path",".unity",action=="create_isolated");
            if(action=="open"){
                if(AssetDatabase.LoadAssetAtPath<SceneAsset>(path)==null)throw new ArgumentException("Scene asset not found: "+path);
                scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
            }else{
                scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!EditorSceneManager.SaveScene(scene,path))throw new InvalidOperationException("New scene save failed; previous scene remains saved at "+previous+". Inspect editor before retrying.");
            }
            return new JObject{["path"]=scene.path,["previous_scene"]=previous,["previous_scene_setup"]=previousSetup,["dirty"]=scene.isDirty,["note"]="Original scenes were saved and not overwritten. Reacquire instance IDs after switching. Scene creation/switch is not Undoable."};
        }
        static readonly Dictionary<string,StaticEditorFlags> EditableStaticFlags=new Dictionary<string,StaticEditorFlags>(StringComparer.Ordinal)
        {
            ["ContributeGI"]=StaticEditorFlags.ContributeGI,
            ["BatchingStatic"]=StaticEditorFlags.BatchingStatic,
            ["ReflectionProbeStatic"]=StaticEditorFlags.ReflectionProbeStatic,
            ["OccluderStatic"]=StaticEditorFlags.OccluderStatic,
            ["OccludeeStatic"]=StaticEditorFlags.OccludeeStatic
        };
        static StaticEditorFlags ParseStaticFlags(JToken value)
        {
            StaticEditorFlags result=0;
            if(value==null)return result;
            foreach(string name in ((JArray)value).Values<string>())
            {
                if(!EditableStaticFlags.TryGetValue(name,out var flag))throw new ArgumentException("Unsupported static flag: "+name+". Allowed: "+string.Join(", ",EditableStaticFlags.Keys));
                result|=flag;
            }
            return result;
        }
        internal static StaticEditorFlags MergeStaticFlags(StaticEditorFlags current,StaticEditorFlags add,StaticEditorFlags remove)
        {
            if((add&remove)!=0)throw new ArgumentException("A static flag cannot be added and removed together");
            return (current|add)&~remove;
        }
        static JObject StaticSet(JObject a)
        {
            var root=FindObject(RequiredId(a,"id"));if(root.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Static changes require active-scene target");
            bool recursive=a.Value<bool?>("recursive")==true,preview=a.Value<bool?>("validate_only")==true,renderers=a.Value<bool?>("renderer_only")==true;
            var add=ParseStaticFlags(a["static_add"]);var remove=ParseStaticFlags(a["static_remove"]);
            if((add|remove)==0)throw new ArgumentException("Provide static_add or static_remove");
            MergeStaticFlags(0,add,remove);
            if(!preview&&recursive&&a.Value<bool?>("confirm")!=true)throw new ArgumentException("Recursive static changes require confirm=true; preview with validate_only=true first");
            var candidates=recursive?root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject).ToArray():new[]{root};
            if(candidates.Length>20000)throw new ArgumentException("Static edit exceeds 20000 objects; split the hierarchy");
            var exclusions=new List<Transform>();
            if(a["exclude_paths"] is JArray excluded)
                foreach(string path in excluded.Values<string>().Distinct(StringComparer.Ordinal))
                {
                    var matches=candidates.Where(go=>HierarchyPath(go)==path).Take(2).ToArray();
                    if(matches.Length!=1)throw new ArgumentException("Excluded path is missing or ambiguous within target scope: "+path);
                    exclusions.Add(matches[0].transform);
                }
            var targets=candidates.Where(go=>!exclusions.Any(t=>go.transform==t||go.transform.IsChildOf(t))&&(!renderers||go.GetComponent<Renderer>()!=null||go.GetComponent<Terrain>()!=null)).ToArray();
            var affected=targets.Where(go=>GameObjectUtility.GetStaticEditorFlags(go)!=MergeStaticFlags(GameObjectUtility.GetStaticEditorFlags(go),add,remove)).ToArray();
            var summary=new JObject{["id"]=root.GetInstanceID(),["path"]=HierarchyPath(root),["matched"]=targets.Length,["excluded_or_filtered"]=candidates.Length-targets.Length,["would_change"]=affected.Length,["changed"]=0,["preview"]=preview,["sample_paths"]=new JArray(affected.Take(12).Select(HierarchyPath)),["note"]="Explicit static flags only; exclude moving/interactive objects before recursive edits. Existing unrelated flags are preserved."};
            if(preview||affected.Length==0)return summary;
            return EditorOps.Atomic("TP-MCP edit static flags",()=>{
                Undo.RecordObjects(affected.Cast<Object>().ToArray(),"Set static flags");
                foreach(var go in affected)
                {
                    GameObjectUtility.SetStaticEditorFlags(go,MergeStaticFlags(GameObjectUtility.GetStaticEditorFlags(go),add,remove));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(go);EditorUtility.SetDirty(go);
                }
                EditorSceneManager.MarkSceneDirty(root.scene);summary["changed"]=affected.Length;return summary;
            });
        }
        static JObject CompactObjectInspection(GameObject go)
        {
            var t=go.transform;return new JObject{["id"]=go.GetInstanceID(),["name"]=go.name,["hierarchy_path"]=HierarchyPath(go),["active"]=go.activeSelf,["parent_id"]=t.parent==null?0:t.parent.gameObject.GetInstanceID(),["position"]=V(t.localPosition),["rotation"]=V(t.localEulerAngles),["scale"]=V(t.localScale),["space"]="local",["static_flags"]=GameObjectUtility.GetStaticEditorFlags(go).ToString(),["components"]=new JArray(go.GetComponents<Component>().Select(c=>c==null?new JObject{["type"]="Missing script"}:new JObject{["id"]=c.GetInstanceID(),["type"]=c.GetType().FullName}))};
        }
        // Conservative audit of ordinary stationary mesh renderers. No automatic
        // inference that a decorative or interactive object should be solid.
        internal static bool IsGeneratedTextMesh(GameObject go)=>go.GetComponents<Component>().Any(c=>c!=null&&(c.GetType().FullName=="TMPro.TextMeshPro"||c.GetType().FullName=="UnityEngine.TextMesh"));
        internal static string ColliderSkip(GameObject go,float minSize,out Mesh mesh,out long triangles,bool inspectPrefab=false)
        {
            mesh=null;triangles=0;
            if(!go.activeInHierarchy)return "inactive";
            if(IsGeneratedTextMesh(go))return "generated_text_mesh";
            var renderer=go.GetComponent<MeshRenderer>();var filter=go.GetComponent<MeshFilter>();
            if(renderer==null||!renderer.enabled||filter==null||filter.sharedMesh==null)return "no_enabled_mesh";
            if(LongestSide(renderer.bounds.size)<minSize)return "below_min_size";
            if(!inspectPrefab&&PrefabUtility.IsPartOfPrefabInstance(go))return "prefab_instance";
            if(go.GetComponentInParent<Rigidbody>()!=null||go.GetComponentInParent<LODGroup>()!=null)return "rigidbody_or_lod";
            if(go.GetComponentInParent<Collider>()!=null||go.GetComponentInChildren<Collider>(true)!=null)return "existing_collider_coverage";
            mesh=filter.sharedMesh;
            for(int i=0;i<mesh.subMeshCount;i++)
            {
                if(mesh.GetTopology(i)!=MeshTopology.Triangles)return "non_triangle_mesh";
                triangles+=(long)mesh.GetIndexCount(i)/3;
            }
            return triangles<1||triangles>100000?"mesh_triangle_limit":null;
        }
        static JObject ColliderAudit(string action,JObject a)
        {
            bool fix=action=="collider_fix";
            if(a["id"]==null)throw new ArgumentException(action+" requires the audited root via target_path/id");
            if(fix&&a.Value<bool?>("include_prefab_instances")==true)throw new ArgumentException("Prefab instance auditing is read-only; collider_fix cannot include prefab instances");
            var scene=SceneManager.GetActiveScene();var root=FindObject(RequiredId(a,"id"));
            if(root.scene!=scene||!scene.isLoaded||EditorSceneManager.IsPreviewScene(scene)||IsNdmfPreviewScene(scene)||PrefabStageUtility.GetCurrentPrefabStage()!=null)
                throw new ArgumentException("Collider audit/fix requires a normal active-scene root");
            float minSize=a["min_size"]==null?0:EditorOps.Number(a["min_size"]);
            if(minSize<0)throw new ArgumentException("min_size must be nonnegative");
            var scope=root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject).ToArray();
            if(scope.Length>20000)throw new ArgumentException("Collider scope exceeds 20000 objects; split the hierarchy");
            var paths=scope.ToLookup(HierarchyPath,StringComparer.Ordinal);var excluded=new List<Transform>();
            if(a["exclude_paths"] is JArray exclusions)
                foreach(string path in exclusions.Values<string>().Distinct(StringComparer.Ordinal))
                {
                    var matches=paths[path].Take(2).ToArray();
                    if(matches.Length!=1)throw new ArgumentException("Excluded path missing or ambiguous: "+path);
                    excluded.Add(matches[0].transform);
                }
            var eligible=new List<GameObject>();var prefabCandidates=new List<GameObject>();var prefabRoots=new Dictionary<GameObject,int>();var skipped=new Dictionary<string,int>();var costs=new Dictionary<GameObject,long>();
            foreach(var go in scope)
            {
                string reason=excluded.Any(t=>go.transform==t||go.transform.IsChildOf(t))?"excluded":
                    paths[HierarchyPath(go)].Count()!=1?"ambiguous_path":ColliderSkip(go,minSize,out _,out _);
                if(reason!=null){
                    skipped[reason]=skipped.TryGetValue(reason,out int prior)?prior+1:1;
                    if(reason=="prefab_instance")
                    {
                        var instance=PrefabUtility.GetOutermostPrefabInstanceRoot(go)??go;
                        prefabRoots[instance]=prefabRoots.TryGetValue(instance,out int count)?count+1:1;
                        if(!fix&&a.Value<bool?>("include_prefab_instances")==true&&ColliderSkip(go,minSize,out _,out long prefabCost,true)==null){prefabCandidates.Add(go);costs.Add(go,prefabCost);}
                    }
                    continue;
                }
                ColliderSkip(go,minSize,out _,out long cost);eligible.Add(go);costs.Add(go,cost);
            }
            if(!fix)
            {
                int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=Limit(a,100,200);
                return new JObject{["root"]=HierarchyPath(root),["candidate_count"]=eligible.Count,["offset"]=offset,["truncated"]=(long)offset+limit<eligible.Count,
                    ["candidates"]=new JArray(eligible.Skip(offset).Take(limit).Select(go=>new JObject{["path"]=HierarchyPath(go),["triangles"]=costs[go],["size"]=V(go.GetComponent<MeshRenderer>().bounds.size)})),
                    ["skipped"]=JObject.FromObject(skipped),["prefab_root_count"]=prefabRoots.Count,["prefab_offset"]=Math.Max(0,a.Value<int?>("prefab_offset")??0),
                    ["skipped_prefab_roots"]=new JArray(prefabRoots.OrderBy(x=>HierarchyPath(x.Key),StringComparer.Ordinal).ThenBy(x=>x.Key.GetInstanceID()).Skip(Math.Max(0,a.Value<int?>("prefab_offset")??0)).Take(limit).Select(x=>new JObject{["path"]=HierarchyPath(x.Key),["id"]=x.Key.GetInstanceID(),["skipped_count"]=x.Value})),
                    ["prefab_candidate_count"]=prefabCandidates.Count,["prefab_candidates"]=new JArray(prefabCandidates.Skip(offset).Take(limit).Select(go=>new JObject{["path"]=HierarchyPath(go),["triangles"]=costs[go],["size"]=V(go.GetComponent<MeshRenderer>().bounds.size),["repairable"]=false})),["scene_token"]=BridgeServer.SceneToken,["note"]="Review exact paths; missing collider does not imply a defect. Select only stationary solid geometry, not glass, effects, triggers or moving parts."};
            }
            Write();
            if(a.Value<bool?>("confirm")!=true||a.Value<bool?>("validate_only")==true||string.IsNullOrEmpty(scene.path)||a.Value<string>("expected_scene")!=scene.path||
                a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)
                throw new ArgumentException("Collider fix requires reviewed target_paths, exact expected_scene, current expected_scene_token and confirm=true");
            if(!(a["target_paths"] is JArray selected)||selected.Count<1||selected.Count>128)throw new ArgumentException("Select 1–128 exact audited paths");
            var requested=selected.Values<string>().ToArray();
            if(requested.Distinct(StringComparer.Ordinal).Count()!=requested.Length)throw new ArgumentException("Duplicate target paths");
            var byPath=eligible.ToDictionary(HierarchyPath,StringComparer.Ordinal);
            var targets=requested.Select(path=>byPath.TryGetValue(path,out var go)?go:throw new ArgumentException("Path is no longer eligible: "+path)).ToArray();
            if(targets.Any(go=>targets.Any(other=>other!=go&&go.transform.IsChildOf(other.transform))))throw new ArgumentException("Select non-nested mesh objects; ancestor/descendant collider coverage may overlap");
            if(targets.Sum(go=>costs[go])>500000)throw new ArgumentException("Collider fix exceeds 500000 triangles; split selection");
            return EditorOps.Atomic("TP-MCP repair selected mesh colliders",()=>{
                var rows=new JArray();
                foreach(var go in targets)
                {
                    if(ColliderSkip(go,minSize,out var mesh,out _)!=null)throw new InvalidOperationException("Collider eligibility changed: "+HierarchyPath(go));
                    var collider=Undo.AddComponent<MeshCollider>(go);
                    if(collider==null)throw new InvalidOperationException("MeshCollider creation failed: "+HierarchyPath(go));
                    Undo.RecordObject(collider,"Assign stationary mesh collider");
                    collider.convex=false;collider.isTrigger=false;collider.sharedMesh=mesh;
                    if(collider.sharedMesh!=mesh)throw new InvalidOperationException("MeshCollider assignment failed");
                    EditorOps.Dirty(collider);rows.Add(new JObject{["path"]=HierarchyPath(go),["id"]=collider.GetInstanceID()});
                }
                return new JObject{["created"]=rows.Count,["colliders"]=rows,["note"]="Non-convex mesh colliders assigned. Verify actual collision in Play Mode/VRChat; no automatic scene save."};
            });
        }
        private static JObject GameObjectTool(string action, JObject a)
        {
            if(action=="static_set")return StaticSet(a);
            if(action=="collider_audit"||action=="collider_fix")return ColliderAudit(action,a);
            if (action == "inspect") { var target=FindObject(RequiredId(a,"id"));if(a["fields"]!=null)return ProjectFields(ObjectInfo(target),a,new[]{"id","name","hierarchy_path"},"id","name","hierarchy_path");return a.Value<string>("response_detail")=="compact"?CompactObjectInspection(target):ObjectInfo(target); }
            Write(); GameObject go;
            if (action == "delete") { go = FindObject(RequiredId(a,"id"));if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required for object deletion");return EditorOps.Atomic("Delete scene object",()=>{Undo.DestroyObjectImmediate(go);if(go!=null)throw new InvalidOperationException("Unity did not delete object");return new JObject{["deleted"]=true};}); }
            // Validate inputs before changing the hierarchy.
            Vector3? pos = a["position"] != null ? Vector(a["position"]) : (Vector3?)null;
            Vector3? rot = a["rotation"] != null ? Vector(a["rotation"]) : (Vector3?)null;
            Vector3? scale = a["scale"] != null ? Vector(a["scale"]) : (Vector3?)null;
            bool? active = a.Value<bool?>("active"); string objectName = a.Value<string>("name");
            if(action!="create"&&(a["material_path"]!=null||a["collider"]!=null))throw new ArgumentException("material_path and collider are creation options");
            var material=a["material_path"]==null?null:EditorOps.Load<Material>(a,"material_path");
            if(material!=null&&(a.Value<string>("primitive")??"empty")=="empty")throw new ArgumentException("material_path requires a rendered primitive");
            int? parentId = a.Value<int?>("parent_id"); var parent = parentId.HasValue && parentId.Value != 0 ? FindObject(parentId.Value).transform : null;
            if(action=="create"&&objectName!=null&&a.Value<bool?>("unique_name")==true)objectName=CreationName(objectName,parent,a);
            return EditorOps.Atomic("TP-MCP edit object",()=>{
            if (action == "create")
            {
                string primitive = a.Value<string>("primitive") ?? "empty";
                if (primitive == "empty") go = new GameObject("GameObject");
                else { if (!Enum.TryParse<PrimitiveType>(primitive, true, out var kind) || !Enum.IsDefined(typeof(PrimitiveType), kind)) throw new ArgumentException("Unknown primitive"); go = GameObject.CreatePrimitive(kind); }
                Undo.RegisterCreatedObjectUndo(go, "Bridge create object");
                if(material!=null)go.GetComponent<Renderer>().sharedMaterial=material;
                if(a.Value<string>("collider")=="none")foreach(var collider in go.GetComponents<Collider>())Undo.DestroyObjectImmediate(collider);
            }
            else go = FindObject(RequiredId(a,"id"));
            if (parent == go.transform || (parent != null && parent.IsChildOf(go.transform))) throw new ArgumentException("Parent would create a cycle");
            if(parent!=null&&parent.gameObject.scene!=go.scene)throw new ArgumentException("Cross-scene reparenting is not supported; move objects explicitly in Unity");
            Undo.RecordObjects(new Object[] { go, go.transform }, "Bridge edit object");
            if (parentId.HasValue) Undo.SetTransformParent(go.transform, parent, "Bridge reparent");
            if (action == "create") { pos = pos ?? Vector3.zero; rot = rot ?? Vector3.zero; scale = scale ?? Vector3.one; }
            if (objectName != null) go.name = objectName; Place(go.transform,pos,rot,a); if (scale.HasValue) ApplyScale(go.transform,scale.Value,a); if (active.HasValue) go.SetActive(active.Value);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go); PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform); EditorSceneManager.MarkSceneDirty(go.scene); return ObjectMutation(go,a);
            });
        }
        internal static JObject ProjectFields(JObject row,JObject a,string[] compact,params string[] retained)
        {
            var requested=a["fields"] as JArray;
            if(requested==null&&a.Value<string>("response_detail")=="full")return row;
            var keys=requested==null?compact:requested.Values<string>().ToArray();
            foreach(var key in keys)if(row.Property(key)==null)throw new ArgumentException("Unknown field: "+key+". Available fields: "+string.Join(", ",row.Properties().Select(p=>p.Name)));
            var result=new JObject();
            foreach(string key in retained.Concat(keys).Distinct(StringComparer.Ordinal))if(row.Property(key)!=null)result[key]=row[key].DeepClone();
            return result;
        }
        internal static JObject ObjectListRow(GameObject go,JObject a)
        {
            if(a["fields"]==null&&a.Value<string>("response_detail")!="full")return new JObject{["id"]=go.GetInstanceID(),["name"]=go.name,["hierarchy_path"]=HierarchyPath(go)};
            var fields=a["fields"] as JArray;
            if(fields!=null&&fields.Values<string>().Contains("component_types"))
            {
                bool identityOnly=fields.Values<string>().All(x=>new[]{"id","name","hierarchy_path","component_types"}.Contains(x));
                var row=identityOnly?new JObject{["id"]=go.GetInstanceID(),["name"]=go.name,["hierarchy_path"]=HierarchyPath(go)}:ObjectInfo(go);
                row["component_types"]=new JArray(go.GetComponents<Component>().Select(c=>c==null?"Missing script":c.GetType().FullName));
                return ProjectFields(row,a,new[]{"id","name","hierarchy_path"},"id","name","hierarchy_path");
            }
            return ProjectFields(ObjectInfo(go),a,new[]{"id","name","hierarchy_path"},"id","name","hierarchy_path");
        }
        internal static JObject ObjectMutation(GameObject go,JObject a)
        {
            if(a.Value<string>("response_detail")=="full")return ObjectInfo(go);
            var result=new JObject{["id"]=go.GetInstanceID(),["name"]=go.name};
            var renderer=go.GetComponent<Renderer>();if(renderer!=null)result["renderer_id"]=renderer.GetInstanceID();
            return result;
        }
        internal static JObject ComponentSummary(Component c) => new JObject { ["id"]=c.GetInstanceID(),["type"]=c.GetType().FullName,["object_id"]=c.gameObject.GetInstanceID() };
        internal static JObject ComponentMutationResult(Component c,JObject a) => a.Value<string>("response_detail")=="full"?ComponentInfo(c):ComponentSummary(c);
        internal static JObject ComponentInfo(Component c)
        {
            var so = new SerializedObject(c); var p = so.GetIterator(); var list = new JArray(); bool enter = true;
            while (list.Count < 150 && p.NextVisible(enter)) { enter = p.hasVisibleChildren; list.Add(new JObject { ["path"] = p.propertyPath, ["type"] = p.propertyType.ToString(), ["value"] = PropertyValue(p) }); }
            return new JObject { ["id"] = c.GetInstanceID(), ["type"] = c.GetType().FullName, ["object_id"] = c.gameObject.GetInstanceID(), ["properties"] = list };
        }
        internal static JToken PropertyValue(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: return new JValue(p.longValue);
                case SerializedPropertyType.Boolean: return new JValue(p.boolValue);
                case SerializedPropertyType.Float: return new JValue(p.doubleValue);
                case SerializedPropertyType.String: return new JValue(p.stringValue);
                case SerializedPropertyType.Enum: return new JObject { ["index"] = p.enumValueIndex, ["options"] = new JArray(p.enumNames) };
                case SerializedPropertyType.Vector3: return V(p.vector3Value);
                case SerializedPropertyType.Color: return EditorOps.ColorJson(p.colorValue);
                case SerializedPropertyType.Vector2: return new JArray(p.vector2Value.x,p.vector2Value.y);
                case SerializedPropertyType.ObjectReference: return p.objectReferenceValue == null ? JValue.CreateNull() : (JToken)new JObject { ["id"] = p.objectReferenceInstanceIDValue, ["name"] = p.objectReferenceValue.name, ["asset_path"] = AssetDatabase.GetAssetPath(p.objectReferenceValue) };
                default: return p.isArray ? (JToken)new JObject { ["size"] = p.arraySize } : JValue.CreateNull();
            }
        }
        private static JObject ComponentTool(string action, JObject a)
        {
            int id = RequiredId(a,"id");
            if(action!="add"&&a["component_type"]!=null&&FindComponent(id).GetType().FullName!=a.Value<string>("component_type"))
                throw new ArgumentException("Component ID does not match requested component_type; resolve its owning path again");
            if (action == "inspect")
            {
                var target=FindComponent(id);
                if(a["property_names"] is JArray requested)
                {
                    var serialized=new SerializedObject(target);var rows=new JArray();
                    foreach(string name in requested.Values<string>().Distinct(StringComparer.Ordinal))
                    {
                        var property=serialized.FindProperty(name);
                        rows.Add(property==null?new JObject{["path"]=name,["error"]="NOT_FOUND"}:new JObject{["path"]=name,["type"]=property.propertyType.ToString(),["value"]=PropertyValue(property)});
                    }
                    var inspection=ComponentSummary(target);inspection["properties"]=rows;return inspection;
                }
                return a.Value<string>("response_detail")=="compact"?ComponentSummary(target):ComponentInfo(target);
            }
            Write();
            if (action == "add")
            {
                var go = FindObject(id); var type = VrchatTools.FindType(Required(a, "type"));
                if (type == null || type.IsAbstract || !typeof(Component).IsAssignableFrom(type) || !type.FullName.StartsWith("UnityEngine.", StringComparison.Ordinal) || typeof(Transform).IsAssignableFrom(type)) throw new ArgumentException("Only standard UnityEngine components supported by add");
                if (type.FullName == "UnityEngine.EventSystems.EventSystem")
                {
                    var existing = Objects().SelectMany(g => g.GetComponents(type)).FirstOrDefault(c => c != null);
                    if (existing != null) throw new InvalidOperationException("Active scene already contains an EventSystem on " + existing.gameObject.name + " (component ID " + existing.GetInstanceID() + "). Reuse or inspect it rather than creating another.");
                }
                var prior = go.GetComponent(type);
                if (prior != null && (typeof(Rigidbody).IsAssignableFrom(type) || Attribute.IsDefined(type,typeof(DisallowMultipleComponent),true))) throw new InvalidOperationException("Component already exists: " + type.FullName + " (ID " + prior.GetInstanceID() + ")");
                return EditorOps.Atomic("Add component",()=>{var added = Undo.AddComponent(go, type); if (added == null) throw new InvalidOperationException("Component could not be added: " + type.FullName + (prior == null ? "" : "; existing component ID " + prior.GetInstanceID())); return ComponentMutationResult(added,a);});
            }
            var c = FindComponent(id);
            if(action=="remove")
            {
                if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");
                if(!(c is Collider||c is Light||c is Camera||c is AudioSource||c is ReflectionProbe))throw new ArgumentException("Removal is limited to standard colliders, lights, cameras, audio sources and reflection probes");
                if(PrefabUtility.IsPartOfPrefabInstance(c))throw new InvalidOperationException("Unpack the prefab before removing components");
                var owner=c.gameObject;string type=c.GetType().FullName;
                return EditorOps.Atomic("TP-MCP remove component",()=>{
                    Undo.DestroyObjectImmediate(c);if(c!=null)throw new InvalidOperationException("Unity did not remove the component; check required component dependencies");
                    EditorSceneManager.MarkSceneDirty(owner.scene);return new JObject{["removed"]=true,["id"]=id,["object_id"]=owner.GetInstanceID(),["type"]=type};
                });
            }
            if(action=="enable")
            {
                if(!c.GetType().FullName.StartsWith("UnityEngine.",StringComparison.Ordinal)||c is MonoBehaviour)throw new ArgumentException("Use the dedicated SDK tool for custom or protected behaviours");
                bool enabled=a.Value<bool?>("enabled")??throw new ArgumentException("Missing enabled");
                return EditorOps.Atomic("TP-MCP set component enabled",()=>{
                    Undo.RecordObject(c,"Set enabled");
                    if(c is Behaviour behaviour)behaviour.enabled=enabled;else if(c is Collider collider)collider.enabled=enabled;else if(c is Renderer renderer)renderer.enabled=enabled;else throw new ArgumentException("Component has no supported enabled state");
                    EditorOps.Dirty(c);return new JObject{["id"]=id,["enabled"]=enabled};
                });
            }
            var so = new SerializedObject(c); string path = Required(a, "property");
            if(VrchatTools.IsWorldDescriptor(c)&&(path=="spawns"||path.StartsWith("spawns.",StringComparison.Ordinal)))throw new ArgumentException("Use vrchat_world.set_spawns or world_network.set_spawns for the protected spawn array");
            if (path == "m_Script" || path == "m_GameObject" || path == "m_Father" || path == "m_Component" || path == "m_ObjectHideFlags" || path.StartsWith("m_Component.",StringComparison.Ordinal) || path.StartsWith("m_Prefab",StringComparison.Ordinal) || path.StartsWith("m_CorrespondingSourceObject",StringComparison.Ordinal) || path.StartsWith("m_Children", StringComparison.Ordinal) || path.EndsWith(".Array.size", StringComparison.Ordinal)) throw new ArgumentException("Protected field");
            var p = so.FindProperty(path); if (p == null || !p.editable || a["value"] == null) throw new ArgumentException("Missing or non-editable property/value"); var val = a["value"];
            if (c.GetType().FullName == "VRC.Udon.UdonBehaviour" && (path == "programSource" || path == "serializedProgramAsset" || path.StartsWith("publicVariables",StringComparison.Ordinal)||path.StartsWith("serializedPublicVariables",StringComparison.Ordinal))) throw new ArgumentException("Use UdonSharp SDK tools for backing program and fields");
            if (UdonIntegration.IsProxy(c)) throw new ArgumentException("Use udon_behaviour.set_fields for UdonSharp proxies");
            return EditorOps.Atomic("Set component property",()=>{Undo.RecordObject(c,"Set component property");AssignProperty(p,val);
            so.ApplyModifiedProperties(); PrefabUtility.RecordPrefabInstancePropertyModifications(c); EditorSceneManager.MarkSceneDirty(c.gameObject.scene); var result=ComponentMutationResult(c,a); if(a.Value<string>("response_detail")!="full"){var actual=new SerializedObject(c).FindProperty(path);result["changed_property"]=path;result["value"]=actual==null?JValue.CreateNull():PropertyValue(actual);} return result;});
        }
        internal static Object ResolvePropertyReference(Object reference,Type expected)
        {
            if(reference==null)return null;
            if(expected==null)throw new ArgumentException("Cannot establish reference type; supply the exact component ID");
            if(expected.IsInstanceOfType(reference))return reference;
            if(reference is GameObject go&&typeof(Component).IsAssignableFrom(expected))
            {
                if(EditorUtility.IsPersistent(go)||!go.scene.IsValid()||!go.scene.isLoaded)throw new ArgumentException("Automatic component resolution requires a live scene GameObject");
                var matches=go.GetComponents(expected).Where(c=>c!=null&&expected.IsInstanceOfType(c)).Take(2).ToArray();
                if(matches.Length!=1)throw new ArgumentException("Expected one compatible "+expected.FullName+" on "+HierarchyPath(go)+"; found "+matches.Length+(matches.Length==2?" or more; provide exact component ID":""));
                return matches[0];
            }
            throw new ArgumentException("Incompatible reference for "+expected.FullName);
        }
        static Type SerializedReferenceType(SerializedProperty p)
        {
            string type=p.type;
            if(!type.StartsWith("PPtr<",StringComparison.Ordinal)||!type.EndsWith(">",StringComparison.Ordinal))return null;
            string name=type.Substring(5,type.Length-6).TrimStart('$');
            if(name=="GameObject"||name==typeof(GameObject).FullName)return typeof(GameObject);
            if(name=="Object"||name==typeof(Object).FullName)return typeof(Object);
            var matches=TypeCache.GetTypesDerivedFrom<Component>().Where(t=>t.Name==name||t.FullName==name).Concat(typeof(Component).Name==name||typeof(Component).FullName==name?new[]{typeof(Component)}:Array.Empty<Type>()).Distinct().Take(2).ToArray();
            return matches.Length==1?matches[0]:null;
        }
        internal static void AssignProperty(SerializedProperty p,JToken val,Type expectedType=null)
        {
            if(val==null)throw new ArgumentException("Missing value");
            if(p.isArray && p.propertyType!=SerializedPropertyType.String) { if(!(val is JArray arr)||arr.Count>256)throw new ArgumentException("Expected array of up to 256 values"); p.arraySize=arr.Count; Type element=expectedType!=null&&expectedType.IsArray?expectedType.GetElementType():expectedType!=null&&expectedType.IsGenericType&&expectedType.GetGenericTypeDefinition()==typeof(List<>)?expectedType.GetGenericArguments()[0]:null; for(int i=0;i<arr.Count;i++){try{AssignProperty(p.GetArrayElementAtIndex(i),arr[i],element);}catch(Exception e){throw new ArgumentException(p.propertyPath+"["+i+"]: expected "+(element?.Name??"serialized element")+"; "+e.Message,e);}} return; }
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: if(val.Type!=JTokenType.Integer)throw new ArgumentException("Expected integer");p.longValue = val.Value<long>(); break;
                case SerializedPropertyType.Boolean: if(val.Type!=JTokenType.Boolean)throw new ArgumentException("Expected boolean");p.boolValue = val.Value<bool>(); break;
                case SerializedPropertyType.Float: p.doubleValue = EditorOps.Number(val); break;
                case SerializedPropertyType.String: if(val.Type!=JTokenType.String)throw new ArgumentException("Expected string");p.stringValue = val.Value<string>(); break;
                case SerializedPropertyType.Color: p.colorValue=EditorOps.ColorValue(val); break;
                case SerializedPropertyType.Vector2: if(!(val is JArray v2)||v2.Count!=2)throw new ArgumentException("Expected two numbers"); p.vector2Value=new Vector2(EditorOps.Number(v2[0]),EditorOps.Number(v2[1])); break;
                case SerializedPropertyType.Vector3: p.vector3Value = Vector(val); break;
                case SerializedPropertyType.Enum: if(val.Type!=JTokenType.Integer)throw new ArgumentException("Expected integer enum index");int index = val.Value<int>(); if (index < 0 || index >= p.enumNames.Length) throw new ArgumentException("Enum index out of range"); p.enumValueIndex = index; break;
                case SerializedPropertyType.ObjectReference: if(val.Type!=JTokenType.Null&&val.Type!=JTokenType.String&&val.Type!=JTokenType.Integer)throw new ArgumentException("Expected null, asset path or integer reference ID");var reference = val.Type == JTokenType.Null ? null : val.Type == JTokenType.String ? AssetDatabase.LoadMainAssetAtPath(val.Value<string>()) : EditorUtility.InstanceIDToObject(val.Value<int>()); if (reference == null && val.Type != JTokenType.Null) throw new ArgumentException("Reference not found");
                    if(reference!=null&&!EditorUtility.IsPersistent(reference)){var owner=p.serializedObject.targetObject as Component;var refObject=reference as GameObject??(reference as Component)?.gameObject;if(refObject!=null){FindObject(refObject.GetInstanceID());if(owner==null||owner.gameObject.scene!=refObject.scene)throw new ArgumentException("Scene object references require a same-scene component target");}} if(reference!=null&&expectedType!=null)reference=ResolvePropertyReference(reference,expectedType);else if(reference is GameObject)reference=ResolvePropertyReference(reference,SerializedReferenceType(p)); p.objectReferenceValue = reference; if (p.objectReferenceValue != reference) throw new ArgumentException("Incompatible reference"); break;
                default: throw new ArgumentException("Unsupported property type: " + p.propertyType);
            }
        }
        private static JObject Assets(string action, JObject a)
        {
            if(AssetWorkflow.Handles(action))return AssetWorkflow.Run(action,a);
            if(action=="dirty")return new JObject{["dirty_assets"]=EditorOps.DirtyAssets()};
            if(action=="trash_preview")return EditorOps.Trash(a, true);
            if(action=="trash")return EditorOps.Trash(a);
            if(action=="create_folder") { Write(); string path=EditorOps.AssetPath(a,"path",null); if(AssetDatabase.IsValidFolder(path))return new JObject{["path"]=path,["already_exists"]=true}; string parent=Path.GetDirectoryName(path).Replace('\\','/'); if(!AssetDatabase.IsValidFolder(parent))throw new ArgumentException("Parent folder missing: "+parent); if(File.Exists(path)||File.Exists(path+".meta"))throw new ArgumentException("Path already occupied"); var guid=AssetDatabase.CreateFolder(parent,Path.GetFileName(path)); if(string.IsNullOrEmpty(guid))throw new InvalidOperationException("Folder creation failed");return new JObject{["path"]=AssetDatabase.GUIDToAssetPath(guid)}; }
            if(action=="save") { Write(); var obj=EditorOps.Load<Object>(a,"path"); string path=AssetDatabase.GetAssetPath(obj); AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path)); var result=EditorOps.Info(obj); result["dirty_scope"]="asset_path_only"; result["dirty_remaining_for_path"]=new JArray(EditorOps.DirtyAssets().Where(x=>x.Value<string>("path")==path)); return result; }
            if (action == "inspect") { string path = Required(a, "path"); var obj = AssetDatabase.LoadMainAssetAtPath(path); if (obj == null) throw new ArgumentException("Asset not found"); return new JObject { ["path"] = path, ["guid"] = AssetDatabase.AssetPathToGUID(path), ["id"] = obj.GetInstanceID(), ["type"] = obj.GetType().FullName }; }
            int limit = Limit(a, 50, 300); var ids = AssetDatabase.FindAssets(a.Value<string>("query") ?? "", new[] { "Assets" }); return new JObject { ["total"] = ids.Length, ["paths"] = new JArray(ids.Take(limit).Select(AssetDatabase.GUIDToAssetPath)) };
        }
    }
}
