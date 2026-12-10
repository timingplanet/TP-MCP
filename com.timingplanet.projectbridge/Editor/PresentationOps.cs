using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    internal static class PresentationOps
    {
        static void Keys(JObject a,params string[] keys){var bad=a.Properties().FirstOrDefault(p=>!keys.Contains(p.Name));if(bad!=null)throw new ArgumentException("Unknown settings key: "+bad.Name);}
        static float Number(JObject a,string key,float fallback,float min,float max)
        {float n=a[key]==null?fallback:EditorOps.Number(a[key]);if(n<min||n>max)throw new ArgumentException(key+" out of range");return n;}
        static bool Bool(JObject a,string key,bool fallback)
        {if(a[key]==null)return fallback;if(a[key].Type!=JTokenType.Boolean)throw new ArgumentException(key+" must be boolean");return a.Value<bool>(key);}
        static int Int(JObject a,string key,int fallback,int min,int max)
        {if(a[key]==null)return fallback;if(a[key].Type!=JTokenType.Integer)throw new ArgumentException(key+" must be integer");int n=a.Value<int>(key);if(n<min||n>max)throw new ArgumentException(key+" out of range");return n;}
        static T EnumValue<T>(JObject a,string key,T fallback) where T:struct
        {if(a[key]==null)return fallback;if(a[key].Type!=JTokenType.String||!Enum.TryParse(a.Value<string>(key),false,out T value)||!Enum.IsDefined(typeof(T),value))throw new ArgumentException("Invalid "+key);return value;}
        static void Confirm(JObject a)
        {
            ToolCatalog.Write();
            if(a.Value<bool?>("confirm")!=true||a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)
                throw new ArgumentException("Require confirm and current domain and scene token");
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null)throw new InvalidOperationException("Close Prefab Mode");
        }
        static GameObject Target(int id)
        {
            var go=ToolCatalog.FindObject(id);
            if(go.scene!=SceneManager.GetActiveScene()||EditorSceneManager.IsPreviewScene(go.scene)||ToolCatalog.IsNdmfPreviewScene(go.scene))throw new ArgumentException("Require active normal scene object");
            return go;
        }
        static AudioSource Source(int id)
        {
            var s=ToolCatalog.FindComponent(id) as AudioSource;
            if(s==null)throw new ArgumentException("AudioSource component ID required");
            Target(s.gameObject.GetInstanceID());return s;
        }
        internal static JObject ZonePlan(JObject a)
        {
            if(!(a["zones"] is JArray zones)||zones.Count<1||zones.Count>32)throw new ArgumentException("Provide 1–32 zones");
            string version=a.Value<string>("template_version")??(zones.OfType<JObject>().Any(z=>z["edge_width"]!=null)?"legacy":"metres");if(version!="legacy"&&version!="metres")throw new ArgumentException("template_version must be legacy or metres");
            bool legacy=version=="legacy";string sampling=a.Value<string>("sampling")??"body";if(!new[]{"body","head","feet"}.Contains(sampling)||legacy&&a["sampling"]!=null)throw new ArgumentException("sampling is body, head or feet for metres only");
            var sources=new JArray();var gains=new JArray();var transforms=new JArray();var shapes=new JArray();var priorities=new JArray();var edges=new JArray();var seen=new HashSet<int>();var markers=new HashSet<int>();var warnings=new JArray();
            void AddSource(int id,float gain)
            {
                var s=Source(id);if(!seen.Add(id)||s.clip==null||!s.enabled||!s.gameObject.activeInHierarchy)throw new ArgumentException("Unique active enabled sources with clips required");
                if(s.playOnAwake)throw new ArgumentException("Disable play_on_awake on dedicated zone source: "+ToolCatalog.HierarchyPath(s.gameObject));
                if(s.mute||s.pitch<=0)throw new ArgumentException("Ambient source must not be muted and needs positive pitch: "+ToolCatalog.HierarchyPath(s.gameObject));
                if(s.spatialBlend>0.001f)warnings.Add("Source "+ToolCatalog.HierarchyPath(s.gameObject)+" is spatial; use 2D for non-positional ambience.");
                sources.Add(id);gains.Add(gain);
            }
            AddSource(ToolCatalog.RequiredId(a,"default_source_id"),Number(a,"default_gain",1,0,1));
            foreach(var item in zones)
            {
                if(!(item is JObject z))throw new ArgumentException("Zone must be object");
                Keys(z,"marker_id","source_id","shape","priority",legacy?"edge_width":"edge_metres","gain");
                var go=Target(ToolCatalog.RequiredId(z,"marker_id"));
                if(!markers.Add(go.GetInstanceID())||!go.activeInHierarchy)throw new ArgumentException("Unique active marker objects required");
                var scale=go.transform.lossyScale;
                if(!legacy){var x=go.transform.TransformVector(Vector3.right).normalized;var y=go.transform.TransformVector(Vector3.up).normalized;var zz=go.transform.TransformVector(Vector3.forward).normalized;if(Mathf.Abs(Vector3.Dot(x,y))>.001f||Mathf.Abs(Vector3.Dot(x,zz))>.001f||Mathf.Abs(Vector3.Dot(y,zz))>.001f)throw new ArgumentException("Metre-based zones require orthogonal world axes (no shear): "+ToolCatalog.HierarchyPath(go));}
                if(Mathf.Abs(scale.x)<.001f||Mathf.Abs(scale.y)<.001f||Mathf.Abs(scale.z)<.001f)throw new ArgumentException("Zone marker scale must be nonzero");
                string shape=ToolCatalog.Required(z,"shape");if(shape!="box"&&shape!="sphere")throw new ArgumentException("shape must be box or sphere");
                if(shape=="sphere"&&(Mathf.Abs(Mathf.Abs(scale.x)-Mathf.Abs(scale.y))>.001f||Mathf.Abs(Mathf.Abs(scale.y)-Mathf.Abs(scale.z))>.001f))throw new ArgumentException("Sphere requires uniform world scale");
                AddSource(ToolCatalog.RequiredId(z,"source_id"),Number(z,"gain",1,0,1));
                transforms.Add(go.transform.GetInstanceID());shapes.Add(shape=="sphere"?1:0);priorities.Add(Int(z,"priority",0,-10000,10000));float edge=legacy?Number(z,"edge_width",.15f,.001f,.5f):Number(z,"edge_metres",.5f,.01f,20f);edges.Add(edge);
                if(!legacy&&edge>Mathf.Min(Mathf.Abs(scale.x),Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z)))*.5f)warnings.Add("Fade exceeds the half-size of "+ToolCatalog.HierarchyPath(go)+"; full volume cannot be reached even at its center.");
                if(legacy)warnings.Add("Legacy normalized feet sampling may attenuate floor-aligned zones. Use metres with a new v2 template.");
            }
            var fields=new JObject{["sources"]=sources,["gains"]=gains,["zones"]=transforms,["shapes"]=shapes,["priorities"]=priorities,[legacy?"edgeWidths":"edgeMetres"]=edges,["fadeSeconds"]=Number(a,"fade_seconds",1.5f,.02f,30)};if(!legacy)fields["samplingMode"]=sampling=="head"?1:sampling=="feet"?2:0;
            return new JObject{["template"]=legacy?"ambient_zones":"ambient_zones_v2",["template_version"]=version,["fields"]=fields,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,["warnings"]=warnings,["note"]="Read-only wiring plan. Create the returned UdonSharp template (do not apply v2 fields to legacy scripts), wait for import, prepare/attach to a dedicated active controller, then use udon_behaviour.set_fields. Markers represent static local [-.5,.5] box or radius .5 sphere; scale determines size. Metres mode samples body/head/feet and uses world metre edges. Legacy explicitly retains fractional feet behavior. Highest priority wins; ties blend, boundary fades to default. Dedicated sources start at runtime; no network sync. Review source IDs and test in ClientSim."};
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="zone_plan"){AssetWorkflow.StableInspection();return ZonePlan(a);}
            if(action.StartsWith("texture_",StringComparison.Ordinal)||action.StartsWith("cubemap_",StringComparison.Ordinal))return PresentationTextures.Run(action,a);
            var go=Target(ToolCatalog.RequiredId(a,"id"));
            if(action=="inspect")
            {
                go.TryGetComponent<Camera>(out var camera);go.TryGetComponent<ParticleSystem>(out var particles);go.TryGetComponent<AudioReverbZone>(out var reverb);
                return new JObject{["path"]=ToolCatalog.HierarchyPath(go),["camera"]=camera==null?null:CameraInfo(camera),["particles"]=particles==null?null:ParticleInfo(particles),["reverb"]=reverb==null?null:ReverbInfo(reverb)};
            }
            Confirm(a);
            if(PrefabUtility.IsPartOfPrefabInstance(go))throw new ArgumentException("Presentation configure requires ordinary scene object; edit source or explicitly unpack manually");
            var settings=a["settings"] as JObject??throw new ArgumentException("settings object required");
            if(settings.Count==0)throw new ArgumentException("Provide at least one setting");
            return EditorOps.Atomic("Configure world presentation",()=>{
                if(action=="camera_configure")
                {
                    Keys(settings,"enabled","orthographic","field_of_view","orthographic_size","near","far","depth","culling_mask");
                    if(go.GetComponents<Camera>().Length>1)throw new ArgumentException("Ambiguous Camera target");
                    if(!go.TryGetComponent<Camera>(out var c)||c==null)c=Undo.AddComponent<Camera>(go);Undo.RecordObject(c,"Configure camera");
                    float near=Number(settings,"near",c.nearClipPlane,.001f,10000),far=Number(settings,"far",c.farClipPlane,.01f,100000);if(near>=far)throw new ArgumentException("near must be below far");
                    if(settings["enabled"]!=null)c.enabled=Bool(settings,"enabled",c.enabled);if(settings["orthographic"]!=null)c.orthographic=Bool(settings,"orthographic",c.orthographic);if(settings["field_of_view"]!=null)c.fieldOfView=Number(settings,"field_of_view",c.fieldOfView,1,179);if(settings["orthographic_size"]!=null)c.orthographicSize=Number(settings,"orthographic_size",c.orthographicSize,.001f,10000);if(settings["near"]!=null||settings["far"]!=null){if(near>=c.farClipPlane){c.farClipPlane=far;c.nearClipPlane=near;}else{c.nearClipPlane=near;c.farClipPlane=far;}}if(settings["depth"]!=null)c.depth=Number(settings,"depth",c.depth,-100,100);if(settings["culling_mask"]!=null)c.cullingMask=Int(settings,"culling_mask",c.cullingMask,int.MinValue,int.MaxValue);EditorOps.Dirty(c);return CameraInfo(c);
                }
                if(action=="reverb_configure")
                {
                    Keys(settings,"enabled","preset","min_distance","max_distance");
                    if(go.GetComponents<AudioReverbZone>().Length>1)throw new ArgumentException("Ambiguous AudioReverbZone target");
                    if(!go.TryGetComponent<AudioReverbZone>(out var r)||r==null)r=Undo.AddComponent<AudioReverbZone>(go);Undo.RecordObject(r,"Configure reverb zone");
                    float min=Number(settings,"min_distance",r.minDistance,0,10000),max=Number(settings,"max_distance",r.maxDistance,0,10000);if(min>max)throw new ArgumentException("min_distance exceeds max_distance");
                    if(settings["preset"]!=null){var preset=EnumValue(settings,"preset",r.reverbPreset);if(preset==AudioReverbPreset.User)throw new ArgumentException("Custom User preset not supported");r.reverbPreset=preset;}
                    if(settings["min_distance"]!=null||settings["max_distance"]!=null){if(min>r.maxDistance){r.maxDistance=max;r.minDistance=min;}else{r.minDistance=min;r.maxDistance=max;}}if(settings["enabled"]!=null)r.enabled=Bool(settings,"enabled",r.enabled);EditorOps.Dirty(r);return ReverbInfo(r);
                }
                if(action=="mixer_assign")
                {
                    Keys(settings,"source_id","mixer_path","group_path","clear");
                    var source=Source(ToolCatalog.RequiredId(settings,"source_id"));if(source.gameObject!=go)throw new ArgumentException("Source must belong to target");
                    AudioMixerGroup group=null;
                    if(Bool(settings,"clear",false)){if(settings["mixer_path"]!=null||settings["group_path"]!=null)throw new ArgumentException("Choose clear or mixer/group");}
                    else{var mixer=EditorOps.Load<AudioMixer>(settings,"mixer_path");string name=ToolCatalog.Required(settings,"group_path");var groups=mixer.FindMatchingGroups(name);if(groups.Length!=1)throw new ArgumentException("Group search must match exactly one AudioMixerGroup");group=groups[0];}
                    Undo.RecordObject(source,"Assign mixer");source.outputAudioMixerGroup=group;EditorOps.Dirty(source);
                    return new JObject{["source_id"]=source.GetInstanceID(),["group"]=group==null?null:group.name,["note"]="Existing mixer routing only; no mixer asset or exposed parameter edited."};
                }
                if(action=="particles_configure")
                {
                    Keys(settings,"duration","loop","play_on_awake","max_particles","lifetime","speed","size","color","rate","shape","radius","material_path");
                    if(go.GetComponents<ParticleSystem>().Length>1)throw new ArgumentException("Ambiguous ParticleSystem target");
                    if(!go.TryGetComponent<ParticleSystem>(out var p)||p==null)p=Undo.AddComponent<ParticleSystem>(go);Undo.RecordObject(p,"Configure particles");
                    var main=p.main;var emission=p.emission;var shape=p.shape;
                    if(settings["duration"]!=null){if(p.isPlaying)throw new InvalidOperationException("Stop particle preview before changing duration");main.duration=Number(settings,"duration",main.duration,.1f,120);}
                    if(settings["loop"]!=null)main.loop=Bool(settings,"loop",main.loop);if(settings["play_on_awake"]!=null)main.playOnAwake=Bool(settings,"play_on_awake",main.playOnAwake);if(settings["max_particles"]!=null)main.maxParticles=Int(settings,"max_particles",main.maxParticles,1,10000);
                    if(settings["lifetime"]!=null)main.startLifetime=Number(settings,"lifetime",1,.01f,60);
                    if(settings["speed"]!=null)main.startSpeed=Number(settings,"speed",1,0,100);
                    if(settings["size"]!=null)main.startSize=Number(settings,"size",.1f,.001f,100);
                    if(settings["color"]!=null)main.startColor=EditorOps.ColorValue(settings["color"]);
                    if(settings["rate"]!=null){emission.enabled=true;emission.rateOverTime=Number(settings,"rate",10,0,1000);}
                    if(settings["shape"]!=null){shape.shapeType=EnumValue(settings,"shape",shape.shapeType);shape.enabled=true;}
                    if(settings["radius"]!=null)shape.radius=Number(settings,"radius",shape.radius,.001f,1000);
                    if(settings["material_path"]!=null){var renderer=p.GetComponent<ParticleSystemRenderer>();if(renderer==null)throw new ArgumentException("Missing particle renderer");Undo.RecordObject(renderer,"Particle material");renderer.sharedMaterial=EditorOps.Load<Material>(settings,"material_path");EditorOps.Dirty(renderer);}
                    EditorOps.Dirty(p);return ParticleInfo(p);
                }
                throw new ArgumentException("Unsupported presentation action");
            });
        }
        static JObject CameraInfo(Camera c)=>new JObject{["id"]=c.GetInstanceID(),["enabled"]=c.enabled,["orthographic"]=c.orthographic,["field_of_view"]=c.fieldOfView,["orthographic_size"]=c.orthographicSize,["near"]=c.nearClipPlane,["far"]=c.farClipPlane,["depth"]=c.depth,["culling_mask"]=c.cullingMask};
        static JObject ReverbInfo(AudioReverbZone r)=>new JObject{["id"]=r.GetInstanceID(),["enabled"]=r.enabled,["preset"]=r.reverbPreset.ToString(),["min_distance"]=r.minDistance,["max_distance"]=r.maxDistance};
        static JObject CurveInfo(ParticleSystem.MinMaxCurve c)=>new JObject{["mode"]=c.mode.ToString(),["constant"]=c.mode==ParticleSystemCurveMode.Constant?new JValue(c.constant):JValue.CreateNull(),["multiplier"]=c.curveMultiplier};
        static JObject ParticleInfo(ParticleSystem p){var m=p.main;return new JObject{["lifetime"]=CurveInfo(m.startLifetime),["speed"]=CurveInfo(m.startSpeed),["size"]=CurveInfo(m.startSize),["rate"]=CurveInfo(p.emission.rateOverTime),["emission_enabled"]=p.emission.enabled,["shape_enabled"]=p.shape.enabled,["radius"]=p.shape.radius,["id"]=p.GetInstanceID(),["duration"]=m.duration,["loop"]=m.loop,["play_on_awake"]=m.playOnAwake,["max_particles"]=m.maxParticles,["shape"]=p.shape.shapeType.ToString(),["note"]="Constant settings can replace existing curves; unspecified modules and curves remain unchanged."};}
    }
}
