using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    // Optional integrations: package-backed inspection and native Unity placement; no private build hooks.
    internal static class IntegrationOps
    {
        static readonly Dictionary<string,string> Packages=new Dictionary<string,string>{{"modular_avatar","nadena.dev.modular-avatar"},{"vrcfury","com.vrcfury.vrcfury"},{"audiolink","com.llealloo.audiolink"},{"ndmf","nadena.dev.ndmf"},{"light_volumes","red.sim.lightvolumes"}};
        static string Package(JObject a){string key=ToolCatalog.Required(a,"integration");if(!Packages.TryGetValue(key,out string id))throw new ArgumentException("Unknown integration");return id;}
        static string Root(string id)=>"Packages/"+id+"/";
        static bool Installed(string id)=>UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Any(p=>p.name==id);
        static string ScriptPath(MonoBehaviour component){var script=MonoScript.FromMonoBehaviour(component);return script==null?"":AssetDatabase.GetAssetPath(script);}
        internal static JArray Status(){var installed=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();return new JArray(Packages.Select(pair=>{var p=installed.FirstOrDefault(x=>x.name==pair.Value);return new JObject{["integration"]=pair.Key,["package"]=pair.Value,["installed"]=p!=null,["version"]=p?.version};}));}
        static JObject Page(IEnumerable<JObject> rows,JObject a){var list=rows.ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["total"]=list.Length,["offset"]=offset,["items"]=new JArray(list.Skip(offset).Take(ToolCatalog.Limit(a,50,200)))};}
        static FieldInfo Field(Type type,string name){return type.GetField(name,BindingFlags.Instance|BindingFlags.Public)??throw new InvalidOperationException("Installed Modular Avatar API does not expose public field: "+name);}
        static object EnumField(FieldInfo field,string name){if(!field.FieldType.IsEnum||!Enum.GetNames(field.FieldType).Contains(name))throw new InvalidOperationException("Installed Modular Avatar API does not support "+field.Name+"="+name);return Enum.Parse(field.FieldType,name);}
        static JObject MergeAnimator(JObject a)
        {
            ToolCatalog.Write();if(!Installed(Packages["modular_avatar"]))throw new InvalidOperationException("Install Modular Avatar through VCC first");
            if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review controller and confirm=true to add a merge animator");
            var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id"));var type=VrchatTools.FindType("nadena.dev.modular_avatar.core.ModularAvatarMergeAnimator");var descriptor=VrchatTools.FindType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor");
            if(type==null||descriptor==null||!typeof(Component).IsAssignableFrom(type))throw new InvalidOperationException("Modular Avatar or SDK avatar API unavailable");
            bool insideAvatar=false;for(var t=go.transform;t!=null;t=t.parent)if(t.GetComponent(descriptor)!=null){insideAvatar=true;break;}if(!insideAvatar)throw new ArgumentException("Target must be inside an avatar hierarchy");
            if(go.GetComponent(type)!=null)throw new InvalidOperationException("Merge Animator already exists; inspect it instead of replacing it");
            var controller=EditorOps.Load<RuntimeAnimatorController>(a,"path");var animator=Field(type,"animator");if(!animator.FieldType.IsInstanceOfType(controller))throw new ArgumentException("Controller type not accepted by installed Modular Avatar");
            var layer=Field(type,"layerType");var pathMode=Field(type,"pathMode");var mergeMode=Field(type,"mergeAnimatorMode");var delete=Field(type,"deleteAttachedAnimator");if(delete.FieldType!=typeof(bool))throw new InvalidOperationException("Unsupported deleteAttachedAnimator field");
            object layerValue=EnumField(layer,a.Value<string>("layer")??"FX"),pathValue=EnumField(pathMode,a.Value<string>("path_mode")??"Relative"),mergeValue=EnumField(mergeMode,"Append");
            return EditorOps.Atomic("TP-MCP add MA Merge Animator",()=>{var c=Undo.AddComponent(go,type);if(c==null)throw new InvalidOperationException("Could not add Modular Avatar Merge Animator");Undo.RecordObject(c,"Configure merge animator");animator.SetValue(c,controller);layer.SetValue(c,layerValue);pathMode.SetValue(c,pathValue);mergeMode.SetValue(c,mergeValue);delete.SetValue(c,false);EditorOps.Dirty(c);return new JObject{["component_id"]=c.GetInstanceID(),["object_id"]=go.GetInstanceID(),["controller"]=AssetDatabase.GetAssetPath(controller),["layer"]=layerValue.ToString(),["path_mode"]=pathValue.ToString(),["merge_mode"]="Append",["delete_attached_animator"]=false,["note"]="Authored configuration only; build-time merge not verified"};});
        }
        internal static JToken Run(string action,JObject a)
        {
            if(action=="status")return new JObject{["integrations"]=Status(),["note"]="Optional packages are not installed automatically"};
            if(action=="ma_merge_animator")return MergeAnimator(a);
            if(action.StartsWith("lighting_",StringComparison.Ordinal)||action.StartsWith("bakery_",StringComparison.Ordinal))return OptionalLightingOps.Run(action,a);
            string id=Package(a);if(!Installed(id))throw new InvalidOperationException("Optional package not installed: "+id);
            if(action=="components"){
                IEnumerable<GameObject> scope=a["id"]==null?ToolCatalog.Objects():ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id")).GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject);
                return Page(scope.SelectMany(g=>g.GetComponents<MonoBehaviour>()).Where(c=>c!=null).Select(c=>new{Component=c,Path=ScriptPath(c)}).Where(c=>c.Path.StartsWith(Root(id),StringComparison.Ordinal)).Select(c=>new JObject{["id"]=c.Component.GetInstanceID(),["object_id"]=c.Component.gameObject.GetInstanceID(),["type"]=c.Component.GetType().FullName,["script"]=c.Path,["hierarchy_path"]=ToolCatalog.HierarchyPath(c.Component.gameObject),["enabled"]=c.Component.enabled}),a);
            }
            if(action=="prefabs")return Page(AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith(Root(id),StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.Ordinal).Select(p=>new JObject{["path"]=p,["guid"]=AssetDatabase.AssetPathToGUID(p)}),a);
            if(action=="place_prefab"){
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review package prefab then confirm=true");string path=ToolCatalog.Required(a,"path");
                if(!path.StartsWith(Root(id),StringComparison.Ordinal)||path.Contains("..")||path.Contains("\\")||!path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)||!AssetDatabase.GetAllAssetPaths().Contains(path))throw new ArgumentException("Select an exact path from this integration's prefabs action");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(prefab==null||!PrefabUtility.IsPartOfPrefabAsset(prefab))throw new ArgumentException("Package prefab not found");
                var parent=a["parent_id"]==null?null:ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"parent_id")).transform;
                var pos=a["position"]==null?(Vector3?)null:ToolCatalog.Vector(a["position"]);var rot=a["rotation"]==null?(Vector3?)null:ToolCatalog.Vector(a["rotation"]);var scale=a["scale"]==null?(Vector3?)null:ToolCatalog.Vector(a["scale"]);
                string name=ToolCatalog.CreationName(a.Value<string>("name")??prefab.name,parent,a);
                return EditorOps.Atomic("TP-MCP place integration prefab",()=>{var go=PrefabUtility.InstantiatePrefab(prefab,parent==null?SceneManager.GetActiveScene():parent.gameObject.scene) as GameObject;if(go==null)throw new InvalidOperationException("Prefab instantiation failed");Undo.RegisterCreatedObjectUndo(go,"Place package prefab");if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent package prefab");go.name=name;go.transform.localPosition=prefab.transform.localPosition;go.transform.localRotation=prefab.transform.localRotation;go.transform.localScale=prefab.transform.localScale;ToolCatalog.Place(go.transform,pos,rot,a);if(scale.HasValue)ToolCatalog.ApplyScale(go.transform,scale.Value,a);EditorOps.Dirty(go.transform);var result=ToolCatalog.ObjectInfo(go);result["source_prefab"]=path;return result;});
            }
            throw new ArgumentException("Unknown integration action");
        }
    }
}
