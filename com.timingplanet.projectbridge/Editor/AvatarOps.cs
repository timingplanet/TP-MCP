using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class AvatarOps
    {
        private static Component Descriptor(JObject a)
        {
            var d = ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id"));
            if (d.GetType().FullName != "VRC.SDK3.Avatars.Components.VRCAvatarDescriptor")
                throw new ArgumentException("VRChat avatar descriptor component ID required");
            return d;
        }
        internal static string Relative(Transform root, Transform target)
        {
            if (target != root && !target.IsChildOf(root)) throw new ArgumentException("Target must be inside the supplied hierarchy root");
            for (var t = target; t != root; t = t.parent)
            {
                if (t.name.Contains("/") || t.parent.Cast<Transform>().Count(s => s.name == t.name) != 1)
                    throw new ArgumentException("Ambiguous animation path; rename duplicate siblings or names containing slash");
            }
            return AnimationUtility.CalculateTransformPath(target, root);
        }
        private static JObject Asset(Object o) => o == null ? null : EditorOps.Info(o);
        private static string EnumName(SerializedProperty p) => p != null && p.propertyType == SerializedPropertyType.Enum && p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length ? p.enumNames[p.enumValueIndex] : null;
        private static IEnumerable<SerializedProperty> Slots(SerializedObject so)
        {
            foreach (var name in new[]{"baseAnimationLayers", "specialAnimationLayers"})
            {
                var array = so.FindProperty(name); if (array == null || !array.isArray) continue;
                for(int i=0;i<array.arraySize;i++) yield return array.GetArrayElementAtIndex(i);
            }
        }
        private static JArray LayerInfo(SerializedObject so) => new JArray(Slots(so).Select(p => new JObject {
            ["layer"] = EnumName(p.FindPropertyRelative("type")),
            ["slot"] = p.propertyPath,
            ["is_default"] = p.FindPropertyRelative("isDefault")?.boolValue ?? false,
            ["controller"] = Asset(p.FindPropertyRelative("animatorController")?.objectReferenceValue),
            ["mask"] = Asset(p.FindPropertyRelative("mask")?.objectReferenceValue)
        }));
        internal static JObject Run(string action, JObject a)
        {
            if(action == "inspect") return VrchatTools.Avatar(a);
            var d = Descriptor(a); var root = d.transform; var so = new SerializedObject(d);
            if(action == "playable_controllers")
            {
                var rows=new JArray();string filter=a.Value<string>("parameter");int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,100,200);
                foreach(var slot in Slots(so)){
                    var source=slot.FindPropertyRelative("animatorController")?.objectReferenceValue as RuntimeAnimatorController;
                    var controller=source as AnimatorController;if(source is AnimatorOverrideController over)controller=over.runtimeAnimatorController as AnimatorController;
                    var all=controller==null?Array.Empty<AnimatorControllerParameter>():controller.parameters;
                    var filtered=all.Where(x=>string.IsNullOrEmpty(filter)||x.name==filter).ToArray();
                    var layers=controller==null?Array.Empty<AnimatorControllerLayer>():controller.layers;
                    rows.Add(new JObject{["layer"]=EnumName(slot.FindPropertyRelative("type")),["slot"]=slot.propertyPath,["is_default"]=slot.FindPropertyRelative("isDefault")?.boolValue??false,["controller"]=Asset(source),["base_controller"]=Asset(controller),["parameter_count"]=all.Length,["matching_parameter_count"]=filtered.Length,["parameters"]=new JArray(filtered.Skip(offset).Take(limit).Select(x=>new JObject{["name"]=x.name,["type"]=x.type.ToString()})),["layer_count"]=layers.Length,["layers"]=new JArray(layers.Take(200).Select((x,i)=>new JObject{["index"]=i,["name"]=x.name,["default_weight"]=x.defaultWeight})),["layers_truncated"]=layers.Length>200});
                }
                return new JObject{["descriptor_id"]=d.GetInstanceID(),["object_id"]=d.gameObject.GetInstanceID(),["playing"]=EditorApplication.isPlaying,["customize_animation_layers"]=so.FindProperty("customizeAnimationLayers")?.boolValue??false,["root_animator_controller"]=Asset(d.GetComponent<Animator>()?.runtimeAnimatorController),["playable_controllers"]=rows,["offset"]=offset,["note"]="Current descriptor references, including generated controllers when retained by the processor. Not proof of playback; SDK/emulator graphs may be separate or inaccessible. Inspect runtime_test.playable_graph on the actual runtime Animator."};
            }
            if(action == "inventory")
            {
                int limit=ToolCatalog.Limit(a,20,50); int offset=Math.Max(0,a.Value<int?>("offset")??0);
                var renderers=d.GetComponentsInChildren<Renderer>(true);
                var rows = new JArray();
                foreach(var r in renderers.Skip(offset).Take(limit))
                {
                    string relative=null; string problem=null;
                    try { relative=Relative(root,r.transform); } catch(ArgumentException e) { problem=e.Message; }
                    var skin=r as SkinnedMeshRenderer;
                    var mesh=skin!=null?skin.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
                    var shapes=new JArray();
                    if(skin!=null&&mesh!=null) for(int i=0;i<Math.Min(mesh.blendShapeCount,50);i++) shapes.Add(new JObject{["index"]=i,["name"]=mesh.GetBlendShapeName(i),["weight"]=skin.GetBlendShapeWeight(i)});
                    rows.Add(new JObject{["id"]=r.GetInstanceID(),["object_id"]=r.gameObject.GetInstanceID(),["relative_path"]=relative,["path_problem"]=problem,["type"]=r.GetType().FullName,["mesh"]=Asset(mesh),["vertices"]=mesh==null?0:mesh.vertexCount,["enabled"]=r.enabled,["active"]=r.gameObject.activeInHierarchy,["materials"]=new JArray(r.sharedMaterials.Select((m,i)=>new JObject{["slot"]=i,["asset"]=Asset(m)})),["blendshapes"]=shapes,["blendshape_count"]=skin!=null&&mesh!=null?mesh.blendShapeCount:0});
                }
                return new JObject{["avatar"]=ToolCatalog.ObjectInfo(d.gameObject),["descriptor_id"]=d.GetInstanceID(),["renderer_count"]=renderers.Length,["offset"]=offset,["next_offset"]=offset+rows.Count<renderers.Length?(JToken)(offset+rows.Count):JValue.CreateNull(),["renderers"]=rows,["layers"]=LayerInfo(so),["expression_menu"]=Asset(so.FindProperty("expressionsMenu")?.objectReferenceValue),["expression_parameters"]=Asset(so.FindProperty("expressionParameters")?.objectReferenceValue)};
            }
            if(action=="blendshapes")
            {
                var skin=ToolCatalog.ResolveComponent<SkinnedMeshRenderer>(ToolCatalog.RequiredId(a,"target_id"));
                if(skin==null||skin.sharedMesh==null)throw new ArgumentException("SkinnedMeshRenderer with mesh required");
                Relative(root,skin.transform);var mesh=skin.sharedMesh;int offset=Math.Max(0,a.Value<int?>("offset")??0);int limit=ToolCatalog.Limit(a,100,500);
                var rows=new JArray();for(int i=offset;i<mesh.blendShapeCount && rows.Count<limit;i++)rows.Add(new JObject{["index"]=i,["name"]=mesh.GetBlendShapeName(i),["weight"]=skin.GetBlendShapeWeight(i)});
                return new JObject{["renderer_id"]=skin.GetInstanceID(),["count"]=mesh.blendShapeCount,["offset"]=offset,["next_offset"]=offset+rows.Count<mesh.blendShapeCount?(JToken)(offset+rows.Count):JValue.CreateNull(),["blendshapes"]=rows};
            }
            if(action=="set_blendshapes")
            {
                var skin=ToolCatalog.ResolveComponent<SkinnedMeshRenderer>(ToolCatalog.RequiredId(a,"target_id"));
                if(skin.sharedMesh==null)throw new ArgumentException("SkinnedMeshRenderer with mesh required");Relative(root,skin.transform);
                if(!(a["weights"] is JArray weights)||weights.Count<1||weights.Count>128)throw new ArgumentException("Provide 1–128 blendshape entries");
                var plan=new Dictionary<int,float>();var mesh=skin.sharedMesh;
                foreach(var row in weights.OfType<JObject>())
                {
                    if(row.Properties().Any(x=>!new[]{"name","index","value"}.Contains(x.Name)))throw new ArgumentException("Unknown blendshape entry field");
                    string name=row["name"]==null?null:ToolCatalog.Required(row,"name");
                    if(row["index"]!=null&&row["index"].Type!=JTokenType.Integer)throw new ArgumentException("Integer blendshape index required");
                    int i=row["index"]==null?(name==null?-1:mesh.GetBlendShapeIndex(name)):row.Value<int>("index");
                    float value=EditorOps.Number(row["value"]);
                    if(i<0||i>=mesh.blendShapeCount||(name!=null&&mesh.GetBlendShapeName(i)!=name)||value<0||value>100||plan.ContainsKey(i))
                        throw new ArgumentException("Invalid or duplicate blendshape selection; inspect exact mesh and weights");
                    plan.Add(i,value);
                }
                if(plan.Count!=weights.Count)throw new ArgumentException("Each blendshape entry must be an object");
                return EditorOps.Atomic("Set avatar blendshape weights",()=>{
                    Undo.RecordObject(skin,"Set blendshape weights");
                    var before=new JArray(plan.Select(x=>new JObject{["index"]=x.Key,["name"]=mesh.GetBlendShapeName(x.Key),["weight"]=skin.GetBlendShapeWeight(x.Key)}));
                    foreach(var pair in plan)skin.SetBlendShapeWeight(pair.Key,pair.Value);
                    EditorOps.Dirty(skin);
                    return new JObject{["renderer_id"]=skin.GetInstanceID(),["before"]=before,["after"]=new JArray(plan.Select(x=>new JObject{["index"]=x.Key,["name"]=mesh.GetBlendShapeName(x.Key),["weight"]=skin.GetBlendShapeWeight(x.Key)}))};
                });
            }
            if(action=="dynamics")
            {
                var types=new[]{"VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone","VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBoneCollider","VRC.SDK3.Dynamics.Contact.Components.VRCContactSender","VRC.SDK3.Dynamics.Contact.Components.VRCContactReceiver"};
                var available=types.Select(n=>new{ name=n,type=VrchatTools.FindType(n)}).ToArray();
                var rows=new JArray();
                foreach(var entry in available.Where(x=>x.type!=null))
                    foreach(var c in d.GetComponentsInChildren(entry.type,true).OfType<Component>())
                    {
                        var serialized=new SerializedObject(c);var fields=new JObject();
                        foreach(string key in new[]{"rootTransform","radius","height","shapeType","parameter","collisionTags","colliders","ignoreTransforms","allowSelf","allowOthers","localOnly","receiverType"})
                        {
                            var field=serialized.FindProperty(key);if(field==null)continue;
                            if(field.isArray&&field.propertyType!=SerializedPropertyType.String)
                            {
                                var values=new JArray();for(int i=0;i<Math.Min(field.arraySize,64);i++)values.Add(DynamicsValue(field.GetArrayElementAtIndex(i),root));
                                fields[key]=new JObject{["count"]=field.arraySize,["values"]=values,["truncated"]=field.arraySize>64};
                            }
                            else fields[key]=DynamicsValue(field,root);
                        }
                        rows.Add(new JObject{["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject),["type"]=entry.name,["active"]=c.gameObject.activeInHierarchy,["enabled"]=c is Behaviour behaviour?new JValue(behaviour.enabled):JValue.CreateNull(),["fields"]=fields});
                    }
                int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);
                return new JObject{["descriptor_id"]=d.GetInstanceID(),["available_types"]=new JArray(available.Select(x=>new JObject{["type"]=x.name,["available"]=x.type!=null})),["total"]=rows.Count,["offset"]=offset,["components"]=new JArray(rows.Skip(offset).Take(limit)),["note"]="Observed serialized SDK fields only; missing fields are not invented. No runtime collision, permissions or performance-rank assertion."};
            }
            if(action=="set_blendshape")
            {
                var skin=ToolCatalog.ResolveComponent<SkinnedMeshRenderer>(ToolCatalog.RequiredId(a,"target_id"));
                if(skin==null||skin.sharedMesh==null) throw new ArgumentException("SkinnedMeshRenderer with mesh required");
                Relative(root,skin.transform);
                if(a["name"]==null&&a["index"]==null)throw new ArgumentException("Provide blendshape name or index from blendshapes inventory");
                string name=a["name"]==null?null:ToolCatalog.Required(a,"name");int index=a["index"]==null?skin.sharedMesh.GetBlendShapeIndex(name):a.Value<int>("index");
                if(index<0||index>=skin.sharedMesh.blendShapeCount)throw new ArgumentException(name==null?"Blendshape index out of range":"Blendshape not found: "+name);
                string actual=skin.sharedMesh.GetBlendShapeName(index);if(name!=null&&name!=actual)throw new ArgumentException("Blendshape name/index mismatch; inspect again");name=actual;
                float value=EditorOps.Number(a["value"]); if(value<0||value>100) throw new ArgumentException("Weight must be 0 to 100");
                return EditorOps.Atomic("Set avatar blendshape",()=>{Undo.RecordObject(skin,"Set blendshape");skin.SetBlendShapeWeight(index,value);EditorOps.Dirty(skin);return new JObject{["name"]=name,["index"]=index,["weight"]=skin.GetBlendShapeWeight(index),["renderer_id"]=skin.GetInstanceID()};});
            }
            if(action=="assign_layer")
            {
                string name=ToolCatalog.Required(a,"layer"); var matches=Slots(so).Where(p=>EnumName(p.FindPropertyRelative("type"))==name).ToArray();
                if(matches.Length!=1) throw new ArgumentException("Playable layer missing or ambiguous; inspect avatar inventory first");
                var controller=EditorOps.Load<AnimatorController>(a,"path"); var slot=matches[0];
                if(Slots(so).Any(p=>p.propertyPath!=slot.propertyPath&&p.FindPropertyRelative("isDefault")?.boolValue==false&&p.FindPropertyRelative("animatorController")?.objectReferenceValue==controller))throw new ArgumentException("Controller already assigned to another custom playable slot");
                var field=slot.FindPropertyRelative("animatorController"); var isDefault=slot.FindPropertyRelative("isDefault"); var custom=so.FindProperty("customizeAnimationLayers");
                if(field==null||isDefault==null||custom==null)throw new InvalidOperationException("Unsupported SDK playable layer fields");
                if(field.objectReferenceValue!=null&&field.objectReferenceValue!=controller&&a.Value<bool?>("replace")!=true)throw new InvalidOperationException("Existing controller would be replaced; inspect and explicitly set replace=true");
                return EditorOps.Atomic("Assign avatar playable layer",()=>{Undo.RecordObject(d,"Assign avatar layer");field.objectReferenceValue=controller;isDefault.boolValue=false;custom.boolValue=true;so.ApplyModifiedProperties();EditorOps.Dirty(d);return new JObject{["layers"]=LayerInfo(new SerializedObject(d))};});
            }
            if(action=="audit")return Audit(d,so);
            throw new ArgumentException("Unsupported avatar action");
        }
        static JToken DynamicsValue(SerializedProperty p,Transform root)
        {
            if(p.propertyType==SerializedPropertyType.ObjectReference)
            {
                var o=p.objectReferenceValue;if(o==null)return JValue.CreateNull();
                var t=o is GameObject go?go.transform:(o as Component)?.transform;
                return new JObject{["id"]=o.GetInstanceID(),["name"]=o.name,["within_avatar"]=t==null?JValue.CreateNull():new JValue(t==root||t.IsChildOf(root))};
            }
            return ToolCatalog.PropertyValue(p);
        }
        private static JObject Audit(Component d, SerializedObject so)
        {
            var warnings=new JArray(); var transforms=d.GetComponentsInChildren<Transform>(true);
            var renderers=d.GetComponentsInChildren<Renderer>(true);
            int missing=transforms.Sum(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            if(missing>0)warnings.Add("Missing scripts: "+missing);
            if(d.GetComponent<Animator>()==null)warnings.Add("Avatar root Animator missing");
            int ambiguous=0; foreach(var t in transforms) { if(t==d.transform)continue; if(t.name.Contains("/")||t.parent.Cast<Transform>().Count(s=>s.name==t.name)>1)ambiguous++; }
            if(ambiguous>0)warnings.Add("Objects with ambiguous animation names: "+ambiguous);
            int nullMaterials=renderers.Sum(r=>r.sharedMaterials.Count(m=>m==null)); if(nullMaterials>0)warnings.Add("Empty renderer material slots: "+nullMaterials);
            var menu=so.FindProperty("expressionsMenu")?.objectReferenceValue;
            var parameters=so.FindProperty("expressionParameters")?.objectReferenceValue;
            if(so.FindProperty("customExpressions")?.boolValue==true&&(menu==null||parameters==null))warnings.Add("Custom expressions enabled but menu or parameters missing");
            var controllerNames=new HashSet<string>(StringComparer.Ordinal);var parameterTypes=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);var customControllers=new HashSet<RuntimeAnimatorController>();
            foreach(var slot in Slots(so)) if(slot.FindPropertyRelative("isDefault")?.boolValue==false)
            {
                var c=slot.FindPropertyRelative("animatorController")?.objectReferenceValue as AnimatorController;
                if(c==null)warnings.Add("Custom playable layer lacks an AnimatorController: "+EnumName(slot.FindPropertyRelative("type")));
                else {if(!customControllers.Add(c))warnings.Add("Controller reused across custom playable layers: "+c.name);foreach(var p in c.parameters){controllerNames.Add(p.name);if(!parameterTypes.TryGetValue(p.name,out var types)){types=new HashSet<string>(StringComparer.Ordinal);parameterTypes.Add(p.name,types);}types.Add(p.type.ToString());}}
            }
            var mergeNames=new HashSet<string>(StringComparer.Ordinal);var mergeSources=new JArray();
            var mergeType=VrchatTools.FindType("nadena.dev.modular_avatar.core.ModularAvatarMergeAnimator");
            if(mergeType!=null)foreach(var merge in d.GetComponentsInChildren(mergeType,true).OfType<Component>()){
                var source=new SerializedObject(merge).FindProperty("animator")?.objectReferenceValue as RuntimeAnimatorController;
                var controller=source as AnimatorController;
                if(source is AnimatorOverrideController overrideController)controller=overrideController.runtimeAnimatorController as AnimatorController;
                if(controller==null)continue;foreach(var parameter in controller.parameters)mergeNames.Add(parameter.name);
                mergeSources.Add(new JObject{["component_id"]=merge.GetInstanceID(),["controller"]=Asset(source),["parameters"]=new JArray(controller.parameters.Select(x=>x.name))});
            }
            var unmatched=new JArray();var suppliedByMerge=new JArray();var typeDifferences=new JArray();
            if(parameters!=null){var array=new SerializedObject(parameters).FindProperty("parameters");if(array!=null&&array.isArray)for(int i=0;i<array.arraySize;i++){var item=array.GetArrayElementAtIndex(i);string name=item.FindPropertyRelative("name")?.stringValue;string kind=EnumName(item.FindPropertyRelative("valueType"));if(!string.IsNullOrEmpty(name)&&kind!=null&&parameterTypes.TryGetValue(name,out var actual)&&actual.Any(t=>t!=kind))typeDifferences.Add(new JObject{["parameter"]=name,["expression_type"]=kind,["controller_types"]=new JArray(actual.OrderBy(x=>x)),["note"]="VRChat may convert mismatched types; review intended behavior"});if(!string.IsNullOrEmpty(name)&&!controllerNames.Contains(name)){if(mergeNames.Contains(name))suppliedByMerge.Add(name);else unmatched.Add(name);}}}
            return new JObject{["descriptor_id"]=d.GetInstanceID(),["objects"]=transforms.Length,["renderers"]=renderers.Length,["missing_scripts"]=missing,["warnings"]=warnings,["expression_parameters_not_found_in_custom_controllers"]=new JArray(unmatched.Concat(suppliedByMerge).Select(x=>x.DeepClone())),["expression_parameters_in_authored_merge_sources"]=suppliedByMerge,["expression_parameters_unresolved_in_inspected_sources"]=unmatched,["authored_merge_sources"]=mergeSources,["expression_controller_type_differences"]=typeDifferences,["expression_reference_audit"]=VrcCreation.AuditExpressions(d),["note"]="Advisory checks only; parameters can be intentionally unused or driven by other mechanisms. Not official VRChat performance rank or upload validation."};
        }
    }
}
