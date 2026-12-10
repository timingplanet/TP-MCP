using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class PerformanceInventory
    {
        static long Bytes(Object x)=>x==null?0:Math.Max(0,Profiler.GetRuntimeMemorySizeLong(x));
        static Mesh MeshOf(Renderer r)
        {
            if(r is SkinnedMeshRenderer skin)return skin.sharedMesh;
            if(r is MeshRenderer&&r.TryGetComponent<MeshFilter>(out var f)&&f!=null)return f.sharedMesh;
            return null;
        }
        static long Triangles(Mesh m)
        {
            if(m==null)return 0;long n=0;for(int i=0;i<m.subMeshCount;i++)if(m.GetTopology(i)==MeshTopology.Triangles)n+=(long)m.GetIndexCount(i)/3;return n;
        }
        static JObject Row(Object x)=>new JObject{["name"]=x.name,["path"]=AssetDatabase.GetAssetPath(x),["id"]=x.GetInstanceID(),["editor_native_bytes"]=Bytes(x)};
        // Only known 2D and cubemap layouts. No extrapolation to other build targets.
        internal static long? TexturePayload(Texture t)
        {
            if(t==null||(!(t is Texture2D)&&!(t is Cubemap)))return null;
            if(t.graphicsFormat==GraphicsFormat.None||t.width<=0||t.height<=0||t.mipmapCount<=0)return null;
            try
            {
                // Native API returns uint; bound dimensions to avoid overflow for oversized uncompressed images.
                if(t.width>8192||t.height>8192)return null;
                long size=GraphicsFormatUtility.ComputeMipChainSize(t.width,t.height,t.graphicsFormat,t.mipmapCount);
                return size>0?size*(t is Cubemap?6L:1L):(long?)null;
            }
            catch{return null;}
        }
        static JObject TextureRow(Texture t,string platform)
        {
            var row=Row(t);row["width"]=t.width;row["height"]=t.height;row["dimension"]=t.dimension.ToString();row["graphics_format"]=t.graphicsFormat.ToString();row["mip_count"]=t.mipmapCount;
            var payload=TexturePayload(t);row["current_format_mip_payload_estimate_bytes"]=payload.HasValue?new JValue(payload.Value):JValue.CreateNull();
            if(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) is TextureImporter importer)
            {
                var p=importer.GetPlatformTextureSettings(platform=="android"?"Android":"Standalone");
                row["target_override"]=p.overridden;row["configured_max_size"]=p.overridden?p.maxTextureSize:importer.maxTextureSize;
                row["configured_format"]=p.overridden?p.format.ToString():"Default importer selection";
                row["readable"]=importer.isReadable;
                row["next_action"]="Inspect asset_importer settings; review compression and target size for visual quality.";
            }
            else if(t is Cubemap)
            {
                row["next_action"]="Native cubemap has no TextureImporter settings. Rebuild a new cube-shaped texture from the original face/lat-long source; review orientation, compression, HDR and references before replacing. Do not reimport the native asset in place.";
                row["native_cubemap"]=true;
            }
            return row;
        }
        static JObject FileSize(JObject a)
        {
            string path=ToolCatalog.Required(a,"artifact_path");
            if(!(path.StartsWith("Library/",StringComparison.Ordinal)||path.StartsWith("Temp/",StringComparison.Ordinal))||path.Contains("\\")||path.Contains(":")||path.Split('/').Any(x=>string.IsNullOrWhiteSpace(x)||x=="."||x=="..")||!(path.EndsWith(".vrcw",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".vrca",StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Use an existing project-relative Library/ or Temp/ .vrcw/.vrca path");
            string root=Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)),full=Path.GetFullPath(Path.Combine(root,path));
            if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal)||!File.Exists(full))throw new ArgumentException("Build artifact not found in project");
            for(string p=full;p!=null&&p!=root;p=Path.GetDirectoryName(p))if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new ArgumentException("Linked paths unsupported");
            var file=new FileInfo(full);
            return new JObject{["path"]=path,["bytes"]=file.Length,["modified_utc"]=file.LastWriteTimeUtc.ToString("o"),["evidence"]="existing_local_file_size",["platform_verified"]=false,["scene_verified"]=false,["note"]="Actual local file bytes only. Not proof of current scene, platform, SDK acceptance, or final network download size."};
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="artifact_size")return FileSize(a);
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending)throw new InvalidOperationException("Wait for stable editor");
            string platform=a.Value<string>("platform")??(EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android?"android":"pc");
            string kind=a.Value<string>("kind")??"world";
            bool activeOnly=a.Value<bool?>("active_only")==true;
            if(action=="readiness"&&(EditorApplication.isPlayingOrWillChangePlaymode||activeOnly||a["id"]!=null))throw new ArgumentException("Readiness requires full active scene in Edit Mode; omit id and active_only");
            int limit=ToolCatalog.Limit(a,20,100);
            var root=a["id"]==null?null:ToolCatalog.FindObject(a.Value<int>("id"));
            var objects=(root==null?ToolCatalog.Objects():root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject)).Where(x=>!activeOnly||x.activeInHierarchy).Take(50001).ToArray();
            if(objects.Length>50000)throw new InvalidOperationException("Inventory exceeds 50000 objects; select a subtree");
            var renderers=objects.SelectMany(go=>go.GetComponents<Renderer>()).Where(r=>r!=null&&(!activeOnly||r.enabled)).ToArray();
            var meshes=renderers.Select(MeshOf).Where(m=>m!=null).Distinct().ToArray();
            var triangleCache=meshes.ToDictionary(m=>m,Triangles);
            long RendererTriangles(Renderer r){var m=MeshOf(r);return m==null?0:triangleCache.TryGetValue(m,out long n)?n:Triangles(m);}
            var materials=renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m!=null).Distinct().ToArray();
            var textures=new HashSet<Texture>();
            foreach(var m in materials)if(m.shader!=null)foreach(string prop in m.GetTexturePropertyNames()){var t=m.GetTexture(prop);if(t!=null)textures.Add(t);}
            var textureRows=textures.Select(t=>TextureRow(t,platform)).OrderByDescending(t=>t.Value<long>("editor_native_bytes")).ToArray();
            var meshRows=meshes.Select(m=>{var row=Row(m);row["triangles"]=triangleCache[m];row["vertices"]=m.vertexCount;row["submeshes"]=m.subMeshCount;row["readable"]=m.isReadable;return row;}).OrderByDescending(x=>x.Value<long>("editor_native_bytes")).ToArray();
            var shaderRows=materials.GroupBy(m=>m.shader==null?"<missing>":m.shader.name).Select(g=>new JObject{["shader"]=g.Key,["materials"]=g.Count(),["material_pass_count_sum"]=g.Sum(m=>m.passCount),["editor_supported"]=g.All(m=>m.shader!=null&&m.shader.isSupported),["transparent_materials"]=g.Count(m=>m.renderQueue>=3000),["instancing_enabled_materials"]=g.Count(m=>m.enableInstancing)}).OrderByDescending(x=>x.Value<int>("materials")).ToArray();
            var lods=objects.SelectMany(o=>o.GetComponents<LODGroup>()).Where(g=>g!=null).ToArray();
            var lodRows=lods.Select(g=>new JObject{["path"]=ToolCatalog.HierarchyPath(g.gameObject),["enabled"]=g.enabled,["levels"]=new JArray(g.GetLODs().Select((l,i)=>new JObject{["index"]=i,["transition_height"]=l.screenRelativeTransitionHeight,["triangle_instances"]= (l.renderers??Array.Empty<Renderer>()).Where(r=>r!=null).Distinct().Sum(RendererTriangles)}))}).ToArray();
            var lightmaps=new HashSet<Texture>();
            foreach(var l in LightmapSettings.lightmaps??Array.Empty<LightmapData>()){if(l==null)continue;foreach(var t in new[]{l.lightmapColor,l.lightmapDir,l.shadowMask})if(t!=null)lightmaps.Add(t);}
            var lightingRows=lightmaps.Select(t=>TextureRow(t,platform)).OrderByDescending(t=>t.Value<long>("editor_native_bytes")).ToArray();
            var lights=objects.SelectMany(o=>o.GetComponents<Light>()).Where(l=>l!=null&&(!activeOnly||l.enabled)).ToArray();
            var lightRows=lights.Where(l=>l.lightmapBakeType!=LightmapBakeType.Baked).OrderByDescending(l=>l.shadows!=LightShadows.None).ThenByDescending(l=>l.range).Take(limit).Select(l=>new JObject{["id"]=l.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(l.gameObject),["type"]=l.type.ToString(),["bake_type"]=l.lightmapBakeType.ToString(),["shadow_mode"]=l.shadows.ToString(),["enabled"]=l.enabled,["range"]=l.range});
            var cameras=objects.SelectMany(o=>o.GetComponents<Camera>()).Where(c=>c!=null).ToArray();
            long triangleInstances=renderers.Sum(RendererTriangles);
            var notes=new JArray();
            void Finding(string code,string severity,string msg)=>notes.Add(new JObject{["code"]=code,["severity"]=severity,["message"]=msg});
            if(platform=="android")
            {
                if(kind=="world"&&triangleInstances>250000)Finding("geometry_budget_review","advisory","Total mesh triangle instances exceed the VRChat mobile world guideline of roughly 250000; includes all LOD levels, not visible-frame geometry.");
                if(kind=="avatar"&&materials.Any(m=>m.shader==null||!m.shader.name.StartsWith("VRChat/Mobile/",StringComparison.Ordinal)))Finding("avatar_mobile_shader_review","warning","Review avatar materials against the installed SDK's Android shader allowlist; name prefix alone does not prove compatibility.");
                if(kind=="avatar"&&objects.Any(o=>o.GetComponents<Camera>().Length>0||o.GetComponents<AudioSource>().Length>0||o.GetComponents<Rigidbody>().Length>0||o.GetComponents<Collider>().Length>0||o.GetComponents<Light>().Length>0))Finding("avatar_mobile_components","warning","Some avatar cameras, audio, lights and physics components are disabled on Android; consult current SDK limitations.");
                if(lights.Any(l=>l.lightmapBakeType!=LightmapBakeType.Baked&&l.shadows!=LightShadows.None))Finding("mobile_realtime_shadows","advisory","Review non-baked shadow-casting lights on mobile.");
                if(textureRows.Any(t=>t.Value<int>("width")>2048||t.Value<int>("height")>2048))Finding("mobile_texture_review","advisory","Large editor textures detected; inspect target importer overrides and actual Android build.");
            }
            if(materials.Length>100)Finding("material_count_review","advisory","Review material reuse, batching and shader pass counts; no universal draw-call limit inferred.");
            if(lods.Any(g=>g.GetLODs().Length==0))Finding("empty_lod","warning","One or more LODGroups contain no levels.");
            if(lodRows.Any(g=>((JArray)g["levels"]).Zip(((JArray)g["levels"]).Skip(1),(x,y)=>y.Value<long>("triangle_instances")>x.Value<long>("triangle_instances")).Any(x=>x)))Finding("lod_geometry_review","advisory","Some lower detail LOD levels contain more triangles than the preceding level; review LOD groups.");
            if(shaderRows.Any(r=>r.Value<bool>("editor_supported")==false))Finding("shader_editor_support","warning","Some shaders are missing or unsupported in the current editor; inspect materials and the target build.");
            var result=new JObject{
                ["platform_review"]=platform,["kind"]=kind,["active_build_target"]=EditorUserBuildSettings.activeBuildTarget.ToString(),["evidence"]="editor_static_inventory",["scope"]=root==null?"active_scene":ToolCatalog.HierarchyPath(root),["active_only"]=activeOnly,["objects"]=objects.Length,["renderers"]=renderers.Length,
                ["triangle_instances_all_lods"]=triangleInstances,["unique_meshes"]=meshes.Length,["unique_materials"]=materials.Length,["unique_textures"]=textures.Count,["material_slots"]=renderers.Sum(r=>(long)r.sharedMaterials.Length),["current_format_texture_payload_estimate_bytes"]=textureRows.Where(r=>r["current_format_mip_payload_estimate_bytes"].Type!=JTokenType.Null).Sum(r=>r.Value<long>("current_format_mip_payload_estimate_bytes")),["texture_payload_estimate_count"]=textureRows.Count(r=>r["current_format_mip_payload_estimate_bytes"].Type!=JTokenType.Null),["mesh_editor_native_bytes"]=meshRows.Sum(r=>r.Value<long>("editor_native_bytes")),["texture_editor_native_bytes"]=textureRows.Sum(r=>r.Value<long>("editor_native_bytes")),
                ["top_meshes"]=new JArray(meshRows.Take(limit)),["top_textures"]=new JArray(textureRows.Take(limit)),["shaders"]=new JArray(shaderRows.Take(limit)),["lod_group_count"]=lods.Length,["lod_groups"]=new JArray(lodRows.Take(limit)),["lights"]=lights.Length,["non_baked_lights"]=lights.Count(l=>l.lightmapBakeType!=LightmapBakeType.Baked),["shadow_lights"]=lights.Count(l=>l.shadows!=LightShadows.None),["non_baked_light_details"]=new JArray(lightRows),
                ["loaded_lightmap_textures"]=lightmaps.Count,["loaded_lightmap_payload_estimate_bytes"]=lightingRows.Where(r=>r["current_format_mip_payload_estimate_bytes"].Type!=JTokenType.Null).Sum(r=>r.Value<long>("current_format_mip_payload_estimate_bytes")),["loaded_lightmap_editor_native_bytes"]=lightingRows.Sum(r=>r.Value<long>("editor_native_bytes")),["top_loaded_lightmaps"]=new JArray(lightingRows.Take(limit)),["lightmap_scope"]="Currently loaded LightmapSettings; not restricted to selected subtree",["occluder_static_objects"]=objects.Count(o=>(GameObjectUtility.GetStaticEditorFlags(o)&StaticEditorFlags.OccluderStatic)!=0),["occludee_static_objects"]=objects.Count(o=>(GameObjectUtility.GetStaticEditorFlags(o)&StaticEditorFlags.OccludeeStatic)!=0),["occlusion_enabled_cameras"]=cameras.Count(c=>c.useOcclusionCulling),["occlusion_bake_verified"]=false,["findings"]=notes,["official_sdk_validation"]=false,["note"]="Unique native editor allocations by category; categories can overlap. Not GPU resident memory, compressed build size, actual draw calls, or device FPS. LOD counts include inactive levels; shader support is for current editor, not target. Mip payload estimates use current imported 2D/cubemap dimensions and graphics format; omit unsupported layouts and exclude allocation overhead, streaming residency and bundle compression."
            };
            if(action=="readiness")
            {
                
                var scene=SceneManager.GetActiveScene();
                var paths=string.IsNullOrEmpty(scene.path)?Array.Empty<string>():AssetDatabase.GetDependencies(scene.path,true).Distinct().ToArray();
                long sourceBytes=0;int counted=0;
                foreach(string p in paths.Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)))if(File.Exists(p)){sourceBytes+=new FileInfo(p).Length;counted++;}
                result["scene_path"]=scene.path;result["scene_dirty"]=scene.isDirty;result["domain"]=BridgeServer.Domain;result["scene_token"]=BridgeServer.SceneToken;result["saved_scene_dependency_count"]=paths.Length;result["source_asset_file_bytes"]=sourceBytes;result["source_files_counted"]=counted;result["source_size_note"]="Uncompressed source file inventory only; excludes package paths, build transformations, generated bundle content and unsaved changes. No defensible compressed download estimate without build.";
                result["local_preflight"]=PreflightOps.Run(new JObject{["kind"]=kind,["limit"]=limit});
                result["sdk_public_api"]=new JObject{["world_builder_api_loaded"]=VrchatTools.FindType("VRC.SDK3.Editor.IVRCSdkWorldBuilderApi")!=null,["avatar_builder_api_loaded"]=VrchatTools.FindType("VRC.SDK3A.Editor.IVRCSdkAvatarBuilderApi")!=null,["validation_performed"]=false,["note"]="Availability observation only. Use SDK Builder for authoritative validation and actual build."};
                if(a["artifact_path"]!=null)result["local_build_artifact"]=FileSize(a);
            }
            return result;
        }
    }
}
