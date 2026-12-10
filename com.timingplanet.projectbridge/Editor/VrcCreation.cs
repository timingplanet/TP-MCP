using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class VrcCreation
    {
        internal static JObject Run(string action,JObject a)
        {
            string kind=ToolCatalog.Required(a,"kind"); Type t;
            switch(kind)
            {
                case "world_descriptor": t=VrchatTools.FindType("VRC.SDK3.Components.VRCSceneDescriptor","VRC.SDKBase.VRC_SceneDescriptor");break;
                case "pickup": t=VrchatTools.FindType("VRC.SDK3.Components.VRCPickup","VRC.SDKBase.VRC_Pickup");break;
                case "object_sync": t=VrchatTools.FindType("VRC.SDK3.Components.VRCObjectSync");break;
                case "station": t=VrchatTools.FindType("VRC.SDK3.Components.VRCStation","VRC.SDKBase.VRC_Station");break;
                case "mirror": t=VrchatTools.FindType("VRC.SDK3.Components.VRCMirrorReflection","VRC.SDKBase.VRC_MirrorReflection");break;
                case "ui_shape": t=VrchatTools.FindType("VRC.SDK3.Components.VRCUiShape","VRC.SDKBase.VRC_UiShape");break;
                case "portal": t=VrchatTools.FindType("VRC.SDK3.Components.VRCPortalMarker","VRC.SDKBase.VRC_PortalMarker");break;
                case "avatar_descriptor": t=VrchatTools.FindType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor");break;
                case "physbone": t=VrchatTools.FindType("VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone");break;
                case "physbone_collider": t=VrchatTools.FindType("VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBoneCollider");break;
                case "contact_sender": t=VrchatTools.FindType("VRC.SDK3.Dynamics.Contact.Components.VRCContactSender");break;
                case "contact_receiver": t=VrchatTools.FindType("VRC.SDK3.Dynamics.Contact.Components.VRCContactReceiver");break;
                default: throw new ArgumentException("Unknown SDK component kind");
            }
            if(t==null||t.IsAbstract||!typeof(Component).IsAssignableFrom(t))throw new InvalidOperationException("Component unavailable in installed VRChat SDK: "+kind);
            if(action=="list")return new JObject{["components"]=new JArray(ToolCatalog.Objects().SelectMany(g=>g.GetComponents(t)).OfType<Component>().Take(500).Select(ToolCatalog.ComponentInfo))};
            var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id")); var existing=go.GetComponent(t);
            if(kind=="world_descriptor")
            {
                if(go.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene()||UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null||UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(go.scene)||ToolCatalog.IsNdmfPreviewScene(go.scene))throw new ArgumentException("World descriptor requires the active normal scene");
                var descriptors=ToolCatalog.Objects().SelectMany(o=>o.GetComponents(t)).OfType<Component>().Where(c=>c!=null).ToArray();
                if(descriptors.Length>1||descriptors.Any(c=>c.gameObject!=go))throw new InvalidOperationException("World descriptor already exists; inspect/repair instead of adding. Existing component IDs: "+string.Join(", ",descriptors.Select(c=>c.GetInstanceID()+ " ("+ToolCatalog.HierarchyPath(c.gameObject)+")")));
            }
            if(existing!=null && !(kind=="pickup"&&a.Value<bool?>("networked")==true))return new JObject{["already_present"]=true,["component"]=ToolCatalog.ComponentInfo(existing)};
            return EditorOps.Atomic("Add VRChat "+kind,()=>{
                if(kind=="pickup") { if(go.GetComponent<Rigidbody>()==null)Undo.AddComponent<Rigidbody>(go); if(go.GetComponent<Collider>()==null)Undo.AddComponent<BoxCollider>(go); if(go.GetComponent<Rigidbody>()==null||go.GetComponent<Collider>()==null)throw new InvalidOperationException("Pickup physics creation failed"); }
                var c=existing; if(c==null)c=Undo.AddComponent(go,t); if(c==null)throw new InvalidOperationException("SDK component creation failed"); EditorOps.Dirty(c);
                if(kind=="pickup"&&a.Value<bool?>("networked")==true) {var sync=VrchatTools.FindType("VRC.SDK3.Components.VRCObjectSync"); if(sync==null)throw new InvalidOperationException("Object Sync unavailable"); if(go.GetComponent(sync)==null) {var added=Undo.AddComponent(go,sync); if(added==null)throw new InvalidOperationException("Object Sync failed");EditorOps.Dirty(added);} }
                return new JObject{["component"]=ToolCatalog.ComponentInfo(c),["object"]=ToolCatalog.ObjectInfo(go),["note"]="Configure fields with component.set and verify in SDK; no upload performed."};
            });
        }
        internal static JObject Expressions(string action,JObject a)
        {
            var menuType=VrchatTools.FindType("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu");var paramType=VrchatTools.FindType("VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters");
            if(menuType==null||paramType==null)throw new InvalidOperationException("Avatars SDK not installed");
            if(action=="create_menu"||action=="create_parameters") {ToolCatalog.Write();var path=EditorOps.AssetPath(a,"path",".asset",true);var asset=ScriptableObject.CreateInstance(action=="create_menu"?menuType:paramType);AssetDatabase.CreateAsset(asset,path);return EditorOps.Info(asset);}
            if(action=="assign")return EditorOps.Atomic("Assign expression assets",()=>{
                var c=ToolCatalog.FindComponent(a.Value<int>("id"));if(c.GetType().FullName!="VRC.SDK3.Avatars.Components.VRCAvatarDescriptor")throw new ArgumentException("Avatar descriptor component ID required");var so=new SerializedObject(c);var custom=so.FindProperty("customExpressions");if(custom==null)throw new InvalidOperationException("SDK customExpressions field unavailable");
                foreach(var pair in new[]{new{key="menu_path",property="expressionsMenu",type=menuType},new{key="parameters_path",property="expressionParameters",type=paramType}}) {if(a[pair.key]==null)continue;var asset=AssetDatabase.LoadAssetAtPath(EditorOps.AssetPath(a,pair.key,".asset"),pair.type);var p=so.FindProperty(pair.property);if(asset==null||p==null)throw new ArgumentException("Invalid expression asset or unavailable field: "+pair.key);p.objectReferenceValue=asset;if(p.objectReferenceValue!=asset)throw new ArgumentException("Incompatible asset");}custom.boolValue=true;so.ApplyModifiedProperties();EditorOps.Dirty(c);var result=ToolCatalog.ComponentInfo(c);result["expression_reference_audit"]=AuditExpressions(c);return result;
            });
            var obj=EditorOps.Load<ScriptableObject>(a,"path");bool menu=menuType.IsInstanceOfType(obj);if(!menu&&!paramType.IsInstanceOfType(obj))throw new ArgumentException("Expected VRChat expression asset");var serialized=new SerializedObject(obj);var list=serialized.FindProperty(menu?"controls":"parameters");if(list==null||!list.isArray)throw new InvalidOperationException("SDK expression layout unavailable");
            if(action=="inspect")return ExpressionInfo(obj,list,menu);
            return EditorOps.Atomic("Edit expression asset",()=>{
                string name=ToolCatalog.Required(a,"name");int index=-1;for(int i=0;i<list.arraySize;i++)if(list.GetArrayElementAtIndex(i).FindPropertyRelative("name")?.stringValue==name){index=i;break;}
                if(action=="remove") {if(index<0)throw new ArgumentException("Entry not found");list.DeleteArrayElementAtIndex(index);}
                else {
                    if((action=="upsert_control")!=menu)throw new ArgumentException("Wrong expression asset type");
                    bool isNew=index<0;if(index<0){if(menu&&list.arraySize>=8)throw new ArgumentException("VRChat menus allow at most 8 controls");index=list.arraySize;list.InsertArrayElementAtIndex(index);}var item=list.GetArrayElementAtIndex(index); RequiredField(item,"name").stringValue=name;
                    if(menu){
                        string kind=ToolCatalog.Required(a,"kind");int axes=kind=="RadialPuppet"?1:kind=="TwoAxisPuppet"?2:kind=="FourAxisPuppet"?4:0;
                        if(axes==0&&kind!="Toggle"&&kind!="Button"&&kind!="SubMenu")throw new ArgumentException("Supported controls: Toggle, Button, SubMenu, RadialPuppet, TwoAxisPuppet, FourAxisPuppet");
                        SetEnum(RequiredField(item,"type"),kind);
                        var parameter=RequiredField(RequiredField(item,"parameter"),"name");parameter.stringValue=kind=="Toggle"||kind=="Button"?ToolCatalog.Required(a,"parameter"):(a.Value<string>("parameter")??"");
                        RequiredField(item,"value").floatValue=a["value"]==null?1:EditorOps.Number(a["value"]);
                        var sub=RequiredField(item,"subMenu");sub.objectReferenceValue=null;
                        if(kind=="SubMenu"){var submenu=AssetDatabase.LoadAssetAtPath(EditorOps.AssetPath(a,"menu_path",".asset"),menuType);if(submenu==null||submenu==obj)throw new ArgumentException("Invalid submenu");sub.objectReferenceValue=submenu;}
                        var icon=item.FindPropertyRelative("icon");if(icon!=null){if(a["icon_path"]!=null)icon.objectReferenceValue=EditorOps.Load<Texture2D>(a,"icon_path");else if(isNew)icon.objectReferenceValue=null;}
                        var names=a["sub_parameters"] as JArray;
                        if((names?.Count??0)!=axes || (names!=null&&names.Any(x=>string.IsNullOrWhiteSpace(x.Value<string>()))))throw new ArgumentException("Control "+kind+" requires "+axes+" nonempty sub_parameters");
                        var subParams=item.FindPropertyRelative("subParameters");if(subParams==null||!subParams.isArray){if(axes>0)throw new InvalidOperationException("SDK axis parameters unavailable");}else{ subParams.arraySize=axes;for(int j=0;j<axes;j++)RequiredField(subParams.GetArrayElementAtIndex(j),"name").stringValue=names[j].Value<string>(); }
                        var labels=item.FindPropertyRelative("labels");if(labels!=null&&labels.isArray){labels.arraySize=axes>1?axes:0;for(int j=0;j<labels.arraySize;j++){var label=labels.GetArrayElementAtIndex(j);var labelName=label.FindPropertyRelative("name");if(labelName!=null)labelName.stringValue="";var labelIcon=label.FindPropertyRelative("icon");if(labelIcon!=null)labelIcon.objectReferenceValue=null;}}
                    }
                    else {string kind=ToolCatalog.Required(a,"kind");if(kind!="Bool"&&kind!="Int"&&kind!="Float")throw new ArgumentException("Bool, Int or Float required");SetEnum(RequiredField(item,"valueType"),kind);float value=a["value"]==null?0:EditorOps.Number(a["value"]);if((kind=="Bool"&&value!=0&&value!=1)||(kind=="Int"&&(value<0||value>255||value!=Mathf.Floor(value)))||(kind=="Float"&&(value< -1||value>1)))throw new ArgumentException("Invalid default value");RequiredField(item,"defaultValue").floatValue=value;RequiredField(item,"saved").boolValue=a.Value<bool?>("saved")??true;RequiredField(item,"networkSynced").boolValue=a.Value<bool?>("synced")??true;}
                }
                serialized.ApplyModifiedProperties();EditorOps.Dirty(obj);return ExpressionInfo(obj,list,menu);
            });
        }
        // Advisory only: generated parameters and built-ins are not fully known before SDK processing.
        internal static JObject AuditExpressions(Component descriptor)
        {
            var so=new SerializedObject(descriptor);var parameters=so.FindProperty("expressionParameters")?.objectReferenceValue;var menu=so.FindProperty("expressionsMenu")?.objectReferenceValue;
            var known=new Dictionary<string,string>(StringComparer.Ordinal);var issues=new JArray();int bits=0;
            var mergeSources=new Dictionary<string,JArray>(StringComparer.Ordinal);
            var mergeType=VrchatTools.FindType("nadena.dev.modular_avatar.core.ModularAvatarMergeAnimator");
            if(mergeType!=null)foreach(var merge in descriptor.GetComponentsInChildren(mergeType,true).OfType<Component>()){
                var source=new SerializedObject(merge).FindProperty("animator")?.objectReferenceValue as RuntimeAnimatorController;
                var controller=source as UnityEditor.Animations.AnimatorController;if(source is AnimatorOverrideController over)controller=over.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
                if(controller==null)continue;
                foreach(var parameter in controller.parameters){if(!mergeSources.TryGetValue(parameter.name,out var sources)){sources=new JArray();mergeSources.Add(parameter.name,sources);}sources.Add(new JObject{["component_id"]=merge.GetInstanceID(),["controller_path"]=AssetDatabase.GetAssetPath(source),["type"]=parameter.type.ToString()});}
            }
            if(parameters!=null){var arr=new SerializedObject(parameters).FindProperty("parameters");if(arr!=null&&arr.isArray)for(int i=0;i<arr.arraySize;i++){
                var item=arr.GetArrayElementAtIndex(i);string name=item.FindPropertyRelative("name")?.stringValue;var type=item.FindPropertyRelative("valueType");if(string.IsNullOrWhiteSpace(name)||type==null||type.enumValueIndex<0||type.enumValueIndex>=type.enumNames.Length)continue;
                string kind=type.enumNames[type.enumValueIndex];if(known.ContainsKey(name))issues.Add(new JObject{["code"]="duplicate_expression_parameter",["parameter"]=name});known[name]=kind;if(item.FindPropertyRelative("networkSynced")?.boolValue??true)bits+=kind=="Bool"?1:8;
            }}
            if(bits>256)issues.Add(new JObject{["code"]="estimated_sync_budget_exceeded",["estimated_synced_bits"]=bits});
            var visited=new HashSet<int>();var pending=new Queue<Object>();if(menu!=null)pending.Enqueue(menu);
            while(pending.Count>0&&visited.Count<128){var current=pending.Dequeue();if(current==null||!visited.Add(current.GetInstanceID()))continue;var controls=new SerializedObject(current).FindProperty("controls");if(controls==null||!controls.isArray)continue;
                if(controls.arraySize>8)issues.Add(new JObject{["code"]="menu_capacity_exceeded",["menu_path"]=AssetDatabase.GetAssetPath(current)});
                for(int i=0;i<Math.Min(controls.arraySize,64);i++){
                    var control=controls.GetArrayElementAtIndex(i);string label=control.FindPropertyRelative("name")?.stringValue;string path=AssetDatabase.GetAssetPath(current);
                    void Check(string name,bool axis){if(string.IsNullOrWhiteSpace(name))return;if(!known.TryGetValue(name,out string kind)){bool hasMerge=mergeSources.TryGetValue(name,out var sources);issues.Add(new JObject{["code"]="unresolved_menu_parameter",["menu_path"]=path,["control"]=label,["parameter"]=name,["found_in_authored_merge_source"]=hasMerge,["authored_merge_sources"]=hasMerge?sources.DeepClone():new JArray(),["note"]=hasMerge?"Present in an authored merge controller but not declared in assigned expression asset; parameter injection and processed runtime behavior are not verified":"Not declared in assigned expression asset; built-in or build-time injected parameter possible"});}else if(axis&&kind!="Float")issues.Add(new JObject{["code"]="puppet_parameter_not_float",["menu_path"]=path,["control"]=label,["parameter"]=name,["type"]=kind});}
                    Check(control.FindPropertyRelative("parameter")?.FindPropertyRelative("name")?.stringValue,false);var axes=control.FindPropertyRelative("subParameters");if(axes!=null&&axes.isArray)for(int j=0;j<Math.Min(axes.arraySize,4);j++)Check(axes.GetArrayElementAtIndex(j).FindPropertyRelative("name")?.stringValue,true);
                    var child=control.FindPropertyRelative("subMenu")?.objectReferenceValue;if(child!=null&&!visited.Contains(child.GetInstanceID()))pending.Enqueue(child);
                }
            }
            return new JObject{["issues"]=issues,["menus_scanned"]=visited.Count,["truncated"]=pending.Count>0,["estimated_synced_bits"]=bits,["note"]="Authored asset audit; not official SDK or processed-avatar validation."};
        }
        private static SerializedProperty RequiredField(SerializedProperty p,string name)=>p.FindPropertyRelative(name)??throw new InvalidOperationException("SDK field unavailable: "+name);
        private static void SetEnum(SerializedProperty p,string value){int idx=Array.IndexOf(p.enumNames,value);if(idx<0)throw new ArgumentException("Enum value not supported: "+value);p.enumValueIndex=idx;}
        private static JObject ExpressionInfo(Object asset,SerializedProperty list,bool menu){var result=EditorOps.Info(asset);var rows=new JArray();int bits=0;for(int i=0;i<list.arraySize;i++){var p=list.GetArrayElementAtIndex(i);var e=p.FindPropertyRelative(menu?"type":"valueType");string kind=e==null||e.enumValueIndex<0||e.enumValueIndex>=e.enumNames.Length?"Unknown":e.enumNames[e.enumValueIndex];var row=new JObject{["name"]=p.FindPropertyRelative("name")?.stringValue,["kind"]=kind};if(menu){row["parameter"]=p.FindPropertyRelative("parameter")?.FindPropertyRelative("name")?.stringValue;row["value"]=p.FindPropertyRelative("value")?.floatValue??0;row["submenu"]=AssetDatabase.GetAssetPath(p.FindPropertyRelative("subMenu")?.objectReferenceValue);row["icon"]=AssetDatabase.GetAssetPath(p.FindPropertyRelative("icon")?.objectReferenceValue);var axes=p.FindPropertyRelative("subParameters");row["sub_parameters"]=new JArray(axes!=null&&axes.isArray?Enumerable.Range(0,axes.arraySize).Select(j=>axes.GetArrayElementAtIndex(j).FindPropertyRelative("name")?.stringValue):Enumerable.Empty<string>());}else{bool synced=p.FindPropertyRelative("networkSynced")?.boolValue??true;row["synced"]=synced;row["saved"]=p.FindPropertyRelative("saved")?.boolValue??false;row["default"]=p.FindPropertyRelative("defaultValue")?.floatValue??0;if(synced)bits+=kind=="Bool"?1:8;}rows.Add(row);}result["entries"]=rows;if(!menu){result["estimated_synced_bits"]=bits;result["estimated_sync_budget_exceeded"]=bits>256;result["note"]="Estimated authored sync bits against 256-bit budget; build-time injection and SDK validation may change final cost.";}return result;}
    }
}
