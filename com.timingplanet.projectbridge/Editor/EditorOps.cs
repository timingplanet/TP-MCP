using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class EditorOps
    {
        internal static string AssetPath(JObject a, string key, string extension, bool create = false)
        {
            string path = ToolCatalog.Required(a, key);
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.Contains("\\") || path.Split('/').Any(s => !DeveloperWorkflowPolicy.SafeAssetSegment(s)) || (extension != null && !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Use a valid Assets-relative path ending in " + extension);
            var root = Path.GetFullPath(Application.dataPath); var full = Path.GetFullPath(Path.Combine(root,path.Substring(7)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar,StringComparison.Ordinal)) throw new ArgumentException("Path outside Assets");
            for (string current=full;current!=null;current=Path.GetDirectoryName(current)) { if ((File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0) throw new ArgumentException("Linked asset paths not supported"); if(current==root)break; }
            if (create)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) != null || Directory.Exists(path) || File.Exists(path) || File.Exists(path + ".meta")) throw new ArgumentException("Asset already exists: " + path);
                var folder = Path.GetDirectoryName(path).Replace('\\','/');
                if (!AssetDatabase.IsValidFolder(folder)) throw new ArgumentException("Create the folder first: " + folder);
            }
            return path;
        }
        internal static T Load<T>(JObject a, string key) where T : Object
        {
            var path = AssetPath(a,key,null); var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new ArgumentException("Asset not found or wrong type: " + path); return asset;
        }
        internal static JObject Info(Object obj) => new JObject { ["id"] = obj.GetInstanceID(), ["name"] = obj.name, ["type"] = obj.GetType().FullName, ["path"] = AssetDatabase.GetAssetPath(obj) };
        internal static JObject Atomic(string label, Func<JObject> run)
        {
            ToolCatalog.Write(); Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName(label);
            try { var result = run(); Undo.CollapseUndoOperations(group); return result; }
            catch { Undo.RevertAllDownToGroup(group); throw; }
        }
        internal static void Dirty(Object obj)
        {
            EditorUtility.SetDirty(obj);
            if (obj is Component c) { PrefabUtility.RecordPrefabInstancePropertyModifications(c); EditorSceneManager.MarkSceneDirty(c.gameObject.scene); }
        }
        internal static Color ColorValue(JToken v)
        {
            if (!(v is JArray arr) || (arr.Count != 3 && arr.Count != 4)) throw new ArgumentException("Color requires RGB or RGBA numbers");
            return new Color(Number(arr[0]),Number(arr[1]),Number(arr[2]),arr.Count == 4 ? Number(arr[3]) : 1f);
        }
        internal static float Number(JToken v)
        {
            if (v == null || (v.Type != JTokenType.Integer && v.Type != JTokenType.Float)) throw new ArgumentException("Expected number"); float n = v.Value<float>(); if (float.IsNaN(n) || float.IsInfinity(n)) throw new ArgumentException("Non-finite number"); return n;
        }
        internal static JArray ColorJson(Color c) => new JArray(c.r,c.g,c.b,c.a);
        internal static JObject MaterialTool(string action, JObject a)
        {
            if(action=="inspect_slot"){var r=ClipOps.ResolveRenderer(ToolCatalog.RequiredId(a,"id"));int slot=a.Value<int?>("slot")??0;var mats=r.sharedMaterials;if(slot<0||slot>=mats.Length)throw new ArgumentException("Material slot out of range");return mats[slot]==null?new JObject{["slot"]=slot,["missing"]=true}:MaterialInspection(mats[slot],a);}
            if (action == "create")
            {
                ToolCatalog.Write(); string path = AssetPath(a,"path",".mat",true); var shader = Shader.Find(a.Value<string>("shader") ?? "Standard"); if (shader == null) throw new ArgumentException("Shader not found");
                var mat = new Material(shader);try{if(a["properties"]!=null)ApplyProperties(mat,a);AssetDatabase.CreateAsset(mat,path);return MaterialMutation(mat,a);}catch{if(!EditorUtility.IsPersistent(mat))Object.DestroyImmediate(mat);throw;}
            }
            if(action=="duplicate")
            {
                ToolCatalog.Write(); var source=Load<Material>(a,"source_path"); var path=AssetPath(a,"path",".mat",true);
                var copy=new Material(source);
                try { AssetDatabase.CreateAsset(copy,path); return MaterialMutation(copy,a); }
                catch { if(!EditorUtility.IsPersistent(copy))Object.DestroyImmediate(copy); throw; }
            }
            var m = Load<Material>(a,"path"); if (action == "inspect") return MaterialInspection(m,a);
            if(action=="set_many")return Atomic("TP-MCP edit material properties",()=>{Undo.RecordObject(m,"Edit material properties");ApplyProperties(m,a);Dirty(m);return MaterialMutation(m,a);});
            if(action=="assign_many")
            {
                bool all=a.Value<bool?>("all_slots")==true;int slot=a.Value<int?>("slot")??0;
                if(all&&a["slot"]!=null)throw new ArgumentException("Choose slot or all_slots");
                if((a["ids"]==null)==(a["root_id"]==null))throw new ArgumentException("Choose ids or root_id");
                var renderers=a["ids"]!=null?((JArray)a["ids"]).Values<int>().Select(id=>ClipOps.ResolveRenderer(id)).Distinct().ToArray():ToolCatalog.FindObject(a.Value<int>("root_id")).GetComponentsInChildren<Renderer>(true);
                if(renderers.Length<1||renderers.Length>256)throw new ArgumentException("Assign 1–256 renderers");
                foreach(var r in renderers)if(r.sharedMaterials.Length==0||(!all&&(slot<0||slot>=r.sharedMaterials.Length)))throw new ArgumentException("Material slot unavailable on "+r.gameObject.name);
                return Atomic("TP-MCP bulk assign material",()=>{
                    int slots=0;foreach(var r in renderers){var mats=r.sharedMaterials;Undo.RecordObject(r,"Assign material");if(all){for(int i=0;i<mats.Length;i++)mats[i]=m;slots+=mats.Length;}else{mats[slot]=m;slots++;}r.sharedMaterials=mats;Dirty(r);}
                    return new JObject{["assigned_renderers"]=renderers.Length,["assigned_slots"]=slots,["material_path"]=AssetDatabase.GetAssetPath(m)};
                });
            }
            if(action=="set_emission")return Atomic("TP-MCP set emission",()=>{
                if(!IsStandard(m))throw new ArgumentException("set_emission supports Standard and Standard (Specular setup); use shader-specific properties for custom shaders");
                var color=ColorValue(a["value"]);string gi=a.Value<string>("emission_gi")??"preserve";
                if(color.r<0||color.g<0||color.b<0)throw new ArgumentException("Emission RGB must be nonnegative HDR values");
                Undo.RecordObject(m,"Set Standard emission");
                if(gi!="preserve")
                {
                    var flags=m.globalIlluminationFlags&~(MaterialGlobalIlluminationFlags.BakedEmissive|MaterialGlobalIlluminationFlags.RealtimeEmissive);
                    if(gi=="baked")flags|=MaterialGlobalIlluminationFlags.BakedEmissive;
                    else if(gi=="realtime")flags|=MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    else if(gi!="none")throw new ArgumentException("Unknown emission_gi");
                    m.globalIlluminationFlags=flags;
                }
                m.SetColor("_EmissionColor",color);SyncStandard(m);Dirty(m);
                var result=MaterialMutation(m,a,"_EmissionColor");result["emission_gi_flags"]=m.globalIlluminationFlags.ToString();return result;
            });
            if(action=="set_mode")return Atomic("Bridge material mode",()=>{
                if(!IsStandard(m))throw new ArgumentException("set_mode supports the built-in Standard and Standard (Specular setup) shaders only");
                string mode=ToolCatalog.Required(a,"mode");int n=Array.IndexOf(new[]{"opaque","cutout","fade","transparent"},mode);
                if(n<0)throw new ArgumentException("Invalid Standard rendering mode");
                Undo.RecordObject(m,"Set material mode");m.SetFloat("_Mode",n);SyncStandard(m,true);Dirty(m);return MaterialMutation(m,a);
            });
            if (action == "assign") return Atomic("Bridge assign material", () => {
                var r = ClipOps.ResolveRenderer(ToolCatalog.RequiredId(a,"id"));
                var materials = r.sharedMaterials; int slot = a.Value<int?>("slot") ?? 0; if (slot < 0 || slot >= materials.Length) throw new ArgumentException("Material slot out of range");
                Undo.RecordObject(r,"Assign material"); materials[slot] = m; r.sharedMaterials = materials; Dirty(r); var result=ToolCatalog.ComponentMutationResult(r,a);result["slot"]=slot;result["material_path"]=AssetDatabase.GetAssetPath(m);return result;
            });
            return Atomic("Bridge edit material", () => {
                string key=ToolCatalog.Required(a,"property");
                // Unity stores texture scale/offset separately from declared shader properties.
                if(key.EndsWith("_ST",StringComparison.Ordinal))
                {
                    string textureKey=key.Substring(0,key.Length-3);
                    if(!(a["value"] is JArray st)||st.Count!=4||!IsTexture(m,textureKey)||a["tiling"]!=null||a["offset"]!=null)throw new ArgumentException("Texture _ST requires [scaleX,scaleY,offsetX,offsetY] for a declared texture property");
                    Undo.RecordObject(m,"Edit texture scale/offset");m.SetTextureScale(textureKey,new Vector2(Number(st[0]),Number(st[1])));m.SetTextureOffset(textureKey,new Vector2(Number(st[2]),Number(st[3])));
                }
                else
                {
                    Undo.RecordObject(m,"Edit material");ApplyMaterialProperty(m,key,a);
                }
                if(a.Value<bool?>("sync_keywords")!=false)SyncStandard(m,key=="_Mode");
                Dirty(m);return MaterialMutation(m,a,key);
            });
        }
        static void ApplyProperties(Material m,JObject a)
        {
            if(!(a["properties"] is JObject values)||values.Count<1||values.Count>64)throw new ArgumentException("properties must contain 1–64 shader properties");
            foreach(var entry in values.Properties())
            {
                string key=entry.Name;
                if(key.EndsWith("_ST",StringComparison.Ordinal))
                {
                    string textureKey=key.Substring(0,key.Length-3);
                    if(!(entry.Value is JArray st)||st.Count!=4||!IsTexture(m,textureKey))throw new ArgumentException("Texture _ST requires [scaleX,scaleY,offsetX,offsetY] for a declared texture property");
                    m.SetTextureScale(textureKey,new Vector2(Number(st[0]),Number(st[1])));m.SetTextureOffset(textureKey,new Vector2(Number(st[2]),Number(st[3])));
                }
                else ApplyMaterialProperty(m,key,new JObject{["value"]=entry.Value.DeepClone()});
            }
            if(a.Value<bool?>("sync_keywords")!=false)SyncStandard(m,values["_Mode"]!=null);
        }
        static bool IsStandard(Material m)=>m.shader!=null&&(m.shader.name=="Standard"||m.shader.name=="Standard (Specular setup)");
        static bool IsTexture(Material m,string key)
        {
            int index=m.shader==null?-1:m.shader.FindPropertyIndex(key);
            return index>=0&&m.shader.GetPropertyType(index)==UnityEngine.Rendering.ShaderPropertyType.Texture;
        }
        static Vector2 TextureVector(JToken value)
        {
            if(!(value is JArray v)||v.Count!=2)throw new ArgumentException("Texture tiling/offset requires two numbers");
            return new Vector2(Number(v[0]),Number(v[1]));
        }
        internal static void ApplyMaterialProperty(Material m,string key,JObject a)
        {
            int index=m.shader==null?-1:m.shader.FindPropertyIndex(key);
            if(index<0)throw new ArgumentException("Shader property not found: "+key+". Inspect the material for supported properties.");
            var type=m.shader.GetPropertyType(index);var val=a["value"];
            if((a["tiling"]!=null||a["offset"]!=null)&&type!=UnityEngine.Rendering.ShaderPropertyType.Texture)throw new ArgumentException("tiling/offset require a texture property");
            if(val==null&&a["tiling"]==null&&a["offset"]==null)throw new ArgumentException("Provide value, tiling or offset");
            switch(type)
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color:m.SetColor(key,ColorValue(val));break;
                case UnityEngine.Rendering.ShaderPropertyType.Vector:
                    if(!(val is JArray vec)||vec.Count!=4)throw new ArgumentException("Expected 4 numbers");
                    m.SetVector(key,new Vector4(Number(vec[0]),Number(vec[1]),Number(vec[2]),Number(vec[3])));break;
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range:
                    float number=Number(val);
                    if(IsStandard(m)&&key=="_Mode"&&(number<0||number>3||number!=Mathf.Floor(number)))throw new ArgumentException("Standard _Mode must be 0–3; prefer set_mode");
                    m.SetFloat(key,number);break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    Vector2? tiling=a["tiling"]==null?(Vector2?)null:TextureVector(a["tiling"]);
                    Vector2? offset=a["offset"]==null?(Vector2?)null:TextureVector(a["offset"]);
                    if(val!=null)
                    {
                        if(val.Type!=JTokenType.Null&&val.Type!=JTokenType.String)throw new ArgumentException("Texture value must be a path, empty string or null");
                        string path=val.Type==JTokenType.Null?null:val.Value<string>();if(string.Equals(path,"null",StringComparison.Ordinal))path=null;
                        var tex=string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<Texture>(path);
                        if(!string.IsNullOrEmpty(path)&&tex==null)throw new ArgumentException("Texture asset not found: "+path+". Use null or an empty string to clear.");
                        m.SetTexture(key,tex);
                    }
                    if(tiling.HasValue)m.SetTextureScale(key,tiling.Value);
                    if(offset.HasValue)m.SetTextureOffset(key,offset.Value);
                    break;
                default:throw new ArgumentException("Unsupported shader property type");
            }
        }
        // Only synchronize the built-in Standard family. Never guess keyword conventions for custom shaders.
        internal static void SyncStandard(Material m,bool syncMode=false)
        {
            if(!IsStandard(m))return;
            bool Has(string key)=>m.HasProperty(key)&&m.GetTexture(key)!=null;
            void Keyword(string key,bool enabled){if(enabled)m.EnableKeyword(key);else m.DisableKeyword(key);}
            Keyword("_NORMALMAP",Has("_BumpMap")||Has("_DetailNormalMap"));
            Keyword("_METALLICGLOSSMAP",Has("_MetallicGlossMap"));
            Keyword("_SPECGLOSSMAP",Has("_SpecGlossMap"));
            Keyword("_PARALLAXMAP",Has("_ParallaxMap"));
            Keyword("_DETAIL_MULX2",Has("_DetailAlbedoMap")||Has("_DetailNormalMap"));
            Keyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A",m.HasProperty("_SmoothnessTextureChannel")&&m.GetFloat("_SmoothnessTextureChannel")==1);
            if(m.HasProperty("_EmissionColor"))
            {
                // Emission visibility is independent of whether the material contributes to GI.
                // A fresh Standard material can have only EmissiveIsBlack set; Fixup alone
                // does not reliably clear that flag when a script assigns an HDR color.
                bool emits=m.GetColor("_EmissionColor").maxColorComponent>0f;
                var flags=m.globalIlluminationFlags;
                m.globalIlluminationFlags=emits?flags&~MaterialGlobalIlluminationFlags.EmissiveIsBlack:flags|MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                Keyword("_EMISSION",emits);
            }
            if(!syncMode)return;
            int mode=(int)m.GetFloat("_Mode");
            if(mode<0||mode>3)throw new ArgumentException("Invalid Standard rendering mode");
            m.SetOverrideTag("RenderType",mode==0?"":mode==1?"TransparentCutout":"Transparent");
            m.SetInt("_SrcBlend",(int)(mode==2?UnityEngine.Rendering.BlendMode.SrcAlpha:UnityEngine.Rendering.BlendMode.One));
            m.SetInt("_DstBlend",(int)(mode>=2?UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha:UnityEngine.Rendering.BlendMode.Zero));
            m.SetInt("_ZWrite",mode<2?1:0);
            Keyword("_ALPHATEST_ON",mode==1);Keyword("_ALPHABLEND_ON",mode==2);Keyword("_ALPHAPREMULTIPLY_ON",mode==3);
            m.renderQueue=mode==0?-1:mode==1?(int)UnityEngine.Rendering.RenderQueue.AlphaTest:(int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        static JObject MaterialMutation(Material m,JObject a,string key=null)
        {
            if(a.Value<string>("response_detail")=="full")return MaterialInfo(m);
            var result=new JObject{["id"]=m.GetInstanceID(),["name"]=m.name,["path"]=AssetDatabase.GetAssetPath(m),["shader_keywords"]=new JArray(m.shaderKeywords)};
            if(key!=null)result["changed_property"]=key;
            return result;
        }
        static JObject MaterialInspection(Material m,JObject a)
        {
            if(a["property_names"] is JArray names)
            {
                var info=MaterialInfo(m);var rows=(JArray)info["properties"];var selected=new JArray();
                foreach(string name in names.Values<string>().Distinct(StringComparer.Ordinal))
                {
                    var row=rows.OfType<JObject>().FirstOrDefault(x=>x.Value<string>("name")==name);
                    selected.Add(row==null?new JObject{["name"]=name,["error"]="NOT_FOUND"}:(JObject)row.DeepClone());
                }
                info["properties"]=selected;return info;
            }
            if(a.Value<string>("response_detail")=="compact")return new JObject{["id"]=m.GetInstanceID(),["name"]=m.name,["path"]=AssetDatabase.GetAssetPath(m),["shader"]=m.shader==null?null:m.shader.name,["shader_keywords"]=new JArray(m.shaderKeywords)};
            return MaterialInfo(m);
        }
        private static JObject MaterialInfo(Material m)
        {
            var result = Info(m); var shader=m.shader; result["shader"] = shader==null?null:shader.name; result["shader_supported"]=shader!=null&&shader.isSupported; result["shader_is_error"]=shader!=null&&shader.name=="Hidden/InternalErrorShader"; result["shader_keywords"]=new JArray(m.shaderKeywords); var props = new JArray();
            if(shader==null){result["properties"]=props;return result;}
            for (int i=0; i<Math.Min(m.shader.GetPropertyCount(),200); i++) { string key=m.shader.GetPropertyName(i); var type=m.shader.GetPropertyType(i); var item=new JObject{["name"]=key,["type"]=type.ToString()};
                switch(type) { case UnityEngine.Rendering.ShaderPropertyType.Color: item["value"]=ColorJson(m.GetColor(key)); break; case UnityEngine.Rendering.ShaderPropertyType.Float: case UnityEngine.Rendering.ShaderPropertyType.Range: item["value"]=m.GetFloat(key);break; case UnityEngine.Rendering.ShaderPropertyType.Vector: var v=m.GetVector(key); item["value"]=new JArray(v.x,v.y,v.z,v.w);break; case UnityEngine.Rendering.ShaderPropertyType.Texture: item["value"]=AssetDatabase.GetAssetPath(m.GetTexture(key));var scale=m.GetTextureScale(key);var offset=m.GetTextureOffset(key);item["tiling"]=new JArray(scale.x,scale.y);item["offset"]=new JArray(offset.x,offset.y);break; } props.Add(item); }
            result["properties"]=props; return result;
        }
        // Package paths are AssetDatabase identifiers, never filesystem write destinations.
        // The normal Assets-only write boundary is deliberately unchanged.
        internal static string PackagePrefabId(string path,bool list)
        {
            if(list&&path=="Packages")return null;
            if(string.IsNullOrEmpty(path)||!path.StartsWith("Packages/",StringComparison.Ordinal)||path.Contains("\\"))
                throw new ArgumentException("Use an exact Packages/<package-id> path");
            var parts=path.Split('/');
            if(parts.Length<(list?2:3)||parts.Any(s=>s.Length==0||s=="."||s==".."||s.Any(char.IsControl)||s.IndexOfAny(new[]{':','*','?','"','<','>','|'})>=0))
                throw new ArgumentException("Invalid package asset path");
            if(!list&&!path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Package source must be a .prefab asset");
            return parts[1];
        }
        static string RegisteredPackagePrefabId(string path,bool list)
        {
            var id=PackagePrefabId(path,list);
            if(id!=null&&!UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Any(p=>p.name==id))
                throw new ArgumentException("Package is not registered: "+id);
            return id;
        }
        internal static GameObject LoadPrefabSource(JObject a,bool placement)
        {
            var path=ToolCatalog.Required(a,"path");
            if(!path.StartsWith("Packages/",StringComparison.Ordinal))return Load<GameObject>(a,"path");
            RegisteredPackagePrefabId(path,false);
            if(placement&&a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review installed package prefab, then confirm=true for scene placement");
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(asset==null||!PrefabUtility.IsPartOfPrefabAsset(asset)||AssetDatabase.GetAssetPath(asset)!=path)
                throw new ArgumentException("Registered package prefab not found at exact path: "+path);
            return asset;
        }
        static JObject ListPackagePrefabs(JObject a)
        {
            string path=ToolCatalog.Required(a,"path"),id=RegisteredPackagePrefabId(path,true);
            var packages=new HashSet<string>(UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p=>p.name),StringComparer.Ordinal);
            string query=a.Value<string>("name")??"";
            if(query.Length>200)throw new ArgumentException("Package prefab name filter max 200 characters");
            var rows=AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith(path+"/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)&&
                packages.Contains(p.Split('/')[1])&&(query.Length==0||Path.GetFileNameWithoutExtension(p).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);
            return new JObject{["package"]=id,["total"]=rows.Length,["offset"]=offset,["truncated"]=(long)offset+limit<rows.Length,
                ["items"]=new JArray(rows.Skip(offset).Take(limit).Select(p=>new JObject{["path"]=p,["guid"]=AssetDatabase.AssetPathToGUID(p)}))};
        }
        internal static JObject PrefabTool(string action,JObject a)
        {
            if(PrefabWorkflow.Handles(action))return PrefabWorkflow.Run(action,a);
            if(action=="package_list")return ListPackagePrefabs(a);
            if (action=="inspect") { var go=LoadPrefabSource(a,false);var all=go.GetComponentsInChildren<Transform>(true);int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,100,500);return new JObject{["asset"]=Info(go),["root_local_rotation"]=ToolCatalog.V(go.transform.localEulerAngles),["root_local_scale"]=ToolCatalog.V(go.transform.localScale),["total"]=all.Length,["offset"]=offset,["truncated"]=(long)offset+limit<all.Length,["hierarchy"]=new JArray(all.Skip(offset).Take(limit).Select(t=>ToolCatalog.ObjectListRow(t.gameObject,a)))}; }
            if (action=="instantiate") { var asset=LoadPrefabSource(a,true); if (!PrefabUtility.IsPartOfPrefabAsset(asset)) throw new ArgumentException("Prefab asset required"); int parentId=a.Value<int?>("parent_id")??0;var parent=parentId==0?null:ToolCatalog.FindObject(parentId).transform;var requested=a.Value<string>("name");string instanceName=requested==null?null:ToolCatalog.CreationName(requested,parent,a); var pos=a["position"]==null?(Vector3?)null:ToolCatalog.Vector(a["position"]); var rot=a["rotation"]==null?(Vector3?)null:ToolCatalog.Vector(a["rotation"]); float? yaw=a.Value<float?>("yaw"); if(yaw.HasValue&&(rot.HasValue||ToolCatalog.WorldSpace(a)||float.IsNaN(yaw.Value)||float.IsInfinity(yaw.Value)))throw new ArgumentException("yaw is parent-local and mutually exclusive with rotation"); var scale=a["scale"]==null?(Vector3?)null:ToolCatalog.Vector(a["scale"]); return Atomic("Bridge instantiate prefab",()=>{ var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent==null?SceneManager.GetActiveScene():parent.gameObject.scene); if(go==null)throw new InvalidOperationException("Prefab instantiation failed"); Undo.RegisterCreatedObjectUndo(go,"Instantiate prefab"); if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent prefab");if(instanceName!=null)go.name=instanceName; go.transform.localPosition=asset.transform.localPosition; go.transform.localRotation=asset.transform.localRotation; go.transform.localScale=asset.transform.localScale; ToolCatalog.Place(go.transform,pos,rot,a); if(yaw.HasValue)go.transform.localRotation=Quaternion.AngleAxis(yaw.Value,Vector3.up)*asset.transform.localRotation; if(scale.HasValue)ToolCatalog.ApplyScale(go.transform,scale.Value,a); Dirty(go.transform); var result=ToolCatalog.ObjectMutation(go,a);result["source_root_rotation"]=ToolCatalog.V(asset.transform.localEulerAngles);result["placed_local_rotation"]=ToolCatalog.V(go.transform.localEulerAngles);return result; }); }
            ToolCatalog.Write(); string path=AssetPath(a,"path",".prefab",true); var source=ToolCatalog.FindObject(a.Value<int>("id")); var saved=PrefabUtility.SaveAsPrefabAsset(source,path); if(saved==null)throw new InvalidOperationException("Prefab save failed"); return Info(saved);
        }
        static string PersistentPath(Object x) => (x is AssetImporter importer ? importer.assetPath : AssetDatabase.GetAssetPath(x)) ?? "";
        internal static Object[] DirtyObjects() => Resources.FindObjectsOfTypeAll<Object>()
            .Where(x=>x!=null && EditorUtility.IsPersistent(x) && EditorUtility.IsDirty(x) && PersistentPath(x).StartsWith("Assets/",StringComparison.Ordinal)).ToArray();
        static JArray DescribeDirty(IEnumerable<Object> objects) => new JArray(objects.GroupBy(PersistentPath).OrderBy(g=>g.Key)
                .Select(g=>new JObject{["path"]=g.Key,["guid"]=AssetDatabase.AssetPathToGUID(g.Key),["objects"]=new JArray(g.Select(x=>new JObject{["name"]=x.name,["type"]=x.GetType().FullName,["id"]=x.GetInstanceID()})),["save_action"]="assets.save"}));
        internal static JArray DirtyAssets() => DescribeDirty(DirtyObjects());
        // Only exclude importer-produced runtime objects, never importer settings or authored assets.
        // Shader and generated font atlas dirtiness is commonly reported after Unity compilation.
        static bool GeneratedDirty(Object obj,string path)
        {
            if(obj is AssetImporter)return false;
            var importer=AssetImporter.GetAtPath(path);
            if(importer==null)return false;
            bool shader=obj is Shader&&importer.GetType().Name=="ShaderImporter";
            bool fontAtlas=obj is Texture2D&&AssetDatabase.IsSubAsset(obj)&&importer.GetType().Name=="TrueTypeFontImporter";
            return DeveloperWorkflowPolicy.IsImporterGeneratedDirty(shader,fontAtlas,false);
        }
        internal static JArray DirtyAssetScope(string path)
        {
            var relevant=new HashSet<string>(AssetDatabase.GetDependencies(path,true),StringComparer.Ordinal){path};
            var blocked=new HashSet<string>(StringComparer.Ordinal);
            foreach(var obj in DirtyObjects())
            {
                string dirtyPath=PersistentPath(obj);
                // Never exempt the operation's actual target, or dirty importer settings.
                if(!relevant.Contains(dirtyPath))continue;
                if(!DeveloperWorkflowPolicy.RelevantDirtyBlocks(dirtyPath==path,true,GeneratedDirty(obj,dirtyPath)))continue;
                blocked.Add(dirtyPath);
            }
            return new JArray(blocked.OrderBy(x=>x,StringComparer.Ordinal));
        }
        // Inspect live native object dependencies as well as serialized references. This is a bounded,
        // best-effort check, not a proof that dynamic references do not exist. Unknowns fail closed.
        internal static string DirtyRelation(Object obj,string target)
        {
            if(PersistentPath(obj)==target)return "dirty_target";
            try {
                var dependencies=EditorUtility.CollectDependencies(new[]{obj});
                if(dependencies==null)return "unverified";
                if(dependencies.Any(d=>d!=null&&PersistentPath(d)==target))return "live_dependency";
                using(var serialized=new SerializedObject(obj)){
                    var prop=serialized.GetIterator();int count=0;
                    while(prop.Next(true)){
                        if(++count>100000)return "unverified";
                        if(prop.propertyType==SerializedPropertyType.ObjectReference){var reference=prop.objectReferenceValue;if(reference!=null&&PersistentPath(reference)==target)return "live_dependency";if(reference==null&&prop.objectReferenceInstanceIDValue!=0)return "unverified";}
                    }
                }
                return "no_observed_dependency";
            } catch(Exception){return "unverified";}
        }
        internal static JObject Trash(JObject a, bool preview = false)
        {
            if (!preview) ToolCatalog.Write();
            else if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isPlaying || PlayTransitions.Pending || EditorApplication.isCompiling || EditorApplication.isUpdating) throw new InvalidOperationException("Wait for stable Edit Mode before checking asset cleanup");
            AssetWorkflow.StableInspection();
            if(Lightmapping.isRunning||EnvironmentOps.NativeBakePending||ScriptImports.HasPending||BridgeLogs.NeedsPump||UdonIntegration.CompileScheduled)throw new InvalidOperationException("Wait for lighting bake or script import before cleanup");
            string path=AssetPath(a,"path",null);
            if(!preview && a.Value<bool?>("confirm")!=true)throw new ArgumentException("Explicit confirm=true required to move an asset to trash");
            var ext=Path.GetExtension(path).ToLowerInvariant();bool folder=AssetDatabase.IsValidFolder(path);
            if(folder){if(!Directory.Exists(path)||Directory.EnumerateFileSystemEntries(path).Any())throw new ArgumentException("Only physically empty Assets subfolders can be trashed; recursive folder cleanup is not supported");}
            else if(ext!=".mat"&&ext!=".prefab"&&ext!=".anim"&&ext!=".controller"&&ext!=".asset")throw new ArgumentException("Supported cleanup: materials, prefabs, clips, controllers, standalone TerrainData, VRChat expression menus/parameters and empty folders. Scripts and Udon program assets are excluded");
            var obj=AssetDatabase.LoadMainAssetAtPath(path);
            if(!folder&&(obj==null||(ext==".mat"&&!(obj is Material))||(ext==".prefab"&&!(obj is GameObject))||(ext==".anim"&&!(obj is AnimationClip))||(ext==".controller"&&!(obj is UnityEditor.Animations.AnimatorController))||(ext==".asset"&&!(obj is TerrainData)&&obj.GetType().FullName!="VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu"&&obj.GetType().FullName!="VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters")))throw new ArgumentException("Asset missing or wrong type; .asset cleanup supports TerrainData and VRChat expression assets only");
            var guid=AssetDatabase.AssetPathToGUID(path);
            if(string.IsNullOrEmpty(guid)||(!preview && guid!=ToolCatalog.Required(a,"expected_guid")))throw new InvalidOperationException("Asset identity changed; inspect again");
            string revision=folder?null:AssetWorkflow.Revision(path);
            if(!preview&&a["expected_revision"]!=null&&a.Value<string>("expected_revision")!=revision)throw new InvalidOperationException("Asset revision changed; preview again");
            var dirtyScenes=new JArray();for(int i=0;i<SceneManager.sceneCount;i++){var scene=SceneManager.GetSceneAt(i);if(scene.isDirty||string.IsNullOrEmpty(scene.path))dirtyScenes.Add(new JObject{["name"]=scene.name,["path"]=scene.path});}
            if(dirtyScenes.Count>0)return new JObject{["preview"]=preview,["trashed"]=false,["path"]=path,["guid"]=guid,["blocked_by"]="dirty_scenes",["dirty_scenes"]=dirtyScenes,["dirty_assets"]=DirtyAssets(),["note"]="Save or discard listed dirty/unsaved scenes before cleanup; no asset moved."};
            var dirtyObjects=DirtyObjects();var dirty=DescribeDirty(dirtyObjects);var classified=new JArray();bool scoped=a.Value<bool?>("allow_unrelated_dirty")==true;
            if(dirtyObjects.Length>128)return new JObject{["preview"]=preview,["trashed"]=false,["path"]=path,["guid"]=guid,["blocked_by"]="dirty_assets",["dirty_assets"]=dirty,["note"]="Too many dirty objects for bounded live dependency scan; save or discard relevant content manually."};
            foreach(var d in dirtyObjects){
                string dirtyPath=PersistentPath(d);
                string relation=DirtyRelation(d,path);
                // Importer-generated objects remain subject to saved dependency scanning.
                // Refine uninspectable generated objects with positive saved evidence.
                // A clear saved graph does not prove live references are absent.
                if(relation=="unverified"&&dirtyPath!=path&&GeneratedDirty(d,dirtyPath)){
                    try {
                        if(AssetDatabase.GetDependencies(dirtyPath,true).Contains(path))
                            relation="saved_dependency";
                    } catch(Exception) { /* retain unverified */ }
                }
                classified.Add(new JObject{["path"]=dirtyPath,["id"]=d.GetInstanceID(),["relation"]=relation,
                    ["generated_import_object"]=GeneratedDirty(d,dirtyPath)});
            }
            bool relevant=classified.Any(x=>DeveloperWorkflowPolicy.IsBlockingCleanupRelation(x.Value<string>("relation")));
            if(relevant||(!scoped&&dirty.Count>0))return new JObject{["preview"]=preview,["trashed"]=false,["path"]=path,["guid"]=guid,["blocked_by"]="dirty_assets",["dirty_assets"]=dirty,["dirty_classification"]=classified,["scoped_cleanup_available"]=!relevant,["note"]=relevant?"Dirty target, live dependency or unverified dirty object blocks cleanup; no asset moved.":"No observed live dependency in dirty Assets objects. Explicit allow_unrelated_dirty=true permits a scoped saved-reference scan without saving them."};
            // Scan saved project asset dependencies even when scoped mode is selected.
            var candidates=AssetDatabase.GetAllAssetPaths().Where(x=>x.StartsWith("Assets/",StringComparison.Ordinal)&&x!=path&&!AssetDatabase.IsValidFolder(x)).ToArray();
            if(candidates.Length>5000)throw new InvalidOperationException("Project too large for synchronous reference scan; use Unity Project window for manual cleanup");
            var refs=candidates.Where(x=>AssetDatabase.GetDependencies(x,false).Contains(path)).Take(20).ToArray();
            if(preview || refs.Length>0)return new JObject{["preview"]=preview,["trashed"]=false,["path"]=path,["guid"]=guid,["saved_reference_scan_clear"]=refs.Length==0,["revision"]=revision,["references"]=new JArray(refs),["dirty_classification"]=classified,["allow_unrelated_dirty"]=scoped,["note"]=refs.Length>0?"Saved assets reference this asset; remove references before trashing.":"No saved direct Assets dependencies found. Dynamic/string references and external package references are not proven absent. Trash requires confirm=true and expected_guid and repeats all checks."};
            if(folder&&Directory.EnumerateFileSystemEntries(path).Any())throw new InvalidOperationException("Folder is no longer empty");
            string backup=folder?null:AssetWorkflow.Backup(path);
            if(AssetDatabase.AssetPathToGUID(path)!=guid||(!folder&&AssetWorkflow.Revision(path)!=revision))throw new InvalidOperationException("Asset changed during cleanup; no trash attempted");
            if(!AssetDatabase.MoveAssetToTrash(path))throw new InvalidOperationException("Unity could not move asset to trash; inspect "+path+" and backup "+backup);
            return new JObject{["trashed"]=true,["path"]=path,["guid"]=guid,["revision"]=revision,["backup"]=backup,["dirty_classification"]=classified,["note"]="Moved to OS trash, not Unity Undo. No unrelated assets saved. Dynamic references are not detectable."};
        }
        internal static JObject Diagnostics(JObject a)
        {
            var objects=ToolCatalog.Objects().ToArray(); var renderers=objects.SelectMany(g=>g.GetComponents<Renderer>()).ToArray(); var missing=new JArray(); long triangles=0; int meshes=0; foreach(var go in objects) { if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go)>0)missing.Add(ToolCatalog.ObjectInfo(go)); var f=go.GetComponent<MeshFilter>(); var s=go.GetComponent<SkinnedMeshRenderer>(); foreach(var mesh in new[]{f==null?null:f.sharedMesh,s==null?null:s.sharedMesh}) { if(mesh==null)continue; meshes++; for(int i=0;i<mesh.subMeshCount;i++)if(mesh.GetTopology(i)==MeshTopology.Triangles)triangles+=(long)mesh.GetIndexCount(i)/3; } }
            return new JObject{["event_system_warning_history"]=BridgeLogs.EventSystemWarnings(),["event_system_startup_trace"]=BridgeLogs.EventSystemTrace(),["loaded_event_systems"]=RuntimeOps.EventSystems(),["event_systems"]=new JArray(objects.SelectMany(g=>g.GetComponents<Component>()).Where(c=>c!=null&&c.GetType().FullName=="UnityEngine.EventSystems.EventSystem").Select(c=>new JObject{["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["name"]=c.gameObject.name,["active"]=c.gameObject.activeInHierarchy, ["enabled"]=((Behaviour)c).enabled})),["objects"]=objects.Length,["renderers"]=renderers.Length,["mesh_instances"]=meshes,["estimated_triangles"]=triangles,["distinct_materials"]=renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m!=null).Distinct().Count(),["lights"]=objects.Sum(g=>g.GetComponents<Light>().Length),["colliders"]=objects.Sum(g=>g.GetComponents<Collider>().Length),["missing_script_objects"]=new JArray(missing.Take(100)),["build_target"]=EditorUserBuildSettings.activeBuildTarget.ToString(),["note"]="Scene estimates only; not official VRChat performance rank or SDK validation."};
        }
    }
}
