using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class PrefabWorkflow
    {
        internal static bool Handles(string action)=>new[]{"asset_inspect","edit_preview","edit","variant_preview","variant_create","overrides","override_inspect","override_revert","override_apply","collider_audit","collider_fix","collider_mesh_preview","collider_mesh_create"}.Contains(action);
        static GameObject Source(string path)
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(root==null||!PrefabUtility.IsPartOfPrefabAsset(root)||PrefabUtility.GetPrefabAssetType(root)==PrefabAssetType.Model)
                throw new ArgumentException("Require an authored .prefab asset, not an imported model");
            return root;
        }
        static string Relative(GameObject root,GameObject go)
        {
            if(go==root)return ".";
            var names=new Stack<string>();var t=go.transform;
            while(t!=null&&t!=root.transform){names.Push(t.name);t=t.parent;}
            if(t==null)throw new ArgumentException("Object outside prefab root");
            return string.Join("/",names);
        }
        static GameObject Resolve(GameObject root,string path)
        {
            var matches=root.GetComponentsInChildren<Transform>(true).Where(t=>Relative(root,t.gameObject)==path).Take(2).ToArray();
            if(matches.Length!=1)throw new ArgumentException("Expected exactly one prefab-relative path: "+path);
            return matches[0].gameObject;
        }
        internal static void CheckNames(GameObject root)
        {
            // Unity matches children by name on overwrite. Refuse ambiguous files conservatively.
            var objects=root.GetComponentsInChildren<Transform>(true);
            if(objects.Length>2000||objects.Any(t=>t.name.Contains("/")||t.name=="."||string.IsNullOrWhiteSpace(t.name))||objects.GroupBy(t=>t.name,StringComparer.Ordinal).Any(g=>g.Count()>1))
                throw new InvalidOperationException("Prefab edit requires globally unique, nonempty object names without slashes, and at most 2000 objects");
            foreach(var t in objects)
            {
                var components=t.GetComponents<Component>();
                if(components.Any(c=>c==null)||components.GroupBy(c=>c.GetType()).Any(g=>g.Count()>1))
                    throw new InvalidOperationException("Missing scripts or duplicate component types make safe reference matching uncertain: "+Relative(root,t.gameObject));
            }
        }
        static string Key(GameObject root,Object obj)
        {
            if(obj is GameObject go)return Relative(root,go)+"|GameObject";
            var c=(Component)obj;return Relative(root,c.gameObject)+"|"+c.GetType().FullName;
        }
        internal static Dictionary<string,string> FileIds(GameObject root)
        {
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            foreach(var obj in new Object[]{t.gameObject}.Concat(t.GetComponents<Component>().Where(c=>c!=null).Cast<Object>()))
            {
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long local)||local==0)
                    throw new InvalidOperationException("Cannot verify existing prefab reference identities");
                map.Add(Key(root,obj),guid+":"+local);
            }
            return map;
        }
        // Check observable serialized component object references, not arbitrary script state.
        // Structural links are covered separately by identity verification; preview scene handles
        // and Unity prefab bookkeeping are not comparable to persisted asset objects.
        internal static HashSet<string> AuthoredProBuilderPaths(GameObject root)
        {
            return new HashSet<string>(root.GetComponentsInChildren<Transform>(true).Where(t=>ProBuilderOps.HasAuthoredMesh(t.gameObject)).Select(t=>Relative(root,t.gameObject)),StringComparer.Ordinal);
        }
        internal static Dictionary<string,string> ReferenceSnapshot(GameObject root,ISet<string> probuilderPaths=null)
        {
            var map=new Dictionary<string,string>(StringComparer.Ordinal);int visited=0;
            var generated=new Dictionary<GameObject,string>();
            if(probuilderPaths!=null)foreach(string path in probuilderPaths){var go=Resolve(root,path);var geometry=ProBuilderOps.ReadCollisionGeometry(go)??throw new InvalidOperationException("Missing ProBuilder geometry: "+path);generated.Add(go,geometry.Fingerprint);map.Add("probuilder_geometry|"+path,geometry.Fingerprint);}
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            foreach(var c in t.GetComponents<Component>().Where(x=>x!=null))
            {
                using(var so=new SerializedObject(c))
                {
                    var p=so.GetIterator();
                    while(p.Next(true))
                    {
                        if(++visited>200000)throw new InvalidOperationException("Prefab serialized reference inspection exceeds bound");
                        if(p.propertyType!=SerializedPropertyType.ObjectReference)continue;
                        string prop=p.propertyPath;
                        if(prop=="m_GameObject"||prop=="m_Father"||prop.StartsWith("m_Children.",StringComparison.Ordinal)||
                           prop=="m_CorrespondingSourceObject"||prop=="m_PrefabInstance"||prop=="m_PrefabAsset")continue;
                        var obj=p.objectReferenceValue;string value;
                        // Only the generated render mesh on explicitly reviewed PB targets may differ across load.
                        // All persistent references, missing-reference IDs and all other properties remain strict.
                        if(prop=="m_Mesh"&&(c is MeshFilter||c.GetType().FullName=="UnityEngine.ProBuilder.ProBuilderMesh")&&generated.TryGetValue(c.gameObject,out string fingerprint)&&((obj==null&&p.objectReferenceInstanceIDValue==0)||(obj is Mesh&&!EditorUtility.IsPersistent(obj))))
                        {map.Add(Key(root,c)+"|"+prop,"generated_probuilder:"+fingerprint);continue;}
                        if(obj==null)
                        {
                            if(p.objectReferenceInstanceIDValue!=0)throw new InvalidOperationException("Unresolved reference: "+Key(root,c)+" / "+prop);
                            value="null";
                        }
                        else
                        {
                            var go=obj as GameObject??(obj as Component)?.gameObject;
                            if(go!=null&&(go==root||go.transform.IsChildOf(root.transform)))value="internal:"+Key(root,obj);
                            else
                            {
                                if(!EditorUtility.IsPersistent(obj)||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long local)||string.IsNullOrEmpty(guid)||local==0)
                                    throw new InvalidOperationException("Unverifiable external reference: "+Key(root,c)+" / "+prop);
                                value="external:"+guid+":"+local;
                            }
                        }
                        map.Add(Key(root,c)+"|"+prop,value);
                    }
                }
            }
            return map;
        }
        internal static bool SameReferences(IReadOnlyDictionary<string,string> expected,IReadOnlyDictionary<string,string> observed)
            =>expected.Count==observed.Count&&(expected.Count==0||DeveloperWorkflowPolicy.PreservesIdentities(expected,observed));
        internal static JObject Row(GameObject root,GameObject go)
        {
            JObject lodInfo=null;
            if(go.TryGetComponent<LODGroup>(out var lod)&&lod!=null)
                lodInfo=LodWorkflow.Inspect(lod,r=>r.gameObject==root||r.transform.IsChildOf(root.transform)?new JValue(Relative(root,r.gameObject)):JValue.CreateNull());
            return new JObject{["object_path"]=Relative(root,go),["active"]=go.activeSelf,["local_position"]=ToolCatalog.V(go.transform.localPosition),["local_rotation"]=ToolCatalog.V(go.transform.localEulerAngles),["local_scale"]=ToolCatalog.V(go.transform.localScale),["components"]=new JArray(go.GetComponents<Component>().Select(c=>c==null?"<missing>":c.GetType().FullName)),["nested_prefab_root"]=go!=root&&PrefabUtility.IsAnyPrefabInstanceRoot(go),["source_prefab"]=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go),["lod_group"]=lodInfo};
        }
        static bool ActiveWithin(GameObject root,GameObject go)
        {
            for(var t=go.transform;t!=null;t=t.parent){if(!t.gameObject.activeSelf)return false;if(t.gameObject==root)return true;}
            return false;
        }
        internal static string ColliderSkip(GameObject root,GameObject go,out Mesh mesh)=>ColliderSkip(root,go,out mesh,out _);
        static string ColliderSkip(GameObject root,GameObject go,out Mesh mesh,out ProBuilderOps.CollisionGeometry geometry)
        {
            mesh=null;geometry=null;
            if(ToolCatalog.IsGeneratedTextMesh(go))return "generated_text_mesh";
            // Enumerate actual serialized components. Do not infer renderer existence from visibility or Unity missing-component proxies.
            var filters=go.GetComponents<MeshFilter>().Where(x=>x!=null).ToArray();
            var renderers=go.GetComponents<MeshRenderer>().Where(x=>x!=null).ToArray();
            if(filters.Length==0)return "missing_mesh_filter";
            if(renderers.Length==0)return "missing_mesh_renderer";
            if(filters.Length!=1||renderers.Length!=1)return "ambiguous_mesh_components";
            var filter=filters[0];var renderer=renderers[0];
            // ProBuilder may regenerate its render mesh on instantiation. Check its authored geometry separately.
            if(!renderer.enabled)return "renderer_disabled";
            if(!ActiveWithin(root,go))return "inactive_authored_hierarchy";
            if(go.GetComponentsInChildren<Collider>(true).Any(x=>x!=null))return "existing_collision";
            for(var t=go.transform;t!=null;t=t.parent)
            {
                if(t.GetComponents<Collider>().Any(x=>x!=null))return "existing_collision";
                if(t.GetComponents<Rigidbody>().Any(x=>x!=null))return "rigidbody_ancestor";
                if(t.GetComponents<LODGroup>().Any(x=>x!=null))return "lod_ancestor";
                if(t.gameObject==root)break;
            }
            var nearest=PrefabUtility.GetNearestPrefabInstanceRoot(go);
            if(nearest!=null&&nearest!=root)return "nested_prefab";
            if(ProBuilderOps.HasAuthoredMesh(go))
            {
                try{geometry=ProBuilderOps.ReadCollisionGeometry(go);}catch(Exception){return "invalid_probuilder_geometry";}
                if(geometry==null)return "invalid_probuilder_geometry";return null;
            }
            mesh=filter.sharedMesh;if(mesh==null)return "missing_shared_mesh";
            if(!EditorUtility.IsPersistent(mesh))return "nonpersistent_shared_mesh";
            if(!meshReadableOrSafeScale(go,mesh))return "non_readable_mesh_or_mirrored_scale";
            if(mesh.vertexCount>100000||mesh.subMeshCount>128)return "mesh_limit";
            long triangles=0;for(int i=0;i<mesh.subMeshCount;i++){if(mesh.GetTopology(i)!=MeshTopology.Triangles)return "non_triangle_mesh";triangles+=(long)mesh.GetIndexCount(i)/3;}
            if(triangles==0||triangles>100000)return "triangle_limit";
            return null;
        }
        internal static void PopulateColliderAudit(JObject identity,JObject[] scanned,JObject a)
        {
                identity["skipped_counts"]=DeveloperWorkflowPolicy.ColliderAuditCounts(scanned);
                var all=scanned.Where(x=>x["skip_reason"].Type==JTokenType.Null).ToArray();
                int offset=Math.Max(0,a.Value<int?>("offset")??0);
                identity["candidate_count"]=all.Length;identity["offset"]=offset;identity["candidates"]=new JArray(all.Skip(offset).Take(ToolCatalog.Limit(a,100,300)).Select(x=>x.DeepClone()));
                if(a.Value<bool?>("include_skipped")==true){identity["audit_total"]=scanned.Length;identity["audit_rows"]=new JArray(scanned.Skip(offset).Take(ToolCatalog.Limit(a,100,300)).Select(x=>x.DeepClone()));}
        }
        static bool meshReadableOrSafeScale(GameObject go,Mesh mesh)
        {
            // Nonconvex collider cooking on unreadable mirrored/sheared meshes is not reliable.
            if(mesh.isReadable)return true;
            for(var t=go.transform;t!=null;t=t.parent)
            {
                var scale=t.localScale;
                if(scale.x<=0||scale.y<=0||scale.z<=0)return false;
                if(Mathf.Abs(scale.x-scale.y)>1e-5f||Mathf.Abs(scale.y-scale.z)>1e-5f)return false;
            }
            return true;
        }
        static JArray Edit(GameObject root,JObject a,bool colliders)
        {
            var rows=new JArray();
            if(colliders)
            {
                if(!(a["object_paths"] is JArray paths)||paths.Count<1||paths.Count>64||paths.Any(x=>x.Type!=JTokenType.String)||paths.Values<string>().Distinct().Count()!=paths.Count)throw new ArgumentException("Provide 1–64 unique reviewed object_paths");
                long cost=0;
                foreach(string path in paths.Values<string>())
                {
                    var go=Resolve(root,path);var skip=ColliderSkip(root,go,out var mesh,out var geometry);if(skip!=null)throw new ArgumentException(path+": "+skip);
                    GameObject owner=go;
                    if(geometry!=null)
                    {
                        var assets=a["collision_meshes"] as JObject;string meshPath=assets?.Value<string>(path);if(string.IsNullOrEmpty(meshPath))throw new ArgumentException(path+": create a reviewed persistent collision mesh with collider_mesh_preview/create and supply collision_meshes mapping");
                        mesh=EditorOps.Load<Mesh>(new JObject{["path"]=meshPath},"path");
                        if(!AssetDatabase.IsMainAsset(mesh)||!geometry.Matches(mesh)||EditorOps.DirtyAssetScope(meshPath).Count>0)throw new InvalidOperationException("Collision mesh must be a clean persistent exact geometry match: "+path);
                        cost+=geometry.Triangles.Length/3;
                        // Child collider is deliberately separate from ProBuilder-managed colliders.
                        // ProBuilder refresh cannot replace this child MeshCollider reference.
                        string childName="TPMCP_Collision_"+go.name;if(root.GetComponentsInChildren<Transform>(true).Any(t=>t.name==childName))throw new ArgumentException("Collision child name already exists: "+childName);
                        owner=new GameObject(childName);try{SceneManager.MoveGameObjectToScene(owner,root.scene);owner.transform.SetParent(go.transform,false);owner.layer=go.layer;}catch{Object.DestroyImmediate(owner);throw;}
                    }
                    else {if(a["collision_meshes"]?[path]!=null)throw new ArgumentException("Explicit collision mesh mapping is for ProBuilder targets only: "+path);for(int i=0;i<mesh.subMeshCount;i++)cost+=(long)mesh.GetIndexCount(i)/3;}
                    if(cost>500000)throw new ArgumentException("Combined mesh collider triangle limit exceeded");
                    var c=owner.AddComponent<MeshCollider>();if(c==null)throw new InvalidOperationException("MeshCollider creation failed");c.sharedMesh=mesh;c.convex=false;if(c.sharedMesh!=mesh)throw new InvalidOperationException("Collision mesh assignment failed");
                    rows.Add(new JObject{["object_path"]=path,["collider_path"]=Relative(root,owner),["mesh"]=mesh.name,["mesh_path"]=AssetDatabase.GetAssetPath(mesh),["collider_added"]=true,["mesh_source"]=geometry==null?"persistent_mesh":"probuilder_geometry_export"});
                }
                return rows;
            }
            if(!(a["edits"] is JArray edits)||edits.Count<1||edits.Count>64)throw new ArgumentException("Provide 1–64 edits");
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in edits)
            {
                if(!(item is JObject e)||e.Properties().Any(p=>!new[]{"object_path","position","rotation","scale","active","lod"}.Contains(p.Name)))throw new ArgumentException("Edit supports object_path, local position/rotation/scale, active and lod");
                if(e["object_path"]?.Type!=JTokenType.String||!seen.Add(e.Value<string>("object_path"))||e.Count<2)throw new ArgumentException("Each edit requires a unique object_path and at least one change");
                var go=Resolve(root,e.Value<string>("object_path"));
                if(e["position"]!=null)go.transform.localPosition=ToolCatalog.Vector(e["position"]);
                if(e["rotation"]!=null)go.transform.localRotation=Quaternion.Euler(ToolCatalog.Vector(e["rotation"]));
                if(e["scale"]!=null){var v=ToolCatalog.Vector(e["scale"]);if(Mathf.Abs(v.x)<1e-6f||Mathf.Abs(v.y)<1e-6f||Mathf.Abs(v.z)<1e-6f)throw new ArgumentException("Degenerate scale");go.transform.localScale=v;}
                if(e["active"]!=null){if(e["active"].Type!=JTokenType.Boolean)throw new ArgumentException("active must be boolean");go.SetActive(e.Value<bool>("active"));}
                if(e["lod"]!=null)
                {
                    if(!(e["lod"] is JObject lod)||lod.Properties().Any(p=>!new[]{"levels","fade_mode","animate_cross_fading"}.Contains(p.Name)))throw new ArgumentException("Invalid lod configuration");
                    LodWorkflow.Configure(go,lod,t=>{
                        if(t.Type!=JTokenType.String)throw new ArgumentException("Prefab LOD renderer paths must be strings");
                        var obj=Resolve(root,t.Value<string>());var renderers=obj.GetComponents<Renderer>();
                        if(renderers.Length!=1)throw new ArgumentException("Renderer path must select exactly one Renderer");
                        return renderers[0];
                    },false);
                }
                rows.Add(Row(root,go));
            }
            return rows;
        }
        static string Plan(JObject a,string revision,string mode)
        {
            var data=new JObject{["mode"]=mode,["revision"]=revision,["edits"]=a["edits"]?.DeepClone(),["object_paths"]=a["object_paths"]?.DeepClone()};
            return UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(data.ToString(Newtonsoft.Json.Formatting.None)));
        }
        static JToken PropertyValue(SerializedProperty p)
        {
            switch(p.propertyType)
            {
                case SerializedPropertyType.Boolean:return new JValue(p.boolValue);
                case SerializedPropertyType.Integer:return new JValue(p.longValue);
                case SerializedPropertyType.Float:return new JValue(p.doubleValue);
                case SerializedPropertyType.String:return new JValue(p.stringValue);
                case SerializedPropertyType.Enum:return new JValue(p.intValue);
                case SerializedPropertyType.Vector3:return ToolCatalog.V(p.vector3Value);
                case SerializedPropertyType.Color:var c=p.colorValue;return new JArray(c.r,c.g,c.b,c.a);
                default:throw new ArgumentException("Unsupported property type");
            }
        }
        static JObject Override(string action,JObject a,string path)
        {
            var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id"));
            var outer=PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if(outer==null)throw new ArgumentException("Target is not a prefab instance: "+ToolCatalog.HierarchyPath(go));
            string actualPath=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(outer);
            if(actualPath!=path)throw new ArgumentException("Prefab source mismatch. Target: "+ToolCatalog.HierarchyPath(go)+". Actual outer source: "+actualPath+". Requested: "+path);
            if(action=="overrides")
            {
                var mods=PrefabUtility.GetPropertyModifications(outer)??Array.Empty<PropertyModification>();
                int offset=Math.Max(0,a.Value<int?>("offset")??0);
                return new JObject{["asset"]=AssetWorkflow.Identity(path),["instance_id"]=outer.GetInstanceID(),["total"]=mods.Length,["offset"]=offset,["properties"]=new JArray(mods.Skip(offset).Take(ToolCatalog.Limit(a,100,300)).Select(m=>new JObject{["target"]=m.target==null?null:m.target.name,["target_type"]=m.target==null?null:m.target.GetType().FullName,["property_path"]=m.propertyPath,["default_override"]=m.target==null?JValue.CreateNull():new JValue(PrefabUtility.IsDefaultOverride(m)),["reviewable_path"]=m.target!=null&&!PrefabUtility.IsDefaultOverride(m)&&DeveloperWorkflowPolicy.AllowedOverridePath(m.propertyPath),["value"]=m.value,["reference_path"]=m.objectReference==null?null:AssetDatabase.GetAssetPath(m.objectReference)})),["note"]="Property overrides only. Default and unsupported paths cannot be prepared. reviewable_path is a preliminary filter, not confirmation of type, ownership or editability; use override_inspect for a reviewed plan."};
            }
            if(action!="override_inspect")
            {
                ToolCatalog.Write();AssetWorkflow.RequireRevision(a,path);
                if(a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)throw new ArgumentException("Require current domain and scene token");
                if(PrefabStageUtility.GetCurrentPrefabStage()!=null||EditorSceneManager.IsPreviewScene(go.scene)||ToolCatalog.IsNdmfPreviewScene(go.scene)||ScriptImports.HasPending||EnvironmentOps.NativeBakePending||Lightmapping.isRunning)throw new InvalidOperationException("Require stable normal scene, no Prefab Mode, bake or pending imports");
            }
            Object target=go;
            if(a["component_id"]!=null){var c=ToolCatalog.FindComponent(a.Value<int>("component_id"));if(c.gameObject!=go)throw new ArgumentException("Component must belong to target object");target=c;}
            string property=ToolCatalog.Required(a,"property_path");
            using(var so=new SerializedObject(target))
            {
                var p=so.FindProperty(property);
                if(p==null||!p.prefabOverride||!p.editable||p.isDefaultOverride)throw new ArgumentException("Require an explicit non-default editable property override");
                if(!DeveloperWorkflowPolicy.AllowedOverridePath(property)||!new[]{SerializedPropertyType.Boolean,SerializedPropertyType.Integer,SerializedPropertyType.Float,SerializedPropertyType.String,SerializedPropertyType.Enum,SerializedPropertyType.Vector3,SerializedPropertyType.Color}.Contains(p.propertyType))throw new ArgumentException("Only individual supported scalar/vector/color properties; no structural or reference overrides");
                var identity=AssetWorkflow.Identity(path);
                var current=PropertyValue(p);
                var common=new[]{"override-v1",path,identity.Value<string>("guid"),identity.Value<string>("revision"),BridgeServer.Domain,BridgeServer.SceneToken,target.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture),property,p.propertyType.ToString(),current.ToString(Newtonsoft.Json.Formatting.None)};
                string applyToken=DeveloperWorkflowPolicy.ReviewToken(common.Concat(new[]{"override_apply"}).ToArray()),revertToken=DeveloperWorkflowPolicy.ReviewToken(common.Concat(new[]{"override_revert"}).ToArray());
                bool exactSource=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go)==path&&PrefabUtility.GetCorrespondingObjectFromSourceAtPath(target,path)!=null;
                // Revert is also restricted to the exact instance source; do not implicitly choose a nested asset.
                if(!exactSource)throw new ArgumentException("Property not owned by the exact outer asset; nested instance overrides remain manual");
                if(action=="override_inspect")
                {
                    identity["instance_id"]=go.GetInstanceID();identity["target_id"]=target.GetInstanceID();
                    identity["property_path"]=property;identity["property_type"]=p.propertyType.ToString();identity["current_value"]=current;
                    identity["apply_plan_token"]=applyToken;identity["revert_plan_token"]=revertToken;
                    identity["domain"]=BridgeServer.Domain;identity["scene_token"]=BridgeServer.SceneToken;return identity;
                }
                if(a.Value<string>("plan_token")!=(action=="override_apply"?applyToken:revertToken))throw new InvalidOperationException("Require matching plan_token from override_inspect; property value or instance identity may have changed");
                string backup=null;
                if(action=="override_apply")
                {
                    // Never choose a nested or variant base implicitly.
                    if(!exactSource)throw new ArgumentException("Property not owned by exact outer asset");
                    AssetWorkflow.Clean(path,false);
                    backup=AssetWorkflow.Backup(path);
                    AssetWorkflow.RequireRevision(a,path);
                    try{PrefabUtility.ApplyPropertyOverride(p,path,InteractionMode.UserAction);}catch(Exception ex){throw new InvalidOperationException("Apply outcome uncertain; inspect source and instance before retry. Recovery: "+backup+". "+ex.GetBaseException().Message,ex);}
                }
                else PrefabUtility.RevertPropertyOverride(p,InteractionMode.UserAction);
                so.Update();var after=so.FindProperty(property);
                return new JObject{["action"]=action,["path"]=path,["property_path"]=property,["override_remaining"]=after!=null&&after.prefabOverride,["backup_directory"]=backup,["note"]="Single property operation; no unrelated overrides applied."};
            }
        }
        internal static JObject Run(string action,JObject a)
        {
            string path=EditorOps.AssetPath(a,"path",".prefab");
            if(action=="overrides"||action=="override_inspect"||action=="override_apply"||action=="override_revert")return Override(action,a,path);
            var source=Source(path);
            var identity=AssetWorkflow.Identity(path);identity["prefab_type"]=PrefabUtility.GetPrefabAssetType(source).ToString();
            if(action=="asset_inspect")
            {
                var all=source.GetComponentsInChildren<Transform>(true);int offset=Math.Max(0,a.Value<int?>("offset")??0);
                identity["total"]=all.Length;identity["offset"]=offset;identity["hierarchy"]=new JArray(all.Skip(offset).Take(ToolCatalog.Limit(a,100,300)).Select(t=>Row(source,t.gameObject)));return identity;
            }
            if(action=="variant_create"||action=="variant_preview")
            {
                var dest=EditorOps.AssetPath(a,"destination",".prefab",true);
                string token=AssetWorkflow.PlanToken("variant_create",path,dest,identity.Value<string>("guid"),identity.Value<string>("revision"));
                if(action=="variant_preview"){identity["destination"]=dest;identity["plan_token"]=token;return identity;}
                AssetWorkflow.Clean(path);AssetWorkflow.RequireRevision(a,path);
                if(a.Value<string>("plan_token")!=token)throw new InvalidOperationException("Require reviewed variant_preview plan_token");
                EditorOps.AssetPath(a,"destination",".prefab",true);
                var scene=EditorSceneManager.NewPreviewScene();
                try
                {
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(source,scene);
                    if(instance==null)throw new InvalidOperationException("Prefab instance creation failed");
                    var saved=PrefabUtility.SaveAsPrefabAsset(instance,dest,out bool ok);
                    if(!ok||saved==null||PrefabUtility.GetPrefabAssetType(saved)!=PrefabAssetType.Variant)throw new InvalidOperationException("Variant outcome uncertain; inspect destination");
                    return new JObject{["asset"]=AssetWorkflow.Identity(dest),["base_path"]=path,["prefab_type"]="Variant"};
                }
                finally{EditorSceneManager.ClosePreviewScene(scene);}
            }
            // Audit saved prefab objects directly; never load/edit preview contents for a read-only scan.
            if(action=="collider_mesh_preview"||action=="collider_mesh_create")
            {
                AssetWorkflow.StableInspection();string objectPath=ToolCatalog.Required(a,"object_path"),dest=EditorOps.AssetPath(a,"destination",".asset",true);var go=Resolve(source,objectPath);
                var reason=ColliderSkip(source,go,out _,out var geometry);if(reason!=null||geometry==null)throw new ArgumentException("Require eligible authored ProBuilder geometry: "+(reason??"not_probuilder"));
                string meshRevision=identity.Value<string>("revision"),token=DeveloperWorkflowPolicy.ReviewToken("probuilder-collision-mesh-v1",path,identity.Value<string>("guid"),meshRevision,objectPath,dest,geometry.Fingerprint);
                identity["object_path"]=objectPath;identity["destination"]=dest;identity["geometry_sha256"]=geometry.Fingerprint;identity["vertices"]=geometry.Vertices.Length;identity["triangles"]=geometry.Triangles.Length/3;identity["plan_token"]=token;identity["note"]="New collision-only Mesh asset; no render mesh or prefab edit. Use collider_fix with exact collision_meshes mapping to create a separate child collider. Regenerate explicitly after geometry changes.";
                if(action=="collider_mesh_preview")return identity;
                AssetWorkflow.Clean(path);AssetWorkflow.RequireRevision(a,path);if(a.Value<string>("plan_token")!=token)throw new ArgumentException("Require matching reviewed collider_mesh_preview token");EditorOps.AssetPath(a,"destination",".asset",true);
                var created=new Mesh{name=System.IO.Path.GetFileNameWithoutExtension(dest),indexFormat=geometry.Vertices.Length>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
                try{created.vertices=geometry.Vertices;created.triangles=geometry.Triangles;created.RecalculateBounds();AssetDatabase.CreateAsset(created,dest);AssetDatabase.SaveAssetIfDirty(created);var persisted=AssetDatabase.LoadAssetAtPath<Mesh>(dest);if(!geometry.Matches(persisted))throw new InvalidOperationException("Exported collision geometry differs from plan");identity["created"]=true;identity["asset"]=AssetWorkflow.Identity(dest);return identity;}
                catch(Exception e){throw new InvalidOperationException("Collision mesh export may have left a new asset at "+dest+"; inspect before retry. Prefab unchanged. "+e.GetBaseException().Message,e);}
                finally{if(created!=null&&!EditorUtility.IsPersistent(created))Object.DestroyImmediate(created);}
            }
            if(action=="collider_audit")
            {
                AssetWorkflow.StableInspection();
                var scanned=source.GetComponentsInChildren<Transform>(true).Select(t=>{
                    var go=t.gameObject;string skip=ColliderSkip(source,go,out var mesh,out var geometry);
                    var filters=go.GetComponents<MeshFilter>().Where(x=>x!=null).ToArray();
                    var renderers=go.GetComponents<MeshRenderer>().Where(x=>x!=null).ToArray();
                    return new JObject{["object_path"]=Relative(source,go),["skip_reason"]=skip==null?JValue.CreateNull():new JValue(skip),["mesh_source"]=geometry!=null?"probuilder_geometry":mesh!=null?"persistent_mesh":null,["requires_persistent_mesh_export"]=geometry!=null,["geometry_sha256"]=geometry?.Fingerprint,["vertices"]=geometry!=null?new JValue(geometry.Vertices.Length):mesh!=null?new JValue(mesh.vertexCount):JValue.CreateNull(),["triangles"]=geometry!=null?new JValue(geometry.Triangles.Length/3):JValue.CreateNull(),["active_self"]=go.activeSelf,["active_within_prefab"]=ActiveWithin(source,go),["mesh_filters"]=filters.Length,["mesh_renderers"]=renderers.Length,["renderer_enabled"]=renderers.Length==1?new JValue(renderers[0].enabled):JValue.CreateNull(),["shared_mesh"]=filters.Length==1&&filters[0].sharedMesh!=null?filters[0].sharedMesh.name:null,["mesh_path"]=filters.Length==1&&filters[0].sharedMesh!=null?AssetDatabase.GetAssetPath(filters[0].sharedMesh):null};
                }).ToArray();
                PopulateColliderAudit(identity,scanned,a);
                identity["mutation_preconditions_checked"]=false;identity["note"]="Read-only saved prefab audit. ProBuilder candidates require explicit collider_mesh_preview/create export; repair uses a child collider and rechecks geometry, references and clean state. Ordinary candidates use persistent shared meshes.";return identity;
            }
            bool preview=action=="edit_preview";
            bool collider=action=="collider_fix";
            if(preview){ToolCatalog.Write();AssetWorkflow.StableInspection();}
            else{AssetWorkflow.Clean(path);AssetWorkflow.RequireRevision(a,path);}
            CheckNames(source);
            var existingIds=FileIds(source);
            HashSet<string> probuilderPaths=null;
            if(collider&&a["collision_meshes"]!=null)
            {
                if(!(a["collision_meshes"] is JObject mapping)||!(a["object_paths"] is JArray selected)||mapping.Count>64||mapping.Properties().Any(p=>p.Value.Type!=JTokenType.String||!selected.Values<string>().Contains(p.Name)))throw new ArgumentException("collision_meshes must map selected object_paths to persistent mesh asset paths");
                probuilderPaths=new HashSet<string>(mapping.Properties().Select(p=>p.Name),StringComparer.Ordinal);
                foreach(string selectedPath in probuilderPaths){var target=Resolve(source,selectedPath);if(ColliderSkip(source,target,out _,out var geo)!=null||geo==null)throw new ArgumentException("Explicit collision mesh requires eligible ProBuilder target: "+selectedPath);}
                if(probuilderPaths.Count>0)foreach(var t in source.GetComponentsInChildren<Transform>(true))if(ProBuilderOps.HasAuthoredMesh(t.gameObject))probuilderPaths.Add(Relative(source,t.gameObject));
            }
            // Ordinary prefab edits do not change authored mesh topology. Use the same
            // narrowly scoped generated-render-mesh policy as collision repair, with
            // exact authored geometry fingerprints checked through every load/save.
            if(!collider)probuilderPaths=AuthoredProBuilderPaths(source);
            var originalReferences=ReferenceSnapshot(source,probuilderPaths);
            string revision=identity.Value<string>("revision");
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                if(!SameReferences(originalReferences,ReferenceSnapshot(root,probuilderPaths)))throw new InvalidOperationException("Loaded prefab references differ from the source; no save attempted");
                string token=Plan(a,revision,collider?"collider":"edit");
                if(!preview&&!collider&&a.Value<string>("plan_token")!=token)throw new ArgumentException("Reviewed edit plan_token required");
                var changes=Edit(root,a,collider);CheckNames(root);var expectedReferences=ReferenceSnapshot(root,probuilderPaths);if(originalReferences.Where(p=>p.Key.StartsWith("probuilder_geometry|",StringComparison.Ordinal)).Any(p=>!expectedReferences.TryGetValue(p.Key,out string observed)||observed!=p.Value))throw new InvalidOperationException("Authored ProBuilder geometry changed during edit; no save attempted");identity["changes"]=changes;identity["plan_token"]=token;identity["reference_count_checked"]=expectedReferences.Count;
                if(preview){identity["saved"]=false;return identity;}
                if(AssetWorkflow.Revision(path)!=revision)throw new InvalidOperationException("Asset changed during edit; no save attempted");
                string backup=AssetWorkflow.Backup(path);identity["backup_directory"]=backup;
                if(AssetWorkflow.Revision(path)!=revision)throw new InvalidOperationException("Asset changed during backup; no save attempted");
                try
                {
                    var saved=PrefabUtility.SaveAsPrefabAsset(root,path,out bool success);
                    if(!success||saved==null)throw new InvalidOperationException("Prefab save outcome uncertain; inspect backup before retry");
                    var after=FileIds(saved);bool preserved=AssetDatabase.AssetPathToGUID(path)==identity.Value<string>("guid")&&DeveloperWorkflowPolicy.PreservesIdentities(existingIds,after);
                    bool references=SameReferences(expectedReferences,ReferenceSnapshot(saved,probuilderPaths));
                    identity["saved"]=true;identity["reference_ids_preserved"]=preserved;identity["serialized_references_match"]=references;identity["new_revision"]=AssetWorkflow.Revision(path);
                    if(!preserved||!references)identity["warning"]="Reference identity or observed serialized references differ after save. Inspect recovery backup before further edits. No automatic rollback.";
                    return identity;
                }
                catch(Exception ex){throw new InvalidOperationException("Prefab save or post-save inspection may have changed the asset; inspect before retry. Recovery: "+backup+". "+ex.GetBaseException().Message,ex);}
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
    }
}
