using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    [InitializeOnLoad]
    internal static class EnvironmentOps
    {
        const string BakeKey="TimingPlanet.ProjectBridge.BakeJob";
        static JObject bake;
        static DateTime idleSince=DateTime.MinValue;
        static bool cancellationEventAvailable;
        static EnvironmentOps()
        {
            try{bake=JObject.Parse(SessionState.GetString(BakeKey,"{}"));}catch{bake=new JObject();}
            if(ActiveJob){bake["state"]="interrupted";bake["note"]="Domain reloaded before outcome could be verified; inspect Unity Lighting window.";Persist();}
            Lightmapping.bakeStarted+=OnBakeStarted;Lightmapping.bakeCompleted+=OnBakeCompleted;EditorApplication.update+=TrackBake;
            // Unity 2022 has no documented public cancellation event; later editors may.
            // Probe only the exact public Action event; never use internal editor APIs.
            try
            {
                var evt=typeof(Lightmapping).GetEvent("bakeCancelled",System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static);
                if(evt!=null&&evt.EventHandlerType==typeof(Action)){evt.AddEventHandler(null,(Action)OnBakeCancelled);cancellationEventAvailable=true;}
            }
            catch(Exception){cancellationEventAvailable=false;}
        }
        internal static bool NativeBakePending=>ActiveJob;
        static bool ActiveJob=>new[]{"queued","running","cancel_requested"}.Contains(bake.Value<string>("state"));
        static string LightingPath()=>AssetDatabase.GetAssetPath(Lightmapping.lightingDataAsset)??"";
        static void Persist()=>SessionState.SetString(BakeKey,bake.ToString(Newtonsoft.Json.Formatting.None));
        static JToken OutputIdentity(UnityEngine.Object obj)
        {
            if(obj==null)return JValue.CreateNull();
            string path=AssetDatabase.GetAssetPath(obj);
            bool known=AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long local);
            return new JObject{["path"]=path,["guid"]=known?guid:null,["local_file_id_exact"]=known?DeveloperWorkflowPolicy.ExactFileId(local):null};
        }
        static JObject OutputSnapshot()
        {
            // Identity observations, not a content hash or proof that assets were untouched.
            var maps=LightmapSettings.lightmaps??Array.Empty<LightmapData>();
            return new JObject{["scene"]=SceneManager.GetActiveScene().path,["lighting_data"]=OutputIdentity(Lightmapping.lightingDataAsset),
                ["lightmap_count"]=maps.Length,["lightmaps"]=new JArray(maps.Take(256).Select(m=>new JObject{["color"]=OutputIdentity(m?.lightmapColor),["direction"]=OutputIdentity(m?.lightmapDir),["shadow_mask"]=OutputIdentity(m?.shadowMask)})),
                ["truncated"]=maps.Length>256,["scene_dirty"]=SceneManager.GetActiveScene().isDirty};
        }
        static JObject SafeOutputSnapshot()
        {
            try{return OutputSnapshot();}catch(Exception e){return new JObject{["error"]=e.GetBaseException().Message};}
        }
        static void Finish(string state)
        {
            bake["state"]=state;bake["finished_utc"]=DateTime.UtcNow.ToString("o");
            if(SceneManager.GetActiveScene().path==bake.Value<string>("scene")){bake["lighting_data_after"]=LightingPath();bake["lighting_guid_after"]=AssetDatabase.AssetPathToGUID(LightingPath());bake["lightmap_count_after"]=LightmapSettings.lightmaps?.Length??0;bake["scene_dirty_after"]=SceneManager.GetActiveScene().isDirty;bake["outputs_after"]=SafeOutputSnapshot();}
            bake["note"]="Unity may create or modify baked assets even on cancellation. A completion event alone does not prove usable lightmaps.";Persist();
        }
        static void OnBakeStarted(){if(ActiveJob&&bake.Value<string>("state")!="cancel_requested"){bake["state"]="running";bake["started_utc"]=DateTime.UtcNow.ToString("o");Persist();}}
        static void OnBakeCompleted()
        {
            if(!ActiveJob)return;
            bake["completion_event_observed"]=true;
            if(bake.Value<string>("state")=="cancel_requested"){Persist();return;}
            Finish("completion_event_observed");
        }
        static void OnBakeCancelled()
        {
            if(!ActiveJob)return;
            bake["cancellation_event_observed"]=true;Persist();
        }
        static void TrackBake()
        {
            if(!ActiveJob)return;
            if(Lightmapping.isRunning){idleSince=DateTime.MinValue;if(bake.Value<string>("state")=="queued")OnBakeStarted();return;}
            if(bake.Value<string>("state")=="queued"&&DateTime.TryParse(bake.Value<string>("requested_utc"),null,System.Globalization.DateTimeStyles.RoundtripKind,out var requested)&&DateTime.UtcNow-requested.ToUniversalTime()<TimeSpan.FromSeconds(10))return;
            if(idleSince==DateTime.MinValue){idleSince=DateTime.UtcNow;return;}if(DateTime.UtcNow-idleSince<TimeSpan.FromSeconds(1))return;
            Finish(bake.Value<bool?>("cancellation_event_observed")==true?"cancellation_event_observed":
                bake.Value<string>("state")=="cancel_requested"?"cancel_outcome_unknown":"idle_without_completion_event");
        }
        static JObject BakeStatus(){TrackBake();var result=Snapshot();result["job"]=bake.DeepClone();result["cancellation_event_available"]=cancellationEventAvailable;result["progress"]=Lightmapping.isRunning?(JToken)new JValue(Lightmapping.buildProgress):JValue.CreateNull();return result;}
        static float Value(JObject a,string key,float fallback,float min,float max){if(a[key]==null)return fallback;float value=EditorOps.Number(a[key]);if(value<min||value>max)throw new ArgumentException(key+" out of range");return value;}
        static T Choice<T>(JObject a,string key,T fallback) where T:struct{if(a[key]==null)return fallback;string value=ToolCatalog.Required(a,key);if(!Enum.GetNames(typeof(T)).Contains(value))throw new ArgumentException("Invalid "+key+": "+value);return (T)Enum.Parse(typeof(T),value);}
        static Color Tint(JObject a,string key,Color fallback)=>a[key]==null?fallback:EditorOps.ColorValue(a[key]);
        static JObject Snapshot()=>new JObject{["scene"]=SceneManager.GetActiveScene().path,["skybox"]=AssetDatabase.GetAssetPath(RenderSettings.skybox),["ambient_mode"]=RenderSettings.ambientMode.ToString(),["ambient_light"]=EditorOps.ColorJson(RenderSettings.ambientLight),["ambient_sky"]=EditorOps.ColorJson(RenderSettings.ambientSkyColor),["ambient_equator"]=EditorOps.ColorJson(RenderSettings.ambientEquatorColor),["ambient_ground"]=EditorOps.ColorJson(RenderSettings.ambientGroundColor),["ambient_intensity"]=RenderSettings.ambientIntensity,["reflection_intensity"]=RenderSettings.reflectionIntensity,["fog"]=RenderSettings.fog,["fog_mode"]=RenderSettings.fogMode.ToString(),["fog_color"]=EditorOps.ColorJson(RenderSettings.fogColor),["fog_density"]=RenderSettings.fogDensity,["fog_start"]=RenderSettings.fogStartDistance,["fog_end"]=RenderSettings.fogEndDistance,["sun_id"]=RenderSettings.sun==null?0:RenderSettings.sun.GetInstanceID(),["baking"]=Lightmapping.isRunning,["lightmap_count"]=(LightmapSettings.lightmaps?.Length??0),["lighting_data_path"]=LightingPath(),["note"]="Active scene RenderSettings; use bake_status for tracked job evidence."};
        static void Check(JObject a){ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");var scene=SceneManager.GetActiveScene();if(!scene.IsValid()||!scene.isLoaded||string.IsNullOrEmpty(scene.path)||a.Value<string>("expected_scene")!=scene.path)throw new ArgumentException("Save active scene and supply exact expected_scene path");}
        internal static JObject Run(string action,JObject a)
        {
            if(action=="inspect")return Snapshot();if(action=="bake_status")return BakeStatus();Check(a);
            if(action=="cancel_bake"){if(!Lightmapping.isRunning)return new JObject{["cancel_requested"]=false,["note"]="No running bake"};if(!ActiveJob||bake.Value<string>("scene")!=SceneManager.GetActiveScene().path)throw new InvalidOperationException("Only a tracked TP-MCP bake can be cancelled; use Unity Lighting window for other bakes");bake["state"]="cancel_requested";bake["cancel_requested_utc"]=DateTime.UtcNow.ToString("o");bake["outputs_at_cancel"]=SafeOutputSnapshot();Persist();Lightmapping.Cancel();return BakeStatus();}
            if(Lightmapping.isRunning)throw new InvalidOperationException("A lighting bake is already running");
            if(action=="start_bake"){
                var scenes=ToolCatalog.EditorScenes();var active=SceneManager.GetActiveScene();
                // An invalid handle is neither a preview nor a bakeable scene. Reject explicitly rather than
                // miscounting it as a second normal scene (0.20.0 rejected with a misleading message).
                if(scenes.Any(s=>!s.IsValid()))throw new InvalidOperationException("Scene setup contains an invalid scene handle; reopen the saved scene before requesting a bake. "+ToolCatalog.SceneStatus().ToString(Newtonsoft.Json.Formatting.None));
                var normal=scenes.Where(s=>!EditorSceneManager.IsPreviewScene(s)).ToArray();
                // NDMF uses an additive asset scene, not necessarily a Unity-native preview. Do not
                // silently exempt it from the global BakeAsync safety gate or close package scenes.
                if(normal.Any(s=>ToolCatalog.IsNdmfPreviewScene(s)))throw new InvalidOperationException("NDMF owns an additive preview scene. Global lighting bake is not qualified with this scene loaded; no bake started or scene closed. "+ToolCatalog.SceneStatus().ToString(Newtonsoft.Json.Formatting.None));
                if(normal.Length!=1||normal[0]!=active||!active.IsValid()||!active.isLoaded||active.isDirty||EditorSceneManager.IsPreviewScene(active)||UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null)
                    throw new InvalidOperationException("Open only one saved clean normal scene before requesting a bake. Unity-classified preview scenes are excluded; no preview is closed. "+ToolCatalog.SceneStatus().ToString(Newtonsoft.Json.Formatting.None));
                if(Lightmapping.giWorkflowMode!=Lightmapping.GIWorkflowMode.OnDemand)throw new InvalidOperationException("Disable Auto Generate in Unity Lighting settings first");
                if(a.Value<bool?>("allow_lighting_changes")!=true)throw new ArgumentException("allow_lighting_changes=true required: bake in a disposable saved scene or back up existing scene and lighting assets. Baking is not Undoable.");
                string outputFolder=System.IO.Path.ChangeExtension(SceneManager.GetActiveScene().path,null);
                if((!string.IsNullOrEmpty(LightingPath())||(LightmapSettings.lightmaps?.Length??0)>0||(AssetDatabase.IsValidFolder(outputFolder)&&AssetDatabase.FindAssets("",new[]{outputFolder}).Length>0))&&a.Value<bool?>("allow_existing_lighting")!=true)throw new InvalidOperationException("Existing lighting data or scene output folder may be overwritten; use a disposable scene or back it up and explicitly set allow_existing_lighting=true");
                if(ActiveJob)throw new InvalidOperationException("Previous bake job is not terminal; poll bake_status");
                idleSince=DateTime.MinValue;bake=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["state"]="queued",["scene"]=SceneManager.GetActiveScene().path,["requested_utc"]=DateTime.UtcNow.ToString("o"),["lighting_data_before"]=LightingPath(),["lightmap_count_before"]=LightmapSettings.lightmaps?.Length??0,["outputs_before"]=SafeOutputSnapshot(),["cancellation_event_available"]=cancellationEventAvailable};Persist();
                try{if(!Lightmapping.BakeAsync())throw new InvalidOperationException("Unity declined the bake request; inspect Lighting window");}catch{Finish("request_failed");throw;}var result=BakeStatus();result["accepted"]=true;return result;
            }
            if(action=="detach_bake_data"){
                if(ActiveJob||bake.Value<string>("scene")!=SceneManager.GetActiveScene().path||bake.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id"))throw new InvalidOperationException("Require terminal bake job for this exact active scene");
                if(bake.Value<string>("lighting_data_before")!=""||bake.Value<int>("lightmap_count_before")!=0)throw new InvalidOperationException("Prior baked assets cannot be restored by reference alone; restore backup manually");
                string current=LightingPath();if(string.IsNullOrEmpty(current)||current!=bake.Value<string>("lighting_data_after")||AssetDatabase.AssetPathToGUID(current)!=bake.Value<string>("lighting_guid_after")||AssetDatabase.AssetPathToGUID(current)!=ToolCatalog.Required(a,"expected_guid"))throw new InvalidOperationException("Lighting data identity changed; inspect bake_status");
                Lightmapping.lightingDataAsset=null;EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());bake["reference_detached"]=true;Persist();return new JObject{["detached"]=true,["path"]=current,["asset_deleted"]=false,["note"]="Only the lighting-data reference was cleared. Generated assets and any other bake changes remain; inspect Lighting window before saving."};
            }
            // Validate every input before changing the singleton. Explicitly non-Undoable; snapshot allows restoration.
            if(a["ambient_light"]!=null&&a["ambient_sky"]!=null)throw new ArgumentException("Specify ambient_light or ambient_sky, not both (shared storage)");
            var before=Snapshot();var sky=RenderSettings.skybox;if(a.Value<bool?>("clear_skybox")==true){if(a["skybox_path"]!=null)throw new ArgumentException("Choose skybox_path or clear_skybox");sky=null;}else if(a["skybox_path"]!=null){sky=EditorOps.Load<Material>(a,"skybox_path");if(sky.shader==null||!sky.shader.name.StartsWith("Skybox/",StringComparison.Ordinal))throw new ArgumentException("Expected a built-in Skybox/ material");}
            var sun=RenderSettings.sun;if(a.Value<bool?>("clear_sun")==true){if(a["sun_id"]!=null)throw new ArgumentException("Choose sun_id or clear_sun");sun=null;}else if(a["sun_id"]!=null){sun=ToolCatalog.ResolveComponent<Light>(ToolCatalog.RequiredId(a,"sun_id"));if(sun.type!=LightType.Directional||sun.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Sun must be a directional light in active scene");}
            var ambientMode=Choice(a,"ambient_mode",RenderSettings.ambientMode);var ambient=Tint(a,"ambient_light",RenderSettings.ambientLight);var skyColor=Tint(a,"ambient_sky",RenderSettings.ambientSkyColor);var equator=Tint(a,"ambient_equator",RenderSettings.ambientEquatorColor);var ground=Tint(a,"ambient_ground",RenderSettings.ambientGroundColor);float ambientIntensity=Value(a,"ambient_intensity",RenderSettings.ambientIntensity,0,8),reflection=Value(a,"reflection_intensity",RenderSettings.reflectionIntensity,0,1);bool fog=a.Value<bool?>("fog")??RenderSettings.fog;var fogMode=Choice(a,"fog_mode",RenderSettings.fogMode);var fogColor=Tint(a,"fog_color",RenderSettings.fogColor);float density=Value(a,"fog_density",RenderSettings.fogDensity,0,1),start=Value(a,"fog_start",RenderSettings.fogStartDistance,0,100000),end=Value(a,"fog_end",RenderSettings.fogEndDistance,0,100000);if(end<start)throw new ArgumentException("fog_end must be >= fog_start");
            RenderSettings.skybox=sky;RenderSettings.sun=sun;RenderSettings.ambientMode=ambientMode;
            // ambientLight and ambientSkyColor share storage: write only the requested representation.
            if(a["ambient_light"]!=null&&a["ambient_sky"]==null)RenderSettings.ambientLight=ambient;else if(a["ambient_sky"]!=null)RenderSettings.ambientSkyColor=skyColor;
            if(a["ambient_equator"]!=null)RenderSettings.ambientEquatorColor=equator;if(a["ambient_ground"]!=null)RenderSettings.ambientGroundColor=ground;
            RenderSettings.ambientIntensity=ambientIntensity;RenderSettings.reflectionIntensity=reflection;RenderSettings.fog=fog;RenderSettings.fogMode=fogMode;RenderSettings.fogColor=fogColor;RenderSettings.fogDensity=density;RenderSettings.fogStartDistance=start;RenderSettings.fogEndDistance=end;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());var after=Snapshot();return new JObject{["before"]=before,["after"]=after,["undoable"]=false,["note"]="Scene settings changed but not saved. No automatic bake or DynamicGI update. Restore with another confirmed configure request if needed."};
        }
    }
}
