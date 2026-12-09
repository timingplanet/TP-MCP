import pathlib,hashlib,json,subprocess,re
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
rep(ed/'DeveloperApi.cs','return ToolCatalog.Dispatch(name,args);','return (JObject)ToolCatalog.Call(name,args);')
# Native UPM: a conservative first implementation. No arbitrary URLs or VPM mutations.
add(ed/'DeveloperPackages.cs','''using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using UnityEngine.SceneManagement;
using PackageInfo=UnityEditor.PackageManager.PackageInfo;

namespace TimingPlanet.ProjectBridge
{
    internal static class DeveloperPackages
    {
        const string Key="TimingPlanet.ProjectBridge.PackageJob.v1";
        static JObject job;
        static SearchRequest search;
        static AddRequest add;
        static RemoveRequest remove;
        static string Stamp()=>DateTime.UtcNow.ToString("o");
        static string ProjectRoot=>Path.GetDirectoryName(Application.dataPath);
        static string Manifest=>Path.Combine(ProjectRoot,"Packages","manifest.json");
        static string Vpm=>Path.Combine(ProjectRoot,"Packages","vpm-manifest.json");
        static JObject Read(string path)=>File.Exists(path)?JObject.Parse(File.ReadAllText(path)):new JObject();
        static PackageInfo[] Installed()=>PackageInfo.GetAllRegisteredPackages();
        static string Hash(string path)=>File.Exists(path)?UdonTools.Hash(File.ReadAllBytes(path)):"missing";
        static string Snapshot()=>UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(Hash(Manifest)+":"+Hash(Vpm)+":"+Hash(Path.Combine(ProjectRoot,"Packages","packages-lock.json"))+":"+string.Join(";",Installed().OrderBy(p=>p.name).Select(p=>p.name+"@"+p.version))));
        static JObject Job
        {
            get
            {
                if(job!=null)return job;
                try{job=JObject.Parse(SessionState.GetString(Key,"{}"));}catch{job=new JObject();}
                string state=job.Value<string>("state");
                if(state=="searching"||state=="planned"||state=="queued"){job["state"]="canceled_before_dispatch";job["note"]="Domain changed; plan not reusable.";Save();}
                else if(state=="dispatched"){job["state"]="interrupted_unknown";job["note"]="Domain changed during package operation. Compare actual installed package state; never replay.";Save();}
                return job;
            }
        }
        static void Save()=>SessionState.SetString(Key,job.ToString(Newtonsoft.Json.Formatting.None));
        static bool IsActive=>new[]{"queued","dispatched"}.Contains(Job.Value<string>("state"));
        internal static bool BlocksWrites=>IsActive||Job.Value<string>("state")=="interrupted_unknown";
        static bool Protected(string name)
        {
            if(!name.StartsWith("com.unity.",StringComparison.Ordinal)||name=="com.unity.nuget.newtonsoft-json"||name.StartsWith("com.unity.modules.",StringComparison.Ordinal))return true;
            var vpm=Read(Vpm);return new[]{"dependencies","locked"}.Any(k=>vpm[k] is JObject o&&o.Property(name)!=null);
        }
        static string PackageName(JObject a)
        {
            var name=ToolCatalog.Required(a,"package");if(!Regex.IsMatch(name,@"^[a-z0-9][a-z0-9._-]{2,127}$"))throw new ArgumentException("Exact registry package name required");return name;
        }
        static string Version(JObject a)
        {
            var v=ToolCatalog.Required(a,"version");if(!Regex.IsMatch(v,@"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}$"))throw new ArgumentException("Exact stable version required");return v;
        }
        static bool Official(PackageInfo p)
        {
            // Only the Unity registry, not a custom/scoped registry masquerading as com.unity.
            var registry=p.GetType().GetProperty("registry")?.GetValue(p,null);
            string url=registry?.GetType().GetProperty("url")?.GetValue(registry,null) as string;
            return p.source==PackageSource.Registry&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Host=="packages.unity.com"&&uri.IsDefaultPort&&string.IsNullOrEmpty(uri.UserInfo);
        }
        static JObject Row(PackageInfo p)=>new JObject{["name"]=p.name,["version"]=p.version,["source"]=p.source.ToString(),["official_registry"]=Official(p),["protected"]=Protected(p.name),["dependencies"]=new JArray(p.dependencies.Select(d=>new JObject{["name"]=d.name,["version"]=d.version}))};
        static void Permit(bool clean)
        {
            if(!BridgeServer.AllowPackageChanges||!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable package changes, scene writes and source edits locally");
            if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending||OptionalLightingOps.BlocksWrites()||ScriptImports.HasPending)throw new InvalidOperationException("Wait for idle Edit Mode, imports and bakes");
            if(clean&&Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(s=>s.isDirty||string.IsNullOrEmpty(s.path)))throw new InvalidOperationException("Save all open scenes before package changes");
        }
        static void AvailableForPlan()
        {
            Permit(false);
            if(IsActive||Job.Value<string>("state")=="searching"||Job.Value<string>("state")=="interrupted_unknown")throw new InvalidOperationException("Inspect existing package job first");
        }
        static void Finish(string state,string note){Job["state"]=state;Job["note"]=note;Job["finished_utc"]=Stamp();Save();}
        static JObject View()
        {
            var result=(JObject)Job.DeepClone();
            string name=Job.Value<string>("package");
            if(name!=null){var found=Installed().FirstOrDefault(p=>p.name==name);result["observed_installed_version"]=found?.version;result["observed_manifest_version"]=(Read(Manifest)["dependencies"] as JObject)?[name]?.ToString();}
            result["permission_enabled"]=BridgeServer.AllowPackageChanges;
            return result;
        }
        static void ValidateDependencies(PackageInfo p)
        {
            var installed=Installed();
            foreach(var d in p.dependencies)
            {
                var actual=installed.FirstOrDefault(x=>x.name==d.name);
                if(actual==null||actual.version!=d.version)throw new InvalidOperationException("Dependency "+d.name+" requires exact "+d.version+"; currently "+(actual?.version??"not installed")+". Review manually in UPM/VCC.");
            }
            foreach(var other in installed.Where(x=>x.name!=p.name))
                if(other.dependencies.Any(d=>d.name==p.name&&d.version!=p.version))throw new InvalidOperationException("Existing dependency constraint from "+other.name+" differs from requested version");
        }
        static void ValidateRemove(string name)
        {
            if(Protected(name))throw new InvalidOperationException("Protected package; use VCC or Package Manager manually");
            var installed=Installed();var target=installed.FirstOrDefault(p=>p.name==name);
            if(target==null||!Official(target)||(Read(Manifest)["dependencies"] as JObject)?.Property(name)==null)throw new InvalidOperationException("Only a direct official Unity registry package can be removed");
            if(installed.Any(p=>p.name!=name&&p.dependencies.Any(d=>d.name==name)))throw new InvalidOperationException("Other installed packages depend on this package");
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="list")
            {
                var rows=Installed().OrderBy(p=>p.name).ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);
                var vpm=Read(Vpm);return new JObject{["total"]=rows.Length,["offset"]=offset,["packages"]=new JArray(rows.Skip(offset).Take(ToolCatalog.Limit(a,50,100)).Select(Row)),["vpm_managed"]=new JArray(((vpm["locked"] as JObject)??new JObject()).Properties().Select(p=>new JObject{["name"]=p.Name,["version"]=p.Value["version"]?.ToString()})),["unity"]=Application.unityVersion,["note"]="VPM and SDK packages are inventory-only; use VCC for changes."};
            }
            if(action=="status")return View();
            if(action=="acknowledge")
            {
                Permit(true);
                if(Job.Value<string>("state")!="interrupted_unknown"||Job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id")||a.Value<bool?>("confirm")!=true)throw new ArgumentException("Inspect the exact interrupted job and acknowledge with confirm=true");
                Finish("reviewed_unknown","Operator acknowledged observed package state; no success inferred.");return View();
            }
            if(action=="search"||action=="plan_remove")
            {
                AvailableForPlan();string name=PackageName(a);if(Protected(name))throw new InvalidOperationException("Only unprotected official Unity packages supported for changes");
                string version=action=="search"?Version(a):Installed().FirstOrDefault(p=>p.name==name)?.version;
                if(action=="plan_remove")ValidateRemove(name);
                job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["package"]=name,["version"]=version,["state"]=action=="search"?"searching":"planned",["operation"]=action=="search"?"add":"remove",["snapshot"]=Snapshot(),["requested_utc"]=Stamp(),["domain"]=BridgeServer.Domain};
                Save();
                if(action=="search"){try{search=Client.Search(name+"@"+version);}catch(Exception e){Finish("failed",e.GetBaseException().Message);}}
                return View();
            }
            if(action!="install"&&action!="update"&&action!="remove")throw new ArgumentException("Unknown packages action");
            Permit(true);
            if(Job.Value<string>("state")!="planned"||Job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id")||a.Value<bool?>("confirm")!=true||Job.Value<string>("snapshot")!=Snapshot())throw new InvalidOperationException("Require fresh exact plan, unchanged package graph and confirm=true");
            string planned=Job.Value<string>("operation");
            if((action=="remove")!=(planned=="remove"))throw new ArgumentException("Operation does not match plan");
            string pkg=Job.Value<string>("package");if(Protected(pkg))throw new InvalidOperationException("Protected package");
            var existing=Installed().FirstOrDefault(p=>p.name==pkg);
            if(action=="install"&&existing!=null)throw new ArgumentException("Already installed; use update");
            if(action=="update"&&(existing==null||!Official(existing)||(Read(Manifest)["dependencies"] as JObject)?.Property(pkg)==null))throw new ArgumentException("Update requires existing direct registry package");
            if(action=="remove")ValidateRemove(pkg);
            Job["state"]="queued";Job["requested_action"]=action;Job["accepted_utc"]=Stamp();Save();EditorWake.RequestDeferred();return View();
        }
        internal static void Tick()
        {
            try
            {
                string state=Job.Value<string>("state");
                if(state=="searching"&&search!=null&&search.IsCompleted)
                {
                    var request=search;search=null;
                    if(request.Status!=StatusCode.Success){Finish("failed",request.Error?.message??"Registry search failed");return;}
                    var matches=request.Result.Where(p=>p.name==Job.Value<string>("package")&&p.version==Job.Value<string>("version")).ToArray();
                    if(matches.Length!=1||!Official(matches[0]))throw new InvalidOperationException("Exact official Unity registry version not verified");
                    var match=matches[0];
                    // Unity's compatible version inventory is authoritative for declared Unity compatibility.
                    if(match.versions==null||match.versions.compatible==null||!match.versions.compatible.Contains(match.version))throw new InvalidOperationException("Requested version not listed as compatible with installed Unity");
                    ValidateDependencies(match);
                    if(Job.Value<string>("snapshot")!=Snapshot())throw new InvalidOperationException("Package graph changed during preview");
                    Job["metadata"]=Row(match);Job["compatibility"]="Unity registry compatible version; exact existing dependency versions checked. No independent SDK certification.";Job["state"]="planned";Save();
                }
                else if(state=="queued")
                {
                    if(ScriptImports.Expired(Job.Value<string>("accepted_utc"),DateTime.UtcNow,60)){Finish("canceled_before_dispatch","Package plan expired before dispatch");return;}
                    if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                    Permit(true);if(Job.Value<string>("snapshot")!=Snapshot())throw new InvalidOperationException("Package graph changed before dispatch");
                    if(!DateTime.TryParse(Job.Value<string>("accepted_utc"),out var accepted)||(DateTime.UtcNow-accepted.ToUniversalTime()).TotalSeconds<1)return;
                    var name=Job.Value<string>("package");if(Protected(name))throw new InvalidOperationException("Protected package");
                    if(Job.Value<string>("operation")=="remove")ValidateRemove(name);
                    Job["state"]="dispatched";Job["dispatch_utc"]=Stamp();Save();
                    if(Job.Value<string>("operation")=="remove")remove=Client.Remove(name);else add=Client.Add(name+"@"+Job.Value<string>("version"));
                }
                else if(state=="dispatched")
                {
                    Request r=add!=null?(Request)add:remove;
                    if(r!=null&&r.IsCompleted)
                    {
                        var ok=r.Status==StatusCode.Success;string error=r.Error?.message;add=null;remove=null;
                        Finish(ok?"completed_request":"failed",ok?"UPM reported success; verify registered version and Unity compilation after reload.":error??"UPM request failed");
                    }
                    else if(ScriptImports.Expired(Job.Value<string>("dispatch_utc"),DateTime.UtcNow,300)){Finish("interrupted_unknown","UPM result not observed within 300 seconds; inspect locally, never replay.");}
                }
            }
            catch(Exception e){Finish(Job.Value<string>("state")=="dispatched"?"interrupted_unknown":"failed",e.GetBaseException().Message);}
        }
    }
}
''')
# Unity 2022.3 VersionsInfo.compatible is exposed in some editor versions; use public reflection fail closed if absent.
rep(ed/'DeveloperPackages.cs','if(match.versions==null||match.versions.compatible==null||!match.versions.compatible.Contains(match.version))','var compatible=match.versions?.GetType().GetProperty("compatible")?.GetValue(match.versions,null) as string[];\n                    if(compatible==null||!compatible.Contains(match.version))')
# Ensure state cannot report no pending if a request is still running after timeout; acknowledgement requires actual request terminal.
rep(ed/'DeveloperPackages.cs','Permit(true);\n                if(Job.Value<string>("state")!="interrupted_unknown"','Permit(true);\n                if((add!=null&&!add.IsCompleted)||(remove!=null&&!remove.IsCompleted))throw new InvalidOperationException("UPM request still active; wait for completion");\n                if(!EditorUtility.DisplayDialog("Review interrupted package change","Inspect Unity Package Manager, installed versions and Console first. Acknowledge unknown outcome? No request will be replayed.","Reviewed","Cancel"))throw new InvalidOperationException("Review canceled");\n                add=null;remove=null;\n                if(Job.Value<string>("state")!="interrupted_unknown"')
# Ensure deferred work is reawakened while queued, otherwise an unfocused editor could stall.
rep(ed/'DeveloperPackages.cs','string state=Job.Value<string>("state");\n                if(state=="searching"','string state=Job.Value<string>("state");\n                if(state=="queued"||state=="searching"||state=="dispatched")EditorWake.RequestDeferred();\n                if(state=="searching"&&ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,120)&&search!=null&&!search.IsCompleted){return;}\n                if(state=="searching"')
# Bridge wake callbacks run package pump too; main-thread reentrancy guard inside Tick.
rep(ed/'DeveloperPackages.cs','internal static void Tick()\n        {\n            try','static bool ticking;\n        internal static void Tick()\n        {\n            if(ticking)return;ticking=true;\n            try')
rep(ed/'DeveloperPackages.cs','catch(Exception e){Finish(Job.Value<string>("state")=="dispatched"?"interrupted_unknown":"failed",e.GetBaseException().Message);}','catch(Exception e){Finish(Job.Value<string>("state")=="dispatched"?"interrupted_unknown":"failed",e.GetBaseException().Message);}\n            finally{ticking=false;}')
rep(ed/'BridgeServer.cs','EditorWake.Initialize(() => { PublishHealth(); PumpDeferred(); DrainQueue("wake"); });','EditorWake.Initialize(() => { PublishHealth(); DeveloperPackages.Tick(); PumpDeferred(); DrainQueue("wake"); });')
# Package actions cannot invoke registry while another bridge operation is compiling.
# Preserve staged import job checks and provide bounded schema fallback.
p=ed/'ToolCatalog.cs'
# Avoid using generic UPM package APIs for VPM graph; VPM is explicitly read-only.
for name,guid in [('DeveloperApi.cs','29c6215365b3401b9c4283a2acf814cb'),('DeveloperPackages.cs','ed15171feb55414a83717f7e134f881d')]:
    template=(ed/'ScriptImports.cs.meta').read_text(encoding='utf-8')
    add(ed/(name+'.meta'),'\n'.join(line.rstrip() for line in re.sub(r'guid: [0-9a-f]{32}','guid: '+guid,template).splitlines())+'\n')
