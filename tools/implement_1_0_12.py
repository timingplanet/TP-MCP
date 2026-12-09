import pathlib,hashlib,json,subprocess
root=pathlib.Path('.')
pkg=root/'com.timingplanet.projectbridge'
ed=pkg/'Editor'
changed={}
def load(p):
    p=str(p)
    if p not in changed: changed[p]=pathlib.Path(p).read_bytes().decode('utf-8')
    return changed[p]
def rep(p,a,b,n=1):
    s=load(p)
    assert s.count(a)==n,(str(p),a[:120],s.count(a),n)
    changed[str(p)]=s.replace(a,b)
def add(p,s): changed[str(p)]=s
p=ed/'ScriptImports.cs'
rep(p,'private static readonly string Domain = Guid.NewGuid().ToString("N");','private static string Domain => BridgeServer.Domain;')
rep(p,'job["domain"]=Domain;job["rearmed_utc"]=Stamp();changed=true;','job["original_domain"]=job["original_domain"]??job["domain"]?.DeepClone();job["domain"]=Domain;job["rearmed_utc"]=Stamp();changed=true;')
rep(p,'internal static JObject Enqueue(string path, bool explicitRetry = false)','internal static JObject Enqueue(string path, bool explicitRetry = false, bool newSource = false)')
rep(p,'["domain"] = Domain, ["sha256"] = hash','["domain"] = Domain, ["original_domain"]=Domain, ["new_source"]=newSource, ["sha256"] = hash')
rep(p,'internal static bool NeedsPump => pending;','''internal static bool NeedsPump => pending || Load().Properties().Any(p=>new[]{"queued","awaiting_asset"}.Contains(p.Value.Value<string>("state")));
        internal static JObject Diagnostics()=>new JObject{["queued"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="queued"),["awaiting_asset"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="awaiting_asset"),["pump_pending"]=NeedsPump,["domain"]=Domain};
        internal static JObject Cancel(JObject a)
        {
            ToolCatalog.Write();if(!BridgeServer.AllowSourceWrites||a.Value<bool?>("confirm")!=true)throw new InvalidOperationException("Source permission and confirm=true required");
            string path=ToolCatalog.Required(a,"path");UdonTools.Resolve(path,true);
            var jobs=Load();var job=jobs[path] as JObject;
            if(job==null||job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id")||job.Value<string>("state")!="queued")throw new InvalidOperationException("Only the exact undispatched queued job can be canceled; inspect jobs first");
            job["state"]="canceled";job["finished_utc"]=Stamp();Save(jobs);return Status(path);
        }''')
rep(p,'if (!pending || EditorApplication.isCompiling','if (!NeedsPump || EditorApplication.isCompiling')
rep(p,'var entry = jobs.Properties().FirstOrDefault(p => p.Value.Value<string>("state") == "queued");','var entry = jobs.Properties().Where(p => p.Value.Value<string>("state") == "queued").OrderBy(p=>p.Value.Value<string>("requested_utc")).FirstOrDefault();')
rep(p,'var job = (JObject)entry.Value; string path = entry.Name;','''var job = (JObject)entry.Value; string path = entry.Name;
            if(Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120)){job["state"]="failed";job["error"]="Undispatched import expired; inspect status and explicitly reimport the current source.";Save(jobs);return;}''')
rep(p,'            WakeQueued(path);\n','')
rep(p,'string status = !exists ? "file_missing" : state == "queued" ? "import_queued"','''// Only a newly created source can be reconciled without its own dispatch receipt.
            // The class was absent before creation; require a later successful global compile,
            // a different editor domain, identical source bytes, and a real imported class.
            bool reconciledNew=state=="queued"&&same&&job.Value<bool?>("new_source")==true&&
                job.Value<string>("original_domain")!=Domain&&!busy&&script!=null&&concrete&&!compilerErrors&&
                compilation.Value<string>("state")=="finished"&&DateTime.TryParse(job.Value<string>("requested_utc"),out var requested)&&
                DateTime.TryParse(compilation.Value<string>("observed_utc"),out var finished)&&finished.ToUniversalTime()>=requested.ToUniversalTime();
            string status = !exists ? "file_missing" : reconciledNew ? "compiled_type_available" : state == "canceled" ? "import_canceled" : state == "queued" ? (Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120)?"import_queue_timeout":"import_queued")''')
