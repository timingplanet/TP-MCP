using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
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
            if(action=="compare_parameters")
            {
                var left=EditorOps.Load<ScriptableObject>(a,"path");var right=EditorOps.Load<ScriptableObject>(a,"other_path");
                if(!paramType.IsInstanceOfType(left)||!paramType.IsInstanceOfType(right))throw new ArgumentException("Require two expression parameter assets");
                var l=ParameterRows(left);var r=ParameterRows(right);var issues=DeveloperWorkflowPolicy.CompareExpressionRows(l,r);
                int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);
                return new JObject{["left"]=EditorOps.Info(left),["right"]=EditorOps.Info(right),["left_count"]=l.Count,["right_count"]=r.Count,["same_asset"]=left==right,["authored_layout_matches"]=issues.Count==0,["additional_settings_fully_inspected"]=!l.Concat(r).Any(x=>((JObject)x["advanced_settings"]).Properties().Any(p=>p.Value.Type==JTokenType.String&&p.Value.Value<string>().StartsWith("uninspected:",StringComparison.Ordinal))),["difference_count"]=issues.Count,["offset"]=offset,["differences"]=new JArray(issues.Skip(offset).Take(limit)),["note"]="Ordered authored list, names, types, sync flags and observable additional settings. Prefer the same asset for PC and Quest; processed network layout is not verified."};
            }
            if(action=="create_menu"||action=="create_parameters") {ToolCatalog.Write();var path=EditorOps.AssetPath(a,"path",".asset",true);var asset=ScriptableObject.CreateInstance(action=="create_menu"?menuType:paramType);AssetDatabase.CreateAsset(asset,path);return EditorOps.Info(asset);}
            if(action=="assign")return EditorOps.Atomic("Assign expression assets",()=>{
                var c=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id"));if(c.GetType().FullName!="VRC.SDK3.Avatars.Components.VRCAvatarDescriptor")throw new ArgumentException("Avatar descriptor component ID required");if(a["menu_path"]==null&&a["parameters_path"]==null)throw new ArgumentException("Provide menu_path or parameters_path");Undo.RecordObject(c,"Assign expression assets");var so=new SerializedObject(c);var custom=so.FindProperty("customExpressions");if(custom==null)throw new InvalidOperationException("SDK customExpressions field unavailable");
                foreach(var pair in new[]{new{key="menu_path",property="expressionsMenu",type=menuType},new{key="parameters_path",property="expressionParameters",type=paramType}}) {if(a[pair.key]==null)continue;var asset=AssetDatabase.LoadAssetAtPath(EditorOps.AssetPath(a,pair.key,".asset"),pair.type);var p=so.FindProperty(pair.property);if(asset==null||p==null)throw new ArgumentException("Invalid expression asset or unavailable field: "+pair.key);if(p.objectReferenceValue!=null&&p.objectReferenceValue!=asset&&a.Value<bool?>("replace")!=true)throw new ArgumentException("Existing expression asset would be replaced; inspect then set replace=true");p.objectReferenceValue=asset;if(p.objectReferenceValue!=asset)throw new ArgumentException("Incompatible asset");}custom.boolValue=true;so.ApplyModifiedProperties();EditorOps.Dirty(c);var result=ToolCatalog.ComponentInfo(c);result["expression_reference_audit"]=AuditExpressions(c);return result;
            });
            var obj=EditorOps.Load<ScriptableObject>(a,"path");bool menu=menuType.IsInstanceOfType(obj);if(!menu&&!paramType.IsInstanceOfType(obj))throw new ArgumentException("Expected VRChat expression asset");var serialized=new SerializedObject(obj);var list=serialized.FindProperty(menu?"controls":"parameters");if(list==null||!list.isArray)throw new InvalidOperationException("SDK expression layout unavailable");
            if(action=="inspect")return ExpressionInfo(obj,list,menu);
            string expressionPath=AssetDatabase.GetAssetPath(obj);
            if(AssetDatabase.LoadMainAssetAtPath(expressionPath)!=obj)throw new ArgumentException("Edit only a main expression asset");
            return EditorOps.Atomic("Edit expression asset",()=>{
                serialized.Update();list=serialized.FindProperty(menu?"controls":"parameters");
                RequireExpressionRevision(obj,a.Value<string>("expected_revision"));
                Undo.RegisterCompleteObjectUndo(obj,"Edit expression asset");
                string name=ToolCatalog.Required(a,"name");var matches=Enumerable.Range(0,list.arraySize).Where(i=>list.GetArrayElementAtIndex(i).FindPropertyRelative("name")?.stringValue==name).ToArray();
                int index=matches.Length==1?matches[0]:-1;
                if(a["entry_index"]!=null){index=a.Value<int>("entry_index");if(index<0||index>=list.arraySize||!matches.Contains(index))throw new ArgumentException("Entry index/name mismatch; inspect again");}
                else if(matches.Length>1)throw new ArgumentException("Ambiguous entry name; provide exact entry_index from inspect");
                if(action=="remove"&&a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required; removal can change PC/Quest sync order");
                bool freshParameter=!menu&&index<0&&action=="upsert_parameter";
                if(freshParameter)
                {
                    if(list.arraySize>=8192)throw new ArgumentException("Expression parameter count exceeds supported limit");
                    AppendFreshParameter(obj,list.arraySize);
                    serialized.Update();list=serialized.FindProperty("parameters");index=list.arraySize-1;
                    SetEnum(RequiredField(list.GetArrayElementAtIndex(index),"valueType"),ToolCatalog.Required(a,"kind"));
                    // Preserve the caller arguments; defaults are applied on the new element.
                    var fresh=list.GetArrayElementAtIndex(index);RequiredField(fresh,"saved").boolValue=true;RequiredField(fresh,"networkSynced").boolValue=true;RequiredField(fresh,"defaultValue").floatValue=0;
                }
                if(action=="remove") {if(index<0)throw new ArgumentException("Entry not found");int count=list.arraySize;list.DeleteArrayElementAtIndex(index);if(list.arraySize!=count-1)throw new InvalidOperationException("SDK entry was not removed");}
                else {
                    if((action=="upsert_control")!=menu)throw new ArgumentException("Wrong expression asset type");
                    bool isNew=index<0;if(index<0){if(menu&&list.arraySize>=8)throw new ArgumentException("VRChat menus allow at most 8 controls");index=list.arraySize;list.InsertArrayElementAtIndex(index);}var item=list.GetArrayElementAtIndex(index); string oldKind=EnumValue(item.FindPropertyRelative(menu?"type":"valueType"));RequiredField(item,"name").stringValue=name;
                    if(menu){
                        string kind=ToolCatalog.Required(a,"kind");int axes=kind=="RadialPuppet"?1:kind=="TwoAxisPuppet"?2:kind=="FourAxisPuppet"?4:0;
                        if(axes==0&&kind!="Toggle"&&kind!="Button"&&kind!="SubMenu")throw new ArgumentException("Supported controls: Toggle, Button, SubMenu, RadialPuppet, TwoAxisPuppet, FourAxisPuppet");
                        SetEnum(RequiredField(item,"type"),kind);
                        var parameter=RequiredField(RequiredField(item,"parameter"),"name");parameter.stringValue=kind=="Toggle"||kind=="Button"?ToolCatalog.Required(a,"parameter"):(a.Value<string>("parameter")??"");
                        SetControlValue(item,isNew,oldKind,kind,a["value"]);
                        var sub=RequiredField(item,"subMenu");sub.objectReferenceValue=null;
                        if(kind=="SubMenu"){var submenu=AssetDatabase.LoadAssetAtPath(EditorOps.AssetPath(a,"menu_path",".asset"),menuType);if(submenu==null||submenu==obj)throw new ArgumentException("Invalid submenu");var graph=MenuGraph(submenu,out bool complete);if(!complete||DeveloperWorkflowPolicy.CycleNodes(graph).Length>0||DeveloperWorkflowPolicy.Reaches(MenuId(submenu),MenuId(obj),graph))throw new ArgumentException("Submenu would create a cycle or traversal could not be verified");sub.objectReferenceValue=submenu;}
                        var icon=item.FindPropertyRelative("icon");if(icon!=null){if(a["icon_path"]!=null&&a.Value<bool?>("clear_icon")==true)throw new ArgumentException("Choose icon_path or clear_icon");if(a["icon_path"]!=null)icon.objectReferenceValue=EditorOps.Load<Texture2D>(a,"icon_path");else if(isNew||a.Value<bool?>("clear_icon")==true)icon.objectReferenceValue=null;}
                        var names=a["sub_parameters"] as JArray;
                        if((names?.Count??0)!=axes || (names!=null&&names.Any(x=>string.IsNullOrWhiteSpace(x.Value<string>()))))throw new ArgumentException("Control "+kind+" requires "+axes+" nonempty sub_parameters");
                        if(names!=null&&names.Values<string>().Distinct(StringComparer.Ordinal).Count()!=names.Count)throw new ArgumentException("Control "+kind+" requires distinct sub_parameters; duplicate axis names are not supported");
                        var subParams=item.FindPropertyRelative("subParameters");if(subParams==null||!subParams.isArray){if(axes>0)throw new InvalidOperationException("SDK axis parameters unavailable");}else{ subParams.arraySize=axes;for(int j=0;j<axes;j++)RequiredField(subParams.GetArrayElementAtIndex(j),"name").stringValue=names[j].Value<string>(); }
                        var labels=item.FindPropertyRelative("labels");if(labels!=null&&labels.isArray&&(isNew||oldKind!=kind)){labels.arraySize=axes>1?axes:0;for(int j=0;j<labels.arraySize;j++){var label=labels.GetArrayElementAtIndex(j);var labelName=label.FindPropertyRelative("name");if(labelName!=null)labelName.stringValue="";var labelIcon=label.FindPropertyRelative("icon");if(labelIcon!=null)labelIcon.objectReferenceValue=null;}}
                    }
                    else {
                        string kind=ToolCatalog.Required(a,"kind");if(kind!="Bool"&&kind!="Int"&&kind!="Float")throw new ArgumentException("Bool, Int or Float required");
                        if(oldKind!=kind)throw new ArgumentException("Existing parameter type changes require SDK inspector review");
                        if(a["value"]!=null)
                        {
                            SetParameterDefault(obj,item,kind,EditorOps.Number(a["value"]),freshParameter);
                        }
                        if(a["saved"]!=null)RequiredField(item,"saved").boolValue=a.Value<bool>("saved");
                        if(a["synced"]!=null)RequiredField(item,"networkSynced").boolValue=a.Value<bool>("synced");
                    }
                }
                serialized.ApplyModifiedProperties();EditorOps.Dirty(obj);serialized.Update();return ExpressionInfo(obj,serialized.FindProperty(menu?"controls":"parameters"),menu);
            });
        }
        // The on-disk token alone misses Inspector and MCP edits that have not been saved.
        // EditorJsonUtility uses Unity's native serialized representation, including SDK
        // fields that are not exposed in the compact inspect response. Tokens are opaque.
        internal static string ExpressionRevision(Object asset)
        {
            string snapshot=EditorJsonUtility.ToJson(asset,false);
            if(string.IsNullOrEmpty(snapshot)||snapshot.Length>16777216)throw new InvalidOperationException("Expression live snapshot unavailable or exceeds revision bound");
            return DeveloperWorkflowPolicy.ReviewToken("expression-live-revision-v1",AssetWorkflow.Revision(AssetDatabase.GetAssetPath(asset)),snapshot);
        }
        internal static void RequireExpressionRevision(Object asset,string expected)
        {
            if(expected!=null&&expected!=ExpressionRevision(asset))throw new InvalidOperationException("Expression asset revision changed; inspect again");
        }
        internal static void SetControlValue(SerializedProperty item,bool isNew,string oldKind,string kind,JToken supplied)
        {
            var value=RequiredField(item,"value");
            value.floatValue=DeveloperWorkflowPolicy.ControlValue(isNew,oldKind,kind,value.floatValue,supplied==null?(float?)null:EditorOps.Number(supplied));
        }
        internal static void SetParameterDefault(Object asset,SerializedProperty item,string kind,float value,bool freshParameter)
        {
            if(!DeveloperWorkflowPolicy.ValidLegacyExpressionDefault(kind,value))throw new ArgumentException("Default outside legacy range; advanced representation values must be edited in SDK inspector");
            var current=RequiredField(item,"defaultValue");
            if(!freshParameter&&value!=current.floatValue)
            {
                var actual=AdvancedSettings(item);
                if(actual.Count>0)
                {
                    // Compare against a genuinely fresh parameter of this installed SDK,
                    // not field presence or a hard-coded SDK version. Unknown complex
                    // representations remain protected even if their labels match.
                    var stock=ScriptableObject.CreateInstance(asset.GetType());
                    try
                    {
                        var so=new SerializedObject(stock);var array=so.FindProperty("parameters");
                        if(array==null||!array.isArray)throw new InvalidOperationException("SDK parameter array unavailable");
                        array.arraySize=0;so.ApplyModifiedPropertiesWithoutUndo();
                        AppendFreshParameter(stock,0);so.Update();var entry=so.FindProperty("parameters").GetArrayElementAtIndex(0);
                        SetEnum(RequiredField(entry,"valueType"),kind);
                        so.ApplyModifiedPropertiesWithoutUndo();so.Update();entry=so.FindProperty("parameters").GetArrayElementAtIndex(0);
                        if(!DeveloperWorkflowPolicy.StockExpressionSettings(actual,AdvancedSettings(entry)))
                            throw new ArgumentException("Customized or uninspected SDK parameter default edits require SDK inspector; omitted defaults are preserved");
                    }
                    finally{Object.DestroyImmediate(stock);}
                }
            }
            current.floatValue=value;
        }
        static string EnumValue(SerializedProperty p)=>p!=null&&p.propertyType==SerializedPropertyType.Enum&&p.enumValueIndex>=0&&p.enumValueIndex<p.enumNames.Length?p.enumNames[p.enumValueIndex]:"Unknown";
        internal static void AppendFreshParameter(Object obj,int count)
        {
            var field=obj.GetType().GetField("parameters",BindingFlags.Public|BindingFlags.Instance);
            if(field==null||!field.FieldType.IsArray)throw new InvalidOperationException("SDK parameter array unavailable; add entry in SDK inspector");
            var old=field.GetValue(obj) as Array;if((old?.Length??0)!=count)throw new InvalidOperationException("SDK parameter array differs from serialized view");
            var element=field.FieldType.GetElementType();var fresh=Activator.CreateInstance(element);
            var next=Array.CreateInstance(element,count+1);if(old!=null)Array.Copy(old,next,count);next.SetValue(fresh,count);field.SetValue(obj,next);
        }
        static JObject AdvancedSettings(SerializedProperty item)
        {
            var extra=new JObject();var cursor=item.Copy();var end=cursor.GetEndProperty();bool enter=true;
            while(cursor.Next(enter)&&!SerializedProperty.EqualContents(cursor,end))
            {
                enter=false;if(cursor.depth!=item.depth+1)continue;
                if(new[]{"name","valueType","defaultValue","saved","networkSynced"}.Contains(cursor.name))continue;
                JToken value;
                switch(cursor.propertyType)
                {
                    case SerializedPropertyType.Boolean:value=new JValue(cursor.boolValue);break;
                    case SerializedPropertyType.Integer:value=new JValue(cursor.longValue);break;
                    case SerializedPropertyType.Float:value=new JValue(cursor.doubleValue);break;
                    case SerializedPropertyType.Enum:value=new JValue(EnumValue(cursor));break;
                    case SerializedPropertyType.String:value=new JValue(cursor.stringValue);break;
                    default:value=new JValue("uninspected:"+cursor.propertyType);break;
                }
                extra[cursor.name]=value;
            }
            return extra;
        }
        internal static JArray ParameterRows(Object asset)
        {
            var list=new SerializedObject(asset).FindProperty("parameters");if(list==null||!list.isArray||list.arraySize>8192)throw new InvalidOperationException("SDK parameter list unavailable or exceeds inspection bound");
            return new JArray(Enumerable.Range(0,list.arraySize).Select(i=>{var item=list.GetArrayElementAtIndex(i);return new JObject{["index"]=i,["name"]=RequiredField(item,"name").stringValue,["kind"]=EnumValue(RequiredField(item,"valueType")),["synced"]=RequiredField(item,"networkSynced").boolValue,["advanced_settings"]=AdvancedSettings(item)};}));
        }
        internal static JObject Budget(Object asset,int legacyBits)
        {
            // Prefer the SDK's own public cost calculation when present. Fallback is
            // clearly labeled and never used as a conclusive advanced-layout verdict.
            int? cost=null;try{var method=asset?.GetType().GetMethod("CalcTotalCost",BindingFlags.Public|BindingFlags.Instance,null,Type.EmptyTypes,null);if(method!=null&&method.ReturnType==typeof(int)){int n=(int)method.Invoke(asset,null);if(n>=0)cost=n;}}catch{}
            return new JObject{["estimated_synced_bits"]=cost??legacyBits,["legacy_default_width_estimate"]=legacyBits,["sync_budget_source"]=cost.HasValue?"sdk_public_cost":"legacy_default_width_estimate",["estimated_sync_budget_exceeded"]=cost.HasValue?(JToken)new JValue(cost.Value>256):JValue.CreateNull()};
        }
        static string MenuId(Object menu)=>menu.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture);
        static Dictionary<string,string[]> MenuGraph(Object root,out bool complete)
        {
            var graph=new Dictionary<string,string[]>(StringComparer.Ordinal);var pending=new Queue<Object>();pending.Enqueue(root);complete=true;
            while(pending.Count>0)
            {
                var item=pending.Dequeue();if(item==null)continue;string id=MenuId(item);if(graph.ContainsKey(id))continue;
                if(graph.Count>=128){complete=false;break;}var controls=new SerializedObject(item).FindProperty("controls");
                if(controls==null||!controls.isArray||controls.arraySize>64){complete=false;break;}
                var links=new List<Object>();for(int i=0;i<controls.arraySize;i++){var child=controls.GetArrayElementAtIndex(i).FindPropertyRelative("subMenu")?.objectReferenceValue;if(child!=null)links.Add(child);}
                graph[id]=links.Select(MenuId).Distinct().ToArray();foreach(var child in links)pending.Enqueue(child);
            }
            return graph;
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
            var budget=Budget(parameters,bits);if(budget.Value<bool?>("estimated_sync_budget_exceeded")==true)issues.Add(new JObject{["code"]="sdk_sync_budget_exceeded",["estimated_synced_bits"]=budget["estimated_synced_bits"].DeepClone()});
            if(menu!=null){var graph=MenuGraph(menu,out bool complete);var cycles=DeveloperWorkflowPolicy.CycleNodes(graph);if(cycles.Length>0)issues.Add(new JObject{["code"]="submenu_cycle",["menu_instance_ids"]=new JArray(cycles)});if(!complete)issues.Add(new JObject{["code"]="menu_graph_incomplete"});}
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
            return new JObject{["issues"]=issues,["menus_scanned"]=visited.Count,["truncated"]=pending.Count>0,["estimated_synced_bits"]=budget["estimated_synced_bits"].DeepClone(),["sync_budget_source"]=budget["sync_budget_source"].DeepClone(),["note"]="Authored asset audit; not official SDK or processed-avatar validation."};
        }
        private static SerializedProperty RequiredField(SerializedProperty p,string name)=>p.FindPropertyRelative(name)??throw new InvalidOperationException("SDK field unavailable: "+name);
        private static void SetEnum(SerializedProperty p,string value){int idx=Array.IndexOf(p.enumNames,value);if(idx<0)throw new ArgumentException("Enum value not supported: "+value);p.enumValueIndex=idx;}
        private static JObject ExpressionInfo(Object asset,SerializedProperty list,bool menu){var result=EditorOps.Info(asset);result["revision"]=ExpressionRevision(asset);var rows=new JArray();int bits=0;if(list.arraySize>8192)throw new InvalidOperationException("Expression asset exceeds inspection bound");for(int i=0;i<list.arraySize;i++){var p=list.GetArrayElementAtIndex(i);var e=p.FindPropertyRelative(menu?"type":"valueType");string kind=e==null||e.enumValueIndex<0||e.enumValueIndex>=e.enumNames.Length?"Unknown":e.enumNames[e.enumValueIndex];var row=new JObject{["index"]=i,["name"]=p.FindPropertyRelative("name")?.stringValue,["kind"]=kind};if(menu){row["parameter"]=p.FindPropertyRelative("parameter")?.FindPropertyRelative("name")?.stringValue;row["value"]=p.FindPropertyRelative("value")?.floatValue??0;row["submenu"]=AssetDatabase.GetAssetPath(p.FindPropertyRelative("subMenu")?.objectReferenceValue);row["icon"]=AssetDatabase.GetAssetPath(p.FindPropertyRelative("icon")?.objectReferenceValue);var axes=p.FindPropertyRelative("subParameters");row["sub_parameters"]=new JArray(axes!=null&&axes.isArray?Enumerable.Range(0,axes.arraySize).Select(j=>axes.GetArrayElementAtIndex(j).FindPropertyRelative("name")?.stringValue):Enumerable.Empty<string>());}else{bool synced=p.FindPropertyRelative("networkSynced")?.boolValue??true;row["synced"]=synced;row["saved"]=p.FindPropertyRelative("saved")?.boolValue??false;row["default"]=p.FindPropertyRelative("defaultValue")?.floatValue??0;row["advanced_settings"]=AdvancedSettings(p);if(synced)bits+=kind=="Bool"?1:8;}rows.Add(row);}result["entries"]=rows;if(!menu){result.Merge(Budget(asset,bits));result["note"]="Authored sync cost against 256-bit budget; legacy fallback assumes default widths. Build-time injection can change final cost.";}return result;}
    }
}
