using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    internal static class LodWorkflow
    {
        internal static JObject Inspect(LODGroup group,Func<Renderer,JToken> reference)
        {
            return new JObject{["enabled"]=group.enabled,["fade_mode"]=group.fadeMode.ToString(),["animate_cross_fading"]=group.animateCrossFading,["size"]=group.size,["local_reference_point"]=ToolCatalog.V(group.localReferencePoint),["levels"]=new JArray(group.GetLODs().Select((lod,i)=>new JObject{["index"]=i,["transition_height"]=lod.screenRelativeTransitionHeight,["fade_width"]=lod.fadeTransitionWidth,["renderers"]=new JArray((lod.renderers??Array.Empty<Renderer>()).Select(r=>r==null?JValue.CreateNull():reference(r)))}))};
        }
        internal static LODGroup Configure(GameObject go,JObject a,Func<JToken,Renderer> resolve,bool undo)
        {
            if(!(a["levels"] is JArray levels)||levels.Count<1||levels.Count>8)throw new ArgumentException("Provide 1–8 LOD levels");
            if(go.GetComponents<LODGroup>().Length>1)throw new ArgumentException("Ambiguous LODGroup");
            go.TryGetComponent<LODGroup>(out var group);var seen=new HashSet<Renderer>();var lods=new List<LOD>();float previous=1.00001f;
            foreach(var token in levels)
            {
                if(!(token is JObject level)||level.Properties().Any(p=>!new[]{"transition_height","fade_width","renderers"}.Contains(p.Name)))throw new ArgumentException("Invalid LOD level object");
                if(level["transition_height"]==null||(level["transition_height"].Type!=JTokenType.Float&&level["transition_height"].Type!=JTokenType.Integer))throw new ArgumentException("Numeric transition_height required");
                float height=level.Value<float>("transition_height");
                
                float width=level.Value<float?>("fade_width")??0;
                if(level["fade_width"]!=null&&level["fade_width"].Type!=JTokenType.Float&&level["fade_width"].Type!=JTokenType.Integer)throw new ArgumentException("Numeric fade_width required");
                if(!DeveloperWorkflowPolicy.ValidLodLevel(height,previous,width))throw new ArgumentException("LOD heights must strictly decrease within 0–1; fade width must be 0–1");previous=height;
                if(!(level["renderers"] is JArray refs)||refs.Count<1||refs.Count>128)throw new ArgumentException("Provide 1–128 renderers per LOD");
                var renderers=refs.Select(resolve).ToArray();
                foreach(var r in renderers)
                {
                    if(r==null||(r.transform!=go.transform&&!r.transform.IsChildOf(go.transform))||!seen.Add(r))throw new ArgumentException("Renderer must belong to LOD root, and occur only once");
                    for(var t=r.transform;t!=go.transform;t=t.parent)if(t.GetComponent<LODGroup>()!=null)throw new ArgumentException("Renderer belongs to a nested LODGroup");
                    for(var t=go.transform.parent;t!=null;t=t.parent)
                        if(t.GetComponents<LODGroup>().Any(other=>other.GetLODs().Any(l=>(l.renderers??Array.Empty<Renderer>()).Contains(r))))throw new ArgumentException("Renderer already assigned to an ancestor LODGroup");
                }
                lods.Add(new LOD(height,renderers){fadeTransitionWidth=width});
            }
            var fade=group==null?LODFadeMode.None:group.fadeMode;
            if(a["fade_mode"]!=null&& (a["fade_mode"].Type!=JTokenType.String||!Enum.TryParse(a.Value<string>("fade_mode"),false,out fade)||!Enum.IsDefined(typeof(LODFadeMode),fade)))throw new ArgumentException("Invalid fade mode");
            if(a["animate_cross_fading"]!=null&&a["animate_cross_fading"].Type!=JTokenType.Boolean)throw new ArgumentException("animate_cross_fading must be boolean");
            if(group==null)group=undo?Undo.AddComponent<LODGroup>(go):go.AddComponent<LODGroup>();
            if(undo)Undo.RecordObject(group,"Configure LODGroup");
            group.fadeMode=fade;if(a["animate_cross_fading"]!=null)group.animateCrossFading=a.Value<bool>("animate_cross_fading");
            group.SetLODs(lods.ToArray());group.RecalculateBounds();
            if(undo)EditorOps.Dirty(group);
            return group;
        }
        internal static JObject Run(string action,JObject a)
        {
            var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id"));
            if(action=="inspect")
            {
                if(!go.TryGetComponent<LODGroup>(out var group)||group==null)throw new ArgumentException("No LODGroup on target");
                return Inspect(group,r=>new JValue(r.GetInstanceID()));
            }
            ToolCatalog.Write();
            if(a.Value<bool?>("confirm")!=true||a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)throw new ArgumentException("Require confirm=true and current domain and scene token");
            if(UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(go.scene)||ToolCatalog.IsNdmfPreviewScene(go.scene)||UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null)throw new ArgumentException("Require a normal scene, not Prefab Mode or preview scene");
            bool instance=PrefabUtility.IsPartOfPrefabInstance(go);
            if(instance&&a.Value<bool?>("allow_instance_override")!=true)throw new ArgumentException("Set allow_instance_override=true to modify this instance only, or use prefab.edit for its source");
            return EditorOps.Atomic("Configure LODGroup",()=>{
                var group=Configure(go,a,t=>{if(t.Type!=JTokenType.Integer)throw new ArgumentException("Renderer component ID required");return ToolCatalog.FindComponent(t.Value<int>()) as Renderer;},true);
                var result=Inspect(group,r=>new JValue(r.GetInstanceID()));result["instance_override"]=instance;result["source_prefab_unchanged"]=instance;return result;
            });
        }
    }
}