rep(p,'["compilation_finished_after_dispatch"] = observedAfterRequest,','["compilation_finished_after_dispatch"] = observedAfterRequest, ["new_source_compile_reconciled"]=reconciledNew,')
# Retire reconciled queued jobs in the pump, not in read-only status.
rep(p,'if(Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120))','if(Status(path).Value<bool>("new_source_compile_reconciled")){job["state"]="compiled_reconciled";job["finished_utc"]=Stamp();Save(jobs);return;}\n            if(Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120))')
# Explicit retry old records must preserve new-source evidence only if hash matches.
rep(p,'bool otherDomain=prior.Value<string>("domain")!=Domain;','bool otherDomain=prior.Value<string>("domain")!=Domain;\n                newSource=newSource||prior.Value<bool?>("new_source")==true;')
p=ed/'UdonTools.cs'
rep(p,'if(action=="jobs") return ScriptImports.List();','if(action=="jobs") return ScriptImports.List();\n            if(action=="cancel_job") return ScriptImports.Cancel(a);')
rep(p,'var result = ScriptImports.Enqueue(path);','var result = ScriptImports.Enqueue(path,newSource:action=="create");')
p=ed/'BridgeServer.cs'
rep(p,'internal const string Version = "1.0.11";','internal const string Version = "1.0.12";')
rep(p,'snapshot["pending"] = Volatile.Read(ref pending);','snapshot["pending"] = Volatile.Read(ref pending);\n            snapshot["script_imports"]=ScriptImports.Diagnostics();')
rep(p,'if (Volatile.Read(ref busySnapshot) != 0) { Reply(c, 200, Rpc.Error(message["id"], -32000, "Editor compiling/importing; request not executed. Poll health or retry read-only status after idle.")); return; }','''if (Volatile.Read(ref busySnapshot) != 0) { EditorWake.Request(); Reply(c, 200, Rpc.Error(message["id"], -32000, "Editor last observed compiling/importing; request not executed. Requested fresh main-thread wake. Poll project.health heartbeat and compilation/importing flags.")); return; }''')
rep(p,'EditorWake.Initialize(() => { PumpDeferred(); DrainQueue("wake"); });','EditorWake.Initialize(() => { PublishHealth(); PumpDeferred(); DrainQueue("wake"); });')
# Retain the independent explicit opt-ins while parent permissions are disabled; Available gates both.
rep(p,'set { EditorPrefs.SetBool(Pref + "write", value); if (!value) AdvancedCode.Enabled = false; if (!value) BridgeExtensions.Enabled = false; }','set => EditorPrefs.SetBool(Pref + "write", value);')
rep(p,'set { EditorPrefs.SetBool(Pref + "source", value); if (!value) AdvancedCode.Enabled = false; if (!value) BridgeExtensions.Enabled = false; }','set => EditorPrefs.SetBool(Pref + "source", value);')
rep(p,'internal static bool AllowExistingProjectScripts','internal static bool AllowPackageChanges { get => EditorPrefs.GetBool(Pref + "packages",false); set => EditorPrefs.SetBool(Pref + "packages",value); }\n        internal static bool AllowExistingProjectScripts')
p=ed/'AdvancedCode.cs'
rep(p,'internal static bool Enabled { get; set; } // intentionally resets on reload','''private static string AccessKey=>"TimingPlanet.ProjectBridge."+Application.dataPath+".trusted_code";
        internal static bool Enabled { get=>EditorPrefs.GetBool(AccessKey,false); set=>EditorPrefs.SetBool(AccessKey,value); }''')
