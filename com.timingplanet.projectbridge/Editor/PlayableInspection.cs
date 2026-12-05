using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace TimingPlanet.ProjectBridge
{
    internal static class PlayableInspection
    {
        // Only inspect reachable nodes in the graph exposed by the selected Animator.
        // Snapshot handles are domain-local and never serialized or replayed.
        private static string token;
        private static int animatorId;
        private static Dictionary<string,PlayableHandle> observed=new Dictionary<string,PlayableHandle>();
        static PlayableInspection(){EditorApplication.playModeStateChanged+=_=>{token=null;observed.Clear();};}
        private sealed class Scan
        {
            internal bool valid,truncated;
            internal int outputs,matched,visited;
            internal readonly Dictionary<string,Playable> controllers=new Dictionary<string,Playable>();
            internal readonly HashSet<PlayableHandle> seen=new HashSet<PlayableHandle>();
        }
        private static Scan Inspect(Animator animator)
        {
            var result=new Scan();var graph=animator.playableGraph;result.valid=graph.IsValid();if(!result.valid)return result;
            result.outputs=graph.GetOutputCount();
            void Visit(Playable playable,string path,int depth){
                if(!playable.IsValid())return;
                if(depth>32||result.visited>=256){result.truncated=true;return;}
                if(!result.seen.Add(playable.GetHandle()))return;result.visited++;
                if(playable.GetPlayableType()==typeof(AnimatorControllerPlayable))result.controllers.Add(path,playable);
                int inputs=playable.GetInputCount();if(inputs>128)result.truncated=true;
                for(int i=0;i<Math.Min(inputs,128);i++)Visit(playable.GetInput(i),path+"/"+i,depth+1);
            }
            if(result.outputs>64)result.truncated=true;
            for(int i=0;i<Math.Min(result.outputs,64);i++){
                var output=graph.GetOutput(i);if(!output.IsOutputValid())continue;
                AnimationPlayableOutput animationOutput;try{animationOutput=(AnimationPlayableOutput)output;}catch(InvalidCastException){continue;}
                if(animationOutput.GetTarget()!=animator)continue;
                result.matched++;Visit(output.GetSourcePlayable(),"output:"+i,0);
            }
            return result;
        }
        internal static JObject Run(string action,Animator animator,JObject a)
        {
            var scan=Inspect(animator);
            if(action=="set_playable_bool"){
                if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required for direct runtime playable mutation");
                string node=ToolCatalog.Required(a,"node_path"),requested=ToolCatalog.Required(a,"graph_token"),name=ToolCatalog.Required(a,"parameter");
                bool value=a.Value<bool?>("bool_value")??throw new ArgumentException("Missing bool_value");
                if(token==null||requested!=token||animatorId!=animator.GetInstanceID()||!observed.TryGetValue(node,out var handle)||!scan.controllers.TryGetValue(node,out var current)||!current.GetHandle().Equals(handle))throw new InvalidOperationException("Stale playable snapshot; call runtime_test.playable_graph again on this Animator");
                var controller=(AnimatorControllerPlayable)current;var parameter=Enumerable.Range(0,Math.Min(controller.GetParameterCount(),2048)).Select(i=>controller.GetParameter(i)).FirstOrDefault(x=>x.name==name);
                if(parameter==null)throw new ArgumentException("Playable parameter not found: "+name);if(parameter.type!=AnimatorControllerParameterType.Bool)throw new ArgumentException("Playable parameter is not Bool: "+name);
                controller.SetBool(name,value);
                return new JObject{["node_path"]=node,["parameter"]=name,["value"]=controller.GetBool(name),["frame"]=Time.frameCount,["note"]="Direct Play Mode node mutation only. An emulator may overwrite this on its next update; inspect actual animated targets. Not VRChat menu input."};
            }
            token=Guid.NewGuid().ToString("N");animatorId=animator.GetInstanceID();observed=scan.controllers.ToDictionary(x=>x.Key,x=>x.Value.GetHandle());
            var rows=new JArray();string filter=a.Value<string>("parameter");int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);
            string nodeFilter=a.Value<string>("node_path");var selected=scan.controllers.Where(x=>string.IsNullOrEmpty(nodeFilter)||x.Key==nodeFilter).ToArray();
            if(!string.IsNullOrEmpty(nodeFilter)&&selected.Length==0)throw new ArgumentException("Playable node not found; inspect graph again");
            foreach(var pair in selected.Take(16)){
                var c=(AnimatorControllerPlayable)pair.Value;int count=c.GetParameterCount(),layers=c.GetLayerCount();
                var parameters=Enumerable.Range(0,Math.Min(count,2048)).Select(i=>c.GetParameter(i)).Where(x=>string.IsNullOrEmpty(filter)||x.name==filter).ToArray();
                rows.Add(new JObject{["node_path"]=pair.Key,["parameter_count"]=count,["matching_parameter_count"]=parameters.Length,["parameters_truncated"]=count>2048,["parameters"]=new JArray(parameters.Skip(offset).Take(limit).Select(x=>new JObject{["name"]=x.name,["type"]=x.type.ToString(),["value"]=x.type==AnimatorControllerParameterType.Bool?(JToken)new JValue(c.GetBool(x.name)):x.type==AnimatorControllerParameterType.Int?new JValue(c.GetInteger(x.name)):x.type==AnimatorControllerParameterType.Float?new JValue(c.GetFloat(x.name)):JValue.CreateNull()})),["layer_count"]=layers,["layers"]=new JArray(Enumerable.Range(0,Math.Min(layers,200)).Select(i=>new JObject{["index"]=i,["name"]=c.GetLayerName(i),["weight"]=c.GetLayerWeight(i),["state_hash"]=c.GetCurrentAnimatorStateInfo(i).fullPathHash}))});
            }
            return new JObject{["animator_id"]=animatorId,["graph_token"]=token,["graph_valid"]=scan.valid,["output_count"]=scan.outputs,["matching_animation_outputs"]=scan.matched,["nodes_visited"]=scan.visited,["controller_count"]=scan.controllers.Count,["truncated"]=scan.truncated||selected.Length>16,["offset"]=offset,["controllers"]=rows,["note"]="Only the selected Animator's public playableGraph outputs targeting that Animator are inspected. An empty result does not establish that SDK or emulator controllers are absent. No hidden graphs or private SDK hooks are queried."};
        }
    }
}
