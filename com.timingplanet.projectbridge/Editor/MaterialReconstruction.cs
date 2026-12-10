using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    // Standard shader metallic workflow. Never change existing texture importer settings here.
    internal static class MaterialReconstruction
    {
        static void Confirm(JObject a){ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");if(Lightmapping.isRunning)throw new InvalidOperationException("Wait for lighting bake to finish");}
        static Texture2D Texture(JObject a,string key){return a[key]==null?null:EditorOps.Load<Texture2D>(a,key);}
        static void CheckLinear(Texture2D t,string role){if(t==null)return;var importer=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;if(importer==null||importer.sRGBTexture||importer.textureType==TextureImporterType.NormalMap)throw new ArgumentException(role+" requires a linear non-normal TextureImporter: "+AssetDatabase.GetAssetPath(t)+". Inspect asset_importer, then with user confirmation configure settings {srgb:false, texture_type:Default} using the exact GUID. Current: "+(importer==null?"no TextureImporter":("srgb="+importer.sRGBTexture+", texture_type="+importer.textureType)));}
        // GPU readback avoids enabling Read/Write on existing imported assets.
        static Color32[] ReadLinear(Texture2D source,int width,int height)
        {
            var old=RenderTexture.active;var target=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);Texture2D copy=null;bool oldSrgb=GL.sRGBWrite;
            try{GL.sRGBWrite=false;Graphics.Blit(source,target);RenderTexture.active=target;copy=new Texture2D(width,height,TextureFormat.RGBA32,false,true);copy.ReadPixels(new Rect(0,0,width,height),0,0);copy.Apply();return copy.GetPixels32();}
            finally{GL.sRGBWrite=oldSrgb;RenderTexture.active=old;RenderTexture.ReleaseTemporary(target);if(copy!=null)Object.DestroyImmediate(copy);}
        }
        internal static byte[] PackChannels(Color32[] metal,Color32[] rough,int count,float metallic,float smoothness)
        {
            var bytes=new byte[checked(count*4)];for(int i=0;i<count;i++){bytes[4*i]=metal==null?(byte)Mathf.RoundToInt(metallic*255):metal[i].r;bytes[4*i+3]=rough==null?(byte)Mathf.RoundToInt(smoothness*255):(byte)(255-rough[i].r);}return bytes;
        }
        internal static JObject Create(string path,Texture2D diffuse,Texture2D normal,Texture2D ao,Texture2D rough,Texture2D metal,float metallic=0,float smoothness=.3f)
        {
            EditorOps.AssetPath(new JObject{["path"]=path},"path",".mat",true);if(diffuse==null)throw new ArgumentException("Diffuse texture required");
            if(metallic<0||metallic>1||smoothness<0||smoothness>1)throw new ArgumentException("Metallic and smoothness must be 0–1");
            if(normal!=null&&(!(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) is TextureImporter ni)||ni.textureType!=TextureImporterType.NormalMap))throw new ArgumentException("Normal texture must be imported as NormalMap: "+AssetDatabase.GetAssetPath(normal)+". Inspect asset_importer; confirmed settings {texture_type:NormalMap, srgb:false} using exact GUID.");
            CheckLinear(rough,"Roughness");CheckLinear(metal,"Metalness");CheckLinear(ao,"Occlusion");var shader=Shader.Find("Standard");if(shader==null)throw new InvalidOperationException("Built-in Standard shader unavailable");
            string packedPath=null;Texture2D packed=null;Material material=null;var created=new List<string>();
            try{
                if(rough!=null||metal!=null){
                    var source=rough!=null?rough:metal;int width=Math.Min(2048,source.width),height=Math.Min(2048,source.height);
                    if(width<1||height<1)throw new InvalidOperationException("Invalid source texture dimensions");
                    if(rough!=null&&metal!=null&&((long)rough.width*metal.height!=(long)metal.width*rough.height))throw new ArgumentException("Roughness and metallic maps must have matching aspect ratios");
                    packedPath=path.Substring(0,path.Length-4)+"-metallic-smoothness.png";EditorOps.AssetPath(new JObject{["path"]=packedPath},"path",".png",true);
                    var bytes=PackChannels(metal==null?null:ReadLinear(metal,width,height),rough==null?null:ReadLinear(rough,width,height),width*height,metallic,smoothness);
                    var output=new Texture2D(width,height,TextureFormat.RGBA32,false,true);byte[] png;
                    try{output.LoadRawTextureData(bytes);output.Apply();png=output.EncodeToPNG();if(png==null||png.Length==0)throw new InvalidOperationException("Metallic map encoding failed");}finally{Object.DestroyImmediate(output);}
                    using(var file=new FileStream(packedPath,FileMode.CreateNew,FileAccess.Write,FileShare.None)){created.Add(packedPath);file.Write(png,0,png.Length);}
                    AssetDatabase.ImportAsset(packedPath,ImportAssetOptions.ForceSynchronousImport);
                    var importer=AssetImporter.GetAtPath(packedPath) as TextureImporter;if(importer==null)throw new InvalidOperationException("Packed texture importer unavailable");importer.sRGBTexture=false;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=false;importer.textureCompression=TextureImporterCompression.Compressed;importer.maxTextureSize=Mathf.Clamp(Mathf.NextPowerOfTwo(Math.Max(width,height)),32,2048);importer.SaveAndReimport();
                    packed=AssetDatabase.LoadAssetAtPath<Texture2D>(packedPath);if(packed==null)throw new InvalidOperationException("Packed texture import failed");
                }
                material=new Material(shader);material.SetTexture("_MainTex",diffuse);material.SetFloat("_Metallic",metallic);material.SetFloat("_Glossiness",smoothness);
                if(normal!=null){material.SetTexture("_BumpMap",normal);material.EnableKeyword("_NORMALMAP");}if(ao!=null)material.SetTexture("_OcclusionMap",ao);
                if(packed!=null){material.SetTexture("_MetallicGlossMap",packed);material.SetFloat("_GlossMapScale",1);material.SetFloat("_SmoothnessTextureChannel",0);material.EnableKeyword("_METALLICGLOSSMAP");}
                AssetDatabase.CreateAsset(material,path);created.Add(path);AssetDatabase.SaveAssetIfDirty(material);
                return new JObject{["material"]=EditorOps.Info(material),["packed_map"]=packedPath,["created_paths"]=new JArray(created),["packing"]="metallic in red, 1 - roughness in alpha, linear, max 2048; constants used for absent maps"};
            }catch(Exception ex){if(material!=null&&!EditorUtility.IsPersistent(material))Object.DestroyImmediate(material);throw new InvalidOperationException(ex.Message+"; created paths (inspect before retry): "+string.Join(", ",created),ex);}
        }
        static GameObject Model(JObject a){var path=EditorOps.AssetPath(a,"model_path",null);if(!(AssetImporter.GetAtPath(path) is ModelImporter))throw new ArgumentException("An imported model asset is required");return EditorOps.Load<GameObject>(a,"model_path");}
        // Ordinal renderer index is deterministic for the observed imported model; require exact path and slot counts again before mutation.
        static string Relative(Transform root,Transform target){var names=new Stack<string>();for(var t=target;t!=root;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static JObject Inventory(GameObject model)
        {
            var renderers=model.GetComponentsInChildren<Renderer>(true);return new JObject{["model_path"]=AssetDatabase.GetAssetPath(model),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(model)),["renderers"]=new JArray(renderers.Select((r,i)=>new JObject{["index"]=i,["path"]=Relative(model.transform,r.transform),["type"]=r.GetType().Name,["materials"]=new JArray(r.sharedMaterials.Select((m,j)=>new JObject{["slot"]=j,["name"]=m==null?null:m.name,["path"]=AssetDatabase.GetAssetPath(m)}))}))};
        }
        internal static JObject CreatePrefab(GameObject model,string path,JArray assignments)
        {
            EditorOps.AssetPath(new JObject{["path"]=path},"path",".prefab",true);var source=model.GetComponentsInChildren<Renderer>(true);if(assignments==null||assignments.Count<1||assignments.Count>256)throw new ArgumentException("Provide 1–256 renderer slot assignments");
            var used=new HashSet<string>();var changes=new List<(int renderer,int slot,Material material)>();
            foreach(var item in assignments){if(!(item is JObject row)||row.Properties().Any(p=>!new[]{"renderer","renderer_path","slot","material_path"}.Contains(p.Name))||row["renderer"]?.Type!=JTokenType.Integer||row["slot"]?.Type!=JTokenType.Integer||row["renderer_path"]?.Type!=JTokenType.String||row["material_path"]?.Type!=JTokenType.String)throw new ArgumentException("Each assignment needs renderer (index), renderer_path (exact relative path, empty for root), slot and material_path; use both identifiers from inspect_model to detect stale renderer ordering");int r=row.Value<int>("renderer"),s=row.Value<int>("slot");if(r<0||r>=source.Length||Relative(model.transform,source[r].transform)!=row.Value<string>("renderer_path")||s<0||s>=source[r].sharedMaterials.Length||!used.Add(r+":"+s))throw new ArgumentException("Stale or duplicate renderer/slot assignment; inspect model again");changes.Add((r,s,EditorOps.Load<Material>(row,"material_path")));}
            var preview=EditorSceneManager.NewPreviewScene();GameObject instance=null;
            try{instance=PrefabUtility.InstantiatePrefab(model,preview) as GameObject;if(instance==null)throw new InvalidOperationException("Model instantiation failed");var renderers=instance.GetComponentsInChildren<Renderer>(true);if(renderers.Length!=source.Length)throw new InvalidOperationException("Instantiated renderer count differs");foreach(var change in changes){var r=renderers[change.renderer];if(Relative(instance.transform,r.transform)!=Relative(model.transform,source[change.renderer].transform))throw new InvalidOperationException("Instantiated renderer order differs");var materials=r.sharedMaterials;materials[change.slot]=change.material;r.sharedMaterials=materials;PrefabUtility.RecordPrefabInstancePropertyModifications(r);}var saved=PrefabUtility.SaveAsPrefabAsset(instance,path,out bool ok);if(!ok||saved==null)throw new InvalidOperationException("Prefab save failed; inspect destination");return new JObject{["prefab"]=EditorOps.Info(saved),["assigned_slots"]=changes.Count,["root_local_rotation"]=ToolCatalog.V(saved.transform.localEulerAngles),["root_local_scale"]=ToolCatalog.V(saved.transform.localScale),["note"]="New prefab variant; original model and materials are unchanged. No scene instance retained."};}
            finally{if(instance!=null)Object.DestroyImmediate(instance);EditorSceneManager.ClosePreviewScene(preview);}
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="inspect_model")return Inventory(Model(a));Confirm(a);
            if(action=="create_pbr")return Create(EditorOps.AssetPath(a,"path",".mat",true),Texture(a,"diffuse_path"),Texture(a,"normal_path"),Texture(a,"occlusion_path"),Texture(a,"roughness_path"),Texture(a,"metallic_path"),a["metallic"]==null?0:EditorOps.Number(a["metallic"]),a["smoothness"]==null?.3f:EditorOps.Number(a["smoothness"]));
            var model=Model(a);if(a.Value<string>("expected_guid")!=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(model)))throw new ArgumentException("Model GUID mismatch");return CreatePrefab(model,ToolCatalog.Required(a,"path"),a["assignments"] as JArray);
        }
        // Only a single recognized map set and a single source material may be reconstructed automatically.
        internal static JObject TryModel(string dest,JArray files,JArray warnings)
        {
            var modelFile=files.OfType<JObject>().SingleOrDefault(f=>f.Value<string>("role")=="model");if(modelFile==null)return null;
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(dest+"/"+modelFile.Value<string>("path"));if(model==null)return null;
            var renderers=model.GetComponentsInChildren<Renderer>(true);var slots=renderers.SelectMany(r=>r.sharedMaterials).ToArray();if(slots.Length==0||slots.Length>256||slots.Any(m=>m==null)||slots.Distinct().Count()!=1){warnings.Add("Automatic model reconstruction skipped: source uses multiple or missing material slots; inspect_model and create_model_prefab support explicit assignment.");return null;}
            var maps=new Dictionary<string,string>();string stem=null;var aliases=new Dictionary<string,string>{{"diff","diff"},{"diffuse","diff"},{"albedo","diff"},{"nor_gl","nor_gl"},{"normal_gl","nor_gl"},{"ao","ao"},{"rough","rough"},{"roughness","rough"},{"metal","metal"},{"metallic","metal"}};
            foreach(var f in files.OfType<JObject>().Where(f=>f.Value<string>("role")=="model_dependency")){
                string relative=f.Value<string>("path"),name=Path.GetFileNameWithoutExtension(relative).ToLowerInvariant();name=System.Text.RegularExpressions.Regex.Replace(name,@"_[1248]k$","");var suffix=aliases.Keys.OrderByDescending(k=>k.Length).FirstOrDefault(k=>name.EndsWith("_"+k,StringComparison.Ordinal));if(suffix==null)continue;
                string prefix=name.Substring(0,name.Length-suffix.Length-1);if((stem!=null&&stem!=prefix)||maps.ContainsKey(aliases[suffix])){warnings.Add("Automatic model reconstruction skipped: ambiguous texture sets.");return null;}stem=prefix;maps.Add(aliases[suffix],dest+"/"+relative);
            }
            if(!maps.ContainsKey("diff")){warnings.Add("Automatic model reconstruction skipped: no unambiguous diffuse map name.");return null;}
            foreach(var pair in maps){if(!(AssetImporter.GetAtPath(pair.Value) is TextureImporter ti)){warnings.Add("Automatic model reconstruction skipped: dependency is not a texture.");return null;}if(pair.Key=="nor_gl")ti.textureType=TextureImporterType.NormalMap;else ti.sRGBTexture=pair.Key=="diff";ti.SaveAndReimport();}
            Texture2D Map(string role)=>maps.TryGetValue(role,out string p)?AssetDatabase.LoadAssetAtPath<Texture2D>(p):null;
            model=AssetDatabase.LoadAssetAtPath<GameObject>(dest+"/"+modelFile.Value<string>("path"));if(model==null)throw new InvalidOperationException("Model unavailable after texture reimport");renderers=model.GetComponentsInChildren<Renderer>(true);
            string matPath=dest+"/TPMCP-model.mat";var mat=Create(matPath,Map("diff"),Map("nor_gl"),Map("ao"),Map("rough"),Map("metal"));
            var assignments=new JArray();for(int i=0;i<renderers.Length;i++)for(int j=0;j<renderers[i].sharedMaterials.Length;j++)assignments.Add(new JObject{["renderer"]=i,["renderer_path"]=Relative(model.transform,renderers[i].transform),["slot"]=j,["material_path"]=matPath});
            var prefab=CreatePrefab(model,dest+"/TPMCP-model.prefab",assignments);return new JObject{["material_result"]=mat,["prefab_result"]=prefab,["note"]="Single source material and recognized single texture set; inspect visual result before use."};
        }
    }
}