rep(p,'            AssemblyReloadEvents.beforeAssemblyReload += () => { Enabled = false; };\n','')
rep(p,'Execution opt-in resets on domain reload.','Execution opt-in persists until manually disabled; parent permissions still apply.')
p=ed/'BridgeExtensions.cs'
rep(p,'private static bool enabled;','''private static string AccessKey=>"TimingPlanet.ProjectBridge."+UnityEngine.Application.dataPath+".trusted_extensions";
        private static bool discovered;
        private static void EnsureDiscovered()
        {
            if(!discovered && EditorPrefs.GetBool(AccessKey,false) && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites){discovered=true;Discover();}
        }''')
rep(p,'get => enabled;\n            set { if (value == enabled) return; enabled = value; Entries.Clear(); Problems.Clear(); if (enabled) Discover(); }','''get => EditorPrefs.GetBool(AccessKey,false);
            set { EditorPrefs.SetBool(AccessKey,value); Entries.Clear(); Problems.Clear(); discovered=false; if(value)EnsureDiscovered(); }''')
rep(p,'internal static bool Available => Enabled && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites;','internal static bool Available { get { bool allowed=Enabled&&BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites;if(allowed)EnsureDiscovered();return allowed; } }')
p=ed/'BridgeDashboard.cs'
rep(p,'Full editor privileges; not sandboxed. Both opt-ins reset after domain reload.','Full editor privileges; not sandboxed. Opt-ins persist for this project until manually disabled. Disabling parent write permissions suspends access.')
rep(p,'Trusted C# execution (this domain)','Trusted C# execution (persistent)')
rep(p,'Enable for this domain','Enable until disabled')
rep(p,'Expose installed extensions (this domain)','Expose installed extensions (persistent)')
rep(p,'            c=Card(body,"Advanced editor access");','''            c=Card(body,"Package management");ToggleOf(c,"Allow reviewed Unity package changes",BridgeServer.AllowPackageChanges,v=>{if(!v)BridgeServer.AllowPackageChanges=false;else if(EditorUtility.DisplayDialog("Enable package changes?","Packages can execute editor code. Review exact versions and sources; make backups. VPM changes remain manual.","Enable","Cancel"))BridgeServer.AllowPackageChanges=true;});Text(c,"Package operations use a separate persistent opt-in and exact reviewed plans.",true);
            c=Card(body,"Advanced editor access");''')
p=ed/'OptionalLightingOps.cs'
rep(p,'const string Key = "TimingPlanet.ProjectBridge.BakeryJob.v1";','const string Key = "TimingPlanet.ProjectBridge.BakeryJob.v1";\n        static string DurableKey=>"TimingPlanet.ProjectBridge."+Application.dataPath+".bakery_receipt";')
rep(p,'try { job = JObject.Parse(SessionState.GetString(Key,"{}")); } catch { job = new JObject(); }','try { job = JObject.Parse(SessionState.GetString(Key,"{}")); if(job.Count==0)job=JObject.Parse(EditorPrefs.GetString(DurableKey,"{}")); } catch { job = new JObject(); }')
rep(p,'static void Save() => SessionState.SetString(Key,job.ToString(Newtonsoft.Json.Formatting.None));','static void Save() { string data=job.ToString(Newtonsoft.Json.Formatting.None);SessionState.SetString(Key,data);EditorPrefs.SetString(DurableKey,data); }')
rep(p,'["local_review_required"]=NeedsReview,','["local_review_required"]=NeedsReview,["expected_job_id_required"]=job.Value<string>("state")!=null,')
p=ed/'WorkflowOps.cs'
rep(p,'foreach(var x in calls) {','for(int batchIndex=0;batchIndex<calls.Count;batchIndex++) { var x=calls[batchIndex];')
rep(p,'throw new ArgumentException("Batch cannot contain nested batches, captures, project transitions, runtime tests, Udon operations editor code, online asset or extension tools");','throw new ArgumentException("Batch call index "+batchIndex+" ("+o.Value<string>("tool")+"."+o["arguments"].Value<string>("action")+") is not allowed in batch; execute it separately. No calls executed.");')
rep(p,'throw new ArgumentException("Each batch call requires only tool and arguments object");','throw new ArgumentException("Batch call index "+batchIndex+" requires only tool and arguments object");')
rep(p,'throw new ArgumentException("Unknown or extension batch tool: "+o.Value<string>("tool"));','throw new ArgumentException("Unknown or extension batch tool at index "+batchIndex+": "+o.Value<string>("tool"));')
rep(p,'||o.Value<string>("tool")=="author")','||new[]{"author","packages","api"}.Contains(o.Value<string>("tool")))')
p=ed/'RuntimeOps.cs'
rep(p,'if (kind == "active") value','''if(kind=="position"||kind=="local_position"||kind=="moved")
                {
                    var tr=ToolCatalog.FindObject(id).transform;
                    var pos=kind=="local_position"?tr.localPosition:tr.position;
                    var answer=new JObject{["id"]=id,["kind"]=kind,["value"]=ToolCatalog.V(pos),["frame"]=Time.frameCount,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken};
                    if(kind=="moved")
                    {
                        if(a["baseline"]==null||a.Value<string>("expected_domain")!=BridgeServer.Domain)throw new ArgumentException("moved requires baseline XYZ and current expected_domain from position observation");
                        float min=a.Value<float?>("min_distance")??.01f;
                        if(float.IsNaN(min)||float.IsInfinity(min)||min<=0)throw new ArgumentException("min_distance must be finite and positive");
                        float distance=Vector3.Distance(pos,ToolCatalog.Vector(a["baseline"]));answer["distance_m"]=distance;answer["passed"]=distance>=min;
                    }
                    else if(a["expected"]!=null){float tolerance=a.Value<float?>("tolerance")??.01f;if(float.IsNaN(tolerance)||float.IsInfinity(tolerance)||tolerance<0)throw new ArgumentException("Invalid tolerance");answer["passed"]=Vector3.Distance(pos,ToolCatalog.Vector(a["expected"]))<=tolerance;}
                    return answer;
                }
                if (kind == "active") value''')
