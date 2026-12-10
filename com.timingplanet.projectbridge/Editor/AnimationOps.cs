using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object=UnityEngine.Object;
namespace TimingPlanet.ProjectBridge
{
    internal static class AnimationOps
    {
        internal static JObject Run(string action,JObject a)
        {
            if(action=="binding_audit")return ClipOps.AuditBindings(a);
            if(action=="set_target_curve")return ClipOps.SetTarget(a);
            if(action=="inspect" && EditorOps.AssetPath(a,"path",null).EndsWith(".anim",StringComparison.OrdinalIgnoreCase))return ClipOps.Inspect(EditorOps.Load<AnimationClip>(a,"path"));
            if(action=="create_controller"){ToolCatalog.Write();return Info(AnimatorController.CreateAnimatorControllerAtPath(EditorOps.AssetPath(a,"path",".controller",true)));}
            if(action=="create_clip"){ToolCatalog.Write();var path=EditorOps.AssetPath(a,"path",".anim",true);var clip=new AnimationClip();AssetDatabase.CreateAsset(clip,path);return EditorOps.Info(clip);}
            if(action=="set_curve")return EditorOps.Atomic("Set animation curve",()=>{
                var clip=EditorOps.Load<AnimationClip>(a,"path");ClipOps.RequireEditable(clip);var binding=ToolCatalog.Required(a,"property");var type=VrchatTools.FindType(ToolCatalog.Required(a,"type"));if(type==null||!(type==typeof(GameObject)||typeof(Component).IsAssignableFrom(type)))throw new ArgumentException("Animation binding type unavailable");var points=a["keys"] as JArray;if(points==null||points.Count==0||points.Count>1000)throw new ArgumentException("Provide 1 to 1000 [time,value] keys");var keys=points.Select(k=>{var p=k as JArray;if(p==null||p.Count!=2)throw new ArgumentException("Invalid key");float time=EditorOps.Number(p[0]);if(time<0)throw new ArgumentException("Negative time");return new Keyframe(time,EditorOps.Number(p[1]));}).OrderBy(k=>k.time).ToArray();if(keys.Select(k=>k.time).Distinct().Count()!=keys.Length)throw new ArgumentException("Duplicate key times");var curve=new AnimationCurve(keys);if(a.Value<bool?>("constant")==true)for(int i=0;i<curve.length;i++){AnimationUtility.SetKeyLeftTangentMode(curve,i,AnimationUtility.TangentMode.Constant);AnimationUtility.SetKeyRightTangentMode(curve,i,AnimationUtility.TangentMode.Constant);}Undo.RecordObject(clip,"Edit animation clip");AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(a.Value<string>("relative_path")??"",type,binding),curve);EditorOps.Dirty(clip);return EditorOps.Info(clip);
            });
            var controller=EditorOps.Load<AnimatorController>(a,"path");if(action=="inspect")return Info(controller);
            if(action.StartsWith("blend_tree_",StringComparison.Ordinal))return BlendTreeWorkflow(action,a,controller);
            return EditorOps.Atomic("Edit animator",()=>{
                Undo.RecordObject(controller,"Edit controller");
                if(action=="assign"){var animator=ToolCatalog.FindComponent(a.Value<int>("id")) as Animator;if(animator==null)throw new ArgumentException("Animator component required");Undo.RecordObject(animator,"Assign controller");animator.runtimeAnimatorController=controller;EditorOps.Dirty(animator);return Info(controller);}
                if(action=="assign_avatar_fx") {var descriptor=ToolCatalog.FindComponent(a.Value<int>("id"));Undo.RecordObject(descriptor,"Assign FX controller"); if(descriptor.GetType().FullName!="VRC.SDK3.Avatars.Components.VRCAvatarDescriptor")throw new ArgumentException("Avatar descriptor ID required");var so=new SerializedObject(descriptor);var layers=so.FindProperty("baseAnimationLayers");var custom=so.FindProperty("customizeAnimationLayers");if(layers==null||custom==null)throw new InvalidOperationException("Avatar playable layers not available");for(int i=0;i<layers.arraySize;i++){var layer=layers.GetArrayElementAtIndex(i);var type=layer.FindPropertyRelative("type");if(type==null||type.enumValueIndex<0||type.enumValueIndex>=type.enumNames.Length||type.enumNames[type.enumValueIndex]!="FX")continue;var slot=layer.FindPropertyRelative("animatorController");var isDefault=layer.FindPropertyRelative("isDefault");if(slot==null||isDefault==null)throw new InvalidOperationException("SDK FX layer fields unavailable");if(slot.objectReferenceValue!=null&&slot.objectReferenceValue!=controller&&a.Value<bool?>("replace")!=true)throw new InvalidOperationException("Existing FX controller would be replaced; inspect and explicitly set replace=true");slot.objectReferenceValue=controller;isDefault.boolValue=false;custom.boolValue=true;so.ApplyModifiedProperties();EditorOps.Dirty(descriptor);return ToolCatalog.ComponentInfo(descriptor);}throw new InvalidOperationException("FX layer not found; initialize avatar playable layers in SDK inspector");}
                string name=action=="set_parameter_default" && a["parameter"]!=null ? ToolCatalog.Required(a,"parameter") : ToolCatalog.Required(a,"name");
                if(action=="set_parameter_default" && a["parameter"]!=null && a["name"]!=null && a.Value<string>("name")!=name)throw new ArgumentException("Conflicting name and parameter values");
                if(action=="add_parameter"){if(controller.parameters.Any(p=>p.name==name))throw new ArgumentException("Parameter already exists");if(!Enum.TryParse<AnimatorControllerParameterType>(ToolCatalog.Required(a,"type"),true,out var type)||!Enum.IsDefined(typeof(AnimatorControllerParameterType),type))throw new ArgumentException("Unsupported parameter type");controller.AddParameter(name,type);}
                else if(action=="set_parameter_default"){var parameters=controller.parameters;var p=parameters.FirstOrDefault(x=>x.name==name);if(p==null)throw new ArgumentException("Parameter not found");var v=a["value"];switch(p.type){case AnimatorControllerParameterType.Bool:if(v==null||v.Type!=JTokenType.Boolean)throw new ArgumentException("Boolean required");p.defaultBool=v.Value<bool>();break;case AnimatorControllerParameterType.Int:if(v==null||v.Type!=JTokenType.Integer)throw new ArgumentException("Integer required");p.defaultInt=v.Value<int>();break;case AnimatorControllerParameterType.Float:p.defaultFloat=EditorOps.Number(v);break;default:throw new ArgumentException("Trigger has no persistent default");}controller.parameters=parameters;}
                else if(action=="add_layer"){if(controller.layers.Any(l=>l.name==name))throw new ArgumentException("Layer exists");float weight=a["weight"]==null?1:EditorOps.Number(a["weight"]);if(weight<0||weight>1)throw new ArgumentException("Weight must be 0 to 1");controller.AddLayer(name);var layers=controller.layers;layers[layers.Length-1].defaultWeight=weight;controller.layers=layers;}
                else {int index=a.Value<int?>("layer")??0;if(index<0||index>=controller.layers.Length)throw new ArgumentException("Layer index out of range");if(controller.layers[index].syncedLayerIndex>=0)throw new ArgumentException("Edit the unsynced source layer instead");var sm=controller.layers[index].stateMachine;Undo.RecordObject(sm,"Edit state machine");
                    if(action=="add_state"){if(sm.states.Any(s=>s.state.name==name))throw new ArgumentException("State exists");var clip=a["clip_path"]==null?null:EditorOps.Load<AnimationClip>(a,"clip_path");var state=sm.AddState(name);Undo.RecordObject(state,"Set state");state.motion=clip;state.writeDefaultValues=a.Value<bool?>("write_defaults")??false;if(a.Value<bool?>("default_state")==true)sm.defaultState=state;}
                    else if(action=="add_transition"){var from=sm.states.FirstOrDefault(s=>s.state.name==name).state;var to=sm.states.FirstOrDefault(s=>s.state.name==ToolCatalog.Required(a,"destination")).state;if(from==null||to==null)throw new ArgumentException("Source or destination state missing");string parameter=ToolCatalog.Required(a,"parameter");var p=controller.parameters.FirstOrDefault(x=>x.name==parameter);if(p==null)throw new ArgumentException("Parameter not found: "+parameter);if(controller.parameters.Count(x=>x.name==parameter)!=1)throw new ArgumentException("Ambiguous parameter");
                        if(sm.states.Count(x=>x.state.name==name)!=1||sm.states.Count(x=>x.state.name==a.Value<string>("destination"))!=1)throw new ArgumentException("Ambiguous state");
                        if(a["condition_mode"]!=null&&a["when"]!=null)throw new ArgumentException("Choose condition_mode or legacy when");
                        string mode=a.Value<string>("condition_mode")??((a.Value<bool?>("when")??true)?"If":"IfNot");
                        double? threshold=a["threshold"]==null?(double?)null:a.Value<double>("threshold");
                        if(!DeveloperWorkflowPolicy.ValidTransitionCondition(p.type.ToString(),mode,threshold))throw new ArgumentException("Condition incompatible with parameter type; Int thresholds must be exactly representable");
                        float value=threshold.HasValue?EditorOps.Number(a["threshold"]):0;var condition=(AnimatorConditionMode)Enum.Parse(typeof(AnimatorConditionMode),mode);
                        if(from.transitions.Any(t=>t.destinationState==to&&!t.hasExitTime&&t.duration==0&&t.conditions.Length==1&&t.conditions[0].parameter==parameter&&t.conditions[0].mode==condition&&t.conditions[0].threshold==value))throw new ArgumentException("Equivalent transition already exists");
                        var tr=from.AddTransition(to);Undo.RecordObject(tr,"Set transition");tr.hasExitTime=false;tr.duration=0;tr.AddCondition(condition,value,parameter);}
                }EditorOps.Dirty(controller);return Info(controller);
            });
        }
        static JObject BlendTreeInfo(BlendTree tree)
        {
            return new JObject{["name"]=tree.name,["blend_type"]=tree.blendType.ToString(),["parameter"]=tree.blendParameter,["parameter_y"]=tree.blendParameterY,["automatic_thresholds"]=tree.useAutomaticThresholds,
                ["children"]=new JArray(tree.children.Select(c=>new JObject{["name"]=c.motion==null?null:c.motion.name,["path"]=AssetDatabase.GetAssetPath(c.motion),["threshold"]=c.threshold,["time_scale"]=c.timeScale,["nested_tree"]=c.motion is BlendTree&&c.motion!=null}))};
        }
        static JObject BlendTreeWorkflow(string action,JObject a,AnimatorController controller)
        {
            int layer=a.Value<int?>("layer")??0;if(layer<0||layer>=controller.layers.Length)throw new ArgumentException("Invalid layer");
            var sm=controller.layers[layer].stateMachine;string name=ToolCatalog.Required(a,"name");
            var states=sm.states.Where(x=>x.state.name==name).ToArray();
            if(action=="blend_tree_inspect")
            {
                if(states.Length!=1||!(states[0].state.motion is BlendTree tree)||tree==null)throw new ArgumentException("Exact root-layer blend-tree state required");
                return BlendTreeInfo(tree);
            }
            if(states.Length!=0)throw new ArgumentException("State already exists; replacement is not supported");
            if(controller.layers[layer].syncedLayerIndex>=0)throw new ArgumentException("Create blend trees on an unsynced source layer");
            var originalStates=sm.states.Select(x=>x.state).ToArray();var originalDefault=sm.defaultState;
            string parameter=ToolCatalog.Required(a,"parameter");
            if(controller.parameters.Count(p=>p.name==parameter&&p.type==AnimatorControllerParameterType.Float)!=1)throw new ArgumentException("Existing Float parameter required");
            if(!(a["children"] is JArray children)||children.Count<2||children.Count>16)throw new ArgumentException("Provide 2–16 children");
            var clips=new AnimationClip[children.Count];var thresholds=new float[children.Count];var speeds=new float[children.Count];var planChildren=new JArray();
            for(int i=0;i<children.Count;i++)
            {
                if(!(children[i] is JObject c)||c.Properties().Any(p=>!new[]{"clip_path","threshold","time_scale"}.Contains(p.Name)))throw new ArgumentException("Invalid child settings");
                clips[i]=EditorOps.Load<AnimationClip>(c,"clip_path");
                thresholds[i]=EditorOps.Number(c["threshold"]);speeds[i]=c["time_scale"]==null?1:EditorOps.Number(c["time_scale"]);
                if(Mathf.Abs(thresholds[i])>10000||(i>0&&thresholds[i]<=thresholds[i-1])||speeds[i]<.01f||speeds[i]>10)throw new ArgumentException("Thresholds must strictly increase within ±10000; time_scale must be .01–10");
                string clipPath=AssetDatabase.GetAssetPath(clips[i]);
                if(!AssetDatabase.IsMainAsset(clips[i])||!clipPath.EndsWith(".anim",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Use standalone .anim clips; imported model subclips need explicit extraction first");
                planChildren.Add(new JObject{["clip_path"]=clipPath,["clip_revision"]=AssetWorkflow.Revision(clipPath),["threshold"]=thresholds[i],["time_scale"]=speeds[i]});
            }
            string path=AssetDatabase.GetAssetPath(controller),revision=AssetWorkflow.Revision(path);
            bool defaults=a.Value<bool?>("write_defaults")??false;
            string token=DeveloperWorkflowPolicy.ReviewToken("blend-tree-v1",path,revision,layer.ToString(),name,parameter,defaults.ToString(),planChildren.ToString(Newtonsoft.Json.Formatting.None));
            var result=new JObject{["path"]=path,["revision"]=revision,["layer"]=layer,["name"]=name,["parameter"]=parameter,["children"]=planChildren,["plan_token"]=token,["note"]="New Simple1D blend-tree state, no existing state replaced. Does not create transitions."};
            if(action=="blend_tree_preview")return result;
            if(a.Value<bool?>("confirm")!=true||a.Value<string>("plan_token")!=token)throw new ArgumentException("Require matching preview token and confirm");
            AssetWorkflow.Clean(path);
            foreach(var child in planChildren)if(EditorOps.DirtyAssetScope(child.Value<string>("clip_path")).Count>0)throw new InvalidOperationException("Save referenced clips and dependencies first");
            string backup=AssetWorkflow.Backup(path);
            if(AssetWorkflow.Revision(path)!=revision)throw new InvalidOperationException("Controller changed during backup");
            try{return EditorOps.Atomic("Create 1D blend tree",()=>{
                Undo.RecordObject(controller,"Create blend tree");Undo.RecordObject(sm,"Create blend state");
                var state=controller.CreateBlendTreeInController(name,out var tree,layer);
                if(state==null||tree==null)throw new InvalidOperationException("Blend tree creation failed; inspect controller and backup "+backup);
                Undo.RecordObjects(new Object[]{state,tree},"Configure blend tree");state.writeDefaultValues=defaults;tree.blendType=BlendTreeType.Simple1D;tree.blendParameter=parameter;tree.useAutomaticThresholds=false;
                for(int i=0;i<clips.Length;i++)tree.AddChild(clips[i],thresholds[i]);
                var entries=tree.children;if(entries.Length!=clips.Length)throw new InvalidOperationException("Unexpected blend child count");
                for(int i=0;i<entries.Length;i++){if(entries[i].motion!=clips[i]||Mathf.Abs(entries[i].threshold-thresholds[i])>1e-5f)throw new InvalidOperationException("Blend child identity or threshold changed");entries[i].timeScale=speeds[i];}tree.children=entries;
                if(originalDefault!=null&&sm.defaultState!=originalDefault)sm.defaultState=originalDefault;
                if(!originalStates.All(old=>sm.states.Any(x=>x.state==old))||sm.states.Length!=originalStates.Length+1)throw new InvalidOperationException("Existing state inventory changed; inspect recovery copy "+backup);
                EditorOps.Dirty(tree);EditorOps.Dirty(state);EditorOps.Dirty(controller);
                result["created"]=true;result["saved"]=false;result["backup_directory"]=backup;result["blend_tree"]=BlendTreeInfo(tree);return result;
            });}catch(Exception ex){throw new InvalidOperationException("Blend-tree creation failed or was interrupted. Inspect controller and recovery copy "+backup+" before retry. "+ex.GetBaseException().Message,ex);}
        }
        private static JObject Info(AnimatorController c){var result=EditorOps.Info(c);result["parameters"]=new JArray(c.parameters.Select(p=>new JObject{["name"]=p.name,["type"]=p.type.ToString(),["default_bool"]=p.defaultBool,["default_int"]=p.defaultInt,["default_float"]=p.defaultFloat}));result["layers"]=new JArray(c.layers.Select(l=>new JObject{["name"]=l.name,["default_weight"]=l.defaultWeight,["default_state"]=l.stateMachine.defaultState?.name,["states"]=new JArray(l.stateMachine.states.Select(s=>new JObject{["name"]=s.state.name,["motion"]=AssetDatabase.GetAssetPath(s.state.motion),["write_defaults"]=s.state.writeDefaultValues,["transitions"]=new JArray(s.state.transitions.Take(100).Select(t=>new JObject{["destination"]=t.destinationState?.name,["has_exit_time"]=t.hasExitTime,["duration"]=t.duration,["conditions"]=new JArray(t.conditions.Select(c=>new JObject{["parameter"]=c.parameter,["mode"]=c.mode.ToString(),["threshold"]=c.threshold}))}))}))}));return result;}
    }
}
