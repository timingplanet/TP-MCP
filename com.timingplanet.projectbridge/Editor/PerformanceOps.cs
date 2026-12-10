using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class PerformanceOps
    {
        private static long Triangles(Mesh mesh)
        {
            if (mesh == null) return 0;
            long total = 0;
            for (int i=0;i<mesh.subMeshCount;i++) if (mesh.GetTopology(i)==MeshTopology.Triangles) total += mesh.GetIndexCount(i)/3;
            return total;
        }
        private static Mesh MeshFor(Renderer r) => r is SkinnedMeshRenderer skin ? skin.sharedMesh : r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : null;
        private static JObject Asset(Object asset) => new JObject { ["name"] = asset.name, ["id"] = asset.GetInstanceID(), ["path"] = AssetDatabase.GetAssetPath(asset) };
        internal static JObject Run(string action,JObject a)
        {
            if(action.StartsWith("benchmark_",StringComparison.Ordinal))return RuntimeBenchmark.Run(action,a);
            if(action=="inventory"||action=="readiness"||action=="artifact_size")return PerformanceInventory.Run(action,a);
            if (action == "texture")
            {
                string path=ToolCatalog.Required(a,"path"); var texture=AssetDatabase.LoadAssetAtPath<Texture>(path);
                if(texture==null)throw new ArgumentException("Texture asset not found.");
                var result=Asset(texture);result["width"]=texture.width;result["height"]=texture.height;result["editor_native_bytes"]=Profiler.GetRuntimeMemorySizeLong(texture);
                if(AssetImporter.GetAtPath(path) is TextureImporter importer)
                {
                    var android=importer.GetPlatformTextureSettings("Android");result["readable"]=importer.isReadable;result["mipmaps"]=importer.mipmapEnabled;result["default_max_size"]=importer.maxTextureSize;result["android_override"]=android.overridden;result["android_configured_max_size"]=android.maxTextureSize;result["android_configured_format"]=android.format.ToString();
                }
                result["note"]="Current editor asset size and importer configuration, not measured Android/Quest build memory.";return result;
            }
            int limit=ToolCatalog.Limit(a,20,100); bool activeOnly=a.Value<bool?>("active_only")==true;
            var root=a["id"]==null?null:ToolCatalog.FindObject(a.Value<int>("id"));
            var objects=(root==null?ToolCatalog.Objects():root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject)).Where(go=>!activeOnly||go.activeInHierarchy).ToArray();
            var renderers=objects.SelectMany(go=>go.GetComponents<Renderer>()).Where(r=>!activeOnly||r.enabled).ToArray();
            var rows=new List<JObject>();var materials=new HashSet<Material>();var meshes=new Dictionary<Mesh,long>();var textures=new HashSet<Texture>();long totalTriangles=0,slots=0;
            foreach(var r in renderers)
            {
                var mesh=MeshFor(r);long triangles=0;if(mesh!=null&&!meshes.TryGetValue(mesh,out triangles)){triangles=Triangles(mesh);meshes.Add(mesh,triangles);}totalTriangles+=triangles;
                var shared=r.sharedMaterials;slots+=shared.Length;foreach(var m in shared)if(m!=null)materials.Add(m);
                rows.Add(new JObject{["id"]=r.GetInstanceID(),["object_id"]=r.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(r.gameObject),["type"]=r.GetType().Name,["enabled"]=r.enabled,["active"]=r.gameObject.activeInHierarchy,["triangles"]=triangles,["material_slots"]=shared.Length});
            }
            foreach(var m in materials)if(m.shader!=null)foreach(string name in m.GetTexturePropertyNames()){var t=m.GetTexture(name);if(t!=null)textures.Add(t);}
            var textureRows=textures.Select(t=>{var row=Asset(t);row["width"]=t.width;row["height"]=t.height;row["editor_native_bytes"]=Profiler.GetRuntimeMemorySizeLong(t);return row;}).OrderByDescending(t=>t.Value<long>("editor_native_bytes")).ToArray();
            var lights=objects.SelectMany(go=>go.GetComponents<Light>()).Where(l=>!activeOnly||l.enabled).ToArray();var mirrorType=VrchatTools.FindType("VRC.SDK3.Components.VRCMirrorReflection","VRC.SDKBase.VRC_MirrorReflection");
            var mirrors=mirrorType==null?Array.Empty<Component>():objects.SelectMany(go=>go.GetComponents(mirrorType)).Where(c=>!activeOnly||((!(c is Behaviour b)||b.enabled) && (c.GetComponents<Renderer>().Length==0 || c.GetComponents<Renderer>().Any(r=>r.enabled)))).ToArray();
            return new JObject{["scope"]=root==null?"active_scene":ToolCatalog.HierarchyPath(root),["active_only"]=activeOnly,["objects"]=objects.Length,["renderers"]=renderers.Length,["mesh_renderers"]=renderers.Count(r=>r is MeshRenderer||r is SkinnedMeshRenderer),["skinned_renderers"]=renderers.Count(r=>r is SkinnedMeshRenderer),["triangle_instances"]=totalTriangles,["unique_meshes"]=meshes.Count,["material_slots"]=slots,["unique_materials"]=materials.Count,["unique_referenced_textures"]=textures.Count,["referenced_texture_editor_native_bytes"]=textureRows.Sum(t=>t.Value<long>("editor_native_bytes")),["lights"]=lights.Length,["non_baked_lights"]=lights.Count(l=>l.lightmapBakeType!=LightmapBakeType.Baked),["shadow_lights"]=lights.Count(l=>l.shadows!=LightShadows.None),["mirrors"]=mirrors.Length,["top_geometry"]=new JArray(rows.OrderByDescending(r=>r.Value<long>("triangles")).Take(limit)),["top_material_slots"]=new JArray(rows.OrderByDescending(r=>r.Value<long>("material_slots")).Take(limit).Select(r=>r.DeepClone())),["top_textures"]=new JArray(textureRows.Take(limit)),["note"]="Static inventory only. Triangle topology counted per renderer instance; no LOD/culling, batching, draw-call, particle, lightmap, or actual VRChat/Quest performance estimate. Texture memory is editor-native, not GPU/build memory. No assets modified."};
        }
    }
}