p=ed/'EditorOps.cs'
rep(p,'return new JObject{["asset"]=Info(go),["total"]=all.Length','return new JObject{["asset"]=Info(go),["root_local_rotation"]=ToolCatalog.V(go.transform.localEulerAngles),["root_local_scale"]=ToolCatalog.V(go.transform.localScale),["total"]=all.Length')
rep(p,'var rot=a["rotation"]==null?(Vector3?)null:ToolCatalog.Vector(a["rotation"]); var scale=','var rot=a["rotation"]==null?(Vector3?)null:ToolCatalog.Vector(a["rotation"]); float? yaw=a.Value<float?>("yaw"); if(yaw.HasValue&&(rot.HasValue||ToolCatalog.WorldSpace(a)||float.IsNaN(yaw.Value)||float.IsInfinity(yaw.Value)))throw new ArgumentException("yaw is parent-local and mutually exclusive with rotation"); var scale=')
rep(p,'ToolCatalog.Place(go.transform,pos,rot,a); if(scale.HasValue)','ToolCatalog.Place(go.transform,pos,rot,a); if(yaw.HasValue)go.transform.localRotation=Quaternion.AngleAxis(yaw.Value,Vector3.up)*asset.transform.localRotation; if(scale.HasValue)')
rep(p,'Dirty(go.transform); return ToolCatalog.ObjectMutation(go,a); }); }\n            ToolCatalog.Write(); string path=','Dirty(go.transform); var result=ToolCatalog.ObjectMutation(go,a);result["source_root_rotation"]=ToolCatalog.V(asset.transform.localEulerAngles);result["placed_local_rotation"]=ToolCatalog.V(go.transform.localEulerAngles);return result; }); }\n            ToolCatalog.Write(); string path=')
p=ed/'MaterialReconstruction.cs'
rep(p,'["assigned_slots"]=changes.Count,','["assigned_slots"]=changes.Count,["root_local_rotation"]=ToolCatalog.V(saved.transform.localEulerAngles),["root_local_scale"]=ToolCatalog.V(saved.transform.localScale),')
p=ed/'ToolCatalog.cs'
rep(p,'new[]{"vizvid_playlist_inspect","vizvid_playlist_append"}.Contains(action)','new[]{"vizvid_playlist_inspect","vizvid_playlist_append","lighting_add"}.Contains(action)')
rep(p,'["kind"] = Action("active","light_enabled","renderer_enabled","animator_bool","material_slot","animator_state")','["kind"] = Action("active","light_enabled","renderer_enabled","animator_bool","material_slot","animator_state","position","local_position","moved"), ["baseline"]=Vec, ["min_distance"]=Prop("number","Minimum movement from baseline in world meters"), ["tolerance"]=Prop("number","Position assertion tolerance in meters"), ["expected_domain"]=Prop("string","Domain from baseline observation")')
rep(p,'["action"] = Action("inspect", "read", "create", "update", "status", "reimport", "jobs", "templates")','["action"] = Action("inspect", "read", "create", "update", "status", "reimport", "jobs", "templates","cancel_job"), ["job_id"]=Prop("string","Exact undispatched queued job to cancel"), ["confirm"]=Prop("boolean","Confirm cancellation")')
# Add yaw only to prefab schema line and clarify batch exclusions.
s=load(p); lines=s.splitlines(keepends=True)
for i,l in enumerate(lines):
    if 'Tool("prefab",' in l: lines[i]=l.replace('["rotation"] = Vec, ["scale"] = Vec','["rotation"] = Vec, ["yaw"]=Prop("number","Additional parent-local yaw preserving prefab root correction; mutually exclusive with rotation and world space"), ["scale"] = Vec')
    if 'Tool("batch",' in l: lines[i]=l.replace('Prior successful changes remain.','Rejected batch calls identify their zero-based index, tool and action. Prior successful changes remain.')
    if 'Tool("integrations",' in l: lines[i]=l.replace('lighting_add_many adds','lighting_add accepts exact target_path or target_global_id for the owning object. lighting_add_many adds')
    if 'Tool("project",' in l: lines[i]=l.replace('"operation_status"),','"operation_status","tool_call"),').replace('Extension arguments only','Exact arguments for extension_call or limited tool_call').replace('Confirm trusted extension invocation','Confirm trusted extension or catalog fallback invocation').replace('operation_status checks','tool_call invokes packages/api through normal guards with matching known_catalog_sha256 and confirm=true when client discovery is stale. operation_status checks')
