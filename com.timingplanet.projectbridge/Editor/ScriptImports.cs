using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace TimingPlanet.ProjectBridge
{
    [InitializeOnLoad]
    internal static class ScriptImports
    {
        private const string Key = "TimingPlanet.ProjectBridge.ScriptImports.v1";
        private static string Domain => BridgeServer.Domain;
        private static JObject records;
        private static bool pending;
        private static double nextAssetCheck;
        private static double nextSweep;
        private static int pumpAttempts, dispatches;
        private static string lastPumpUtc,lastDispatchUtc,lastBlocker;
        internal static void Sweep(bool force=false)
        {
            // Receipt maintenance does not import assets or dispatch work.
            if(!force&&EditorApplication.timeSinceStartup<nextSweep)return;
            nextSweep=EditorApplication.timeSinceStartup+.5;
            var jobs=Load();bool changed=false;
            foreach(var prop in jobs.Properties())
            {
                if(!(prop.Value is JObject job))continue;
                string state=job.Value<string>("state");
                var retired=DeveloperWorkflowPolicy.RetireImportState(state,job.Value<int?>("queue_schema")??0,
                    !string.IsNullOrEmpty(job.Value<string>("dispatch_utc")),job.Value<string>("domain")==Domain,
                    job.Value<string>("requested_utc"),job.Value<string>("asset_wait_utc"),DateTime.UtcNow);
                if(retired==null)continue;
                job["previous_state"]=state;job["state"]=retired;job["finished_utc"]=Stamp();
                job["note"]="Record retired without replay. Source and program assets unchanged. Inspect status and explicitly reimport if necessary.";changed=true;
            }
            if(changed)Save(jobs);
            pending=jobs.Properties().Any(p=>new[]{"queued","awaiting_asset"}.Contains(p.Value.Value<string>("state")));
        }
        static ScriptImports()
        {
            Sweep(true);
            var jobs=Load();bool changed=false;
            foreach(var property in jobs.Properties())
            {
                var job=(JObject)property.Value;
                if(job.Value<string>("state")=="queued"&&job.Value<int?>("queue_schema")==DeveloperWorkflowPolicy.ImportQueueSchema&&job.Value<string>("domain")!=Domain)
                {
                    job["original_domain"]=job["original_domain"]??job["domain"]?.DeepClone();job["domain"]=Domain;job["rearmed_utc"]=Stamp();changed=true;
                }
            }
            if(changed)Save(jobs);
            pending=jobs.Properties().Any(p=>new[]{"queued","awaiting_asset"}.Contains(p.Value.Value<string>("state")));
            if(pending)EditorWake.RequestDeferred();
        }
        private static JObject Load() { if (records != null) return records; try { return records = JObject.Parse(SessionState.GetString(Key, "{}")); } catch { return records = new JObject(); } }
        private static void Save(JObject jobs) => SessionState.SetString(Key, jobs.ToString(Newtonsoft.Json.Formatting.None));
        private static string Stamp() => DateTime.UtcNow.ToString("o");
        internal static JObject List(){Sweep(true);return new JObject{["jobs"]=new JArray(Load().Properties().Select(p=>SafeStatus(p.Name)))};}
        static JObject SafeStatus(string path){try{return Status(path);}catch(Exception e){return new JObject{["path"]=path,["status"]="inspection_failed",["job"]=Load()[path]?.DeepClone(),["error"]=e.GetBaseException().Message};}}
        internal static JArray LocalRecords(){Sweep(true);return new JArray(Load().Properties().Select(p=>new JObject{["path"]=p.Name,["job"]=p.Value.DeepClone()}));}
        internal static void CancelLocally(string path,string jobId)
        {
            var jobs=Load();var job=jobs[path] as JObject;
            if(job==null||job.Value<string>("job_id")!=jobId||job.Value<string>("state")!="queued"||job["dispatch_utc"]!=null)
                throw new InvalidOperationException("Only an exact undispatched queued job can be canceled");
            job["state"]="canceled";job["finished_utc"]=Stamp();Save(jobs);Sweep(true);
        }
        internal static JObject RetryLocally(string path,string jobId)
        {
            ToolCatalog.Write();if(!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable source writes first");
            var record=Load()[path] as JObject;
            if(record==null||record.Value<string>("job_id")!=jobId)throw new InvalidOperationException("Record changed; refresh queue");
            if(new[]{"queued","importing","awaiting_asset"}.Contains(record.Value<string>("state")))throw new InvalidOperationException("Cancel undispatched work or inspect active import first");
            return Enqueue(path,true);
        }
        static bool ActiveReceipt(JObject job)=>DeveloperWorkflowPolicy.ActiveImportReceipt(job.Value<string>("state"),
            job.Value<string>("domain")==Domain,Expired(job.Value<string>("compile_requested_utc"),DateTime.UtcNow,60));
        internal static void CheckSourceWrite(string path)
        {
            Sweep(true);
            var jobs=Load();
            var prior=jobs[path] as JObject;
            // Reconcile observed terminal errors before applying the active receipt guard.
            if(prior!=null&&prior.Value<string>("state")=="compile_requested")Status(path);
            if(prior!=null && ActiveReceipt(prior))
                throw new InvalidOperationException("Active import or compilation receipt exists; inspect or cancel undispatched work before changing source");
            if(prior==null && jobs.Count>=100 && !jobs.Properties().Any(p=>!ActiveReceipt((JObject)p.Value)))
                throw new InvalidOperationException("Script import queue full; no source written");
        }
        internal static JObject Enqueue(string path, bool explicitRetry = false, bool newSource = false)
        {
            Sweep(true);
            var full = UdonTools.Resolve(path, true);
            if (!File.Exists(full) || new FileInfo(full).Length > 524288) throw new ArgumentException("Missing or oversized script");
            var jobs = Load();
            // Keep queued entries; prune only completed historical records.
            if (jobs[path] == null && jobs.Count >= 100)
            {
                var old = jobs.Properties().Where(p => !ActiveReceipt((JObject)p.Value)).OrderBy(p => p.Value.Value<string>("requested_utc")).FirstOrDefault();
                if (old == null) throw new InvalidOperationException("Script import queue full; inspect pending scripts before retrying");
                old.Remove();
            }
            string hash=UdonTools.Hash(File.ReadAllBytes(full));
            if(jobs[path] is JObject active && ActiveReceipt(active) && active.Value<string>("sha256")!=hash)
                throw new InvalidOperationException("Source changed while an import receipt is active; inspect or cancel queued work before retrying");
            if (jobs[path] is JObject prior && prior.Value<string>("sha256")==hash)
            {
                string state=prior.Value<string>("state");
                bool otherDomain=prior.Value<string>("domain")!=Domain;
                newSource=newSource||(prior.Value<bool?>("new_source")==true&&prior.Value<int?>("queue_schema")==DeveloperWorkflowPolicy.ImportQueueSchema);
                bool stale=Expired(prior.Value<string>("requested_utc"),DateTime.UtcNow,30);
                if (state=="queued" && !(explicitRetry && (otherDomain||stale)))
                {
                    pending=true; EditorWake.RequestDeferred(); return Status(path);
                }
                if (state=="awaiting_asset" && !(explicitRetry && (otherDomain||stale)))
                {
                    pending=true; EditorWake.RequestDeferred(); return Status(path);
                }
                if (state=="importing" && !otherDomain) return Status(path);
                if (state=="compile_requested" && !otherDomain && !Expired(prior.Value<string>("compile_requested_utc"),DateTime.UtcNow,60) && Status(path).Value<string>("status")!="compilation_errors") return Status(path);
            }
            jobs[path] = new JObject { ["job_id"] = Guid.NewGuid().ToString("N"), ["queue_schema"]=DeveloperWorkflowPolicy.ImportQueueSchema, ["state"] = "queued", ["requested_utc"] = Stamp(), ["domain"] = Domain, ["original_domain"]=Domain, ["new_source"]=newSource, ["sha256"] = hash };
            Save(jobs); pending = true; EditorWake.RequestDeferred();
            return Status(path);
        }
        internal static bool Expired(string timestamp, DateTime now, double seconds) => !DeveloperWorkflowPolicy.TryUtcTimestamp(timestamp,out var since) || (now-since.ToUniversalTime()).TotalSeconds>=seconds;
        internal static bool HasPending { get { Sweep();return Load().Properties().Any(p=>new[]{"queued","importing","awaiting_asset","compile_requested"}.Contains(p.Value.Value<string>("state")) && new[]{"import_queued","importing","awaiting_asset_import","awaiting_domain_reload","inspection_failed"}.Contains(SafeStatus(p.Name).Value<string>("status"))); } }
        internal static bool NeedsPump => pending || Load().Properties().Any(p=>new[]{"queued","awaiting_asset"}.Contains(p.Value.Value<string>("state")));
        internal static JObject Diagnostics(){Sweep();return new JObject{["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning,["queued"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="queued"),["awaiting_asset"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="awaiting_asset"),["pump_pending"]=NeedsPump,["domain"]=Domain,["pump_attempts"]=pumpAttempts,["dispatches"]=dispatches,["last_pump_utc"]=lastPumpUtc,["last_dispatch_utc"]=lastDispatchUtc,["last_blocker"]=lastBlocker,["retired"]=Load().Properties().Count(p=>new[]{"upgrade_retired","upgrade_interrupted","queue_expired","import_interrupted"}.Contains(p.Value.Value<string>("state")))};}
        internal static JObject Cancel(JObject a)
        {
            if(!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites||a.Value<bool?>("confirm")!=true)throw new InvalidOperationException("Source permission and confirm=true required");
            string path=ToolCatalog.Required(a,"path");UdonTools.Resolve(path,true);
            CancelLocally(path,ToolCatalog.Required(a,"job_id"));return Status(path);
        }
        internal static void WakeQueued(string path)
        {
            var job=Load()[path] as JObject;
            if(job==null||job.Value<string>("state")!="queued")return;
            // Only a job which has not dispatched can be reawakened. Pump rechecks permissions and hash.
            pending=true;EditorWake.RequestDeferred();
        }
        internal static void Pump()
        {
            Sweep();if(!NeedsPump)return;
            pumpAttempts++;lastPumpUtc=Stamp();
            lastBlocker=EditorApplication.isCompiling?"compiling":EditorApplication.isUpdating?"importing":EditorApplication.isPlayingOrWillChangePlaymode?"play_mode":
                DeveloperPackages.BlocksWrites?"package_operation":OptionalLightingOps.BlocksWrites()?"bakery_operation":Lightmapping.isRunning||EnvironmentOps.NativeBakePending?"native_bake":UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null?"prefab_stage":UdonIntegration.CompileScheduled?"udon_compile":TestRunnerOps.BlocksRemote?"test_runner":null;
            if(lastBlocker!=null)return;
            var jobs = Load();
            var waiting = jobs.Properties().FirstOrDefault(p => p.Value.Value<string>("state") == "awaiting_asset");
            if (waiting != null)
            {
                if (EditorApplication.timeSinceStartup < nextAssetCheck) return;
                nextAssetCheck = EditorApplication.timeSinceStartup + 0.5;
                var waitingJob = (JObject)waiting.Value;
                try
                {
                    if (!BridgeServer.AllowWrites || !BridgeServer.AllowSourceWrites) throw new InvalidOperationException("Source edits disabled before compilation");
                    string full = UdonTools.Resolve(waiting.Name, true);
                    if (!File.Exists(full) || new FileInfo(full).Length > 524288 || UdonTools.Hash(File.ReadAllBytes(full)) != waitingJob.Value<string>("sha256")) throw new InvalidOperationException("Source changed while waiting for import");
                    if (AssetDatabase.LoadAssetAtPath<MonoScript>(waiting.Name) != null) RequestCompile(jobs, waitingJob, waiting.Name);
                    else if (!DeveloperWorkflowPolicy.TryUtcTimestamp(waitingJob.Value<string>("asset_wait_utc"), out var since) || (DateTime.UtcNow - since.ToUniversalTime()).TotalSeconds >= 15) throw new InvalidOperationException("Targeted import did not produce a MonoScript after waiting; inspect Unity import restrictions and script folder.");
                }
                catch (Exception e) { waitingJob["state"] = "failed"; waitingJob["error"] = e.GetBaseException().Message; Save(jobs); }
                return;
            }
            var entry = jobs.Properties().Where(p => p.Value.Value<string>("state") == "queued").OrderBy(p=>p.Value.Value<string>("requested_utc")).FirstOrDefault();
            if (entry == null) { pending = false; return; }
            var job = (JObject)entry.Value; string path = entry.Name;
            try
            {
                if(Status(path).Value<bool>("new_source_compile_reconciled")){job["state"]="compiled_reconciled";job["finished_utc"]=Stamp();Save(jobs);return;}
            }
            catch(Exception e){job["state"]="failed";job["error"]="Could not inspect queued source: "+e.GetBaseException().Message;Save(jobs);return;}
            if(Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120)){job["state"]="failed";job["error"]="Undispatched import expired; inspect status and explicitly reimport the current source.";Save(jobs);return;}
            // Give the source-write RPC response time to leave the editor before importing.
            if (DeveloperWorkflowPolicy.TryUtcTimestamp(job.Value<string>("requested_utc"), out var queuedAt) && (DateTime.UtcNow - queuedAt.ToUniversalTime()).TotalSeconds < 1) return;
            job["state"] = "importing"; job["domain"]=Domain; job["dispatch_utc"] = Stamp(); dispatches++;lastDispatchUtc=Stamp(); Save(jobs);
            try
            {
                if (!BridgeServer.AllowWrites || !BridgeServer.AllowSourceWrites) throw new InvalidOperationException("Source edits disabled before import");
                var full = UdonTools.Resolve(path, true);
                if (!File.Exists(full) || new FileInfo(full).Length > 524288 || UdonTools.Hash(File.ReadAllBytes(full)) != job.Value<string>("sha256")) throw new InvalidOperationException("Source changed after scheduling; inspect and reimport explicitly");
                // Refresh discovers newly created folders, then target the exact script. Do not force synchronous C# compilation.
                BridgeLogs.MarkRequested();
                AssetDatabase.Refresh();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                job["guid_after_import"] = AssetDatabase.AssetPathToGUID(path);
                job["monoscript_after_import"] = AssetDatabase.LoadAssetAtPath<MonoScript>(path) != null;
                if(!job.Value<bool>("monoscript_after_import")) { job["state"]="awaiting_asset"; job["asset_wait_utc"]=Stamp(); Save(jobs); return; }
                RequestCompile(jobs, job, path);
            }
            catch (Exception e) { job["state"] = "failed"; job["error"] = e.GetBaseException().Message; Save(jobs); }
        }
        private static void RequestCompile(JObject jobs, JObject job, string path)
        {
            job["guid_after_import"] = AssetDatabase.AssetPathToGUID(path);
            job["monoscript_after_import"] = true;
            job["state"] = "compile_requested"; job["compile_requested_utc"] = Stamp(); job["domain"] = Domain;
            Save(jobs);
            // If Refresh already initiated a compilation, don't erase its diagnostics or queue another compilation.
            if (!EditorApplication.isCompiling) CompilationPipeline.RequestScriptCompilation();
        }
        internal static JObject Status(string path)
        {
            Sweep();string full = UdonTools.Resolve(path, false); bool exists = File.Exists(full);
            var job = Load()[path] as JObject;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            var type = script == null ? null : script.GetClass();
            var udon = VrchatTools.FindType("UdonSharp.UdonSharpBehaviour");
            bool concrete = type != null && udon != null && type != udon && !type.IsAbstract && udon.IsAssignableFrom(type);
            string hash = exists && new FileInfo(full).Length <= 524288 ? UdonTools.Hash(File.ReadAllBytes(full)) : null;
            string state = job?.Value<string>("state") ?? "not_tracked";
            bool same = job != null && hash != null && hash == job.Value<string>("sha256");
            bool reload = job != null && job.Value<string>("domain") != Domain;
            bool busy = EditorApplication.isCompiling || EditorApplication.isUpdating;
            var compilation=BridgeLogs.Compilation();
            bool observedAfterRequest = DeveloperWorkflowPolicy.TryUtcTimestamp(job?.Value<string>("dispatch_utc"),out var dispatch) && DeveloperWorkflowPolicy.TryUtcTimestamp(compilation.Value<string>("observed_utc"),out var observed) && observed.ToUniversalTime()>=dispatch.ToUniversalTime() && compilation.Value<string>("state")=="finished";
            bool compilerErrors=(compilation.Value<int?>("error_count") ?? 0) > 0 || (compilation["diagnostics"] as JArray??new JArray()).Any(d=>d.Value<string>("type")=="Error");
            if(DeveloperWorkflowPolicy.CompletedFailedImport(state,same,!reload,busy,observedAfterRequest,compilerErrors))
            {
                job["previous_state"]=state;job["state"]=state="compilation_errors_observed";job["finished_utc"]=Stamp();job["compiler_observed_utc"]=compilation.Value<string>("observed_utc");job["compiler_error_count"]=compilation.Value<int?>("error_count")??0;
                job["note"]="Matching source bytes and a finished global compiler error observed after dispatch. A hash-guarded repair or explicit reimport is allowed; no automatic replay.";Save(Load());
            }
            bool compileTimedOut=state=="compile_requested" && same && !reload && !busy && Expired(job.Value<string>("compile_requested_utc"),DateTime.UtcNow,60);
            // Only a newly created source can be reconciled without its own dispatch receipt.
            // The class was absent before creation; require a later successful global compile,
            // a different editor domain, identical source bytes, and a real imported class.
            bool importedTextMatches=false;
            if(same&&script!=null&&job.Value<bool?>("new_source")==true)
            {
                try{importedTextMatches=string.Equals(script.text,File.ReadAllText(full),StringComparison.Ordinal);}catch(IOException){}
            }
            bool reconciledNew=DeveloperWorkflowPolicy.CanReconcileNewSource(state,same,job?.Value<bool?>("new_source")==true,
                job?.Value<string>("original_domain"),Domain,busy,concrete,importedTextMatches,compilerErrors,
                compilation.Value<string>("state"),job?.Value<string>("requested_utc"),compilation.Value<string>("observed_utc"));
            string status = !exists ? "file_missing" : reconciledNew ? "compiled_type_available" : state == "canceled" ? "import_canceled" : state=="upgrade_retired"?"import_upgrade_retired":state=="upgrade_interrupted"||state=="import_interrupted"?"import_interrupted":state=="queue_expired"?"import_queue_timeout":state == "queued" ? (Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120)?"import_queue_timeout":"import_queued") : state == "awaiting_asset" ? "awaiting_asset_import" : state == "failed" ? "import_failed" : state == "importing" ? (reload ? "import_interrupted" : "importing") : job != null && !same ? "source_changed" : busy ? "editor_busy" : state=="compilation_errors_observed"&&same ? "compilation_errors" : state=="compile_requested" && same && observedAfterRequest && compilerErrors ? "compilation_errors" : compileTimedOut ? "compile_timeout" : script == null ? "not_imported" : type == null ? "class_unavailable" : !concrete ? "not_concrete_udonsharp" : state=="compile_requested" && same && !reload ? (observedAfterRequest && compilerErrors ? "compilation_errors" : "awaiting_domain_reload") : "compiled_type_available";
            return new JObject { ["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning, ["path"] = path, ["status"] = status, ["file_exists"] = exists, ["sha256"] = hash, ["asset_guid"] = AssetDatabase.AssetPathToGUID(path), ["monoscript_present"] = script != null, ["class_name"] = type?.FullName, ["concrete_udonsharp"] = concrete, ["job"] = job == null ? JValue.CreateNull() : (JToken)job.DeepClone(), ["job_hash_matches"] = same, ["domain_reload_since_request"] = reload, ["editor_busy"] = busy, ["compilation"] = compilation, ["compilation_finished_after_dispatch"] = observedAfterRequest, ["new_source_compile_reconciled"]=reconciledNew, ["note"] = "Compiled type availability does not prove the latest source revision or Udon program compiled. Retired, expired or interrupted jobs require explicit reimport without editing source. Legacy records are not replayed. If no reload is observed after 60 seconds, compile_timeout is not proof of successful compilation. Inspect compiler diagnostics and reimport explicitly." };
        }
    }
}
