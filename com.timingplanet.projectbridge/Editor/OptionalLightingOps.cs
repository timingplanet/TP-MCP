using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    // Independently implemented, optional public API adapter. No proprietary package code or hard reference.
    [InitializeOnLoad]
    internal static class OptionalLightingOps
    {
        const string Key = "TimingPlanet.ProjectBridge.BakeryJob.v1";
        static string DurableKey=>"TimingPlanet.ProjectBridge."+Application.dataPath+".bakery_receipt";
        const string VolumePackage = "red.sim.lightvolumes";
        const BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;
        const BindingFlags InstancePublic = BindingFlags.Public | BindingFlags.Instance;
        static readonly Dictionary<string,string> Types = new Dictionary<string,string>(StringComparer.Ordinal) {
            {"bakery_direct","BakeryDirectLight"}, {"bakery_point","BakeryPointLight"},
            {"bakery_sky","BakerySkyLight"}, {"bakery_mesh","BakeryLightMesh"},
            {"bakery_volume","BakeryVolume"}, {"bakery_group_selector","BakeryLightmapGroupSelector"},
            {"bakery_settings","ftLightmapsStorage"},
            {"volume_manager","VRCLightVolumes.LightVolumeManager"},
            {"light_volume","VRCLightVolumes.LightVolumeInstance"},
            {"point_light_volume","VRCLightVolumes.PointLightVolumeInstance"},
            {"volume_audiolink","VRCLightVolumes.LightVolumeAudioLink"}
        };
        static JObject job;
        static JObject volumeJob;
        const string VolumeKey="TimingPlanet.ProjectBridge.VolumeOutput.v1";
        static string VolumeDurableKey=>VolumeKey+"."+Application.dataPath;
        static bool VolumeQueued=>volumeJob?.Value<string>("state")=="queued";
        static bool VolumeDispatching=>volumeJob?.Value<string>("state")=="dispatching";
        static bool VolumeObserving=>volumeJob?.Value<string>("state")=="observing_outputs";
        static readonly HashSet<string> VolumeUnknownStates=new HashSet<string>(StringComparer.Ordinal){"awaiting_local_review","interrupted_unknown","output_unverified"};
        internal static bool VolumeNeedsReview=>VolumeUnknownStates.Contains(volumeJob?.Value<string>("state"));
        // Unknown receipts prevent replay but do not freeze unrelated scene editing.
        static bool VolumeBlocks=>VolumeQueued||VolumeDispatching||VolumeObserving;
        static JObject lastVolumeObservation;
        static double volumeStableSince,volumeNextPoll,volumeFirstReadyAt=-1;
        const double VolumeObservationTimeout=120,VolumeObservationCeiling=600;
        static void SaveVolume(){string data=volumeJob.ToString(Newtonsoft.Json.Formatting.None);SessionState.SetString(VolumeKey,data);EditorPrefs.SetString(VolumeDurableKey,data);}
        static void FinishVolume(string state,string note){volumeJob["state"]=state;volumeJob["note"]=note;volumeJob["state_utc"]=DateTime.UtcNow.ToString("o");SaveVolume();}
        static EventInfo finishEvent;
        static EventHandler finishHandler;
        const double DispatchTimeoutSeconds = 30;
        static double queuedAt;
        static double requestedAt;
        static volatile bool completionObserved;
        static bool sawRunning;
        static Action pendingDispatch;
        internal static bool NeedsPump => VolumeQueued||VolumeObserving||(Pending && job.Value<string>("state")!="dispatching");
        // Main-thread only, outside RPC dispatch. Take the closure before invocation so
        // reentrant editor callbacks cannot dispatch the same bake twice.
        internal static void Pump()
        {
            Tick();
            if(VolumeQueued){PumpVolume();return;}
            if(job.Value<string>("state")!="queued")return;
            var dispatch=pendingDispatch;pendingDispatch=null;
            if(dispatch==null){End("canceled_before_dispatch","Bakery queued dispatch was lost; no vendor render invoked.");return;}
            dispatch();
        }
        static OptionalLightingOps()
        {
            try { job = JObject.Parse(SessionState.GetString(Key,"{}")); if(job.Count==0)job=JObject.Parse(EditorPrefs.GetString(DurableKey,"{}")); } catch { job = new JObject(); }
            if (Pending) { job["state"]=job.Value<string>("state")=="queued"?"canceled_before_dispatch":"interrupted"; job["note"]="Domain changed; queued dispatch canceled, or active outcome unknown."; Save(); }
            try{volumeJob=JObject.Parse(SessionState.GetString(VolumeKey,"{}"));if(volumeJob.Count==0)volumeJob=JObject.Parse(EditorPrefs.GetString(VolumeDurableKey,"{}"));}
            catch{volumeJob=new JObject();}
            if(VolumeQueued)FinishVolume("canceled_before_dispatch","Reload canceled undispatched volume request; no replay.");
            else if(VolumeDispatching||VolumeObserving||volumeJob.Value<string>("state")=="awaiting_local_review")FinishVolume("interrupted_unknown","Editor reload or upgrade; inspect output assets and Console. Never replay an uncertain request.");
            EditorApplication.update += Tick;
            AssemblyReloadEvents.beforeAssemblyReload += Unsubscribe;
        }
        static readonly HashSet<string> BakeryPendingStates=new HashSet<string>(StringComparer.Ordinal){"queued","dispatching","awaiting_activity","running"};
        static bool Pending => BakeryPendingStates.Contains(job.Value<string>("state"));
        internal static bool NeedsReview => new[]{"interrupted","dispatch_outcome_unknown","idle_without_completion_event","no_activity_observed","busy_state_unknown"}.Contains(job.Value<string>("state"));
        internal static void ReviewUnknownLocally()
        {
            if(!NeedsReview||Busy()!=false||Lightmapping.isRunning||EnvironmentOps.NativeBakePending)throw new InvalidOperationException("Review requires a known idle Bakery and Unity");
            if(!EditorUtility.DisplayDialog("Review unknown Bakery outcome","Inspect Bakery progress, Console, scene and generated assets first. Only acknowledge if no bake is pending or running. This does not mark the bake successful.","Acknowledge inspected outcome","Keep blocked"))return;
            if(Busy()!=false||Lightmapping.isRunning||EnvironmentOps.NativeBakePending)throw new InvalidOperationException("Lighting became busy; review not recorded");
            job["reviewed_state"]=job.Value<string>("state");End("reviewed_unknown","Local operator acknowledged inspection; outcome remains unverified.");
        }
        static void Save() { string data=job.ToString(Newtonsoft.Json.Formatting.None);SessionState.SetString(Key,data);EditorPrefs.SetString(DurableKey,data); }
        static Type RendererType() => VrchatTools.FindType("ftRenderLightmap");
        static Type ComponentType(string key)
        {
            if(!Types.TryGetValue(key,out var name)) throw new ArgumentException("Unknown lighting component kind");
            var t=VrchatTools.FindType(name);
            return t!=null && typeof(Component).IsAssignableFrom(t) && !t.IsAbstract ? t : null;
        }
        static string Kind(Component c) => Types.FirstOrDefault(x=>x.Value==c.GetType().FullName).Key;
        static bool IsVolume(string key) => !key.StartsWith("bakery_",StringComparison.Ordinal);
        static object ReadStatic(Type type,string name)
        {
            if(type==null)return null;
            var f=type.GetField(name,StaticPublic);
            if(f!=null)return f.GetValue(null);
            var p=type.GetProperty(name,StaticPublic);
            return p!=null&&p.CanRead&&p.GetIndexParameters().Length==0?p.GetValue(null,null):null;
        }
        static MethodInfo Method(Type t,string name,params Type[] args) => t?.GetMethod(name,InstancePublic,null,args,null);
        static bool? Busy()
        {
            try { return ReadStatic(RendererType(),"bakeInProgress") is bool b ? (bool?)b : null; }
            catch { return null; }
        }
        internal static bool BlocksWrites() => VolumeBlocks || Pending || Busy()==true;
        static string PackageVersion(string id) => UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name==id)?.version;
        static bool AudioInstalled()=>PackageVersion("com.llealloo.audiolink")!=null;
        static bool VolumeInstalled()=>PackageVersion(VolumePackage)!=null;
        static JObject Capability()
        {
            var t=RendererType();var busy=Busy();
            return new JObject {
                ["bakery_detected"]=t!=null,
                ["bakery_version"]=t?.Assembly.GetName().Version?.ToString(),
                ["bakery_version_note"]="Assembly version only; vendor version may differ.",
                ["bakery_busy"]=busy.HasValue?(JToken)new JValue(busy.Value):JValue.CreateNull(),
                ["bakery_load_settings_api"]=Method(t,"LoadRenderSettings")!=null,
                ["bakery_full_bake_api"]=Method(t,"RenderButton",typeof(bool))!=null,
                ["bakery_probe_bake_api"]=Method(t,"RenderLightProbesButton",typeof(bool))!=null,
                ["bakery_reflection_bake_api"]=Method(t,"RenderReflectionProbesButton",typeof(bool))!=null,
                ["bakery_completion_api"]=t?.GetEvent("OnFinishedFullRender",StaticPublic)?.EventHandlerType==typeof(EventHandler),
                ["light_volumes_package"]=VolumePackage, ["light_volumes_version"]=PackageVersion(VolumePackage),
                ["audiolink_version"]=PackageVersion("com.llealloo.audiolink"),
                ["scene_readiness"]=SceneReadiness(),
                ["components"]=new JArray(Types.Select(x=>new JObject{["kind"]=x.Key,["type"]=x.Value,["available"]=ComponentType(x.Key)!=null&&(!IsVolume(x.Key)||VolumeInstalled())})),
                ["direct_atlas_enabled"]=VolumeMethod(false)!=null,["direct_shadow_enabled"]=VolumeMethod(true)!=null,["volume_output_job"]=VolumeStatus(),
                ["note"]="Optional authoring and Bakery dispatch. Progressive volume outputs were live-tested on Light Volumes 3.0.1. Direct atlas and shadow dispatch observes output automatically; uncertain outcomes may be acknowledged through the API. Runtime AudioLink remains unqualified."
            };
        }
        static JObject SceneReadiness()
        {
            var scene=SceneManager.GetActiveScene();
            var components=ComponentsIn(scene).ToArray();
            var managerCount=components.Count(c=>Kind(c)=="volume_manager");
            var volumes=components.Where(c=>Kind(c)=="light_volume"||Kind(c)=="point_light_volume").ToArray();
            int missingManagers=0, incompleteBakedVolumes=0;
            foreach(var volume in volumes)
            {
                var so=new SerializedObject(volume);
                var manager=so.FindProperty("LightVolumeManager")?.objectReferenceValue as Component;
                if(manager==null||manager.gameObject.scene!=scene)missingManagers++;
                if(Kind(volume)=="light_volume"&&so.FindProperty("Bake")?.boolValue==true&&
                    new[]{"Texture0","Texture1","Texture2"}.Any(field=>so.FindProperty(field)?.objectReferenceValue==null))
                    incompleteBakedVolumes++;
            }
            return new JObject {
                ["path"]=scene.path, ["dirty"]=scene.isDirty, ["normal_loaded_scene_count"]=ToolCatalog.EditorScenes().Count(),
                ["manager_count"]=managerCount, ["volume_count"]=volumes.Length, ["invalid_manager_references"]=missingManagers,
                ["bake_enabled_volumes_missing_textures"]=incompleteBakedVolumes
            };
        }
        // Exact field allowlist. Never expose arbitrary reflection or generated registries/atlas data.
        static string[] Fields(string kind)
        {
            switch(kind)
            {
                case "bakery_direct":case "bakery_point":case "bakery_sky":case "bakery_mesh":
                    return new[]{"color","intensity","indirectIntensity","samples","bitmask"};
                case "bakery_volume":return new[]{"voxelsPerUnit","adaptiveRes","denoise","enableBaking","resolutionX","resolutionY","resolutionZ","encoding","shadowmaskEncoding"};
                case "bakery_settings":return new[]{"renderSettingsBounces","renderSettingsGISamples","renderSettingsTexelsPerUnit","renderSettingsDenoise","renderSettingsFixSeams"};
                case "volume_manager":return new[]{"BakingMode","VolumeBitmask","ProbeBitmask","Denoise","AutoUpdateVolumes","AutoUpdateTextures","ForceSceneLighting","AdditiveMaxOverdraw"};
                case "light_volume":return new[]{"Color","Intensity","IsDynamic","IsAdditive","SmoothBlending","Bake","AdaptiveResolution","VoxelsPerUnit"};
                case "point_light_volume":return new[]{"Color","Intensity","IsDynamic","LightType","ShadingStrength","Shadows","RebakeShadows"};
                case "volume_audiolink":return new[]{"AudioBand","ColorMode","Delay","SmoothingEnabled","Smoothing","Invert","MinimumAdd","MaximumAdd","MinimumMultiply","MaximumMultiply","Color","NormalizeColors","SetBaseColor","MaterialsIntensity"};
                default:return Array.Empty<string>();
            }
        }
        static bool Supported(SerializedProperty p) => p!=null&&!p.isArray&&(p.propertyType==SerializedPropertyType.Boolean||p.propertyType==SerializedPropertyType.Integer||p.propertyType==SerializedPropertyType.Float||p.propertyType==SerializedPropertyType.Color||p.propertyType==SerializedPropertyType.Enum);
        static JToken Value(SerializedProperty p)
        {
            switch(p.propertyType)
            {
                case SerializedPropertyType.Boolean:return new JValue(p.boolValue);
                case SerializedPropertyType.Enum:return new JValue(p.enumValueIndex);
                case SerializedPropertyType.Integer:return new JValue(p.intValue);
                case SerializedPropertyType.Float:return new JValue(p.floatValue);
                case SerializedPropertyType.Color:return EditorOps.ColorJson(p.colorValue);
                default:throw new ArgumentException("Unsupported serialized value");
            }
        }
        internal static int EnumIndex(JToken value, int count)
        {
            if(value.Type!=JTokenType.Integer)throw new ArgumentException("Enum selection requires an integer index");
            long index=value.Value<long>();
            if(index<0||index>=count)throw new ArgumentException("Enum index is outside the installed package's available options");
            return (int)index;
        }
        static void Assign(SerializedProperty p,JToken value)
        {
            if(p.propertyType==SerializedPropertyType.Enum)
            { p.enumValueIndex=EnumIndex(value,p.enumNames.Length);return; }
            if(p.propertyType==SerializedPropertyType.Boolean)
            { if(value.Type!=JTokenType.Boolean)throw new ArgumentException(p.name+" requires boolean");p.boolValue=value.Value<bool>();return; }
            if(p.propertyType==SerializedPropertyType.Color)
            {
                var c=EditorOps.ColorValue(value);
                if(new[]{c.r,c.g,c.b,c.a}.Any(n=>n<0||n>1))throw new ArgumentException("Use RGB/RGBA channels in 0..1");
                p.colorValue=c;return;
            }
            float nValue=EditorOps.Number(value);float max=65536,min=0;
            switch(p.name)
            {
                case "BakingMode": max=1;break; // only Progressive or Bakery, not custom lightmappers
                case "LightType": max=2;break;
                case "SmoothBlending":case "ShadingStrength":case "Smoothing":max=1;break;
                case "Delay":max=127;break;
                case "AdditiveMaxOverdraw":max=32;break;
                case "voxelsPerUnit":case "VoxelsPerUnit":min=0.1f;max=32;break;
                case "resolutionX":case "resolutionY":case "resolutionZ":min=1;max=256;break;
                case "samples":case "renderSettingsGISamples":min=1;max=4096;break;
                case "renderSettingsBounces":max=16;break;
                case "renderSettingsTexelsPerUnit":min=0.1f;max=256;break;
                case "bitmask":case "VolumeBitmask":case "ProbeBitmask":max=2147483520f;break;
                case "MinimumAdd":case "MaximumAdd":min=-100;max=100;break;
                case "MinimumMultiply":case "MaximumMultiply":case "MaterialsIntensity":max=100;break;
            }
            if(nValue<min||nValue>max)throw new ArgumentException(p.name+" outside TP-MCP supported range");
            if(p.propertyType==SerializedPropertyType.Integer)
            {
                if(value.Type!=JTokenType.Integer)throw new ArgumentException(p.name+" requires an integer");
                long integer=value.Value<long>();
                if(integer<min||integer>max||integer>int.MaxValue||integer<int.MinValue)throw new ArgumentException(p.name+" outside integer range");
                p.intValue=(int)integer;
            }
            else if(p.propertyType==SerializedPropertyType.Float)p.floatValue=nValue;
            else throw new ArgumentException("Unsupported serialized setting");
        }
        internal static int ResolveObjectComponent(GameObject go,string kind)
        {
            var matches=go.GetComponents<Component>().Where(c=>c!=null&&Kind(c)!=null&&(kind==null||Kind(c)==kind)).Take(2).ToArray();
            if(matches.Length!=1)throw new ArgumentException("Require exactly one matching optional lighting component; specify kind or inspect components and use its ID");
            return matches[0].GetInstanceID();
        }
        static Component Resolve(JObject a)
        {
            var c=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id"));
            if(Kind(c)==null)throw new ArgumentException("Select a listed lighting component ID");
            if(c.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Select a component in the active scene");
            return c;
        }
        static JObject Inspect(Component c)
        {
            var kind=Kind(c);var so=new SerializedObject(c);var values=new JObject();var missing=new JArray();var enums=new JObject();
            foreach(var key in Fields(kind)){var p=so.FindProperty(key);if(!Supported(p)){missing.Add(key);continue;}values[key]=Value(p);if(p.propertyType==SerializedPropertyType.Enum)enums[key]=new JArray(p.enumNames);}
            var bounds=c.transform.lossyScale;
            var result=new JObject{["kind"]=kind,["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["type"]=c.GetType().FullName,["hierarchy_path"]=ToolCatalog.HierarchyPath(c.gameObject),["settings"]=values,["unsupported_fields"]=missing,["enum_options"]=enums,["world_scale"]=ToolCatalog.V(bounds),["note"]="Serialized authoring values only; effective lighting, runtime lighting and audio response require verification."};
            if(kind=="light_volume"||kind=="point_light_volume")
            {
                var manager=so.FindProperty("LightVolumeManager");if(manager!=null&&manager.propertyType==SerializedPropertyType.ObjectReference)result["manager_id"]=manager.objectReferenceValue==null?0:manager.objectReferenceValue.GetInstanceID();
            }
            if(kind=="volume_audiolink")
            {
                foreach(var key in new[]{"AudioLink","TargetLightVolumes","TargetPointLightVolumes"})
                {
                    var p=so.FindProperty(key);if(p==null)continue;
                    if(p.propertyType==SerializedPropertyType.ObjectReference)result[key]=p.objectReferenceValue==null?0:p.objectReferenceValue.GetInstanceID();
                    else if(p.isArray){var ids=new JArray();for(int i=0;i<Math.Min(p.arraySize,128);i++){var element=p.GetArrayElementAtIndex(i);if(element.propertyType==SerializedPropertyType.ObjectReference)ids.Add(element.objectReferenceValue==null?0:element.objectReferenceValue.GetInstanceID());}result[key]=ids;}
                }
            }
            if(UdonIntegration.IsProxy(c))result["backing_udon_id"]=UdonIntegration.Backing(c)?.GetInstanceID() ?? 0;
            var textureFields = kind=="volume_manager" ? new[]{"LightVolumeAtlasBase","LightVolumeAtlas"}
                : kind=="light_volume" ? new[]{"Texture0","Texture1","Texture2"}
                : kind=="point_light_volume" ? new[]{"ShadowMapTexture"}
                : kind=="bakery_volume" ? new[]{"bakedTexture0","bakedTexture1","bakedTexture2","bakedTexture3","bakedMask"}
                : Array.Empty<string>();
            if(textureFields.Length>0)
            {
                var textures=new JObject();
                foreach(var field in textureFields)
                {
                    var property=so.FindProperty(field);
                    if(property==null||property.propertyType!=SerializedPropertyType.ObjectReference)continue;
                    var texture=property.objectReferenceValue as Texture;
                    textures[field]=texture==null ? JValue.CreateNull() : (JToken)new JObject {
                        ["asset_path"]=AssetDatabase.GetAssetPath(texture), ["width"]=texture.width, ["height"]=texture.height,
                        ["depth"]=texture is Texture3D volume ? (JToken)new JValue(volume.depth) : JValue.CreateNull(),
                        ["graphics_format"]=texture.graphicsFormat.ToString(),
                        ["estimated_editor_memory_bytes"]=UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture)
                    };
                }
                result["generated_textures"]=textures;
            }
            return result;
        }
        static IEnumerable<Component> ComponentsIn(Scene scene)
        {
            if(!scene.IsValid()||!scene.isLoaded)yield break;
            foreach(var root in scene.GetRootGameObjects())
                foreach(var c in root.GetComponentsInChildren<Component>(true))if(c!=null&&Kind(c)!=null)yield return c;
        }
        static void CheckEdit(JObject a,bool requireClean)
        {
            ToolCatalog.Write();
            if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");
            var scene=SceneManager.GetActiveScene();
            if(!scene.IsValid()||!scene.isLoaded||EditorSceneManager.IsPreviewScene(scene)||ToolCatalog.IsNdmfPreviewScene(scene)||PrefabStageUtility.GetCurrentPrefabStage()!=null||string.IsNullOrEmpty(scene.path)||a.Value<string>("expected_scene")!=scene.path)
                throw new InvalidOperationException("Require a normal saved active scene and exact expected_scene; no prefab stage");
            if(requireClean&&scene.isDirty)throw new InvalidOperationException("Save the scene explicitly before baking");
            if(Lightmapping.isRunning||EnvironmentOps.NativeBakePending||BlocksWrites())throw new InvalidOperationException("A lighting operation is pending or running");
        }
        static void RequireVolume(string kind)
        {
            if(!IsVolume(kind))return;
            if(!VolumeInstalled())throw new InvalidOperationException("VRC Light Volumes package is not registered");
            if(kind=="volume_audiolink"&&!AudioInstalled())throw new InvalidOperationException("Install AudioLink separately first");
        }
        static Component[] Managers()
        {
            return ToolCatalog.EditorScenes().SelectMany(ComponentsIn).Where(c=>Kind(c)=="volume_manager").ToArray();
        }
        static void ApplyLightingChange(Component c, SerializedObject so, string label)
        {
            if(UdonIntegration.IsProxy(c))
            {
                var backing=UdonIntegration.Backing(c);
                if(backing==null)throw new InvalidOperationException("Lighting proxy has no backing UdonBehaviour");
                Undo.RecordObjects(new UnityEngine.Object[]{c,backing},label);
                so.ApplyModifiedProperties();
                UdonIntegration.SyncProxy(c,backing);
            }
            else
            {
                Undo.RecordObject(c,label);
                so.ApplyModifiedProperties();
                EditorOps.Dirty(c);
            }
        }
        static void ValidateAddTarget(GameObject go,Type t)
        {
            if(go.scene!=SceneManager.GetActiveScene()||PrefabUtility.IsPartOfPrefabInstance(go))throw new ArgumentException("Use a non-prefab GameObject in the active scene");
            if(go.GetComponent(t)!=null)throw new ArgumentException("Component already exists; inspect and configure it");
        }
        static JObject RequestedSettings(JObject a,GameObject go,string kind)
        {
            var values=new JObject();
            if(a.Value<bool?>("copy_unity_light")==true)
            {
                if(kind!="bakery_point"&&kind!="bakery_direct")throw new ArgumentException("copy_unity_light supports bakery_point and bakery_direct");
                var light=go.GetComponent<Light>();
                if(light==null||(kind=="bakery_point"&&light.type!=LightType.Point)||(kind=="bakery_direct"&&light.type!=LightType.Directional))
                    throw new ArgumentException("Select a matching Unity Point or Directional light: "+ToolCatalog.HierarchyPath(go));
                values["color"]=EditorOps.ColorJson(light.color);values["intensity"]=light.intensity;
            }
            if(a["settings"]!=null)
            {
                if(!(a["settings"] is JObject requested)||requested.Count==0||requested.Count>24)throw new ArgumentException("Provide 1–24 settings from lighting_inspect");
                foreach(var pair in requested.Properties())values[pair.Name]=pair.Value.DeepClone();
            }
            return values;
        }
        static SerializedObject StageSettings(Component c,JObject values)
        {
            if(values.Count<1||values.Count>24)throw new ArgumentException("Provide 1–24 settings from lighting_inspect");
            var allowed=Fields(Kind(c));var so=new SerializedObject(c);
            foreach(var pair in values.Properties())
            {
                if(!allowed.Contains(pair.Name))throw new ArgumentException("Unsupported setting: "+pair.Name);
                var p=so.FindProperty(pair.Name);if(!Supported(p))throw new ArgumentException("Setting unavailable in installed package: "+pair.Name);
                if(pair.Name=="BakingMode"&&pair.Value.Type==JTokenType.Integer&&pair.Value.Value<int>()==1&&RendererType()==null)throw new InvalidOperationException("Bakery is not detected");
                Assign(p,pair.Value);
            }
            return so;
        }
        static Component AddComponentWithSettings(GameObject go,Type t,string kind,JObject values)
        {
            var c=UdonIntegration.IsProxyType(t)?UdonIntegration.AddProxy(go,t):Undo.AddComponent(go,t);if(c==null)throw new InvalidOperationException("Package component creation failed");
            if(kind=="light_volume"||kind=="point_light_volume")
            {
                var manager=Managers().Single();var so=new SerializedObject(c);var p=so.FindProperty("LightVolumeManager");
                if(p==null||p.propertyType!=SerializedPropertyType.ObjectReference)throw new InvalidOperationException("Installed volume manager reference API unavailable");
                p.objectReferenceValue=manager;if(p.objectReferenceValue!=manager)throw new InvalidOperationException("Manager reference is not assignable");ApplyLightingChange(c,so,"Assign Light Volume Manager");
            }
            if(values.Count>0)ApplyLightingChange(c,StageSettings(c,values),"Configure new optional light");
            EditorOps.Dirty(c);return c;
        }
        static JObject Add(JObject a)
        {
            CheckEdit(a,false);string kind=ToolCatalog.Required(a,"kind");var t=ComponentType(kind);
            if(t==null)throw new InvalidOperationException("Optional component API unavailable");
            if(kind=="bakery_settings")throw new ArgumentException("Use an existing Bakery-owned render settings storage; creation is not supported");
            RequireVolume(kind);var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id"));ValidateAddTarget(go,t);
            if(IsVolume(kind))
            {
                var managers=Managers();
                if(kind=="volume_manager"&&managers.Length!=0)throw new InvalidOperationException("A Light Volume Manager already exists");
                if(kind!="volume_manager"&&(managers.Length!=1||managers[0].gameObject.scene!=go.scene))throw new InvalidOperationException("Require exactly one Light Volume Manager in the active scene first");
            }
            var values=RequestedSettings(a,go,kind);
            return EditorOps.Atomic("TP-MCP add optional lighting component",()=>Inspect(AddComponentWithSettings(go,t,kind,values)));
        }
        static JObject AddMany(JObject a)
        {
            CheckEdit(a,false);string kind=ToolCatalog.Required(a,"kind");
            if(kind!="bakery_point"&&kind!="bakery_direct"&&kind!="bakery_sky"&&kind!="bakery_mesh")throw new ArgumentException("lighting_add_many supports Bakery light components only");
            var t=ComponentType(kind);if(t==null)throw new InvalidOperationException("Optional component API unavailable");
            if(a["id"]!=null||!(a["target_ids"] is JArray targets)||targets.Count<1||targets.Count>128||targets.Any(x=>x.Type!=JTokenType.Integer))
                throw new ArgumentException("Provide 1–128 unique target_ids (GameObject IDs), not id");
            var ids=targets.Values<int>().ToArray();if(ids.Distinct().Count()!=ids.Length)throw new ArgumentException("Duplicate target IDs");
            var objects=ids.Select(ToolCatalog.FindObject).ToArray();
            var requested=new JObject[objects.Length];
            for(int i=0;i<objects.Length;i++){ValidateAddTarget(objects[i],t);requested[i]=RequestedSettings(a,objects[i],kind);}
            return EditorOps.Atomic("TP-MCP add Bakery lights",()=>{
                var rows=new JArray();
                for(int i=0;i<objects.Length;i++)
                {
                    var c=AddComponentWithSettings(objects[i],t,kind,requested[i]);
                    rows.Add(new JObject{["id"]=c.GetInstanceID(),["object_id"]=objects[i].GetInstanceID()});
                }
                return new JObject{["created"]=rows.Count,["kind"]=kind,["results"]=rows,["note"]="Copied numeric color/intensity only when requested; Unity lights remain unchanged. Verify Bakery brightness and range before baking."};
            });
        }
        static JObject Configure(JObject a)
        {
            CheckEdit(a,false);var c=Resolve(a);string kind=Kind(c);RequireVolume(kind);
            if(PrefabUtility.IsPartOfPrefabInstance(c))throw new ArgumentException("Use a non-prefab scene component for experimental lighting edits");
            if(!(a["settings"] is JObject values))throw new ArgumentException("Provide settings from lighting_inspect");
            var so=StageSettings(c,values);
            return EditorOps.Atomic("TP-MCP configure optional lighting",()=>{ApplyLightingChange(c,so,"Configure optional lighting");return Inspect(c);});
        }
        static JObject BindAudio(JObject a)
        {
            CheckEdit(a,false);var c=Resolve(a);if(Kind(c)!="volume_audiolink")throw new ArgumentException("Select a LightVolumeAudioLink component");
            RequireVolume("volume_audiolink");
            if(PrefabUtility.IsPartOfPrefabInstance(c))throw new ArgumentException("Use a non-prefab scene component");
            var audio=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"audio_source_id"));
            if(audio.GetType().FullName!="AudioLink.AudioLink"||audio.gameObject.scene!=c.gameObject.scene)throw new ArgumentException("Select the installed AudioLink component in the active scene");
            if(!(a["target_ids"] is JArray targets)||targets.Count<1||targets.Count>128||targets.Any(x=>x.Type!=JTokenType.Integer))throw new ArgumentException("Provide 1–128 light volume component IDs");
            var ids=targets.Select(x=>x.Value<int>()).ToArray();if(ids.Distinct().Count()!=ids.Length)throw new ArgumentException("Duplicate target IDs");
            var components=ids.Select(ToolCatalog.FindComponent).ToArray();
            if(components.Any(x=>x.gameObject.scene!=c.gameObject.scene||!(new[]{"light_volume","point_light_volume"}).Contains(Kind(x))))throw new ArgumentException("Targets must be listed volumes in the active scene");
            var so=new SerializedObject(c);var source=so.FindProperty("AudioLink");var regular=so.FindProperty("TargetLightVolumes");var point=so.FindProperty("TargetPointLightVolumes");
            if(source==null||source.propertyType!=SerializedPropertyType.ObjectReference||regular==null||!regular.isArray||point==null||!point.isArray)throw new InvalidOperationException("Installed Light Volumes AudioLink API incompatible");
            source.objectReferenceValue=audio;
            if(source.objectReferenceValue!=audio)throw new ArgumentException("AudioLink reference not assignable");
            Action<SerializedProperty,Component[]> assign=(p,rows)=>{p.arraySize=rows.Length;for(int i=0;i<rows.Length;i++){var e=p.GetArrayElementAtIndex(i);if(e.propertyType!=SerializedPropertyType.ObjectReference)throw new InvalidOperationException("Target array incompatible");e.objectReferenceValue=rows[i];if(e.objectReferenceValue!=rows[i])throw new ArgumentException("Target not assignable");}};
            assign(regular,components.Where(x=>Kind(x)=="light_volume").ToArray());assign(point,components.Where(x=>Kind(x)=="point_light_volume").ToArray());
            return EditorOps.Atomic("TP-MCP bind volume AudioLink",()=>{ApplyLightingChange(c,so,"Bind AudioLink");return Inspect(c);});
        }
        static void Unsubscribe()
        {
            try{if(finishEvent!=null&&finishHandler!=null)finishEvent.RemoveEventHandler(null,finishHandler);}catch{}
            finishEvent=null;finishHandler=null;
        }
        static void End(string state,string note)
        {
            pendingDispatch=null;job["state"]=state;job["note"]=note;job["finished_utc"]=DateTime.UtcNow.ToString("o");Save();Unsubscribe();
        }
        // Pure decision function: a missing busy observation or idle startup is not a successful bake.
        internal static string ObserveBakery(string state,bool? busy,bool sawRunning,bool completion,double elapsed)
        {
            if(state=="queued")return elapsed>=DispatchTimeoutSeconds?"canceled_before_dispatch":state;
            if(state=="dispatching")return state;
            if(state!="running"&&state!="awaiting_activity")return state;
            if(busy==true)return "running";
            if(busy==false&&completion)return "completion_event_observed";
            if(busy==false&&sawRunning)return "idle_without_completion_event";
            if(elapsed>120)return busy==null?"busy_state_unknown":"no_activity_observed";
            return state;
        }
        static void Tick()
        {
            ObserveVolume();
            if(!Pending)return;
            var previous=job.Value<string>("state");
            var busy=Busy();double elapsed=EditorApplication.timeSinceStartup-(previous=="queued"?queuedAt:requestedAt);
            var next=ObserveBakery(previous,busy,sawRunning,completionObserved,elapsed);
            if(next=="running"){sawRunning=true;if(previous!=next){job["state"]=next;Save();}return;}
            if(next==previous)return;
            if(next=="canceled_before_dispatch")End(next,"Bakery dispatch expired before invocation; no vendor render invoked. Check project.health editor_wake and local editor dialogs before retrying.");
            else if(next=="completion_event_observed")End(next,"Inspect generated assets and console; completion event is not proof of success.");
            else End(next,"Bakery outcome is uncertain; inspect outputs and console before the next bake. No automatic replay.");
        }
        static JObject Status()
        {
            Tick();var busy=Busy();
            return new JObject{["backend"]="bakery",["job"]=job.DeepClone(),["busy"]=busy.HasValue?(JToken)new JValue(busy.Value):JValue.CreateNull(),["unity_busy"]=Lightmapping.isRunning,["local_review_required"]=false,["acknowledgement_required"]=NeedsReview,["expected_job_id_required"]=job.Value<string>("state")!=null,["scene_token"]=BridgeServer.SceneToken,["note"]="No automatic cancellation or success inference. Completion is observation only. Bakery may reopen the scene; wait for terminal status and resolve paths before further edits."};
        }
        static JObject Start(JObject a)
        {
            CheckEdit(a,true);
            if(NeedsReview)throw new InvalidOperationException("Inspect bakery_status; acknowledge the uncertain job through bakery_status with acknowledge=true, confirm=true and expected_job_id before the next Bakery bake.");
            var scene=SceneManager.GetActiveScene();
            // Both backends operate on loaded scenes. Do not close, ignore or mutate other scenes.
            var scenes=ToolCatalog.EditorScenes();
            if(scenes.Length!=1||scenes[0]!=scene)throw new InvalidOperationException("Bakery dispatch requires exactly one loaded scene (no additive/package previews)");
            if(Busy()!=false)throw new InvalidOperationException("Bakery idle state cannot be verified");
            if(a.Value<bool?>("allow_lighting_changes")!=true||a.Value<bool?>("allow_existing_lighting")!=true)
                throw new ArgumentException("Bakery may overwrite scene/project assets; back up first and explicitly acknowledge both lighting flags");
            if(job.Value<string>("state")!=null&&a.Value<string>("expected_job_id")!=job.Value<string>("job_id"))
                throw new ArgumentException("Inspect bakery_status and acknowledge the previous job ID before starting another");
            var t=RendererType();var load=Method(t,"LoadRenderSettings");string mode=a.Value<string>("bake_mode")??"lightmaps";
            string method=mode=="lightmaps"?"RenderButton":mode=="light_probes"?"RenderLightProbesButton":mode=="reflection_probes"?"RenderReflectionProbesButton":throw new ArgumentException("Unsupported Bakery bake mode");
            var render=Method(t,method,typeof(bool));if(load==null||render==null||load.ReturnType!=typeof(void)||render.ReturnType!=typeof(void))throw new InvalidOperationException("Documented Bakery API signature unavailable");
            string eventName=mode=="lightmaps"?"OnFinishedFullRender":mode=="light_probes"?"OnFinishedProbes":"OnFinishedReflectionProbes";
            var evt=t.GetEvent(eventName,StaticPublic);
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["scene"]=scene.path,["scene_handle"]=scene.handle,["mode"]=mode,["state"]="queued",["requested_utc"]=DateTime.UtcNow.ToString("o")};
            BridgeServer.InvalidateSceneToken();job["scene_token_at_acceptance"]=BridgeServer.SceneToken;
            string id=job.Value<string>("job_id");completionObserved=false;sawRunning=false;queuedAt=EditorApplication.timeSinceStartup;Save();
            // Return acceptance before invoking a potentially slow vendor API. The
            // shared deferred pump is also reached by the event-driven editor wake.
            pendingDispatch=()=>Dispatch(id,t,load,render,evt);
            job["dispatch_route"]="deferred_pump";Save();
            EditorWake.RequestDeferred();
            return Status();
        }
        static void Dispatch(string id,Type t,MethodInfo load,MethodInfo render,EventInfo evt)
        {
            if(job.Value<string>("job_id")!=id||job.Value<string>("state")!="queued")return;
            if(EditorApplication.timeSinceStartup-queuedAt>=DispatchTimeoutSeconds)
            {End("canceled_before_dispatch","Bakery dispatch expired before invocation; no vendor render invoked.");return;}
            var scene=SceneManager.GetActiveScene();var scenes=ToolCatalog.EditorScenes();
            if(!BridgeServer.AllowWrites||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending||
                !scene.IsValid()||!scene.isLoaded||scene.isDirty||scene.path!=job.Value<string>("scene")||scene.handle!=job.Value<int>("scene_handle")||
                EditorSceneManager.IsPreviewScene(scene)||ToolCatalog.IsNdmfPreviewScene(scene)||PrefabStageUtility.GetCurrentPrefabStage()!=null||
                scenes.Length!=1||scenes[0]!=scene||Lightmapping.isRunning||EnvironmentOps.NativeBakePending||Busy()!=false)
            {End("canceled_before_dispatch","Scene, permissions or editor/bake state changed before dispatch; no vendor render invoked.");return;}
            requestedAt=EditorApplication.timeSinceStartup;job["state"]="dispatching";job["dispatch_started_utc"]=DateTime.UtcNow.ToString("o");job["queue_wait_ms"]=Math.Round((requestedAt-queuedAt)*1000,1);Save();
            try
            {
                var instance=ReadStatic(t,"instance");
                if(instance!=null&&!t.IsInstanceOfType(instance))throw new InvalidOperationException("Unexpected Bakery instance type");
                if(evt!=null&&evt.EventHandlerType==typeof(EventHandler)){finishEvent=evt;finishHandler=(sender,args)=>{completionObserved=true;};evt.AddEventHandler(null,finishHandler);}
                if(instance==null)instance=typeof(ScriptableObject).IsAssignableFrom(t)?ScriptableObject.CreateInstance(t):Activator.CreateInstance(t);
                load.Invoke(instance,null);job["vendor_invocation_utc"]=DateTime.UtcNow.ToString("o");Save();render.Invoke(instance,new object[]{false});
                job["vendor_returned_utc"]=DateTime.UtcNow.ToString("o");job["state"]="awaiting_activity";Save();Tick();
            }
            catch(Exception e){End("dispatch_outcome_unknown","Bakery API threw; partial effects may remain: "+e.GetBaseException().Message);}
        }
        // Exact public editor API; no arbitrary caller-controlled reflection.
        // Restrict direct output mutations to the version targeted for native QA.
        internal static MethodInfo VolumeMethod(bool shadows)
        {
            if(PackageVersion(VolumePackage)!="3.0.1")return null;
            try
            {
                var managerType=ComponentType("volume_manager");
                var context=managerType?.GetProperty("Editor",InstancePublic)?.PropertyType;
                var assembly=AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(x=>x.GetName().Name=="red.sim.LightVolumesEditor");
                if(assembly==null||managerType==null)return null;
                string name=shadows?"BakeShadowMaps":"GenerateAtlas";
                var methods=assembly.GetExportedTypes().Where(t=>t.Namespace!=null&&t.Namespace.StartsWith("VRCLightVolumes",StringComparison.Ordinal))
                    .SelectMany(t=>t.GetMethods(StaticPublic|BindingFlags.DeclaredOnly))
                    .Where(m=>m.Name==name&&!m.IsGenericMethod&&m.ReturnType==typeof(void)&&m.GetParameters().Length==1).ToArray();
                var facade=context!=null&&context.FullName!=null&&context.FullName.StartsWith("VRCLightVolumes.",StringComparison.Ordinal)&&context.Name=="LightVolumeManagerEditorContext"
                    ?methods.Where(m=>m.GetParameters()[0].ParameterType==context).ToArray():Array.Empty<MethodInfo>();
                if(facade.Length==1)return facade[0];
                if(facade.Length!=0)return null;
                var legacy=methods.Where(m=>m.GetParameters()[0].ParameterType==managerType).ToArray();
                return legacy.Length==1?legacy[0]:null;
            }
            catch{return null;}
        }
        static Component[] VolumeRegistry(Component manager,bool shadows)
        {
            using(var so=new SerializedObject(manager))
            {
                var p=so.FindProperty(shadows?"PointLightVolumeInstances":"LightVolumeInstances");
                if(p==null||!p.isArray||p.arraySize>128)throw new InvalidOperationException("Unsupported or oversized Light Volumes registry; use Inspector");
                var rows=new List<Component>();
                for(int i=0;i<p.arraySize;i++)
                {
                    var element=p.GetArrayElementAtIndex(i);
                    if(element.propertyType!=SerializedPropertyType.ObjectReference)throw new InvalidOperationException("Unsupported registry layout");
                    if(element.objectReferenceValue==null){if(element.objectReferenceInstanceIDValue!=0)throw new InvalidOperationException("Unresolved registry reference");continue;}
                    var c=element.objectReferenceValue as Component;
                    if(c==null||Kind(c)!=(shadows?"point_light_volume":"light_volume")||c.gameObject.scene!=manager.gameObject.scene||rows.Contains(c))
                        throw new InvalidOperationException("Invalid or duplicate registered volume");
                    using(var v=new SerializedObject(c))
                        if(v.FindProperty("LightVolumeManager")?.objectReferenceValue!=manager)throw new InvalidOperationException("Registered volume points to another manager");
                    rows.Add(c);
                }
                return rows.ToArray();
            }
        }
        static bool VolumeBool(SerializedObject so,string field)
        {
            var p=so.FindProperty(field);
            if(p==null||p.propertyType!=SerializedPropertyType.Boolean)throw new InvalidOperationException("Unsupported Light Volumes field: "+field);
            return p.boolValue;
        }
        static Component[] VolumeTargets(Component manager,bool shadows)
        {
            var selected=new List<Component>();
            foreach(var c in VolumeRegistry(manager,shadows))
            {
                using(var so=new SerializedObject(c))
                {
                    if(shadows)
                    {
                        if(VolumeBool(so,"Shadows")&&VolumeBool(so,"RebakeShadows"))selected.Add(c);
                    }
                    else
                    {
                        var reserve=so.FindProperty("ReserveUVSpace");
                        bool reserved=reserve!=null&&reserve.propertyType==SerializedPropertyType.Boolean&&reserve.boolValue&&!VolumeBool(so,"Bake");
                        if(!reserved&&new[]{"Texture0","Texture1","Texture2"}.Any(n=>!(so.FindProperty(n)?.objectReferenceValue is Texture3D t)||!EditorUtility.IsPersistent(t)))
                            throw new InvalidOperationException("Registered regular volume lacks persistent baked source textures: "+ToolCatalog.HierarchyPath(c.gameObject));
                        selected.Add(c);
                    }
                }
            }
            if(selected.Count==0)throw new InvalidOperationException(shadows?"No registered lights with Shadows and RebakeShadows enabled":"No registered regular volumes");
            return selected.ToArray();
        }
        static Component VolumeManager(int id)
        {
            var scene=SceneManager.GetActiveScene();var scenes=ToolCatalog.EditorScenes();var managers=Managers();
            if(!scene.IsValid()||!scene.isLoaded||scene.isDirty||string.IsNullOrEmpty(scene.path)||scenes.Length!=1||scenes[0]!=scene||
                EditorSceneManager.IsPreviewScene(scene)||ToolCatalog.IsNdmfPreviewScene(scene)||PrefabStageUtility.GetCurrentPrefabStage()!=null||
                managers.Length!=1||managers[0].GetInstanceID()!=id||!managers[0].gameObject.activeInHierarchy)
                throw new InvalidOperationException("Require exactly one active manager in one saved clean normal scene; no additive or prefab stage");
            return managers[0];
        }
        static JToken VolumeTexture(Component c,string field)
        {
            using(var so=new SerializedObject(c))
            {
                var p=so.FindProperty(field);
                if(p==null||p.propertyType!=SerializedPropertyType.ObjectReference||!(p.objectReferenceValue is Texture t))return JValue.CreateNull();
                string path=AssetDatabase.GetAssetPath(t);bool persistent=EditorUtility.IsPersistent(t)&&!string.IsNullOrEmpty(path);
                string guid=null;long local=0;
                bool identity=persistent&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(t,out guid,out local);
                return new JObject{["path"]=path,["persistent"]=persistent,["width"]=t.width,["height"]=t.height,
                    ["depth"]=t is Texture3D tex?(JToken)new JValue(tex.depth):JValue.CreateNull(),
                    ["guid"]=identity?guid:null,["local_file_id_exact"]=identity?local.ToString(System.Globalization.CultureInfo.InvariantCulture):null,
                    ["asset_dependency_hash"]=persistent?AssetDatabase.GetAssetDependencyHash(path).ToString():null,
                    ["identity_observed"]=identity,["dirty"]=EditorUtility.IsDirty(t)};
            }
        }
        static JObject VolumeOutputs(Component manager,bool shadows,Component[] targets)
        {
            var rows=new JObject();
            if(shadows)
            {
                foreach(var c in targets)rows[c.GetInstanceID().ToString()]=VolumeTexture(c,"ShadowMapTexture");
                return new JObject{["target_textures"]=rows,["shadow_collection"]=VolumeTexture(manager,"ShadowTextures"),["scene_dirty"]=manager.gameObject.scene.isDirty};
            }
            return new JObject{["atlas_base"]=VolumeTexture(manager,"LightVolumeAtlasBase"),["atlas"]=VolumeTexture(manager,"LightVolumeAtlas"),["scene_dirty"]=manager.gameObject.scene.isDirty};
        }
        static JObject VolumeStatus()
        {
            ObserveVolume();
            var view=(JObject)(volumeJob??new JObject()).DeepClone();
            if((VolumeNeedsReview||VolumeObserving)&&view.Value<string>("scene")==SceneManager.GetActiveScene().path&&view.Value<string>("domain")==BridgeServer.Domain)
            {
                try
                {
                    var manager=ToolCatalog.FindComponent(view.Value<int>("manager_id"));
                    var targets=((JArray)view["target_ids"]).Values<int>().Select(ToolCatalog.FindComponent).ToArray();
                    var after=VolumeOutputs(manager,view.Value<bool>("shadows"),targets);
                    view["outputs_observed"]=after;
                    view["output_snapshot_changed"]=!JToken.DeepEquals(view["outputs_before"],after);
                }
                catch(Exception e){view["output_inspection_error"]=e.GetBaseException().Message;}
            }
            view["local_review_required"]=false;
            view["acknowledgement_required"]=VolumeNeedsReview;
            view["write_lock"]=VolumeBlocks;
            return view;
        }
        static bool PersistentOutput(JToken value)
        {
            return value is JObject row&&row.Value<bool?>("persistent")==true&&row.Value<bool?>("identity_observed")==true&&
                row.Value<int?>("width")>0&&row.Value<int?>("height")>0&&!string.IsNullOrEmpty(row.Value<string>("path"));
        }
        internal static bool VolumeOutputsReady(JObject snapshot,bool shadows,int count)
        {
            if(snapshot==null||count<1)return false;
            if(!shadows)return PersistentOutput(snapshot["atlas_base"])&&PersistentOutput(snapshot["atlas"]);
            var rows=snapshot["target_textures"] as JObject;
            return rows!=null&&rows.Count==count&&rows.Properties().All(p=>PersistentOutput(p.Value));
        }
        static JObject VolumeEvidence(JObject snapshot)
        {
            if(snapshot==null)return null;
            var copy=(JObject)snapshot.DeepClone();copy.Remove("scene_dirty");
            foreach(var row in copy.Descendants().OfType<JObject>())row.Remove("dirty");
            return copy;
        }
        static void ObserveVolume()
        {
            if(!VolumeObserving)return;
            double now=EditorApplication.timeSinceStartup;
            if(now<volumeNextPoll)return;volumeNextPoll=now+.5;
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||Lightmapping.isRunning||Busy()==true)
            {lastVolumeObservation=null;return;}
            try
            {
                if(volumeJob.Value<string>("domain")!=BridgeServer.Domain||volumeJob.Value<string>("scene")!=SceneManager.GetActiveScene().path||
                    volumeJob.Value<int>("scene_handle")!=SceneManager.GetActiveScene().handle)
                {FinishVolume("interrupted_unknown","Scene or domain changed; inspect output before another direct operation.");return;}
                var manager=ToolCatalog.FindComponent(volumeJob.Value<int>("manager_id"));
                var targets=((JArray)volumeJob["target_ids"]).Values<int>().Select(ToolCatalog.FindComponent).ToArray();
                bool shadows=volumeJob.Value<bool>("shadows");
                var snapshot=VolumeOutputs(manager,shadows,targets);var evidence=VolumeEvidence(snapshot);
                bool changed=!JToken.DeepEquals(VolumeEvidence(volumeJob["outputs_before"] as JObject),evidence);
                // Ready outputs take precedence over the timeout: a long editor import
                // may have prevented all observations until this poll.
                bool ready=VolumeOutputsReady(snapshot,shadows,targets.Length);
                // Start the ceiling only on the first valid observation, not vendor
                // return; a long import before that sample cannot consume its settle window.
                if(ready&&volumeFirstReadyAt<0)volumeFirstReadyAt=now;
                bool ceilingExpired=volumeFirstReadyAt>=0&&now-volumeFirstReadyAt>=VolumeObservationCeiling;
                if(!ready){lastVolumeObservation=null;}
                else if(!JToken.DeepEquals(lastVolumeObservation,evidence)){lastVolumeObservation=evidence;volumeStableSince=now;}
                bool expired=ScriptImports.Expired(volumeJob.Value<string>("vendor_returned_utc"),DateTime.UtcNow,VolumeObservationTimeout);
                string next=DeveloperWorkflowPolicy.VolumeObservationDecision(ready,changed,shadows,ready?now-volumeStableSince:0,expired,ceilingExpired);
                if(next=="observing_outputs")return;
                volumeJob["outputs_observed"]=snapshot;volumeJob["output_snapshot_changed"]=changed;
                if(next=="outputs_observed")
                    FinishVolume(next,"Changed persistent outputs observed and stable; no vendor completion callback or scene-save guarantee.");
                else if(next=="outputs_observed_unchanged")
                    FinishVolume(next,"Persistent outputs remain valid and stable but unchanged. New output generation or vendor completion is not established; no acknowledgement required.");
                else
                    FinishVolume(next,ceilingExpired?"Output evidence did not settle within the observation ceiling. Inspect assets; acknowledge through API before another direct bake. No replay.":"No adequate persistent output observation within polling window. Inspect assets; acknowledge through API before another direct bake. No replay.");
            }
            catch(Exception e)
            {
                volumeJob["output_inspection_error"]=e.GetBaseException().Message;
                FinishVolume("interrupted_unknown","Output inspection interrupted; inspect assets before another direct bake.");
            }
        }
        static void RequireRemoteReview(JObject a,JObject receipt)
        {
            if(!BridgeServer.AllowWrites||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||
                Lightmapping.isRunning||EnvironmentOps.NativeBakePending||Busy()==true||Pending||VolumeBlocks)
                throw new InvalidOperationException("Wait for idle Edit Mode and enable writes before acknowledging a receipt");
            if(a.Value<bool?>("confirm")!=true||string.IsNullOrEmpty(a.Value<string>("expected_job_id"))||a.Value<string>("expected_job_id")!=receipt.Value<string>("job_id"))
                throw new ArgumentException("Inspect the exact uncertain job and supply expected_job_id and confirm=true");
        }
        static JObject AcknowledgeVolume(JObject a)
        {
            if(!VolumeNeedsReview)throw new InvalidOperationException("No uncertain volume job to acknowledge");
            RequireRemoteReview(a,volumeJob);
            var evidence=VolumeStatus();
            volumeJob["outputs_after_review"]=evidence["outputs_observed"]?.DeepClone();
            volumeJob["output_snapshot_changed"]=evidence["output_snapshot_changed"]?.DeepClone();
            FinishVolume("reviewed_unknown","Client acknowledged uncertain vendor outcome; no success inferred or replay.");
            return Capability();
        }
        static JObject AcknowledgeBakery(JObject a)
        {
            if(!NeedsReview)throw new InvalidOperationException("No uncertain Bakery job to acknowledge");
            RequireRemoteReview(a,job);job["reviewed_state"]=job.Value<string>("state");
            End("reviewed_unknown","Client acknowledged uncertain Bakery outcome; no success inferred or replay.");return Status();
        }
        internal static void ReviewVolumeLocally()
        {
            if(!VolumeNeedsReview||Lightmapping.isRunning||EnvironmentOps.NativeBakePending||Busy()==true||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Review requires idle Edit Mode; inspect the Light Volumes Inspector and Console");
            if(!EditorUtility.DisplayDialog("Review Light Volumes output","Verify that Light Volumes packing or shadow baking has stopped, inspect Console and generated textures, and save intentionally if appropriate. Only release the lock when no vendor operation is still running. Acknowledgement is not proof of successful output.","Reviewed; release lock","Keep blocked"))return;
            if(Lightmapping.isRunning||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||Busy()==true)throw new InvalidOperationException("Editor became busy; review not recorded");
            var evidence=VolumeStatus();
            volumeJob["outputs_after_review"]=evidence["outputs_observed"]?.DeepClone();
            volumeJob["output_snapshot_changed"]=evidence["output_snapshot_changed"]?.DeepClone();
            FinishVolume("reviewed_unknown","Operator reviewed vendor activity and released lock. Inspect observed assets; no automatic success or replay.");
        }
        static bool VolumeEditorIdle()=>!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&!PlayTransitions.Pending&&
            !Lightmapping.isRunning&&!EnvironmentOps.NativeBakePending&&!Pending&&Busy()!=true&&!DeveloperPackages.BlocksWrites&&
            !ScriptImports.HasPending&&!BridgeLogs.NeedsPump&&!UdonIntegration.CompileScheduled&&!TestRunnerOps.BlocksRemote&&!ScenarioOps.Active;
        static void PumpVolume()
        {
            if(!VolumeQueued)return;
            if(ScriptImports.Expired(volumeJob.Value<string>("requested_utc"),DateTime.UtcNow,120)){FinishVolume("canceled_before_dispatch","Volume request expired; no vendor invocation.");return;}
            if(!ScriptImports.Expired(volumeJob.Value<string>("requested_utc"),DateTime.UtcNow,1))return;
            try
            {
                if(!BridgeServer.AllowWrites||!VolumeEditorIdle()||volumeJob.Value<string>("scene")!=SceneManager.GetActiveScene().path||
                    volumeJob.Value<int>("scene_handle")!=SceneManager.GetActiveScene().handle)throw new InvalidOperationException("Scene, editor state or permission changed");
                bool shadows=volumeJob.Value<bool>("shadows");var manager=VolumeManager(volumeJob.Value<int>("manager_id"));
                var method=VolumeMethod(shadows)??throw new InvalidOperationException("Supported public vendor API unavailable");
                var targets=VolumeTargets(manager,shadows);
                if(!targets.Select(c=>c.GetInstanceID()).SequenceEqual(((JArray)volumeJob["target_ids"]).Values<int>())||
                    !JToken.DeepEquals(volumeJob["outputs_before"],VolumeOutputs(manager,shadows,targets)))throw new InvalidOperationException("Targets or output identities changed; inspect again");
                object argument=manager;
                if(method.GetParameters()[0].ParameterType!=manager.GetType())
                {
                    argument=manager.GetType().GetProperty("Editor",InstancePublic)?.GetValue(manager,null);
                    if(argument==null||argument.GetType()!=method.GetParameters()[0].ParameterType||
                        !(argument.GetType().GetProperty("IsValid",InstancePublic)?.GetValue(argument,null) is bool valid)||!valid)
                        throw new InvalidOperationException("Vendor editor context is invalid");
                }
                volumeJob["vendor_method"]=method.DeclaringType.FullName+"."+method.Name;
                volumeJob["dispatch_utc"]=DateTime.UtcNow.ToString("o");FinishVolume("dispatching","Vendor call entering; do not replay.");
                method.Invoke(null,new[]{argument});
                volumeJob["vendor_returned_utc"]=DateTime.UtcNow.ToString("o");
                lastVolumeObservation=null;volumeStableSince=0;volumeNextPoll=0;volumeFirstReadyAt=-1;
                FinishVolume("observing_outputs","Vendor returned void; polling actual persistent output references. No success inferred from return alone.");
            }
            catch(Exception e)
            {
                bool invoked=VolumeDispatching;
                volumeJob["error"]=e.GetBaseException().Message;
                FinishVolume(invoked?"interrupted_unknown":"canceled_before_dispatch",invoked?"Partial effects possible; inspect output and Console before another lighting operation.":"Validation failed before invocation; no vendor call.");
            }
        }
        static JObject RunVolumeOutput(JObject a,bool shadows)
        {
            CheckEdit(a,true);
            if(!VolumeEditorIdle())throw new InvalidOperationException("Wait for idle scripts, tests, packages and bakes");
            if(VolumeNeedsReview)throw new InvalidOperationException("Inspect lighting_status; acknowledge the uncertain job using acknowledge=true, confirm=true and expected_job_id before another direct volume operation.");
            if(a.Value<bool?>("allow_lighting_changes")!=true||a.Value<bool?>("allow_existing_lighting")!=true)
                throw new ArgumentException("Back up lighting assets first; allow_lighting_changes and allow_existing_lighting must both be true");
            if(volumeJob.Value<string>("state")!=null&&a.Value<string>("expected_job_id")!=volumeJob.Value<string>("job_id"))
                throw new ArgumentException("Inspect lighting_status.volume_output_job and supply the previous expected_job_id");
            var method=VolumeMethod(shadows)??throw new InvalidOperationException("Requires compatible public Light Volumes 3.0.1 editor API; use vendor Inspector for other versions");
            var manager=VolumeManager(ToolCatalog.RequiredId(a,"id"));var targets=VolumeTargets(manager,shadows);
            var before=VolumeOutputs(manager,shadows,targets);var scene=SceneManager.GetActiveScene();
            volumeJob=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["state"]="queued",["domain"]=BridgeServer.Domain,["scene"]=scene.path,["scene_handle"]=scene.handle,
                ["manager_id"]=manager.GetInstanceID(),["shadows"]=shadows,["action"]=shadows?"lighting_bake_shadows":"lighting_generate_atlas",["target_ids"]=new JArray(targets.Select(c=>c.GetInstanceID())),
                ["target_count"]=targets.Length,["outputs_before"]=before,["requested_utc"]=DateTime.UtcNow.ToString("o"),
                ["note"]="Queued public vendor call. Poll lighting_status; output observation is automatic. Generated assets may be overwritten; no Undo."};
            SaveVolume();BridgeServer.InvalidateSceneToken();EditorWake.RequestDeferred();return VolumeStatus();
        }

        internal static JToken Run(string action,JObject a)
        {
            switch(action)
            {
                case "lighting_status":return a.Value<bool?>("acknowledge")==true?AcknowledgeVolume(a):Capability();
                case "lighting_components":
                    var rows=ComponentsIn(SceneManager.GetActiveScene()).ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);
                    return new JObject{["total"]=rows.Length,["offset"]=offset,["items"]=new JArray(rows.Skip(offset).Take(ToolCatalog.Limit(a,50,200)).Select(Inspect))};
                case "lighting_inspect":return Inspect(Resolve(a));
                case "lighting_add":return Add(a);
                case "lighting_add_many":return AddMany(a);
                case "lighting_configure":return Configure(a);
                case "lighting_bind_audiolink":return BindAudio(a);
                case "lighting_generate_atlas":return RunVolumeOutput(a,false);
                case "lighting_bake_shadows":return RunVolumeOutput(a,true);
                case "bakery_status":return a.Value<bool?>("acknowledge")==true?AcknowledgeBakery(a):Status();
                case "bakery_start":return Start(a);
                default:throw new ArgumentException("Unknown optional lighting action");
            }
        }
    }
}