add(p,''.join(lines))
rep(p,'case "project": return action=="schema"?','case "packages": return DeveloperPackages.Run(action,a);\n                case "api": return DeveloperApi.Run(action,a);\n                case "project": return action=="tool_call"?DeveloperApi.Fallback(a):action=="schema"?')
rep(p,'            Tool("environment",','''            Tool("packages","Inspect installed UPM and VPM-managed package identities. Review exact official Unity registry package versions, then confirmed install/update/remove with local package permission. Dependencies must already be installed at the requested exact version; protected VPM/SDK packages and arbitrary URLs are refused. Async job status survives domain reload; interrupted requests are never replayed. Not allowed in batch.",new JObject{["action"]=Action("list","search","plan_remove","install","update","remove","status","acknowledge"),["package"]=Prop("string","Exact package name"),["version"]=Prop("string","Exact stable version"),["job_id"]=Prop("string","Reviewed plan or interrupted job ID"),["confirm"]=Prop("boolean","Confirm exact reviewed operation"),["limit"]=Prop("integer","Page size"),["offset"]=Prop("integer","Page offset")},"action"),
            Tool("api","Read-only reflection of loaded public API types and member signatures; does not instantiate or invoke. Search by name or inspect exact full type name; ambiguous types require assembly name.",new JObject{["action"]=Action("search","inspect_type"),["query"]=Prop("string","Type name substring"),["type"]=Prop("string","Exact full name"),["assembly"]=Prop("string","Exact assembly simple name"),["limit"]=Prop("integer","Page size"),["offset"]=Prop("integer","Page offset")},"action"),
            Tool("environment",''')
