using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class WorkflowOps
    {
        internal static bool LightingBatchAllowed(string action)=>new[]{"lighting_add","lighting_add_many","lighting_configure","lighting_inspect"}.Contains(action);
        internal static bool IntegrationBatchAllowed(string action)=>LightingBatchAllowed(action)||action=="vizvid_playlist_inspect"||action=="vizvid_playlist_append";
        internal static JObject Batch(JObject a)
        {
            var calls=a["calls"] as JArray; if(calls==null||calls.Count<1||calls.Count>25)throw new ArgumentException("Provide 1 to 25 calls");
            for(int batchIndex=0;batchIndex<calls.Count;batchIndex++) { var x=calls[batchIndex]; if(!(x is JObject o)||o["tool"]?.Type!=JTokenType.String||!(o["arguments"] is JObject)||o.Properties().Any(p=>p.Name!="tool"&&p.Name!="arguments"))throw new ArgumentException("Batch call index "+batchIndex+" requires only tool and arguments object"); if(!ToolCatalog.IsBuiltIn(o.Value<string>("tool")))throw new ArgumentException("Unknown or extension batch tool at index "+batchIndex+": "+o.Value<string>("tool")); if((o.Value<string>("tool")=="lighting"&&o["arguments"].Value<string>("action")=="probe_bake_custom")||(o.Value<string>("tool")=="terrain"&&new[]{"generate","sculpt","resize_heightmap","import_heightmap","create_layer","set_layers","paint_rules"}.Contains(o["arguments"].Value<string>("action")))||(o.Value<string>("tool")=="assets"&&(o["arguments"].Value<string>("action")=="trash"||AssetWorkflow.Handles(o["arguments"].Value<string>("action"))))||(o.Value<string>("tool")=="prefab"&&PrefabWorkflow.Handles(o["arguments"].Value<string>("action")))||(o.Value<string>("tool")=="animation"&&(o["arguments"].Value<string>("action")??"").StartsWith("blend_tree_",StringComparison.Ordinal))||(o.Value<string>("tool")=="performance"&&!new[]{"audit","texture"}.Contains(o["arguments"].Value<string>("action")))||new[]{"environment","model_materials"}.Contains(o.Value<string>("tool"))||(o.Value<string>("tool")=="scene"&&(new[]{"save_as","create_isolated","open","restore_setup"}.Contains(o["arguments"].Value<string>("action"))||(o["arguments"].Value<string>("action")=="save"&&o["arguments"]["scene_handle"]!=null)))||new[]{"batch","capture","project","udonsharp","udon_behaviour","runtime_test","editor_code","polyhaven","asset_importer","sketchfab"}.Contains(o.Value<string>("tool"))||(o.Value<string>("tool")=="integrations"&&!IntegrationBatchAllowed(o["arguments"].Value<string>("action")))||new[]{"author","packages","api","physics","test_runner","scenario","lod","presentation"}.Contains(o.Value<string>("tool")))throw new ArgumentException("Batch call index "+batchIndex+" ("+o.Value<string>("tool")+"."+o["arguments"].Value<string>("action")+") is not allowed in batch; execute it separately. No calls executed."); }
            int lightingTargets=calls.OfType<JObject>().Where(o=>o.Value<string>("tool")=="integrations").Sum(o=>o["arguments"].Value<string>("action")=="lighting_add_many"?((o["arguments"]["target_ids"] as JArray)?.Count??0):1);
            if(lightingTargets>128)throw new ArgumentException("Batch optional integration scope exceeds 128 targets");
            if(calls.OfType<JObject>().Count(o=>o.Value<string>("tool")=="integrations"&&o["arguments"].Value<string>("action")=="vizvid_playlist_append")>1)throw new ArgumentException("At most one VizVid append per batch");
            if(calls.OfType<JObject>().Count(o=>o.Value<string>("tool")=="gameobject"&&o["arguments"].Value<string>("action")=="collider_fix")>1)throw new ArgumentException("At most one collider_fix per batch");
            var result=new JArray();var errors=new JArray();bool validate=a.Value<bool?>("validate_only")==true,keepGoing=a.Value<string>("on_error")=="continue";
            // Validate the whole batch before any execution, even with on_error=continue.
            for(int i=0;i<calls.Count;i++){var call=(JObject)calls[i];try{ToolCatalog.ValidateBuiltInCall(call.Value<string>("tool"),(JObject)call["arguments"]);}catch(Exception e){errors.Add(new JObject{["index"]=i,["code"]="INVALID_ARGUMENT",["error"]=e.GetBaseException().Message});}}
            if(validate||errors.Count>0)
                return new JObject{["ok"]=errors.Count==0,["validated"]=calls.Count-errors.Count,["completed"]=0,["errors"]=errors,["note"]="Schema validation only; no calls executed."};
            for(int i=0;i<calls.Count;i++)
            {
                var call=(JObject)calls[i];string name=call.Value<string>("tool");
                try{result.Add(new JObject{["index"]=i,["tool"]=name,["result"]=ToolCatalog.Call(name,(JObject)call["arguments"])});}
                catch(Exception e)
                {
                    if(!keepGoing)return new JObject{["completed"]=i,["failed_index"]=i,["error"]=e.GetBaseException().Message,["results"]=result,["note"]="Previous successful changes remain. Inspect before retrying."};
                    errors.Add(new JObject{["index"]=i,["tool"]=name,["error"]=e.GetBaseException().Message});
                }
            }
            var summary=new JObject{["completed"]=result.Count,["results"]=result};if(keepGoing){summary["ok"]=errors.Count==0;summary["errors"]=errors;}return summary;
        }

        // Scene-only build planner; never dispatch arbitrary tool names or asset-mutating actions.
        // Validation is bounded and nonmutating. The normal tool implementations remain the write boundary.
        sealed class AuthorItem
        {
            internal int Index,PatternIndex;internal string Tool,Reference,ParentReference;internal JObject Args;
        }
        static void OnlyKeys(JObject a,params string[] allowed)
        {
            foreach(var p in a.Properties())if(!allowed.Contains(p.Name))throw new ArgumentException("Unknown argument: "+p.Name);
        }
        static int PatternCount(JObject p)
        {
            if(p["count"]?.Type!=JTokenType.Integer)throw new ArgumentException("pattern.count must be an integer");
            int n=p.Value<int>("count");if(n<1||n>256)throw new ArgumentException("pattern.count must be 1–256");return n;
        }
        static float PatternNumber(JObject p,string key,float fallback)
        {
            return p[key]==null?fallback:EditorOps.Number(p[key]);
        }
        // Pure deterministic pattern expansion, with no scene or editor dependencies.
        internal static JArray ExpandPattern(JObject p)
        {
            var core=(JObject)p.DeepClone();
            var explicitRotations=core["rotations"];var start=core["rotation_start"];var step=core["rotation_step"];
            core.Remove("rotations");core.Remove("rotation_start");core.Remove("rotation_step");
            var rows=ExpandPatternCore(core);
            if(explicitRotations==null&&start==null&&step==null)return rows;
            if(rows.Any(row=>row["rotation"]!=null))throw new ArgumentException("Choose orient or explicit pattern rotations");
            if(explicitRotations!=null)
            {
                if(start!=null||step!=null||!(explicitRotations is JArray list)||list.Count!=rows.Count)throw new ArgumentException("rotations requires one XYZ vector per copy and no rotation_start/rotation_step");
                for(int i=0;i<rows.Count;i++)rows[i]["rotation"]=ToolCatalog.V(ToolCatalog.Vector(list[i]));
            }
            else
            {
                var initial=start==null?Vector3.zero:ToolCatalog.Vector(start);var delta=step==null?Vector3.zero:ToolCatalog.Vector(step);
                for(int i=0;i<rows.Count;i++)rows[i]["rotation"]=ToolCatalog.V(initial+delta*i);
            }
            return rows;
        }
        static JArray ExpandPatternCore(JObject p)
        {
            string type=ToolCatalog.Required(p,"type");var output=new JArray();
            if(type=="points")
            {
                OnlyKeys(p,"type","positions");
                if(!(p["positions"] is JArray points)||points.Count<1||points.Count>256)throw new ArgumentException("pattern.positions must contain 1–256 vectors");
                foreach(var pos in points)output.Add(new JObject{["position"]=ToolCatalog.V(ToolCatalog.Vector(pos))});
                return output;
            }
            if(type=="linear")
            {
                OnlyKeys(p,"type","count","start","step");int n=PatternCount(p);
                Vector3 start=ToolCatalog.Vector(p["start"]),step=ToolCatalog.Vector(p["step"]);
                for(int i=0;i<n;i++)output.Add(new JObject{["position"]=ToolCatalog.V(start+step*i)});
                return output;
            }
            if(type=="radial")
            {
                OnlyKeys(p,"type","count","center","radius","start_deg","end_deg","orient");int n=PatternCount(p);
                var center=ToolCatalog.Vector(p["center"]);float radius=PatternNumber(p,"radius",-1),start=PatternNumber(p,"start_deg",0),end=PatternNumber(p,"end_deg",start+360);
                if(radius<=0||radius>100000||Mathf.Abs(start)>36000||Mathf.Abs(end)>36000||end<=start||end-start>360)throw new ArgumentException("radial pattern requires positive radius <=100000 and an increasing sweep of at most 360 degrees");
                string orient=p.Value<string>("orient")??"none";if(!new[]{"none","radial","tangent"}.Contains(orient))throw new ArgumentException("orient must be none, radial or tangent");
                bool full=Mathf.Abs(end-start-360)<.0001f;
                for(int i=0;i<n;i++)
                {
                    float deg=start+(end-start)*i/(full?n:Math.Max(1,n-1)),r=deg*Mathf.Deg2Rad;
                    var pos=center+new Vector3(Mathf.Cos(r)*radius,0,Mathf.Sin(r)*radius);
                    var row=new JObject{["position"]=ToolCatalog.V(pos)};
                    if(orient!="none")row["rotation"]=ToolCatalog.V(new Vector3(0,90-deg+(orient=="tangent"?-90:0),0));
                    output.Add(row);
                }
                return output;
            }
            if(type=="grid")
            {
                OnlyKeys(p,"type","counts","start","step");if(!(p["counts"] is JArray counts)||counts.Count!=3||counts.Any(x=>x.Type!=JTokenType.Integer))throw new ArgumentException("grid.counts requires three positive integers");
                var n=counts.Values<int>().ToArray();if(n.Any(x=>x<1||x>256)||(long)n[0]*n[1]*n[2]>256)throw new ArgumentException("Grid may expand to at most 256 objects");
                var start=ToolCatalog.Vector(p["start"]);var step=ToolCatalog.Vector(p["step"]);
                for(int z=0;z<n[2];z++)for(int y=0;y<n[1];y++)for(int x=0;x<n[0];x++)output.Add(new JObject{["position"]=ToolCatalog.V(start+new Vector3(x*step.x,y*step.y,z*step.z))});
                return output;
            }
            throw new ArgumentException("pattern.type must be linear, radial, grid or points");
        }
        static string FormatName(string name,int index)=>name.Replace("{i:02}",index.ToString("D2",CultureInfo.InvariantCulture)).Replace("{i}",index.ToString(CultureInfo.InvariantCulture));
        static JObject AuthorError(int index,int patternIndex,string code,string message)=>new JObject{["index"]=index,["pattern_index"]=patternIndex,["code"]=code,["error"]=message};
        static int ExistingParent(JToken token,ILookup<string,GameObject> paths)
        {
            if(token.Type==JTokenType.Integer){int id=token.Value<int>();if(id==0)return 0;var go=ToolCatalog.FindObject(id);if(go.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())throw new ArgumentException("Parent must be in the active scene");return id;}
            if(token.Type!=JTokenType.String)throw new ArgumentException("parent must be a path, instance ID or earlier $ref");
            string path=token.Value<string>();var matches=paths[path].Take(2).ToArray();
            if(matches.Length!=1)throw new ArgumentException(matches.Length==0?"Parent path not found: "+path:"Ambiguous parent path: "+path);
            return matches[0].GetInstanceID();
        }
        internal static JObject Author(JObject a)
        {
            var items=(JArray)a["items"];var defaults=a["defaults"] as JObject??new JObject();
            if(defaults["ref"]!=null||defaults["pattern"]!=null||defaults["action"]!=null||defaults["id"]!=null)throw new ArgumentException("defaults cannot contain ref, pattern, action or id");
            bool validate=a.Value<string>("action")=="validate"||a.Value<bool?>("validate_only")==true;
            bool keepGoing=a.Value<string>("on_error")=="continue";string detail=a.Value<string>("response_detail")??"compact";
            var plan=new List<AuthorItem>();var errors=new JArray();var declared=new HashSet<string>(StringComparer.Ordinal);var skippedDefaults=new SortedSet<string>(StringComparer.Ordinal);
            var paths=ToolCatalog.Objects().ToLookup(ToolCatalog.HierarchyPath,StringComparer.Ordinal);
            int expanded=0;long meshWork=0;
            for(int i=0;i<items.Count;i++)
            {
                try
                {
                    var row=items[i] as JObject??throw new ArgumentException("item must be an object");
                    if(row["action"]!=null||row["id"]!=null||row["response_detail"]!=null)throw new ArgumentException("Author items cannot specify action, id or response_detail");
                    var args=(JObject)defaults.DeepClone();foreach(var field in row.Properties())args[field.Name]=field.Value.DeepClone();
                    string kind=args.Value<string>("kind")??"primitive";args.Remove("kind");
                    string reference=args.Value<string>("ref");args.Remove("ref");
                    if(reference!=null&&!Regex.IsMatch(reference,@"^[A-Za-z_][A-Za-z0-9_]{0,63}$"))throw new ArgumentException("ref must be a simple identifier");
                    var rawPattern=args["pattern"];args.Remove("pattern");
                    var pattern=rawPattern==null?new JArray(new JObject()):ExpandPattern(rawPattern as JObject??throw new ArgumentException("pattern must be an object"));
                    expanded+=pattern.Count;if(expanded>256)throw new InvalidOperationException("Build exceeds 256 expanded objects");
                    if(rawPattern!=null&&args["position"]!=null)throw new ArgumentException("pattern supplies position; omit item/default position");
                    var rawParent=args["parent"];args.Remove("parent");
                    if(rawParent!=null&&args["parent_id"]!=null)throw new ArgumentException("Choose parent or parent_id");
                    if(rawParent==null)rawParent=args["parent_id"];
                    args.Remove("parent_id");
                    string parentRef=null;int parentId=0;
                    if(rawParent!=null)
                    {
                        if(rawParent.Type==JTokenType.String&&rawParent.Value<string>().StartsWith("$",StringComparison.Ordinal))
                        {
                            parentRef=rawParent.Value<string>().Substring(1);if(!declared.Contains(parentRef))throw new ArgumentException("Parent ref must identify an earlier item: $"+parentRef);
                        }
                        else parentId=ExistingParent(rawParent,paths);
                    }
                    string tool,action="create";
                    switch(kind)
                    {
                        case "empty":tool="gameobject";if(args["primitive"]!=null&&args.Value<string>("primitive")!="empty")throw new ArgumentException("empty kind cannot specify a non-empty primitive");args["primitive"]="empty";break;
                        case "primitive":tool="gameobject";if(args["primitive"]==null)args["primitive"]="cube";break;
                        case "probuilder":tool="probuilder";if(args["shape"]==null)args["shape"]="cube";break;
                        case "prefab":tool="prefab";action="instantiate";break;
                        case "light":tool="lighting";break;
                        case "reflection_probe":tool="lighting";action="probe_create";break;
                        case "text":tool="world_ui";action="text_3d";break;
                        default:throw new ArgumentException("Unknown author kind: "+kind);
                    }
                    foreach(var field in defaults.Properties())
                    {
                        string key=field.Name;
                        if(args[key]!=null&&row[key]==null&&!ToolCatalog.HasToolArgument(tool,key)&&new[]{"gameobject","probuilder","prefab","lighting","world_ui"}.Any(t=>ToolCatalog.HasToolArgument(t,key)))
                        {args.Remove(key);skippedDefaults.Add(kind+":"+key);}
                    }
                    // The existing creation APIs own material/geometry and permission validation.
                    args["action"]=action;args["response_detail"]=detail=="full"?"full":"compact";
                    var pending=new List<AuthorItem>();var keys=new HashSet<string>(StringComparer.Ordinal);
                    for(int j=0;j<pattern.Count;j++)
                    {
                        var item=(JObject)args.DeepClone();var pose=(JObject)pattern[j];
                        if(pose["position"]!=null)item["position"]=pose["position"].DeepClone();
                        if(pose["rotation"]!=null){if(item["rotation"]!=null)throw new ArgumentException("pattern orient supplies rotation; omit explicit rotation");item["rotation"]=pose["rotation"].DeepClone();}
                        if(item["name"]!=null)
                        {
                            if(item["name"].Type!=JTokenType.String)throw new ArgumentException("name must be a string");
                            string name=item.Value<string>("name"),formatted=FormatName(name,j);
                            item["name"]=pattern.Count>1&&name==formatted?name+"_"+j.ToString(CultureInfo.InvariantCulture):formatted;
                        }
                        if(parentId!=0||parentRef!=null)item["parent_id"]=parentId;
                        string key=reference==null?null:rawPattern==null?reference:reference+"["+j.ToString(CultureInfo.InvariantCulture)+"]";
                        if(key!=null&&(!keys.Add(key)||declared.Contains(key)))throw new ArgumentException("Duplicate ref: "+key);
                        ToolCatalog.ValidateBuiltInCall(tool,item);
                        if(item["position"]!=null)ToolCatalog.Vector(item["position"]);
                        if(item["rotation"]!=null)ToolCatalog.Vector(item["rotation"]);
                        if(item["scale"]!=null)
                        {
                            if(tool=="world_ui"){if(EditorOps.Number(item["scale"])<=0)throw new ArgumentException("Text scale must be positive");}
                            else ToolCatalog.Vector(item["scale"]);
                        }
                        if(tool=="probuilder")
                        {
                            meshWork+=ProBuilderOps.EstimateCreationWork(item);
                            if(meshWork>500000)throw new InvalidOperationException("Build exceeds the 500000-unit generated mesh work budget; split complex geometry into smaller builds");
                        }
                        if(item["material_path"]!=null)EditorOps.Load<Material>(item,"material_path");
                        if(tool=="prefab"){var asset=EditorOps.LoadPrefabSource(item,true);if(!PrefabUtility.IsPartOfPrefabAsset(asset))throw new ArgumentException("Prefab asset required");}
                        pending.Add(new AuthorItem{Index=i,PatternIndex=j,Tool=tool,Args=item,Reference=key,ParentReference=parentRef});
                    }
                    plan.AddRange(pending);declared.UnionWith(keys);
                }
                catch(Exception e){errors.Add(AuthorError(i,-1,"INVALID_ARGUMENT",e.GetBaseException().Message));}
            }
            // Enforce the global limit even in continue mode; never execute an oversized plan.
            if(expanded>256||meshWork>500000)return new JObject{["ok"]=false,["created"]=0,["errors"]=errors,["note"]="Expanded object or mesh work limit exceeded; no mutations performed."};
            if(validate||(!keepGoing&&errors.Count>0))return new JObject{["ok"]=errors.Count==0,["validated"]=plan.Count,["created"]=0,["errors"]=errors,["skipped_defaults"]=new JArray(skippedDefaults),["note"]="Preflight only; no mutations performed. Runtime constraints are checked on execution."};
            ToolCatalog.Write();string label=a.Value<string>("undo_group")??"TP-MCP author build";if(label.Length>120)throw new ArgumentException("undo_group max length is 120");
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName(label);
            var refs=new JObject();var ids=new JArray();var results=new JArray();var resolved=new Dictionary<string,int>(StringComparer.Ordinal);int created=0,attempted=0;
            try
            {
                foreach(var item in plan)
                {
                    attempted++;
                    try
                    {
                        if(item.ParentReference!=null){if(!resolved.TryGetValue(item.ParentReference,out int parent))throw new ArgumentException("Dependency was not created: $"+item.ParentReference);item.Args["parent_id"]=parent;}
                        var result=ToolCatalog.Call(item.Tool,item.Args) as JObject??throw new InvalidOperationException("Unexpected creation result");
                        int id=item.Tool=="probuilder"||item.Tool=="world_ui"?result["object"].Value<int>("id"):item.Tool=="lighting"?(result.Value<int?>("object_id")??result["object"].Value<int>("id")):result.Value<int>("id");
                        created++;
                        if(item.Reference!=null){resolved.Add(item.Reference,id);refs[item.Reference]=id;}
                        if(detail=="ids")ids.Add(id);
                        if(detail=="full")results.Add(new JObject{["index"]=item.Index,["pattern_index"]=item.PatternIndex,["result"]=result});
                    }
                    catch(Exception e){errors.Add(AuthorError(item.Index,item.PatternIndex,"CREATE_FAILED",e.GetBaseException().Message));if(!keepGoing)break;}
                }
            }
            finally{Undo.CollapseUndoOperations(group);}
            var summary=new JObject{["ok"]=errors.Count==0,["created"]=created,["failed"]=errors.Count,["not_attempted"]=plan.Count-attempted,["refs"]=refs,["errors"]=errors};
            if(skippedDefaults.Count>0)summary["skipped_defaults"]=new JArray(skippedDefaults);
            if(a.Value<string>("refs_format")=="arrays")summary["refs"]=PackPatternReferences(refs,plan.Where(x=>x.Reference!=null).Select(x=>x.Reference));
            if(detail=="ids")summary["ids"]=ids;if(detail=="full")summary["results"]=results;
            return summary;
        }
        internal static JObject PackPatternReferences(JObject flat,IEnumerable<string> declared)
        {
            var packed=new JObject();
            foreach(string key in declared)
            {
                int bracket=key.IndexOf('[');
                if(bracket<0){if(flat[key]!=null)packed[key]=flat[key].DeepClone();continue;}
                string name=key.Substring(0,bracket);int index=int.Parse(key.Substring(bracket+1,key.Length-bracket-2),CultureInfo.InvariantCulture);
                if(!(packed[name] is JArray array)){array=new JArray();packed[name]=array;}
                while(array.Count<=index)array.Add(JValue.CreateNull());
                array[index]=flat[key]?.DeepClone()??JValue.CreateNull();
            }
            return packed;
        }
        internal static JObject Capture(JObject a)
        {
            var source=a["id"]==null?SceneView.lastActiveSceneView?.camera:ToolCatalog.FindComponent(a.Value<int>("id")) as Camera;
            bool posed=a["position"]!=null||a["rotation"]!=null||a["look_at"]!=null||a["field_of_view"]!=null;
            if(a["id"]!=null&&source==null)throw new ArgumentException("Camera component ID required");
            if(source==null&&(!posed||a["position"]==null||(a["rotation"]==null&&a["look_at"]==null)))throw new ArgumentException("Open Scene view, provide a Camera ID, or supply position and rotation/look_at");
            if(a["rotation"]!=null&&a["look_at"]!=null)throw new ArgumentException("Choose rotation or look_at");
            var position=a["position"]==null?source.transform.position:ToolCatalog.Vector(a["position"]);
            var rotation=a["rotation"]==null?(source==null?Quaternion.identity:source.transform.rotation):Quaternion.Euler(ToolCatalog.Vector(a["rotation"]));
            if(a["look_at"]!=null){var dir=ToolCatalog.Vector(a["look_at"])-position;if(dir.sqrMagnitude<1e-8f)throw new ArgumentException("look_at must differ from position");rotation=Quaternion.LookRotation(dir.normalized);}
            float fov=a["field_of_view"]==null?(source==null?60:source.fieldOfView):EditorOps.Number(a["field_of_view"]);if(fov<1||fov>179)throw new ArgumentException("field_of_view must be 1–179");
            int width=Mathf.Clamp(a.Value<int?>("width")??960,128,1600),height=Mathf.Clamp(a.Value<int?>("height")??540,128,1200);
            GameObject temporary=null;Camera camera=source;RenderTexture target=null;var oldActive=RenderTexture.active;RenderTexture oldTarget=null;Texture2D image=null;
            try {if(posed){temporary=EditorUtility.CreateGameObjectWithHideFlags("TP-MCP capture",HideFlags.HideAndDontSave,typeof(Camera));camera=temporary.GetComponent<Camera>();if(source!=null)camera.CopyFrom(source);camera.enabled=false;camera.transform.SetPositionAndRotation(position,rotation);if(a["field_of_view"]!=null){camera.orthographic=false;camera.fieldOfView=fov;}}target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);oldTarget=camera.targetTexture;camera.targetTexture=target;camera.Render();RenderTexture.active=target;image=new Texture2D(width,height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();var data=image.EncodeToJPG(80);return new JObject{["image_base64"]=Convert.ToBase64String(data),["mime_type"]="image/jpeg",["width"]=width,["height"]=height,["source"]=posed?"temporary_pose":a["id"]==null?"scene_view_camera":"explicit_camera",["render_scope"]="loaded_scenes_visible_to_camera",["loaded_scene_count"]=UnityEngine.SceneManagement.SceneManager.sceneCount,["note"]=a["id"]==null?"Scene view camera render across loaded scenes; scene token is not a render filter; editor overlays and gizmos may be absent.":"Explicit camera render across loaded scenes, not a VRChat client screenshot; editor gizmos and UI may be absent."};}
            finally{if(camera!=null&&target!=null)camera.targetTexture=oldTarget;RenderTexture.active=oldActive;if(target!=null)RenderTexture.ReleaseTemporary(target);if(image!=null)Object.DestroyImmediate(image);if(temporary!=null)Object.DestroyImmediate(temporary);}
        }
        static JObject Text3D(JObject a)
        {
            ToolCatalog.Write();var type=VrchatTools.FindType("TMPro.TextMeshPro");
            if(type==null)throw new InvalidOperationException("Install/import TextMeshPro essentials before creating 3D text");
            int parentId=a.Value<int?>("parent_id")??0;var parent=parentId==0?null:ToolCatalog.FindObject(parentId).transform;
            if(parent!=null&&parent.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())throw new ArgumentException("Parent must be in active scene");
            var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);var rot=a["rotation"]==null?Vector3.zero:ToolCatalog.Vector(a["rotation"]);
            float scale=a["scale"]==null?1:EditorOps.Number(a["scale"]),fontSize=a["font_size"]==null?3:EditorOps.Number(a["font_size"]);
            if(scale<=0||fontSize<=0||fontSize>1000)throw new ArgumentException("Positive scale and font size 0–1000 required");
            string text=a.Value<string>("text")??"Text";if(text.Length>4096)throw new ArgumentException("Text exceeds 4096 characters");
            var color=a["color"]==null?Color.white:EditorOps.ColorValue(a["color"]);
            Object font=null;if(a["font_path"]!=null){font=EditorOps.Load<Object>(a,"font_path");if(font.GetType().FullName!="TMPro.TMP_FontAsset")throw new ArgumentException("TMP font asset required");}
            var dims=Size(a,10,2);
            return EditorOps.Atomic("TP-MCP create 3D text",()=>{
                var go=new GameObject(ToolCatalog.CreationName(a.Value<string>("name")??"Text",parent,a),typeof(RectTransform));Undo.RegisterCreatedObjectUndo(go,"Create 3D text");
                if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent 3D text");
                ToolCatalog.Place(go.transform,pos,rot,a);ToolCatalog.ApplyScale(go.transform,Vector3.one*scale,a);((RectTransform)go.transform).sizeDelta=dims;
                var c=Undo.AddComponent(go,type);if(c==null)throw new InvalidOperationException("TMP component creation failed");
                void SetProp(string key,object value){var prop=type.GetProperty(key);if(prop==null||!prop.CanWrite)throw new InvalidOperationException("TMP property unavailable: "+key);prop.SetValue(c,value,null);}
                if(font!=null)SetProp("font",font);
                if(type.GetProperty("font")?.GetValue(c,null)==null)throw new InvalidOperationException("TMP default font unavailable; import TMP essentials or provide font_path");
                SetProp("text",text);SetProp("fontSize",fontSize);SetProp("color",color);
                var align=type.GetProperty("alignment");string name=a.Value<string>("alignment")??"Center";
                if(align==null||!align.CanWrite||!Enum.GetNames(align.PropertyType).Contains(name))throw new ArgumentException("TMP alignment unavailable: "+name);
                align.SetValue(c,Enum.Parse(align.PropertyType,name),null);EditorOps.Dirty(c);
                return new JObject{["object"]=ToolCatalog.ObjectMutation(go,a),["component_id"]=c.GetInstanceID()};
            });
        }
        // Undo.SetTransformParent preserves world pose. Reset every local RectTransform
        // axis after stretching; changing 2D offsets alone leaves the old world Z.
        internal static void LayoutButtonLabel(RectTransform label)
        {
            label.localScale=Vector3.one;label.localRotation=Quaternion.identity;
            label.anchorMin=Vector2.zero;label.anchorMax=Vector2.one;label.pivot=new Vector2(.5f,.5f);
            label.offsetMin=new Vector2(8,4);label.offsetMax=new Vector2(-8,-4);
            label.anchoredPosition3D=Vector3.zero;
        }
        internal static JObject PersistentListener(SerializedProperty item)
        {
            var target=item.FindPropertyRelative("m_Target")?.objectReferenceValue;
            var mode=item.FindPropertyRelative("m_Mode");int index=mode?.enumValueIndex??-1;
            string modeName=mode!=null&&index>=0&&index<mode.enumNames.Length?mode.enumNames[index]:"Unknown";
            var args=item.FindPropertyRelative("m_Arguments");
            JToken argument=JValue.CreateNull();bool observed=false;
            switch(modeName)
            {
                case "EventDefined":case "Void":observed=true;break;
                case "Object":
                    var objectField=args?.FindPropertyRelative("m_ObjectArgument");
                    if(objectField!=null&&objectField.propertyType==SerializedPropertyType.ObjectReference)
                    {
                        var value=objectField.objectReferenceValue;
                        if(value!=null){var identity=EditorOps.Info(value);if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long local)){identity["guid"]=guid;identity["local_file_id_exact"]=DeveloperWorkflowPolicy.ExactFileId(local);}argument=identity;}
                        observed=value!=null||objectField.objectReferenceInstanceIDValue==0;
                    }
                    break;
                case "Int":
                    var intField=args?.FindPropertyRelative("m_IntArgument");
                    if(intField!=null){argument=new JValue(intField.intValue);observed=true;}break;
                case "Float":
                    var floatField=args?.FindPropertyRelative("m_FloatArgument");
                    if(floatField!=null&&!float.IsNaN(floatField.floatValue)&&!float.IsInfinity(floatField.floatValue)){argument=new JValue(floatField.floatValue);observed=true;}break;
                case "String":
                    var stringField=args?.FindPropertyRelative("m_StringArgument");
                    if(stringField!=null){argument=new JValue(stringField.stringValue);observed=true;}break;
                case "Bool":
                    var boolField=args?.FindPropertyRelative("m_BoolArgument");
                    if(boolField!=null){argument=new JValue(boolField.boolValue);observed=true;}break;
            }
            return new JObject{["target_id"]=target==null?0:target.GetInstanceID(),["method"]=item.FindPropertyRelative("m_MethodName")?.stringValue,
                ["mode"]=modeName,["mode_index"]=index,["argument"]=argument,["argument_observed"]=observed,
                ["object_argument_type"]=args?.FindPropertyRelative("m_ObjectArgumentAssemblyTypeName")?.stringValue,
                ["string_argument"]=args?.FindPropertyRelative("m_StringArgument")?.stringValue,["state"]=item.FindPropertyRelative("m_CallState")?.enumValueIndex??-1};
        }
        internal static JObject Ui(string action,JObject a)
        {
            if(action=="text_3d")return Text3D(a);
            if(action=="inspect")
            {
                var go=ToolCatalog.UiObject(a.Value<int>("id"));
                var items=go.GetComponentsInChildren<Component>(true).Where(c=>c!=null&&c.GetType().FullName=="UnityEngine.UI.Button").Take(100).Select(c=>{
                    var so=new SerializedObject(c);var calls=so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");var events=new JArray();
                    if(calls!=null&&calls.isArray)for(int j=0;j<Math.Min(calls.arraySize,100);j++)events.Add(PersistentListener(calls.GetArrayElementAtIndex(j)));
                    return new JObject{["button_id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject),["listeners"]=events};
                });
                return new JObject{["object"]=ToolCatalog.ObjectInfo(go),["buttons"]=new JArray(items)};
            }
            if(action=="ensure_interaction")return EditorOps.Atomic("Ensure VRChat UI interaction",()=>{
                var go=ToolCatalog.UiObject(a.Value<int>("id"));var canvas=go.GetComponent<Canvas>();if(canvas==null||canvas.renderMode!=RenderMode.WorldSpace)throw new ArgumentException("World-space Canvas GameObject ID required");
                var ray=VrchatTools.FindType("UnityEngine.UI.GraphicRaycaster");var shape=VrchatTools.FindType("VRC.SDK3.Components.VRCUiShape","VRC.SDKBase.VRC_UiShape");
                if(ray==null||shape==null)throw new InvalidOperationException("UI raycaster or VRChat UI Shape unavailable");
                foreach(var type in new[]{ray,shape})if(go.GetComponent(type)==null){var added=Undo.AddComponent(go,type);if(added==null)throw new InvalidOperationException("Could not add "+type.Name);EditorOps.Dirty(added);}
                return new JObject{["object"]=ToolCatalog.ObjectInfo(go),["note"]="UI Shape and raycaster present. Existing EventSystems are not modified. Test interaction in ClientSim."};
            });
            if(action=="wire_button")return EditorOps.Atomic("Wire Udon button event",()=>{
                var button=ToolCatalog.UiButton(a.Value<int>("id"));if(button.GetType().FullName!="UnityEngine.UI.Button")throw new ArgumentException("Button component ID required");var target=ToolCatalog.FindComponent(a.Value<int>("target_id"));if(UdonIntegration.IsProxy(target))target=UdonIntegration.Backing(target);if(target==null||target.GetType().FullName!="VRC.Udon.UdonBehaviour")throw new ArgumentException("UdonBehaviour or proxy target ID required");if(target.gameObject.scene!=button.gameObject.scene)throw new ArgumentException("Button and target must be in same scene");string evt=ToolCatalog.Required(a,"event");var validation=UdonIntegration.ValidateEvent(target,evt);var click=button.GetType().GetProperty("onClick")?.GetValue(button,null) as UnityEngine.Events.UnityEventBase;var method=target.GetType().GetMethod("SendCustomEvent",new[]{typeof(string)});if(click==null||method==null)throw new InvalidOperationException("UI event API unavailable");
                var serialized=new SerializedObject(button); var calls=serialized.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
                if(calls!=null&&calls.isArray)for(int i=0;i<calls.arraySize;i++){var item=calls.GetArrayElementAtIndex(i);if(item.FindPropertyRelative("m_Target")?.objectReferenceValue==target&&item.FindPropertyRelative("m_MethodName")?.stringValue=="SendCustomEvent"&&item.FindPropertyRelative("m_Arguments.m_StringArgument")?.stringValue==evt&&item.FindPropertyRelative("m_Mode")?.enumValueIndex==5&&item.FindPropertyRelative("m_CallState")?.enumValueIndex!=0)return new JObject{["button_id"]=button.GetInstanceID(),["target_id"]=target.GetInstanceID(),["event"]=evt,["event_validation"]=validation,["already_present"]=true};}
                var callback=(UnityEngine.Events.UnityAction<string>)Delegate.CreateDelegate(typeof(UnityEngine.Events.UnityAction<string>),target,method);Undo.RecordObject(button,"Wire Udon event");UnityEditor.Events.UnityEventTools.AddStringPersistentListener(click,callback,evt);EditorOps.Dirty(button);return new JObject{["button_id"]=button.GetInstanceID(),["target_id"]=target.GetInstanceID(),["event"]=evt,["event_validation"]=validation,["note"]="Persistent button event added. Check event_validation and test in ClientSim. Identical active string listeners are reused when detectable."};
            });
            var canvasType=VrchatTools.FindType("UnityEngine.Canvas"); var rectType=typeof(RectTransform);
            if(canvasType==null)throw new InvalidOperationException("Unity UI Canvas unavailable");
            if(action=="canvas")return EditorOps.Atomic("Create world UI canvas",()=>{
                var pos=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);var size=Size(a,800,450);float scale=a["scale"]==null?0.002f:EditorOps.Number(a["scale"]);if(scale<=0)throw new ArgumentException("Canvas scale must be positive");var parentCanvas=a["parent_id"]==null?null:ToolCatalog.FindObject(a.Value<int>("parent_id")).transform; if(parentCanvas!=null&&parentCanvas.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())throw new ArgumentException("Canvas parent must be in active scene"); var rotation=a["rotation"]==null?Vector3.zero:ToolCatalog.Vector(a["rotation"]); bool interactive=a.Value<bool?>("interactive")==true; var shapeType=interactive?VrchatTools.FindType("VRC.SDK3.Components.VRCUiShape","VRC.SDKBase.VRC_UiShape"):null;var rayType=VrchatTools.FindType("UnityEngine.UI.GraphicRaycaster");if(interactive&&(shapeType==null||rayType==null))throw new InvalidOperationException("VRChat UI interaction APIs unavailable");var go=new GameObject(a.Value<string>("name")??"World Canvas",rectType);Undo.RegisterCreatedObjectUndo(go,"Create Canvas");if(parentCanvas!=null)Undo.SetTransformParent(go.transform,parentCanvas,"Parent Canvas");ToolCatalog.Place(go.transform,pos,rotation,a);ToolCatalog.ApplyScale(go.transform,Vector3.one*scale,a);((RectTransform)go.transform).sizeDelta=size;var canvas=Undo.AddComponent(go,canvasType);var so=new SerializedObject(canvas);var mode=so.FindProperty("m_RenderMode");if(mode==null)throw new InvalidOperationException("Canvas render mode unavailable");mode.enumValueIndex=2;so.ApplyModifiedProperties();if(rayType!=null&&Undo.AddComponent(go,rayType)==null)throw new InvalidOperationException("Raycaster creation failed");if(interactive&&Undo.AddComponent(go,shapeType)==null)throw new InvalidOperationException("UI Shape creation failed");EditorOps.Dirty(canvas);return new JObject{["object"]=ToolCatalog.ObjectMutation(go,a),["note"]=interactive?"World-space canvas with raycaster and UI Shape created; existing EventSystems untouched. Test interaction in ClientSim.":"World-space canvas created. Add VRChat UI Shape and configure interaction in SDK as needed."};
            });
            if(ToolCatalog.WorldSpace(a))throw new ArgumentException("Child UI uses anchored offsets; world space is supported only for canvases");
            var parent=ToolCatalog.FindObject(a.Value<int>("parent_id"));if(!(parent.transform is RectTransform))throw new ArgumentException("Parent must be a UI RectTransform");var dims=Size(a,220,60);var offset=a["position"]==null?Vector3.zero:ToolCatalog.Vector(a["position"]);
            return EditorOps.Atomic("Create world UI element",()=>{
                var go=new GameObject(a.Value<string>("name")??action,rectType);Undo.RegisterCreatedObjectUndo(go,"Create UI element");Undo.SetTransformParent(go.transform,parent.transform,"Parent UI element");var rect=(RectTransform)go.transform;rect.localScale=Vector3.one;rect.localRotation=a["rotation"]==null?Quaternion.identity:Quaternion.Euler(ToolCatalog.Vector(a["rotation"]));rect.anchoredPosition3D=offset;rect.sizeDelta=dims;
                string typeName=action=="text"?"TMPro.TextMeshProUGUI":"UnityEngine.UI.Image";var type=VrchatTools.FindType(typeName);if(type==null)throw new InvalidOperationException("Required UI type unavailable: "+typeName);var comp=Undo.AddComponent(go,type);if(comp==null)throw new InvalidOperationException("UI component could not be created");var so=new SerializedObject(comp);if(action=="text"){var text=so.FindProperty("m_text");if(text==null)throw new InvalidOperationException("TMP text property unavailable");text.stringValue=a.Value<string>("text")??"Text";var font=so.FindProperty("m_fontSize");if(font!=null)font.floatValue=a["font_size"]==null?36:EditorOps.Number(a["font_size"]);}var color=so.FindProperty(action=="text"?"m_fontColor":"m_Color");if(color!=null&&a["color"]!=null)color.colorValue=EditorOps.ColorValue(a["color"]);so.ApplyModifiedProperties();if(action=="button"){var bt=VrchatTools.FindType("UnityEngine.UI.Button");if(bt==null)throw new InvalidOperationException("Unity UI Button unavailable");var b=Undo.AddComponent(go,bt);var bs=new SerializedObject(b);var graphic=bs.FindProperty("m_TargetGraphic");if(graphic!=null){graphic.objectReferenceValue=comp;bs.ApplyModifiedProperties();}EditorOps.Dirty(b);
                    var labelType=VrchatTools.FindType("TMPro.TextMeshProUGUI");
                    if(labelType!=null){var label=new GameObject("Label",typeof(RectTransform));Undo.RegisterCreatedObjectUndo(label,"Create button label");Undo.SetTransformParent(label.transform,go.transform,"Parent button label");var lr=(RectTransform)label.transform;LayoutButtonLabel(lr);var lc=Undo.AddComponent(label,labelType);if(lc==null)throw new InvalidOperationException("Could not create button label");var ls=new SerializedObject(lc);var lt=ls.FindProperty("m_text");if(lt!=null)lt.stringValue=a.Value<string>("text")??go.name;var fs=ls.FindProperty("m_fontSize");if(fs!=null)fs.floatValue=a["font_size"]==null?28:EditorOps.Number(a["font_size"]);var rc=ls.FindProperty("m_RaycastTarget");if(rc!=null)rc.boolValue=false;var fc=ls.FindProperty("m_fontColor");if(fc!=null)fc.colorValue=Color.white;ls.ApplyModifiedProperties();var alignment=labelType.GetProperty("alignment");if(alignment!=null&&alignment.CanWrite&&alignment.PropertyType.IsEnum&&Enum.GetNames(alignment.PropertyType).Contains("Center"))alignment.SetValue(lc,Enum.Parse(alignment.PropertyType,"Center"),null);EditorOps.Dirty(lc);}
                    if(a["color"]==null&&color!=null){so.Update();color=so.FindProperty("m_Color");if(color!=null){color.colorValue=new Color(.14f,.28f,.36f,1);so.ApplyModifiedProperties();}}
                }EditorOps.Dirty(comp);return new JObject{["object"]=ToolCatalog.ObjectMutation(go,a),["note"]="UI element created; button events are not wired automatically."};
            });
        }
        private static Vector2 Size(JObject a,float w,float h){if(a["size"]==null)return new Vector2(w,h);var arr=a["size"] as JArray;if(arr==null||arr.Count!=2)throw new ArgumentException("Size requires two numbers");w=EditorOps.Number(arr[0]);h=EditorOps.Number(arr[1]);if(w<=0||h<=0)throw new ArgumentException("Size must be positive");return new Vector2(w,h);}
    }
}
