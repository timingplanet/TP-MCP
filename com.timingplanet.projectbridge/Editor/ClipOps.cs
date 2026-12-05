using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace TimingPlanet.ProjectBridge
{
    internal static class ClipOps
    {
        private static JObject Binding(EditorCurveBinding b) => new JObject{["relative_path"]=b.path,["type"]=b.type.FullName,["property"]=b.propertyName};
        internal static JObject Inspect(AnimationClip clip)
        {
            var floats=AnimationUtility.GetCurveBindings(clip);var objects=AnimationUtility.GetObjectReferenceCurveBindings(clip);
            var rows=new JArray();foreach(var b in floats.Take(200)){var row=Binding(b);var curve=AnimationUtility.GetEditorCurve(clip,b);row["keys"]=new JArray(curve.keys.Take(100).Select(k=>new JArray(k.time,k.value)));row["key_count"]=curve.length;row["kind"]="float";rows.Add(row);}
            foreach(var b in objects.Take(200)){var row=Binding(b);var keys=AnimationUtility.GetObjectReferenceCurve(clip,b);row["keys"]=new JArray(keys.Take(100).Select(k=>new JObject{["time"]=k.time,["asset"]=k.value==null?null:EditorOps.Info(k.value)}));row["key_count"]=keys.Length;row["kind"]="object_reference";rows.Add(row);}
            var result=EditorOps.Info(clip);result["length"]=clip.length;result["frame_rate"]=clip.frameRate;result["bindings"]=rows;result["binding_count"]=floats.Length+objects.Length;result["truncated"]=floats.Length>200||objects.Length>200;return result;
        }
        internal static void RequireEditable(AnimationClip clip){if(!AssetDatabase.IsMainAsset(clip)||!AssetDatabase.GetAssetPath(clip).EndsWith(".anim",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Standalone .anim asset required; imported model clips are read-only");}
        internal static Renderer ResolveRenderer(int id,bool skinnedOnly=false)
        {
            var obj=EditorUtility.InstanceIDToObject(id);
            if(obj is Renderer r && r!=null) { ToolCatalog.FindComponent(id); if(skinnedOnly && !(r is SkinnedMeshRenderer))throw new ArgumentException("SkinnedMeshRenderer required"); return r; }
            var go=ToolCatalog.FindObject(id);
            var candidates=go.GetComponents<Renderer>().Where(x=>x!=null && (!skinnedOnly || x is SkinnedMeshRenderer)).ToArray();
            if(candidates.Length!=1)throw new ArgumentException("Expected one eligible renderer on GameObject; provide renderer component ID (found " + candidates.Length + ")");
            return candidates[0];
        }
        internal static JObject SetTarget(JObject a)
        {
            var clip=EditorOps.Load<AnimationClip>(a,"path");RequireEditable(clip);
            var root=ToolCatalog.FindObject(a.Value<int>("root_id"));string kind=ToolCatalog.Required(a,"kind");
            var input=a["keys"] as JArray;if(input==null||input.Count<1||input.Count>1000)throw new ArgumentException("Provide 1 to 1000 [time,value] pairs");
            string path,property;Type type;
            if(kind=="active") {var go=ToolCatalog.FindObject(a.Value<int>("target_id"));if(go==root)throw new ArgumentException("Cannot animate animation root active state");path=AvatarOps.Relative(root.transform,go.transform);property="m_IsActive";type=typeof(GameObject);}
            else {var renderer=ResolveRenderer(ToolCatalog.RequiredId(a,"target_id"),kind=="blendshape");path=AvatarOps.Relative(root.transform,renderer.transform);type=renderer.GetType();
                if(renderer.gameObject.GetComponents(type).Length!=1)throw new ArgumentException("Ambiguous renderer component binding");
                if(kind=="blendshape"){var skin=renderer as SkinnedMeshRenderer;string name=ToolCatalog.Required(a,"name");if(skin==null||skin.sharedMesh==null||skin.sharedMesh.GetBlendShapeIndex(name)<0)throw new ArgumentException("Blendshape not found on target renderer");property="blendShape."+name;}
                else if(kind=="material"){int slot=a.Value<int?>("slot")??0;if(slot<0||slot>=renderer.sharedMaterials.Length)throw new ArgumentException("Material slot out of range");property="m_Materials.Array.data["+slot+"]";}
                else if(kind=="renderer_enabled")property="m_Enabled";
                else throw new ArgumentException("Unsupported target curve kind");
            }
            var pairs=input.Select(k=>{var p=k as JArray;if(p==null||p.Count!=2)throw new ArgumentException("Expected [time,value]");return p;}).ToArray();
            var times=pairs.Select(p=>EditorOps.Number(p[0])).ToArray();if(times.Any(t=>t<0)||times.Distinct().Count()!=times.Length)throw new ArgumentException("Times must be nonnegative and unique");
            if(kind=="material")
            {
                var keys=pairs.Select(p=>new ObjectReferenceKeyframe{time=EditorOps.Number(p[0]),value=EditorOps.Load<Material>(new JObject{["path"]=p[1].DeepClone()},"path")}).OrderBy(k=>k.time).ToArray();
                return EditorOps.Atomic("Animate material slot",()=>{Undo.RecordObject(clip,"Animate material");AnimationUtility.SetObjectReferenceCurve(clip,EditorCurveBinding.PPtrCurve(path,type,property),keys);EditorOps.Dirty(clip);return Inspect(clip);});
            }
            var floats=pairs.Select(p=>{float v=EditorOps.Number(p[1]);if(kind=="blendshape"?(v<0||v>100):(v!=0&&v!=1))throw new ArgumentException("Invalid key value for "+kind);return new Keyframe(EditorOps.Number(p[0]),v);}).OrderBy(k=>k.time).ToArray();
            var curve=new AnimationCurve(floats);if(kind!="blendshape"||a.Value<bool?>("constant")==true)for(int i=0;i<curve.length;i++){AnimationUtility.SetKeyLeftTangentMode(curve,i,AnimationUtility.TangentMode.Constant);AnimationUtility.SetKeyRightTangentMode(curve,i,AnimationUtility.TangentMode.Constant);}
            return EditorOps.Atomic("Animate hierarchy target",()=>{Undo.RecordObject(clip,"Animate target");AnimationUtility.SetEditorCurve(clip,EditorCurveBinding.FloatCurve(path,type,property),curve);EditorOps.Dirty(clip);return Inspect(clip);});
        }
    }
}
