using System;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    // Native Unity 2022.3 authoring APIs, with bounded operations and explicit asset mutations.
    internal static class AuthoringOps
    {
        static float Num(JObject a,string key,float min,float max)
        {
            float n=EditorOps.Number(a[key]); if(n<min||n>max)throw new ArgumentException(key+" out of range: "+min+" to "+max);return n;
        }
        static T EnumArg<T>(JObject a,string key) where T:struct
        {
            var name=ToolCatalog.Required(a,key);if(!Enum.GetNames(typeof(T)).Contains(name))throw new ArgumentException("Invalid "+key+": "+name);return (T)Enum.Parse(typeof(T),name);
        }
        static void Confirm(JObject a){if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");}
        static JObject Page<T>(T[] items,JObject a,Func<T,JObject> describe)
        {
            int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["total"]=items.Length,["offset"]=offset,["items"]=new JArray(items.Skip(offset).Take(ToolCatalog.Limit(a,50,100)).Select(describe))};
        }
        static JObject CompactOwner(JObject row,GameObject owner,JObject a)
        {
            if(a.Value<string>("response_detail")!="full")row["object"]=ToolCatalog.ObjectListRow(owner,a);
            return row;
        }
        static T[] SceneComponents<T>() where T:Component => ToolCatalog.Objects().SelectMany(g=>g.GetComponents<T>()).Where(c=>c!=null).ToArray();
        static JObject LightInfo(Light l)=>new JObject{["id"]=l.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(l.gameObject),["type"]=l.type.ToString(),["enabled"]=l.enabled,["color"]=EditorOps.ColorJson(l.color),["intensity"]=l.intensity,["range"]=l.range,["spot_angle"]=l.spotAngle,["shadows"]=l.shadows.ToString(),["shadow_strength"]=l.shadowStrength,["bake_type"]=l.lightmapBakeType.ToString(),["culling_mask"]=l.cullingMask};
        static JObject ProbeInfo(ReflectionProbe p)=>new JObject{["id"]=p.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(p.gameObject),["mode"]=p.mode.ToString(),["size"]=ToolCatalog.V(p.size),["center"]=ToolCatalog.V(p.center),["intensity"]=p.intensity,["resolution"]=p.resolution,["importance"]=p.importance,["box_projection"]=p.boxProjection,["blend_distance"]=p.blendDistance,["hdr"]=p.hdr,["culling_mask"]=p.cullingMask,["near_clip"]=p.nearClipPlane,["far_clip"]=p.farClipPlane,["custom_texture"]=AssetDatabase.GetAssetPath(p.customBakedTexture),["baked_texture"]=AssetDatabase.GetAssetPath(p.bakedTexture)};
        static JObject ProbeMutation(ReflectionProbe p,JObject a)=>a.Value<string>("response_detail")=="full"?ProbeInfo(p):new JObject{["id"]=p.GetInstanceID(),["object_id"]=p.gameObject.GetInstanceID(),["name"]=p.gameObject.name};
        static void ApplyProbe(ReflectionProbe p,JObject a)
        {
            if(a["mode"]!=null)p.mode=EnumArg<UnityEngine.Rendering.ReflectionProbeMode>(a,"mode");
            if(a["size"]!=null){var v=ToolCatalog.Vector(a["size"]);if(v.x<=0||v.y<=0||v.z<=0)throw new ArgumentException("Probe size axes must be positive");p.size=v;}
            if(a["center"]!=null)p.center=ToolCatalog.Vector(a["center"]);
            if(a["intensity"]!=null)p.intensity=Num(a,"intensity",0,8);
            if(a["resolution"]!=null){int n=a.Value<int>("resolution");if(n<16||n>512||(n&(n-1))!=0)throw new ArgumentException("Probe resolution must be a power of two 16–512");p.resolution=n;}
            if(a["importance"]!=null){int n=a.Value<int>("importance");if(n<0||n>1000)throw new ArgumentException("Importance must be 0–1000");p.importance=n;}
            if(a["box_projection"]!=null)p.boxProjection=a.Value<bool>("box_projection");
            if(a["blend_distance"]!=null)p.blendDistance=Num(a,"blend_distance",0,10000);
            if(a["hdr"]!=null)p.hdr=a.Value<bool>("hdr");
            if(a["culling_mask"]!=null)p.cullingMask=a.Value<int>("culling_mask");
            if(a["enabled"]!=null)p.enabled=a.Value<bool>("enabled");
            float near=a["near_clip"]==null?p.nearClipPlane:Num(a,"near_clip",.001f,100000),far=a["far_clip"]==null?p.farClipPlane:Num(a,"far_clip",.002f,100000);
            if(far<=near)throw new ArgumentException("far_clip must exceed near_clip");p.nearClipPlane=near;p.farClipPlane=far;EditorOps.Dirty(p);
        }
        static JObject Probe(string action,JObject a)
        {
            if(action=="probe_list")return Page(SceneComponents<ReflectionProbe>(),a,p=>CompactOwner(ProbeInfo(p),p.gameObject,a));
            if(action=="probe_create")
            {
                ToolCatalog.Write();int parentId=a.Value<int?>("parent_id")??0;var parent=parentId==0?null:ToolCatalog.FindObject(parentId).transform;
                if(parent!=null&&parent.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Parent must be in active scene");
                var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);var rot=a["rotation"]==null?Vector3.zero:ToolCatalog.Vector(a["rotation"]);
                return EditorOps.Atomic("TP-MCP create reflection probe",()=>{
                    var go=new GameObject(ToolCatalog.CreationName(a.Value<string>("name")??"Reflection Probe",parent,a));Undo.RegisterCreatedObjectUndo(go,"Create reflection probe");
                    if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent probe");ToolCatalog.Place(go.transform,pos,rot,a);
                    var created=Undo.AddComponent<ReflectionProbe>(go);if(created==null)throw new InvalidOperationException("Probe creation failed");created.mode=UnityEngine.Rendering.ReflectionProbeMode.Baked;
                    ApplyProbe(created,a);return ProbeMutation(created,a);
                });
            }
            var p=ToolCatalog.ResolveComponent<ReflectionProbe>(ToolCatalog.RequiredId(a,"id"));
            if(action=="probe_inspect")return ProbeInfo(p);
            if(action=="probe_configure")return EditorOps.Atomic("TP-MCP configure reflection probe",()=>{Undo.RecordObject(p,"Configure probe");ApplyProbe(p,a);return ProbeMutation(p,a);});
            ToolCatalog.Write();Confirm(a);
            var scene=SceneManager.GetActiveScene();
            if(string.IsNullOrEmpty(scene.path)||scene.isDirty||p.gameObject.scene!=scene||ToolCatalog.Required(a,"expected_scene")!=scene.path||SceneManager.sceneCount!=1)throw new ArgumentException("Custom probe bake requires a single saved clean active scene and exact expected_scene");
            if(Lightmapping.isRunning||p.mode!=UnityEngine.Rendering.ReflectionProbeMode.Custom)throw new InvalidOperationException("Wait for lighting jobs; probe must be in Custom mode");
            string path=EditorOps.AssetPath(a,"path",".exr",true);
            if(!Lightmapping.BakeReflectionProbe(p,path))throw new InvalidOperationException("Probe bake failed; inspect destination before retrying");
            var texture=AssetDatabase.LoadAssetAtPath<Texture>(path);if(texture==null)throw new InvalidOperationException("Probe output not imported; inspect destination");
            Undo.RecordObject(p,"Assign custom probe texture");p.customBakedTexture=texture;EditorOps.Dirty(p);
            return new JObject{["id"]=p.GetInstanceID(),["path"]=path,["baked"]=true,["undoable"]=false};
        }
        internal static JObject Lighting(string action,JObject a)
        {
            if(action.StartsWith("probe_",StringComparison.Ordinal))return Probe(action,a);
            if(action=="list")return Page(SceneComponents<Light>(),a,l=>CompactOwner(LightInfo(l),l.gameObject,a));
            if(action=="environment")return new JObject{["scene"]=SceneManager.GetActiveScene().path,["ambient_mode"]=RenderSettings.ambientMode.ToString(),["ambient_intensity"]=RenderSettings.ambientIntensity,["ambient_light"]=EditorOps.ColorJson(RenderSettings.ambientLight),["skybox"]=AssetDatabase.GetAssetPath(RenderSettings.skybox),["fog"]=RenderSettings.fog,["fog_mode"]=RenderSettings.fogMode.ToString(),["fog_color"]=EditorOps.ColorJson(RenderSettings.fogColor),["fog_density"]=RenderSettings.fogDensity,["reflection_intensity"]=RenderSettings.reflectionIntensity,["baking"]=Lightmapping.isRunning};
            if(action=="create")
            {
                ToolCatalog.Write();int parentId=a.Value<int?>("parent_id")??0;
                var parent=parentId==0?null:ToolCatalog.FindObject(parentId).transform;
                if(parent!=null&&parent.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Parent must be in the active scene");
                var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);
                var rot=a["rotation"]==null?Vector3.zero:ToolCatalog.Vector(a["rotation"]);
                return EditorOps.Atomic("TP-MCP create light",()=>{
                    var go=new GameObject(ToolCatalog.CreationName(a.Value<string>("name")??"Light",parent,a));
                    Undo.RegisterCreatedObjectUndo(go,"Create light");
                    if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent light");
                    ToolCatalog.Place(go.transform,pos,rot,a);
                    var created=Undo.AddComponent<Light>(go);if(created==null)throw new InvalidOperationException("Light creation failed");
                    ApplyLight(created,a);return LightMutation(created,a);
                });
            }
            var l=ToolCatalog.ResolveComponent<Light>(ToolCatalog.RequiredId(a,"id"));if(action=="inspect")return LightInfo(l);
            return EditorOps.Atomic("TP-MCP configure light",()=>{
                Undo.RecordObject(l,"Configure light");ApplyLight(l,a);return LightMutation(l,a);
            });
        }
        static JObject LightMutation(Light l,JObject a)=>a.Value<string>("response_detail")=="full"?LightInfo(l):new JObject{["id"]=l.GetInstanceID(),["object_id"]=l.gameObject.GetInstanceID(),["name"]=l.gameObject.name};
        static void ApplyLight(Light l,JObject a)
        {
                if(a["type"]!=null)l.type=EnumArg<LightType>(a,"type");if(a["color"]!=null)l.color=EditorOps.ColorValue(a["color"]);
                if(a["intensity"]!=null)l.intensity=Num(a,"intensity",0,100000);if(a["range"]!=null)l.range=Num(a,"range",0.001f,100000);
                if(a["spot_angle"]!=null)l.spotAngle=Num(a,"spot_angle",1,179);if(a["shadows"]!=null)l.shadows=EnumArg<LightShadows>(a,"shadows");
                if(a["shadow_strength"]!=null)l.shadowStrength=Num(a,"shadow_strength",0,1);if(a["bake_type"]!=null)l.lightmapBakeType=EnumArg<LightmapBakeType>(a,"bake_type");
                if(a["enabled"]!=null)l.enabled=a.Value<bool>("enabled");if(a["culling_mask"]!=null)l.cullingMask=a.Value<int>("culling_mask");EditorOps.Dirty(l);
        }
        static JObject AudioInfo(AudioSource s)=>new JObject{["id"]=s.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(s.gameObject),["clip"]=AssetDatabase.GetAssetPath(s.clip),["enabled"]=s.enabled,["volume"]=s.volume,["pitch"]=s.pitch,["loop"]=s.loop,["play_on_awake"]=s.playOnAwake,["mute"]=s.mute,["spatial_blend"]=s.spatialBlend,["min_distance"]=s.minDistance,["max_distance"]=s.maxDistance,["rolloff"]=s.rolloffMode.ToString(),["priority"]=s.priority,["playing"]=s.isPlaying};
        internal static JObject Audio(string action,JObject a)
        {
            if(action=="list")return Page(SceneComponents<AudioSource>(),a,s=>CompactOwner(AudioInfo(s),s.gameObject,a));
            if(action=="clip_info"){var clip=EditorOps.Load<AudioClip>(a,"path");var r=EditorOps.Info(clip);r["length_seconds"]=clip.length;r["channels"]=clip.channels;r["frequency"]=clip.frequency;r["samples"]=clip.samples;return r;}
            var s=ToolCatalog.ResolveComponent<AudioSource>(ToolCatalog.RequiredId(a,"id"));if(action=="inspect")return AudioInfo(s);
            return EditorOps.Atomic("TP-MCP configure audio",()=>{
                Undo.RecordObject(s,"Configure audio source");
                if(a["clip_path"]!=null)s.clip=EditorOps.Load<AudioClip>(a,"clip_path");if(a.Value<bool?>("clear_clip")==true){if(a["clip_path"]!=null)throw new ArgumentException("Choose clip_path or clear_clip");s.clip=null;}
                if(a["volume"]!=null)s.volume=Num(a,"volume",0,1);if(a["pitch"]!=null)s.pitch=Num(a,"pitch",-3,3);if(a["spatial_blend"]!=null)s.spatialBlend=Num(a,"spatial_blend",0,1);
                float min=a["min_distance"]==null?s.minDistance:Num(a,"min_distance",0.01f,100000),max=a["max_distance"]==null?s.maxDistance:Num(a,"max_distance",0.01f,100000);if(min>max)throw new ArgumentException("min_distance must not exceed max_distance");s.minDistance=min;s.maxDistance=max;
                if(a["rolloff"]!=null)s.rolloffMode=EnumArg<AudioRolloffMode>(a,"rolloff");if(a["priority"]!=null){int n=a.Value<int>("priority");if(n<0||n>256)throw new ArgumentException("priority must be 0–256");s.priority=n;}
                if(a["enabled"]!=null)s.enabled=a.Value<bool>("enabled");if(a["loop"]!=null)s.loop=a.Value<bool>("loop");if(a["mute"]!=null)s.mute=a.Value<bool>("mute");if(a["play_on_awake"]!=null)s.playOnAwake=a.Value<bool>("play_on_awake");EditorOps.Dirty(s);return a.Value<string>("response_detail")=="full"?AudioInfo(s):new JObject{["id"]=s.GetInstanceID(),["object_id"]=s.gameObject.GetInstanceID(),["name"]=s.gameObject.name};
            });
        }
        static JObject TerrainInfo(TerrainData d)=>new JObject{["asset"]=EditorOps.Info(d),["size"]=ToolCatalog.V(d.size),["heightmap_resolution"]=d.heightmapResolution,["alphamap_resolution"]=d.alphamapResolution,["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)),["terrain_layers"]=new JArray(d.terrainLayers.Select(t=>AssetDatabase.GetAssetPath(t))),["sample_spacing_meters"]=new JArray(d.size.x/(d.heightmapResolution-1),d.size.z/(d.heightmapResolution-1)),["tree_instances"]=d.treeInstanceCount};
        static float Option(JObject a,string key,float fallback,float min,float max)=>a[key]==null?fallback:Num(a,key,min,max);
        static int OptionInt(JObject a,string key,int fallback,int min,int max)
        {
            int n=a[key]==null?fallback:Int(a,key);if(n<min||n>max)throw new ArgumentException(key+" out of range");return n;
        }
        static int HeightResolution(int n)
        {
            if(!new[]{33,65,129,257,513,1025}.Contains(n))throw new ArgumentException("Use power-of-two plus one heightmap resolution, 33–1025");
            return n;
        }
        static void TerrainWrite(TerrainData d,JObject a)
        {
            ToolCatalog.Write();Confirm(a);
            if(a.Value<string>("expected_guid")!=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)))throw new ArgumentException("Terrain GUID mismatch");
            if(d.heightmapResolution>1025)throw new ArgumentException("Whole-terrain edits support heightmap resolutions through 1025");
        }
        static JObject LayerInfo(TerrainLayer l)=>new JObject{
            ["asset"]=EditorOps.Info(l),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(l)),
            ["diffuse_path"]=AssetDatabase.GetAssetPath(l.diffuseTexture),["normal_path"]=AssetDatabase.GetAssetPath(l.normalMapTexture),
            ["mask_path"]=AssetDatabase.GetAssetPath(l.maskMapTexture),["tile_size"]=new JArray(l.tileSize.x,l.tileSize.y),
            ["normal_scale"]=l.normalScale,["metallic"]=l.metallic,["smoothness"]=l.smoothness
        };
        static JObject CreateTerrainLayer(JObject a)
        {
            ToolCatalog.Write();Confirm(a);string path=EditorOps.AssetPath(a,"path",".terrainlayer",true);
            var s=a["settings"] as JObject??throw new ArgumentException("Layer settings required");
            Keys(s,"diffuse_path","normal_path","mask_path","tile_x","tile_z","normal_scale","metallic","smoothness");
            var diffuse=EditorOps.Load<Texture2D>(s,"diffuse_path");
            var normal=s["normal_path"]==null?null:EditorOps.Load<Texture2D>(s,"normal_path");
            var mask=s["mask_path"]==null?null:EditorOps.Load<Texture2D>(s,"mask_path");
            if(normal!=null&&(!(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) is TextureImporter ni)||ni.textureType!=TextureImporterType.NormalMap))throw new ArgumentException("Normal map must be imported as NormalMap first");
            if(mask!=null&&(!(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask)) is TextureImporter mi)||mi.sRGBTexture))throw new ArgumentException("Mask texture must be linear (R metallic, G AO, B height, A smoothness)");
            float tx=Option(s,"tile_x",4,.1f,1000),tz=Option(s,"tile_z",4,.1f,1000);
            float normalScale=Option(s,"normal_scale",1,0,4),metallic=Option(s,"metallic",0,0,1),smoothness=Option(s,"smoothness",.25f,0,1);
            var layer=new TerrainLayer{diffuseTexture=diffuse,normalMapTexture=normal,maskMapTexture=mask,tileSize=new Vector2(tx,tz),normalScale=normalScale,metallic=metallic,smoothness=smoothness};
            try{AssetDatabase.CreateAsset(layer,path);AssetDatabase.SaveAssetIfDirty(layer);return LayerInfo(layer);}
            catch{if(!EditorUtility.IsPersistent(layer))Object.DestroyImmediate(layer);throw;}
        }
        static void CheckAlpha(TerrainData d)
        {
            if(d.alphamapWidth>1024||d.alphamapHeight>1024||d.terrainLayers.Length>8)throw new ArgumentException("Bounded paint supports up to 1024x1024 alpha samples and 8 layers");
        }
        static void RecordAlpha(TerrainData d,string label)
        {
            Undo.RegisterCompleteObjectUndo(d,label);
            foreach(var texture in d.alphamapTextures)if(texture!=null)Undo.RegisterCompleteObjectUndo(texture,label);
        }
        static JObject AssignTerrainLayers(TerrainData d,JObject a)
        {
            TerrainWrite(d,a);CheckAlpha(d);
            if(!(a["layer_paths"] is JArray paths)||paths.Count<1||paths.Count>8||paths.Any(t=>t.Type!=JTokenType.String))throw new ArgumentException("Provide 1–8 TerrainLayer asset paths");
            var layers=paths.Values<string>().Select(path=>EditorOps.Load<TerrainLayer>(new JObject{["path"]=path},"path")).ToArray();
            if(layers.Distinct().Count()!=layers.Length)throw new ArgumentException("Duplicate layer");
            if(d.terrainLayers.Length>0&&a.Value<bool?>("replace")!=true)throw new ArgumentException("Existing layers: replace=true explicitly resets paint to layer zero");
            return EditorOps.Atomic("TP-MCP terrain layers",()=>{
                RecordAlpha(d,"Terrain layers");d.terrainLayers=layers;
                var weights=new float[d.alphamapHeight,d.alphamapWidth,layers.Length];
                for(int z=0;z<d.alphamapHeight;z++)for(int x=0;x<d.alphamapWidth;x++)weights[z,x,0]=1;
                d.SetAlphamaps(0,0,weights);EditorOps.Dirty(d);
                var result=TerrainInfo(d);result["paint_reset_to_layer"]=0;return result;
            });
        }
        // Coordinates use [Z,X], normalized heights and local physical terrain dimensions.
        internal static float SampleHeight(float[,] map,float u,float v)
        {
            float x=Mathf.Clamp01(u)*(map.GetLength(1)-1),z=Mathf.Clamp01(v)*(map.GetLength(0)-1);
            int x0=Mathf.FloorToInt(x),z0=Mathf.FloorToInt(z),x1=Math.Min(x0+1,map.GetLength(1)-1),z1=Math.Min(z0+1,map.GetLength(0)-1);
            return Mathf.Lerp(Mathf.Lerp(map[z0,x0],map[z0,x1],x-x0),Mathf.Lerp(map[z1,x0],map[z1,x1],x-x0),z-z0);
        }
        internal static float[,] ResampleHeights(float[,] source,int resolution)
        {
            var output=new float[resolution,resolution];
            for(int z=0;z<resolution;z++)for(int x=0;x<resolution;x++)output[z,x]=SampleHeight(source,x/(float)(resolution-1),z/(float)(resolution-1));
            return output;
        }
        static float Fade(float x)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(x));
        internal static float HeightBand(float value,float min,float max,float blend,float domainMax)
        {
            float lower=min<=0?1:Fade((value-min+blend)/blend);
            float upper=max>=domainMax?1:Fade((max-value+blend)/blend);
            return lower*upper;
        }
        sealed class PaintRule
        {
            internal int Layer;internal float MinHeight,MaxHeight,MinSlope,MaxSlope,HeightBlend,SlopeBlend,Weight;
        }
        static JObject PaintTerrain(TerrainData d,JObject a)
        {
            TerrainWrite(d,a);CheckAlpha(d);int count=d.terrainLayers.Length;
            if(count<1||d.terrainLayers.Any(l=>l==null))throw new ArgumentException("Assign valid TerrainLayers first");
            int fallback=a.Value<int?>("fallback_layer")??0;if(fallback<0||fallback>=count)throw new ArgumentException("Invalid fallback layer");
            if(!(a["rules"] is JArray rules)||rules.Count<1||rules.Count>8)throw new ArgumentException("Provide 1–8 paint rules");
            var parsed=rules.Select(token=>{
                var r=token as JObject??throw new ArgumentException("Rule must be an object");
                Keys(r,"layer","min_height","max_height","min_slope","max_slope","height_blend","slope_blend","weight");
                var rule=new PaintRule{Layer=Int(r,"layer"),MinHeight=Option(r,"min_height",0,0,1),MaxHeight=Option(r,"max_height",1,0,1),
                    MinSlope=Option(r,"min_slope",0,0,90),MaxSlope=Option(r,"max_slope",90,0,90),HeightBlend=Option(r,"height_blend",.05f,.001f,1),
                    SlopeBlend=Option(r,"slope_blend",8,.1f,90),Weight=Option(r,"weight",1,.001f,10)};
                if(rule.Layer<0||rule.Layer>=count||rule.MinHeight>rule.MaxHeight||rule.MinSlope>rule.MaxSlope)throw new ArgumentException("Invalid paint rule range or layer");return rule;
            }).ToArray();
            float noise=Option(a,"noise_strength",.12f,0,1),wavelength=Option(a,"noise_wavelength",15,.5f,10000);
            int seed=a.Value<int?>("seed")??0;float shift=(seed%100003)*.071f;
            int w=d.alphamapWidth,h=d.alphamapHeight,res=d.heightmapResolution;var heights=d.GetHeights(0,0,res,res);
            var weights=new float[h,w,count];double[] totals=new double[count];
            for(int z=0;z<h;z++)for(int x=0;x<w;x++)
            {
                float u=x/(float)Math.Max(1,w-1),v=z/(float)Math.Max(1,h-1),step=1f/(res-1);
                float u0=Mathf.Max(0,u-step),u1=Mathf.Min(1,u+step),v0=Mathf.Max(0,v-step),v1=Mathf.Min(1,v+step);
                float dx=(SampleHeight(heights,u1,v)-SampleHeight(heights,u0,v))*d.size.y/Mathf.Max(.0001f,(u1-u0)*d.size.x);
                float dz=(SampleHeight(heights,u,v1)-SampleHeight(heights,u,v0))*d.size.y/Mathf.Max(.0001f,(v1-v0)*d.size.z);
                float slope=Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg;
                float variation=(Mathf.PerlinNoise(u*d.size.x/wavelength+shift,v*d.size.z/wavelength-shift)-.5f)*2*noise;
                float elevation=SampleHeight(heights,u,v);
                foreach(var r in parsed)weights[z,x,r.Layer]+=r.Weight*HeightBand(Mathf.Clamp01(elevation+variation*.1f),r.MinHeight,r.MaxHeight,r.HeightBlend,1)*HeightBand(Mathf.Clamp(slope+variation*15,0,90),r.MinSlope,r.MaxSlope,r.SlopeBlend,90);
                float sum=0;for(int i=0;i<count;i++)sum+=weights[z,x,i];
                if(sum<.0001f){weights[z,x,fallback]=1;sum=1;}
                for(int i=0;i<count;i++){weights[z,x,i]/=sum;totals[i]+=weights[z,x,i];}
            }
            return EditorOps.Atomic("TP-MCP slope/height terrain paint",()=>{
                RecordAlpha(d,"Paint terrain");d.SetAlphamaps(0,0,weights);EditorOps.Dirty(d);
                var result=TerrainInfo(d);result["mean_layer_weights"]=new JArray(totals.Select(t=>Math.Round(t/(w*(double)h),4)));return result;
            });
        }
        static float Noise(float x,float z,int octaves,bool ridged)
        {
            float amplitude=1,total=0,sum=0;
            for(int i=0;i<octaves;i++)
            {
                float n=Mathf.Clamp01(Mathf.PerlinNoise(x,z));if(ridged){n=1-Mathf.Abs(2*n-1);n*=n;}
                total+=amplitude;sum+=n*amplitude;x=x*2.03f+17.1f;z=z*2.03f-29.7f;amplitude*=.5f;
            }
            return sum/total;
        }
        internal static float[,] GenerateHeights(int res,Vector3 size,JObject s)
        {
            Keys(s,"preset","seed","wavelength","octaves","base_height","relief","ridge_strength","plateau_height","plateau_radius","plateau_blend","center_x","center_z","erosion_iterations","talus_degrees","hydraulic_droplets","hydraulic_strength","ridge_mask");
            string preset=s.Value<string>("preset")??"mountains";if(preset!="mountains"&&preset!="summit")throw new ArgumentException("preset must be mountains or summit");
            int seed=OptionInt(s,"seed",0,int.MinValue,int.MaxValue),octaves=OptionInt(s,"octaves",5,1,7),erosion=OptionInt(s,"erosion_iterations",0,0,4);
            float wavelength=Option(s,"wavelength",Mathf.Max(size.x,size.z)/4,1,10000),baseHeight=Option(s,"base_height",.08f,0,1),relief=Option(s,"relief",.8f,0,1);
            float ridge=Option(s,"ridge_strength",.8f,0,1),plateau=Option(s,"plateau_height",.72f,0,1),radius=Option(s,"plateau_radius",0,0,5000),blend=Option(s,"plateau_blend",25,.1f,5000);
            float cx=Option(s,"center_x",.5f,0,1),cz=Option(s,"center_z",.5f,0,1),talus=Option(s,"talus_degrees",38,5,80);
            if(preset=="mountains"&&radius>0)throw new ArgumentException("Plateau requires summit preset");
            if(preset=="summit"&&radius+blend>Mathf.Min(size.x,size.z)*.5f)throw new ArgumentException("Summit plateau and blend must fit within half the shorter terrain axis");
            int droplets=OptionInt(s,"hydraulic_droplets",0,0,100000);
            float hydraulic=Option(s,"hydraulic_strength",.35f,0,1),ridgeMask=Option(s,"ridge_mask",0,0,1);
            float seedX=(seed%100003)*.091f,seedZ=(seed%99991)*.137f;
            var map=new float[res,res];
            for(int z=0;z<res;z++)for(int x=0;x<res;x++)
            {
                float u=x/(float)(res-1),v=z/(float)(res-1),nx=u*size.x/wavelength+seedX,nz=v*size.z/wavelength+seedZ;
                float warpX=Noise(nx*.6f+53,nz*.6f,2,false)-.5f,warpZ=Noise(nx*.6f,nz*.6f+71,2,false)-.5f;
                float profile=Mathf.Lerp(Noise(nx+warpX*.9f,nz+warpZ*.9f,octaves,false),Noise(nx+warpX*.9f,nz+warpZ*.9f,octaves,true),ridge);
                if(ridgeMask>0){float ridgeNet=Noise(nx*.65f+warpX,nz*.65f+warpZ,3,true);profile=Mathf.Lerp(profile,Mathf.Pow(Mathf.Clamp01(profile),1.65f)*Mathf.Lerp(.45f,1,ridgeNet),ridgeMask);}
                float value=baseHeight+relief*profile;
                if(preset=="summit"){
                    float dx=(u-cx)*size.x,dz=(v-cz)*size.z,dist=Mathf.Sqrt(dx*dx+dz*dz);
                    float reach=Mathf.Min(size.x,size.z)*.5f;float envelope=1-Fade((dist-radius)/Mathf.Max(1,reach-radius));
                    value=baseHeight+relief*profile*envelope;
                }
                map[z,x]=Mathf.Clamp01(value);
            }
            // Bounded thermal talus relaxation, not a hydraulic erosion simulation.
            float thresholdX=Mathf.Tan(talus*Mathf.Deg2Rad)*size.x/(res-1)/size.y,thresholdZ=Mathf.Tan(talus*Mathf.Deg2Rad)*size.z/(res-1)/size.y;
            for(int pass=0;pass<erosion;pass++){
                var delta=new float[res,res];
                for(int z=1;z<res-1;z++)for(int x=1;x<res-1;x++){
                    float here=map[z,x],max=0;int tx=x,tz=z;
                    float diff=here-map[z,x-1]-thresholdX;if(diff>max){max=diff;tx=x-1;tz=z;}
                    diff=here-map[z,x+1]-thresholdX;if(diff>max){max=diff;tx=x+1;tz=z;}
                    diff=here-map[z-1,x]-thresholdZ;if(diff>max){max=diff;tx=x;tz=z-1;}
                    diff=here-map[z+1,x]-thresholdZ;if(diff>max){max=diff;tx=x;tz=z+1;}
                    float move=max*.125f;delta[z,x]-=move;delta[tz,tx]+=move;
                }
                for(int z=0;z<res;z++)for(int x=0;x<res;x++)map[z,x]=Mathf.Clamp01(map[z,x]+delta[z,x]);
            }
            if(droplets>0&&hydraulic>0)HydraulicErode(map,seed,droplets,hydraulic);
            // Apply the circular plateau after erosion, leaving the building pad exactly flat.
            if(preset=="summit"&&radius>0)for(int z=0;z<res;z++)for(int x=0;x<res;x++){
                float dx=(x/(float)(res-1)-cx)*size.x,dz=(z/(float)(res-1)-cz)*size.z;
                float dist=Mathf.Sqrt(dx*dx+dz*dz);map[z,x]=Mathf.Lerp(plateau,map[z,x],Fade((dist-radius)/blend));
            }
            return map;
        }
        // Deterministic bounded rainfall/droplet model. Bilinear gradient, inertia, sediment capacity,
        // deposition and erosion at four neighboring samples. Experimental, not a fluid solver.
        internal static void HydraulicErode(float[,] map,int seed,int droplets,float strength)
        {
            int h=map.GetLength(0),w=map.GetLength(1);if(w<3||h<3||droplets<0||droplets>100000||strength<0||strength>1)throw new ArgumentException("Invalid hydraulic erosion settings");
            var random=new System.Random(seed^0x53a9c87);
            float Sample(float x,float z,out Vector2 gradient)
            {
                int ix=(int)x,iz=(int)z;float u=x-ix,v=z-iz;
                float a=map[iz,ix],b=map[iz,ix+1],c=map[iz+1,ix],d=map[iz+1,ix+1];
                gradient=new Vector2(Mathf.Lerp(b-a,d-c,v),Mathf.Lerp(c-a,d-b,u));
                return Mathf.Lerp(Mathf.Lerp(a,b,u),Mathf.Lerp(c,d,u),v);
            }
            float Adjust(float x,float z,float amount)
            {
                int ix=(int)x,iz=(int)z;float u=x-ix,v=z-iz,applied=0;
                void Cell(int i,int j,float weight){float old=map[j,i],next=Mathf.Clamp01(old+amount*weight);map[j,i]=next;applied+=next-old;}
                Cell(ix,iz,(1-u)*(1-v));Cell(ix+1,iz,u*(1-v));Cell(ix,iz+1,(1-u)*v);Cell(ix+1,iz+1,u*v);return applied;
            }
            for(int drop=0;drop<droplets;drop++)
            {
                float x=(float)random.NextDouble()*(w-1.001f),z=(float)random.NextDouble()*(h-1.001f),water=1,speed=1,sediment=0;
                Vector2 dir=Vector2.zero;
                for(int step=0;step<48;step++)
                {
                    float before=Sample(x,z,out var gradient);
                    dir=dir*.2f-gradient*.8f;if(dir.sqrMagnitude<1e-12f){Adjust(x,z,sediment);break;}dir.Normalize();
                    float nx=x+dir.x,nz=z+dir.y;
                    if(nx<0||nz<0||nx>=w-1||nz>=h-1){Adjust(x,z,sediment);break;}
                    float after=Sample(nx,nz,out var ignored),delta=after-before;
                    float capacity=Mathf.Max(-delta*speed*water*4,.0001f);
                    if(delta>0||sediment>capacity)
                    {
                        float deposit=delta>0?Mathf.Min(delta,sediment):(sediment-capacity)*.25f;
                        sediment-=Adjust(x,z,deposit);
                    }
                    else
                    {
                        float erode=Mathf.Min((capacity-sediment)*strength*.3f,Mathf.Min(-delta,.02f));
                        sediment-=Adjust(x,z,-erode);
                    }
                    speed=Mathf.Sqrt(Mathf.Max(.01f,speed*speed-delta*4));water*=.96f;x=nx;z=nz;
                    if(step==47||water<.1f){Adjust(x,z,sediment);break;}
                }
            }
        }
        static JObject CommitHeightMap(TerrainData d,float[,] map,string label)
        {
            return EditorOps.Atomic(label,()=>{
                Undo.RegisterCompleteObjectUndo(d,label);d.SetHeights(0,0,map);EditorOps.Dirty(d);
                float min=1,max=0;foreach(float height in map){min=Mathf.Min(min,height);max=Mathf.Max(max,height);}
                var result=TerrainInfo(d);result["min_height"]=min;result["max_height"]=max;result["samples_written"]=map.Length;return result;
            });
        }
        static JObject SculptTerrain(TerrainData d,JObject a)
        {
            TerrainWrite(d,a);var s=a["settings"] as JObject??throw new ArgumentException("Sculpt settings required");
            Keys(s,"mode","center_x","center_z","radius","strength","target_height","iterations");
            string mode=s.Value<string>("mode")??"smooth";if(!new[]{"raise","lower","flatten","smooth"}.Contains(mode))throw new ArgumentException("Unknown sculpt mode");
            float cx=Option(s,"center_x",.5f,0,1),cz=Option(s,"center_z",.5f,0,1),radius=Option(s,"radius",25,.1f,10000),strength=Option(s,"strength",.5f,0,1),target=Option(s,"target_height",.5f,0,1);
            int iterations=OptionInt(s,"iterations",1,1,4),res=d.heightmapResolution;
            var map=d.GetHeights(0,0,res,res);
            for(int pass=0;pass<iterations;pass++){
                var before=(float[,])map.Clone();
                for(int z=0;z<res;z++)for(int x=0;x<res;x++){
                    float dx=(x/(float)(res-1)-cx)*d.size.x,dz=(z/(float)(res-1)-cz)*d.size.z,dist=Mathf.Sqrt(dx*dx+dz*dz);
                    if(dist>=radius)continue;
                    float falloff=1-Fade(dist/radius),h=before[z,x],goal;
                    if(mode=="raise"||mode=="lower")goal=h+(mode=="raise"?1:-1)*strength*falloff;
                    else if(mode=="flatten")goal=Mathf.Lerp(h,target,strength*falloff);
                    else{float avg=(before[Math.Max(0,z-1),x]+before[Math.Min(res-1,z+1),x]+before[z,Math.Max(0,x-1)]+before[z,Math.Min(res-1,x+1)])*.25f;goal=Mathf.Lerp(h,avg,strength*falloff);}
                    map[z,x]=Mathf.Clamp01(goal);
                }
            }
            return CommitHeightMap(d,map,"TP-MCP terrain sculpt");
        }
        static JObject ImportHeightmap(TerrainData d,JObject a)
        {
            TerrainWrite(d,a);string path=EditorOps.AssetPath(a,"heightmap_path",null);
            bool flip=a.Value<bool?>("flip_z")??false;float[,] source;
            if(path.EndsWith(".raw",StringComparison.OrdinalIgnoreCase)){
                int res=a.Value<int?>("source_resolution")??0;if(res<2||res>2049)throw new ArgumentException("RAW source_resolution must be 2–2049, square 16-bit grayscale");
                string endian=a.Value<string>("byte_order")??"little";if(endian!="little"&&endian!="big")throw new ArgumentException("byte_order must be little or big");
                var file=new FileInfo(path);if(!file.Exists||file.Length!=2L*res*res)throw new ArgumentException("RAW byte count must match 16-bit square resolution");
                var bytes=File.ReadAllBytes(path);if(bytes.Length!=2*res*res)throw new ArgumentException("RAW file changed during read");
                source=new float[res,res];for(int z=0;z<res;z++)for(int x=0;x<res;x++){int i=2*(z*res+x);int n=endian=="little"?bytes[i]|(bytes[i+1]<<8):(bytes[i]<<8)|bytes[i+1];source[flip?res-1-z:z,x]=n/65535f;}
            }else{
                var tex=EditorOps.Load<Texture2D>(a,"heightmap_path");if(!tex.isReadable||tex.width<2||tex.height<2||tex.width>2049||tex.height>2049)throw new ArgumentException("Readable texture heightmap, 2–2049 pixels each axis required");
                if(AssetImporter.GetAtPath(path) is TextureImporter ti&&ti.sRGBTexture)throw new ArgumentException("Heightmap texture must be linear (disable sRGB)");
                var pixels=tex.GetPixels();source=new float[tex.height,tex.width];for(int z=0;z<tex.height;z++)for(int x=0;x<tex.width;x++)source[flip?tex.height-1-z:z,x]=Mathf.Clamp01(pixels[z*tex.width+x].r);
            }
            return CommitHeightMap(d,ResampleHeights(source,d.heightmapResolution),"TP-MCP import terrain heightmap");
        }
        static JObject ConfigureTerrain(JObject a)
        {
            ToolCatalog.Write();Confirm(a);var t=ToolCatalog.ResolveComponent<Terrain>(ToolCatalog.RequiredId(a,"id"));
            if(t.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Terrain must be in active scene");
            var s=a["settings"] as JObject??throw new ArgumentException("Terrain settings required");
            Keys(s,"pixel_error","basemap_distance","detail_distance","detail_density","tree_distance","draw_instanced","native_material");
            float error=Option(s,"pixel_error",t.heightmapPixelError,1,200),baseDist=Option(s,"basemap_distance",t.basemapDistance,0,10000),detailDist=Option(s,"detail_distance",t.detailObjectDistance,0,250),density=Option(s,"detail_density",t.detailObjectDensity,0,1),trees=Option(s,"tree_distance",t.treeDistance,0,10000);
            bool instanced=Bool(s,"draw_instanced",t.drawInstanced),native=Bool(s,"native_material",false);
            return EditorOps.Atomic("TP-MCP terrain renderer",()=>{
                Undo.RecordObject(t,"Configure terrain renderer");t.heightmapPixelError=error;t.basemapDistance=baseDist;t.detailObjectDistance=detailDist;t.detailObjectDensity=density;t.treeDistance=trees;t.drawInstanced=instanced;
                if(native)t.materialTemplate=null;EditorOps.Dirty(t);
                return new JObject{["id"]=t.GetInstanceID(),["pixel_error"]=t.heightmapPixelError,["basemap_distance"]=t.basemapDistance,["detail_distance"]=t.detailObjectDistance,["detail_density"]=t.detailObjectDensity,["tree_distance"]=t.treeDistance,["draw_instanced"]=t.drawInstanced,["material_path"]=AssetDatabase.GetAssetPath(t.materialTemplate)};
            });
        }
        internal static JObject TerrainTool(string action,JObject a)
        {
            if(action=="create_layer")return CreateTerrainLayer(a);
            if(action=="inspect_layer")return LayerInfo(EditorOps.Load<TerrainLayer>(a,"path"));
            if(action=="configure")return ConfigureTerrain(a);
            if(action=="list")return Page(SceneComponents<Terrain>(),a,t=>new JObject{["id"]=t.GetInstanceID(),["object"]=ToolCatalog.ObjectListRow(t.gameObject,a),["data_path"]=AssetDatabase.GetAssetPath(t.terrainData)});
            if(action=="create_data"){
                ToolCatalog.Write();string path=EditorOps.AssetPath(a,"path",".asset",true);var size=ToolCatalog.Vector(a["size"]);if(size.x<=0||size.y<=0||size.z<=0||size.x>10000||size.y>10000||size.z>10000)throw new ArgumentException("Terrain size axes must be positive and <=10000");
                int resolution=HeightResolution(a.Value<int?>("resolution")??257);int alpha=a.Value<int?>("alphamap_resolution")??512;if(!new[]{128,256,512,1024}.Contains(alpha))throw new ArgumentException("alphamap_resolution must be 128, 256, 512 or 1024");
                var data=new TerrainData();try{data.heightmapResolution=resolution;data.alphamapResolution=alpha;data.size=size;AssetDatabase.CreateAsset(data,path);}catch{if(!EditorUtility.IsPersistent(data))Object.DestroyImmediate(data);throw;}return TerrainInfo(data);
            }
            var d=EditorOps.Load<TerrainData>(a,"path");if(action=="inspect")return TerrainInfo(d);
            if(action=="place")return EditorOps.Atomic("TP-MCP place terrain",()=>{var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);var go=Terrain.CreateTerrainGameObject(d);Undo.RegisterCreatedObjectUndo(go,"Place terrain");go.name=ToolCatalog.CreationName(a.Value<string>("name")??"Terrain",null,a);go.transform.position=pos;EditorOps.Dirty(go.transform);return ToolCatalog.ObjectMutation(go,a);});
            if(action=="set_layers")return AssignTerrainLayers(d,a);
            if(action=="paint_rules")return PaintTerrain(d,a);
            if(action=="generate"){TerrainWrite(d,a);var settings=a["settings"] as JObject??new JObject();return CommitHeightMap(d,GenerateHeights(d.heightmapResolution,d.size,settings),"TP-MCP generate terrain");}
            if(action=="sculpt")return SculptTerrain(d,a);
            if(action=="import_heightmap")return ImportHeightmap(d,a);
            if(action=="resize_heightmap"){
                TerrainWrite(d,a);int resolution=HeightResolution(a.Value<int?>("resolution")??0);if(resolution==d.heightmapResolution)return TerrainInfo(d);
                var map=ResampleHeights(d.GetHeights(0,0,d.heightmapResolution,d.heightmapResolution),resolution);var size=d.size;
                return EditorOps.Atomic("TP-MCP resize terrain heightmap",()=>{Undo.RegisterCompleteObjectUndo(d,"Resize terrain heightmap");d.heightmapResolution=resolution;d.size=size;d.SetHeights(0,0,map);EditorOps.Dirty(d);return TerrainInfo(d);});
            }
            int x=a.Value<int?>("x")??0,y=a.Value<int?>("y")??0,w=a.Value<int?>("width")??1,h=a.Value<int?>("height")??1;int res=d.heightmapResolution;
            if(x<0||y<0||w<1||h<1||w>64||h>64||x>res-w||y>res-h)throw new ArgumentException("Height patch must fit terrain and be 1–64 samples per axis");
            if(action=="read_heights")return Heights(d,x,y,w,h,a.Value<string>("height_format")=="float32_le_base64");
            ToolCatalog.Write();Confirm(a);if(d.heightmapResolution>2049)throw new ArgumentException("Height edits on terrain resolutions above 2049 are not supported by this bounded Undo workflow");if(a.Value<string>("expected_guid")!=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)))throw new ArgumentException("Terrain GUID mismatch");
            if(!(a["heights"] is JArray rows)||rows.Count!=h)throw new ArgumentException("heights must be height rows of width normalized values");var patch=new float[h,w];for(int iy=0;iy<h;iy++){if(!(rows[iy] is JArray row)||row.Count!=w)throw new ArgumentException("Height row width mismatch");for(int ix=0;ix<w;ix++){float n=EditorOps.Number(row[ix]);if(n<0||n>1)throw new ArgumentException("Normalized heights must be 0–1");patch[iy,ix]=n;}}
            return EditorOps.Atomic("TP-MCP terrain height patch",()=>{Undo.RegisterCompleteObjectUndo(d,"Terrain height patch");d.SetHeights(x,y,patch);EditorOps.Dirty(d);return Heights(d,x,y,w,h);});
        }
        internal static string PackHeights(float[,] heights)
        {
            using(var buffer=new MemoryStream())
            {
                using(var writer=new BinaryWriter(buffer)){foreach(float value in heights)writer.Write(value);return Convert.ToBase64String(buffer.ToArray());}
            }
        }
        static JObject Heights(TerrainData d,int x,int y,int w,int h,bool packed=false){var values=d.GetHeights(x,y,w,h);if(packed)return new JObject{["path"]=AssetDatabase.GetAssetPath(d),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)),["x"]=x,["y"]=y,["width"]=w,["height"]=h,["height_format"]="float32_le_base64",["heights_base64"]=PackHeights(values),["units"]="normalized 0–1; row-major Z then X"};var rows=new JArray();for(int iy=0;iy<h;iy++){var row=new JArray();for(int ix=0;ix<w;ix++)row.Add(values[iy,ix]);rows.Add(row);}return new JObject{["path"]=AssetDatabase.GetAssetPath(d),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)),["x"]=x,["y"]=y,["width"]=w,["height"]=h,["heights"]=rows,["units"]="normalized 0–1, rows along terrain Z; shared TerrainData edits affect all users"};}
        static JObject ImportInfo(AssetImporter i)
        {
            var r=EditorOps.Info(i);r["path"]=i.assetPath;r["guid"]=AssetDatabase.AssetPathToGUID(i.assetPath);
            if(i is TextureImporter t){r["texture_type"]=t.textureType.ToString();r["srgb"]=t.sRGBTexture;r["max_size"]=t.maxTextureSize;r["mipmaps"]=t.mipmapEnabled;r["readable"]=t.isReadable;r["compression"]=t.textureCompression.ToString();}
            else if(i is ModelImporter m){r["global_scale"]=m.globalScale;r["readable"]=m.isReadable;r["import_animation"]=m.importAnimation;r["import_cameras"]=m.importCameras;r["import_lights"]=m.importLights;}
            else if(i is AudioImporter au){var s=au.defaultSampleSettings;r["load_type"]=s.loadType.ToString();r["compression_format"]=s.compressionFormat.ToString();r["quality"]=s.quality;r["force_mono"]=au.forceToMono;}
            return r;
        }
        internal static JObject Importer(string action,JObject a)
        {
            string path=EditorOps.AssetPath(a,"path",null);var i=AssetImporter.GetAtPath(path);if(i==null)throw new ArgumentException("Asset importer not found");if(action=="inspect")return ImportInfo(i);
            ToolCatalog.Write();Confirm(a);if(a.Value<string>("expected_guid")!=AssetDatabase.AssetPathToGUID(path))throw new ArgumentException("Asset GUID mismatch");
            // Validate every requested field before mutating importer. Importer edits are explicitly non-Undoable.
            var settings=a["settings"] as JObject;if(settings==null||settings.Count==0)throw new ArgumentException("Nonempty settings object required");
            if(i is TextureImporter t){Keys(settings,"texture_type","srgb","max_size","mipmaps","readable","compression");var type=settings["texture_type"]==null?t.textureType:EnumArg<TextureImporterType>(settings,"texture_type");if(type!=TextureImporterType.Default&&type!=TextureImporterType.NormalMap&&type!=TextureImporterType.Sprite)throw new ArgumentException("Supported texture types: Default, NormalMap, Sprite");int size=settings["max_size"]==null?t.maxTextureSize:Int(settings,"max_size");if(!new[]{32,64,128,256,512,1024,2048,4096,8192}.Contains(size))throw new ArgumentException("Invalid max_size");var compression=settings["compression"]==null?t.textureCompression:EnumArg<TextureImporterCompression>(settings,"compression");bool srgb=Bool(settings,"srgb",t.sRGBTexture),mip=Bool(settings,"mipmaps",t.mipmapEnabled),read=Bool(settings,"readable",t.isReadable);t.textureType=type;t.sRGBTexture=srgb;t.maxTextureSize=size;t.textureCompression=compression;t.mipmapEnabled=mip;t.isReadable=read;}
            else if(i is ModelImporter m){Keys(settings,"global_scale","readable","import_animation","import_cameras","import_lights");float scale=settings["global_scale"]==null?m.globalScale:Num(settings,"global_scale",0.0001f,1000);bool readable=Bool(settings,"readable",m.isReadable),anim=Bool(settings,"import_animation",m.importAnimation),cam=Bool(settings,"import_cameras",m.importCameras),lights=Bool(settings,"import_lights",m.importLights);m.globalScale=scale;m.isReadable=readable;m.importAnimation=anim;m.importCameras=cam;m.importLights=lights;}
            else if(i is AudioImporter au){Keys(settings,"load_type","compression_format","quality","force_mono");var s=au.defaultSampleSettings;if(settings["load_type"]!=null)s.loadType=EnumArg<AudioClipLoadType>(settings,"load_type");if(settings["compression_format"]!=null)s.compressionFormat=EnumArg<AudioCompressionFormat>(settings,"compression_format");if(settings["quality"]!=null)s.quality=Num(settings,"quality",0,1);bool mono=Bool(settings,"force_mono",au.forceToMono);au.defaultSampleSettings=s;au.forceToMono=mono;}
            else throw new ArgumentException("Only texture, model and audio importer configuration supported");
            i.SaveAndReimport();var current=AssetImporter.GetAtPath(path);if(current==null)throw new InvalidOperationException("Importer unavailable after reimport; inspect asset before retry");var result=ImportInfo(current);result["note"]="Importer reimport is not Undoable; project references and platform overrides may affect results.";return result;
        }
        static void Keys(JObject a,params string[] keys){foreach(var p in a.Properties())if(!keys.Contains(p.Name)||p.Value.Type==JTokenType.Null)throw new ArgumentException("Unknown or null setting: "+p.Name);}
        static int Int(JObject a,string k){if(a[k]?.Type!=JTokenType.Integer)throw new ArgumentException(k+" requires integer");return a.Value<int>(k);}
        static bool Bool(JObject a,string k,bool fallback){if(a[k]==null)return fallback;if(a[k].Type!=JTokenType.Boolean)throw new ArgumentException(k+" requires boolean");return a.Value<bool>(k);}
        internal static JObject MeshTool(string action,JObject a)
        {
            Mesh m; if(a["path"]!=null){var path=EditorOps.AssetPath(a,"path",null);var meshes=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();if(action=="list")return Page(meshes,a,MeshInfo);string name=a.Value<string>("mesh_name");if(name!=null)meshes=meshes.Where(v=>v.name==name).ToArray();if(meshes.Length!=1)throw new ArgumentException("Select unique mesh_name from list");m=meshes[0];}
            else{var g=ToolCatalog.UiObject(ToolCatalog.RequiredId(a,"id"));var meshes=g.GetComponents<MeshFilter>().Select(v=>v.sharedMesh).Concat(g.GetComponents<SkinnedMeshRenderer>().Select(v=>v.sharedMesh)).Where(v=>v!=null).Distinct().ToArray();if(action=="list")return Page(meshes,a,MeshInfo);if(meshes.Length!=1)throw new ArgumentException("Expected one mesh on object; use asset path and mesh_name for imported meshes");m=meshes[0];}
            if(action=="inspect")return MeshInfo(m);if(!m.isReadable)throw new ArgumentException("Mesh not readable; inspect importer before explicitly enabling Read/Write");int offset=Math.Max(0,a.Value<int?>("offset")??0);int limit=ToolCatalog.Limit(a,50,200);return new JObject{["total"]=m.vertexCount,["offset"]=offset,["positions"]=new JArray(m.vertices.Skip(offset).Take(limit).Select(ToolCatalog.V)),["space"]="mesh local"};
        }
        static JObject MeshInfo(Mesh m)=>new JObject{["asset"]=EditorOps.Info(m),["readable"]=m.isReadable,["vertex_count"]=m.vertexCount,["blendshape_count"]=m.blendShapeCount,["bounds_center"]=ToolCatalog.V(m.bounds.center),["bounds_size"]=ToolCatalog.V(m.bounds.size),["submeshes"]=new JArray(Enumerable.Range(0,m.subMeshCount).Take(256).Select(i=>new JObject{["index"]=i,["topology"]=m.GetTopology(i).ToString(),["index_count"]=m.GetIndexCount(i)}))};
    }
}