# Job scheduling is independent of editor RPC; prevent normal writes while UPM mutation runs.
rep(p,'if (OptionalLightingOps.BlocksWrites())','if (DeveloperPackages.BlocksWrites) throw new InvalidOperationException("Package change active or outcome unknown; inspect packages.status and review before edits.");\n            if (OptionalLightingOps.BlocksWrites())')
# Prevent package work while pending compile/bake; main-thread pump on update.
p=ed/'BridgeServer.cs'
rep(p,'            TickServer();\n            PumpDeferred();','            TickServer();\n            DeveloperPackages.Tick();\n            PumpDeferred();')
p=ed/'ToolCatalog.cs'
rep(p,'||name=="mesh")t["annotations"]','||name=="mesh"||name=="api")t["annotations"]')
# Use exact approved manifest, no package source URLs or credentials in results.
p=ed/'DeveloperApi.cs'
add(p,'''using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    internal static class DeveloperApi
    {
        static Type[] Types(Assembly asm)
        {
            try{return asm.GetTypes();}catch(ReflectionTypeLoadException e){return e.Types.Where(t=>t!=null).ToArray();}catch{return Array.Empty<Type>();}
        }
        internal static JObject Run(string action,JObject a)
        {
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,40,100);
            var assemblies=AppDomain.CurrentDomain.GetAssemblies().Where(x=>a["assembly"]==null||x.GetName().Name==a.Value<string>("assembly")).ToArray();
            if(action=="search")
            {
                string q=ToolCatalog.Required(a,"query");if(q.Length<2||q.Length>160)throw new ArgumentException("Query requires 2–160 characters");
                var matches=assemblies.SelectMany(Types).Where(t=>t.IsVisible&&t.FullName!=null&&t.FullName.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(t=>t.FullName).ThenBy(t=>t.Assembly.GetName().Name).ToArray();
                return new JObject{["total"]=matches.Length,["offset"]=offset,["types"]=new JArray(matches.Skip(offset).Take(limit).Select(t=>new JObject{["type"]=t.FullName,["assembly"]=t.Assembly.GetName().Name}))};
            }
            string name=ToolCatalog.Required(a,"type");var types=assemblies.Select(x=>x.GetType(name,false,false)).Where(t=>t!=null&&t.IsVisible).ToArray();
            if(types.Length!=1)throw new ArgumentException("Require one exact visible type; inspect search results and specify assembly if ambiguous");
            var type=types[0];var members=type.GetMembers(BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static).Where(m=>m is MethodInfo||m is ConstructorInfo||m is PropertyInfo||m is FieldInfo||m is EventInfo).OrderBy(m=>m.Name).ThenBy(m=>m.ToString()).ToArray();
            return new JObject{["type"]=type.FullName,["assembly"]=type.Assembly.GetName().Name,["base_type"]=type.BaseType?.FullName,["total"]=members.Length,["offset"]=offset,["members"]=new JArray(members.Skip(offset).Take(limit).Select(m=>new JObject{["name"]=m.Name,["kind"]=m.MemberType.ToString(),["signature"]=m.ToString(),["declaring_type"]=m.DeclaringType?.FullName})),["note"]="Public CLR signatures only; not proof an API is exposed to Udon or supported at runtime."};
        }
        internal static JObject Fallback(JObject a)
        {
            string name=ToolCatalog.Required(a,"tool");
            if(name!="packages"&&name!="api")throw new ArgumentException("Fallback is limited to packages and api");
            if(a.Value<bool?>("confirm")!=true||!(a["arguments"] is JObject args))throw new ArgumentException("confirm=true and arguments required");
            var current=UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(ToolCatalog.Describe().ToString(Newtonsoft.Json.Formatting.None)));
            if(a.Value<string>("known_catalog_sha256")!=current)throw new InvalidOperationException("Catalog changed; inspect project.schema before calling");
            return ToolCatalog.Dispatch(name,args);
        }
    }
}
''')
# resolve actual dispatcher method name from source
import re
catalog=load(ed/'ToolCatalog.cs')
m=re.search(r'internal static JObject (\w+)\(string name,\s*JObject a\)',catalog)
assert m,(catalog[catalog.index('if (!IsBuiltIn(name))')-220:catalog.index('if (!IsBuiltIn(name))')])
rep(p,'ToolCatalog.Dispatch(name,args)','ToolCatalog.'+m.group(1)+'(name,args)')
# Package implementation below