# Regression policy checks for exact package names and API surfaces are source assertions below.
# release metadata and public notes
p=pkg/'package.json';rep(p,'"version": "1.0.11"','"version": "1.0.12"')
p=root/'tools/archive-stamps.json';rep(p,'"1.0.11": "2026-12-08T00:50:00Z"','"1.0.11": "2026-12-08T00:50:00Z",\n  "1.0.12": "2026-12-09T00:20:00Z"')
notes="""# TP-MCP 1.0.12 — Developer workflow and reliability

- Script import jobs expose real pending counts, use a shared bridge domain, have bounded undispatched timeouts and explicit cancellation. New-source reconciliation requires matching bytes, a concrete imported class and successful later compilation across a domain change; updates still require their normal import/compile evidence.
- Advanced editor code and installed-extension opt-ins persist per project until explicitly disabled. Parent scene/source permissions continue to gate use. Old compiled code jobs are not replayed.
- Bakery light creation accepts exact scene paths or global IDs. Last bake receipt has a project-scoped fallback; interrupted bakes remain unknown and are not replayed.
- Batch rejection identifies the zero-based offending index and action.
- Native Unity package inventory and conservative official-registry version review/install/update/remove with explicit local permission, exact version, unchanged manifest/graph, compatibility checks and already-resolved exact dependencies. VPM inventory is read-only; use VCC for VPM changes. No arbitrary Git/URL installs or dependency auto-upgrades.
- Public loaded API signature discovery, a limited catalog-fingerprint-checked fallback for stale client discovery, prefab root orientation evidence and additive parent-local yaw, and runtime position/movement assertions.
- Editor busy errors request a fresh main-thread wake; inspect health and script import evidence before retrying.

Validation: source checks, portable tests and packaging CI are separate from actual Unity/SDK interoperability. Full Unity qualification is required. Package compatibility depends on installed Unity registry metadata; missing evidence fails closed. This stateless HTTP bridge cannot push tool-list refresh notifications; reconnect/reopen the client for fresh discovery. Package changes and trusted editor execution can have non-Undoable effects; back up the project first.
"""
add(root/'docs/RELEASE-1.0.12.md',notes)
p=root/'CHANGELOG.md';s=load(p);i=s.find('\n## ');assert i>=0;add(p,s[:i]+'\n## 1.0.12\n\n'+notes.split('\n\n',1)[1].split('\n\nValidation:',1)[0]+'\n'+s[i:])
p=root/'docs/TECHNICAL.md';add(p,load(p)+'\n\n'+notes)
p=root/'tests/validate_source.py'
rep(p,"manifest['version']=='1.0.11'","manifest['version']=='1.0.12'")
rep(p,'len(files)==39','len(files)==41')
rep(p,"expected={'author',","expected={'packages','api','author',")
rep(p,"assert 'if (!value) AdvancedCode.Enabled = false' in server","assert 'EditorPrefs.SetBool(AccessKey,value)' in advanced and 'internal static bool Available => Enabled && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites' in advanced")
rep(p,"assert 'if (!value) BridgeExtensions.Enabled = false;' in server","assert 'EditorPrefs.SetBool(AccessKey,value)' in registry and 'Enabled&&BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites' in registry")
rep(p,"'Trusted C# execution (this domain)'","'Trusted C# execution (persistent)'")
rep(p,"'EditorWake.Initialize(() => { PumpDeferred(); DrainQueue(\"wake\"); })'","'EditorWake.Initialize(() => { PublishHealth(); DeveloperPackages.Tick(); PumpDeferred(); DrainQueue(\"wake\"); })'")
rep(p,"assert server.index('Queue.Enqueue(work);') < server.index('EditorWake.Request();')","assert server.index('Queue.Enqueue(work);') < server.index('EditorWake.Request();',server.index('Queue.Enqueue(work);'))")
# Existing source guards preserve prior semantics except updated permission and wake contracts.
add(p,load(p)+'''
# 1.0.12 source contracts; real Unity integration tests remain required.
for file, needles in {
    'ScriptImports.cs':['new_source_compile_reconciled','import_queue_timeout','Cancel(JObject a)','original_domain','BridgeServer.Domain'],
    'OptionalLightingOps.cs':['DurableKey','expected_job_id_required'],
    'WorkflowOps.cs':['Batch call index','No calls executed.'],
    'DeveloperPackages.cs':['Client.Search','Client.Add','Client.Remove','AllowPackageChanges','Protected','Snapshot()','ValidateDependencies','interrupted_unknown'],
    'DeveloperApi.cs':['GetMembers(BindingFlags.Public','IsVisible','known_catalog_sha256'],
    'RuntimeOps.cs':['min_distance','baseline','local_position'],
    'EditorOps.cs':['source_root_rotation','Quaternion.AngleAxis(yaw.Value,Vector3.up)']
}.items():
    source=(pkg/'Editor'/file).read_text(encoding='utf-8')
    for needle in needles: assert needle in source,(file,needle)
''')
for path,s in changed.items():pathlib.Path(path).write_bytes(s.encode('utf-8'))
manifest=root/'SHA256SUMS';rows={p:h for h,p in [l.split('  ',1) for l in manifest.read_text(encoding='utf-8').splitlines() if l]}
workflow='.github/workflows/implement-1.0.12.yml'
for path in set(changed)|{workflow,'tools/implement_1_0_12.py'}:rows[path]=hashlib.sha256(pathlib.Path(path).read_bytes()).hexdigest()
manifest.write_text(''.join(f'{h}  {p}\n' for p,h in sorted(rows.items())),encoding='utf-8')
assert all(hashlib.sha256(pathlib.Path(p).read_bytes()).hexdigest()==h for p,h in rows.items())
subprocess.run(['python','tests/validate_source.py'],check=True)
subprocess.run(['git','diff','--check'],check=True)
subprocess.run(['git','config','user.name','github-actions[bot]'],check=True)
subprocess.run(['git','config','user.email','41898282+github-actions[bot]@users.noreply.github.com'],check=True)
subprocess.run(['git','add','--',*changed,'SHA256SUMS'],check=True)
subprocess.run(['git','commit','-m','Implement TP-MCP 1.0.12 reliability and developer workflows'],check=True)
with open(__import__('os').environ['GITHUB_OUTPUT'],'a') as out:out.write('sha='+subprocess.check_output(['git','rev-parse','HEAD'],text=True).strip()+'\n')
subprocess.run(['git','push','origin','HEAD:main'],check=True)
