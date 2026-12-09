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
        static ScriptImports()
        {
            var jobs=Load();bool changed=false;
            foreach(var property in jobs.Properties())
            {
                var job=(JObject)property.Value;
                if(job.Value<string>("state")=="queued"&&job.Value<string>("domain")!=Domain)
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
        internal static JObject List()=>new JObject{["jobs"]=new JArray(Load().Properties().Select(p=>Status(p.Name)))};
        internal static JObject Enqueue(string path, bool explicitRetry = false, bool newSource = false)
        {
            var full = UdonTools.Resolve(path, true);
            if (!File.Exists(full) || new FileInfo(full).Length > 524288) throw new ArgumentException("Missing or oversized script");
            var jobs = Load();
            // Keep queued entries; prune only completed historical records.
            if (jobs[path] == null && jobs.Count >= 100)
            {
                var old = jobs.Properties().Where(p => p.Value.Value<string>("state") != "queued" && p.Value.Value<string>("state") != "importing" && p.Value.Value<string>("state") != "awaiting_asset").OrderBy(p => p.Value.Value<string>("requested_utc")).FirstOrDefault();
                if (old == null) throw new InvalidOperationException("Script import queue full; inspect pending scripts before retrying");
                old.Remove();
            }
            string hash=UdonTools.Hash(File.ReadAllBytes(full));
            if (jobs[path] is JObject prior && prior.Value<string>("sha256")==hash)
            {
                string state=prior.Value<string>("state");
                bool otherDomain=prior.Value<string>("domain")!=Domain;
                newSource=newSource||prior.Value<bool?>("new_source")==true;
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
            jobs[path] = new JObject { ["job_id"] = Guid.NewGuid().ToString("N"), ["state"] = "queued", ["requested_utc"] = Stamp(), ["domain"] = Domain, ["original_domain"]=Domain, ["new_source"]=newSource, ["sha256"] = hash };
            Save(jobs); pending = true; EditorWake.RequestDeferred();
            return Status(path);
        }
        internal static bool Expired(string timestamp, DateTime now, double seconds) => !DateTime.TryParse(timestamp,out var since) || (now-since.ToUniversalTime()).TotalSeconds>=seconds;
        internal static bool HasPending => Load().Properties().Any(p=>new[]{"queued","importing","awaiting_asset","compile_requested"}.Contains(p.Value.Value<string>("state")) && new[]{"import_queued","importing","awaiting_asset_import","awaiting_domain_reload"}.Contains(Status(p.Name).Value<string>("status")));
        internal static bool NeedsPump => pending || Load().Properties().Any(p=>new[]{"queued","awaiting_asset"}.Contains(p.Value.Value<string>("state")));
        internal static JObject Diagnostics()=>new JObject{["queued"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="queued"),["awaiting_asset"]=Load().Properties().Count(p=>p.Value.Value<string>("state")=="awaiting_asset"),["pump_pending"]=NeedsPump,["domain"]=Domain};
        internal static JObject Cancel(JObject a)
        {
            ToolCatalog.Write();if(!BridgeServer.AllowSourceWrites||a.Value<bool?>("confirm")!=true)throw new InvalidOperationException("Source permission and confirm=true required");
            string path=ToolCatalog.Required(a,"path");UdonTools.Resolve(path,true);
            var jobs=Load();var job=jobs[path] as JObject;
            if(job==null||job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id")||job.Value<string>("state")!="queued")throw new InvalidOperationException("Only the exact undispatched queued job can be canceled; inspect jobs first");
            job["state"]="canceled";job["finished_utc"]=Stamp();Save(jobs);return Status(path);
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
            if (!NeedsPump || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || DeveloperPackages.BlocksWrites || OptionalLightingOps.BlocksWrites()) return;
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
                    else if (!DateTime.TryParse(waitingJob.Value<string>("asset_wait_utc"), out var since) || (DateTime.UtcNow - since.ToUniversalTime()).TotalSeconds >= 15) throw new InvalidOperationException("Targeted import did not produce a MonoScript after waiting; inspect Unity import restrictions and script folder.");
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
            if (DateTime.TryParse(job.Value<string>("requested_utc"), out var queuedAt) && (DateTime.UtcNow - queuedAt.ToUniversalTime()).TotalSeconds < 1) return;
            job["state"] = "importing"; job["domain"]=Domain; job["dispatch_utc"] = Stamp(); Save(jobs);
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
            string full = UdonTools.Resolve(path, false); bool exists = File.Exists(full);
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
            bool observedAfterRequest = DateTime.TryParse(job?.Value<string>("dispatch_utc"),out var dispatch) && DateTime.TryParse(compilation.Value<string>("observed_utc"),out var observed) && observed.ToUniversalTime()>=dispatch.ToUniversalTime() && compilation.Value<string>("state")=="finished";
            bool compilerErrors=(compilation.Value<int?>("error_count") ?? 0) > 0 || (compilation["diagnostics"] as JArray??new JArray()).Any(d=>d.Value<string>("type")=="Error");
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
            string status = !exists ? "file_missing" : reconciledNew ? "compiled_type_available" : state == "canceled" ? "import_canceled" : state == "queued" ? (Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,120)?"import_queue_timeout":"import_queued") : state == "awaiting_asset" ? "awaiting_asset_import" : state == "failed" ? "import_failed" : state == "importing" ? (reload ? "import_interrupted" : "importing") : job != null && !same ? "source_changed" : busy ? "editor_busy" : state=="compile_requested" && same && observedAfterRequest && compilerErrors ? "compilation_errors" : compileTimedOut ? "compile_timeout" : script == null ? "not_imported" : type == null ? "class_unavailable" : !concrete ? "not_concrete_udonsharp" : state=="compile_requested" && same && !reload ? (observedAfterRequest && compilerErrors ? "compilation_errors" : "awaiting_domain_reload") : "compiled_type_available";
            return new JObject { ["path"] = path, ["status"] = status, ["file_exists"] = exists, ["sha256"] = hash, ["asset_guid"] = AssetDatabase.AssetPathToGUID(path), ["monoscript_present"] = script != null, ["class_name"] = type?.FullName, ["concrete_udonsharp"] = concrete, ["job"] = job == null ? JValue.CreateNull() : (JToken)job.DeepClone(), ["job_hash_matches"] = same, ["domain_reload_since_request"] = reload, ["editor_busy"] = busy, ["compilation"] = compilation, ["compilation_finished_after_dispatch"] = observedAfterRequest, ["new_source_compile_reconciled"]=reconciledNew, ["note"] = "Compiled type availability does not prove the latest source revision or Udon program compiled. If queued for over 30 seconds or interrupted by reload, explicit reimport can re-arm the same source without editing it. If no reload is observed after 60 seconds, compile_timeout is not proof of successful compilation. Inspect compiler diagnostics and reimport explicitly." };
        }
    }
}
