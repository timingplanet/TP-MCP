using System;
using System.Linq;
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
        static T[] SceneComponents<T>() where T:Component => ToolCatalog.Objects().SelectMany(g=>g.GetComponents<T>()).Where(c=>c!=null).ToArray();
        static JObject LightInfo(Light l)=>new JObject{["id"]=l.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(l.gameObject),["type"]=l.type.ToString(),["enabled"]=l.enabled,["color"]=EditorOps.ColorJson(l.color),["intensity"]=l.intensity,["range"]=l.range,["spot_angle"]=l.spotAngle,["shadows"]=l.shadows.ToString(),["shadow_strength"]=l.shadowStrength,["bake_type"]=l.lightmapBakeType.ToString(),["culling_mask"]=l.cullingMask};
        internal static JObject Lighting(string action,JObject a)
        {
            if(action=="list")return Page(SceneComponents<Light>(),a,LightInfo);
            if(action=="environment")return new JObject{["scene"]=SceneManager.GetActiveScene().path,["ambient_mode"]=RenderSettings.ambientMode.ToString(),["ambient_intensity"]=RenderSettings.ambientIntensity,["ambient_light"]=EditorOps.ColorJson(RenderSettings.ambientLight),["skybox"]=AssetDatabase.GetAssetPath(RenderSettings.skybox),["fog"]=RenderSettings.fog,["fog_mode"]=RenderSettings.fogMode.ToString(),["fog_color"]=EditorOps.ColorJson(RenderSettings.fogColor),["fog_density"]=RenderSettings.fogDensity,["reflection_intensity"]=RenderSettings.reflectionIntensity,["baking"]=Lightmapping.isRunning};
            var l=ToolCatalog.ResolveComponent<Light>(ToolCatalog.RequiredId(a,"id"));if(action=="inspect")return LightInfo(l);
            return EditorOps.Atomic("TP-MCP configure light",()=>{
                Undo.RecordObject(l,"Configure light");
                if(a["type"]!=null)l.type=EnumArg<LightType>(a,"type");if(a["color"]!=null)l.color=EditorOps.ColorValue(a["color"]);
                if(a["intensity"]!=null)l.intensity=Num(a,"intensity",0,100000);if(a["range"]!=null)l.range=Num(a,"range",0.001f,100000);
                if(a["spot_angle"]!=null)l.spotAngle=Num(a,"spot_angle",1,179);if(a["shadows"]!=null)l.shadows=EnumArg<LightShadows>(a,"shadows");
                if(a["shadow_strength"]!=null)l.shadowStrength=Num(a,"shadow_strength",0,1);if(a["bake_type"]!=null)l.lightmapBakeType=EnumArg<LightmapBakeType>(a,"bake_type");
                if(a["enabled"]!=null)l.enabled=a.Value<bool>("enabled");if(a["culling_mask"]!=null)l.cullingMask=a.Value<int>("culling_mask");EditorOps.Dirty(l);return LightInfo(l);
            });
        }
        static JObject AudioInfo(AudioSource s)=>new JObject{["id"]=s.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(s.gameObject),["clip"]=AssetDatabase.GetAssetPath(s.clip),["enabled"]=s.enabled,["volume"]=s.volume,["pitch"]=s.pitch,["loop"]=s.loop,["play_on_awake"]=s.playOnAwake,["mute"]=s.mute,["spatial_blend"]=s.spatialBlend,["min_distance"]=s.minDistance,["max_distance"]=s.maxDistance,["rolloff"]=s.rolloffMode.ToString(),["priority"]=s.priority,["playing"]=s.isPlaying};
        internal static JObject Audio(string action,JObject a)
        {
            if(action=="list")return Page(SceneComponents<AudioSource>(),a,AudioInfo);
            if(action=="clip_info"){var clip=EditorOps.Load<AudioClip>(a,"path");var r=EditorOps.Info(clip);r["length_seconds"]=clip.length;r["channels"]=clip.channels;r["frequency"]=clip.frequency;r["samples"]=clip.samples;return r;}
            var s=ToolCatalog.ResolveComponent<AudioSource>(ToolCatalog.RequiredId(a,"id"));if(action=="inspect")return AudioInfo(s);
            return EditorOps.Atomic("TP-MCP configure audio",()=>{
                Undo.RecordObject(s,"Configure audio source");
                if(a["clip_path"]!=null)s.clip=EditorOps.Load<AudioClip>(a,"clip_path");if(a.Value<bool?>("clear_clip")==true){if(a["clip_path"]!=null)throw new ArgumentException("Choose clip_path or clear_clip");s.clip=null;}
                if(a["volume"]!=null)s.volume=Num(a,"volume",0,1);if(a["pitch"]!=null)s.pitch=Num(a,"pitch",-3,3);if(a["spatial_blend"]!=null)s.spatialBlend=Num(a,"spatial_blend",0,1);
                float min=a["min_distance"]==null?s.minDistance:Num(a,"min_distance",0.01f,100000),max=a["max_distance"]==null?s.maxDistance:Num(a,"max_distance",0.01f,100000);if(min>max)throw new ArgumentException("min_distance must not exceed max_distance");s.minDistance=min;s.maxDistance=max;
                if(a["rolloff"]!=null)s.rolloffMode=EnumArg<AudioRolloffMode>(a,"rolloff");if(a["priority"]!=null){int n=a.Value<int>("priority");if(n<0||n>256)throw new ArgumentException("priority must be 0–256");s.priority=n;}
                if(a["enabled"]!=null)s.enabled=a.Value<bool>("enabled");if(a["loop"]!=null)s.loop=a.Value<bool>("loop");if(a["mute"]!=null)s.mute=a.Value<bool>("mute");if(a["play_on_awake"]!=null)s.playOnAwake=a.Value<bool>("play_on_awake");EditorOps.Dirty(s);return AudioInfo(s);
            });
        }
        static JObject TerrainInfo(TerrainData d)=>new JObject{["asset"]=EditorOps.Info(d),["size"]=ToolCatalog.V(d.size),["heightmap_resolution"]=d.heightmapResolution,["alphamap_resolution"]=d.alphamapResolution,["terrain_layers"]=new JArray(d.terrainLayers.Select(t=>AssetDatabase.GetAssetPath(t))),["tree_instances"]=d.treeInstanceCount};
        internal static JObject TerrainTool(string action,JObject a)
        {
            if(action=="list")return Page(SceneComponents<Terrain>(),a,t=>new JObject{["id"]=t.GetInstanceID(),["object"]=ToolCatalog.ObjectInfo(t.gameObject),["data_path"]=AssetDatabase.GetAssetPath(t.terrainData)});
            if(action=="create_data"){
                ToolCatalog.Write();string path=EditorOps.AssetPath(a,"path",".asset",true);var size=ToolCatalog.Vector(a["size"]);if(size.x<=0||size.y<=0||size.z<=0||size.x>10000||size.y>10000||size.z>10000)throw new ArgumentException("Terrain size axes must be positive and <=10000");
                int resolution=a.Value<int?>("resolution")??257;if(!new[]{33,65,129,257,513,1025}.Contains(resolution))throw new ArgumentException("Use power-of-two plus one heightmap resolution, 33–1025");
                var data=new TerrainData();try{data.heightmapResolution=resolution;data.size=size;AssetDatabase.CreateAsset(data,path);}catch{if(!EditorUtility.IsPersistent(data))Object.DestroyImmediate(data);throw;}return TerrainInfo(data);
            }
            var d=EditorOps.Load<TerrainData>(a,"path");if(action=="inspect")return TerrainInfo(d);
            if(action=="place")return EditorOps.Atomic("TP-MCP place terrain",()=>{var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);var go=Terrain.CreateTerrainGameObject(d);Undo.RegisterCreatedObjectUndo(go,"Place terrain");go.name=ToolCatalog.CreationName(a.Value<string>("name")??"Terrain",null,a);go.transform.position=pos;EditorOps.Dirty(go.transform);return ToolCatalog.ObjectInfo(go);});
            int x=a.Value<int?>("x")??0,y=a.Value<int?>("y")??0,w=a.Value<int?>("width")??1,h=a.Value<int?>("height")??1;int res=d.heightmapResolution;
            if(x<0||y<0||w<1||h<1||w>64||h>64||x>res-w||y>res-h)throw new ArgumentException("Height patch must fit terrain and be 1–64 samples per axis");
            if(action=="read_heights")return Heights(d,x,y,w,h);
            ToolCatalog.Write();Confirm(a);if(d.heightmapResolution>2049)throw new ArgumentException("Height edits on terrain resolutions above 2049 are not supported by this bounded Undo workflow");if(a.Value<string>("expected_guid")!=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)))throw new ArgumentException("Terrain GUID mismatch");
            if(!(a["heights"] is JArray rows)||rows.Count!=h)throw new ArgumentException("heights must be height rows of width normalized values");var patch=new float[h,w];for(int iy=0;iy<h;iy++){if(!(rows[iy] is JArray row)||row.Count!=w)throw new ArgumentException("Height row width mismatch");for(int ix=0;ix<w;ix++){float n=EditorOps.Number(row[ix]);if(n<0||n>1)throw new ArgumentException("Normalized heights must be 0–1");patch[iy,ix]=n;}}
            return EditorOps.Atomic("TP-MCP terrain height patch",()=>{Undo.RegisterCompleteObjectUndo(d,"Terrain height patch");d.SetHeights(x,y,patch);EditorOps.Dirty(d);return Heights(d,x,y,w,h);});
        }
        static JObject Heights(TerrainData d,int x,int y,int w,int h){var values=d.GetHeights(x,y,w,h);var rows=new JArray();for(int iy=0;iy<h;iy++){var row=new JArray();for(int ix=0;ix<w;ix++)row.Add(values[iy,ix]);rows.Add(row);}return new JObject{["path"]=AssetDatabase.GetAssetPath(d),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(d)),["x"]=x,["y"]=y,["width"]=w,["height"]=h,["heights"]=rows,["units"]="normalized 0–1, rows along terrain Z; shared TerrainData edits affect all users"};}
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
