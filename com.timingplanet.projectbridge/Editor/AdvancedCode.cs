using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    // Trusted editor code, not a sandbox. Never auto-run a compiled job or resume an interrupted invocation.
    [InitializeOnLoad]
    internal static class AdvancedCode
    {
        internal static bool IsLegacyEngineReference(string path) =>
            string.Equals(Path.GetFileName(path), "UnityEngine.dll", StringComparison.OrdinalIgnoreCase);
        private const string Key = "TimingPlanet.ProjectBridge.AdvancedCode.v1";
        private const int MaxJobs = 12;
        private const int MaxSourceBytes = 65536;
        private const int MaxDllBytes = 4194304;
        private static readonly string Domain = Guid.NewGuid().ToString("N");
        private static readonly ConcurrentQueue<Completion> Completions = new ConcurrentQueue<Completion>();
        private static AssemblyBuilder builder;
        private static JObject jobs;
        private static string AccessKey=>"TimingPlanet.ProjectBridge."+Application.dataPath+".trusted_code";
        internal static bool Enabled { get=>EditorPrefs.GetBool(AccessKey,false); set=>EditorPrefs.SetBool(AccessKey,value); }
        internal static bool Available => Enabled && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites;
        private static string Stamp() => DateTime.UtcNow.ToString("o");
        private static string Clip(string text, int length) => text == null || text.Length <= length ? text : text.Substring(0,length) + " [truncated]";
        static AdvancedCode()
        {
            Load();
            foreach (var job in jobs.Properties().Select(p => (JObject)p.Value))
            {
                string state = job.Value<string>("state");
                if (state == "building" || state == "ready" || state == "running")
                {
                    job["state"] = state == "running" ? "outcome_unknown" : "interrupted";
                    job["error"] = "Editor domain changed; job cannot be resumed or executed. Inspect scene before submitting new code.";
                    job["finished_utc"] = Stamp();
                }
            }
            Save();
            EditorApplication.update += Pump;
        }
        private static void Load()
        {
            try { jobs = JObject.Parse(SessionState.GetString(Key, "{}")); }
            catch { jobs = new JObject(); }
        }
        private static void Save() => SessionState.SetString(Key, jobs.ToString(Newtonsoft.Json.Formatting.None));
        private static void RequireAccess()
        {
            ToolCatalog.Write();
            if (!Available) throw new InvalidOperationException("Enable scene operations, source edits and trusted C# execution in TP-MCP Control Center > Permissions. Execution opt-in persists until manually disabled; parent permissions still apply.");
        }
        private static string Folder(string id)
        {
            if (!Guid.TryParseExact(id,"N",out var guid) || guid.ToString("N") != id) throw new ArgumentException("Invalid job ID");
            string relative = "Library/ProjectBridge/CodeJobs/" + id;
            string current = Path.GetDirectoryName(Application.dataPath);
            foreach (var part in relative.Split('/'))
            {
                current = Path.Combine(current,part);
                if ((Directory.Exists(current) || File.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse point in job storage path");
            }
            return relative;
        }
        private static string SourcePath(string id) => Folder(id) + "/BridgeSnippet.cs";
        private static string DllPath(string id) => Folder(id) + "/BridgeSnippet_" + id + ".dll";
        private static byte[] ReadBounded(string path, int max)
        {
            if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || new FileInfo(path).Length > max)
                throw new IOException("Missing, redirected or oversized job artifact");
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length > max) throw new IOException("Job artifact exceeds limit");
            return bytes;
        }
        private static JObject Find(string id) => jobs[id] as JObject ?? throw new ArgumentException("Unknown job ID; list recent jobs");
        private static JObject View(JObject job) => (JObject)job.DeepClone();
        internal static JObject Summary() => new JObject { ["enabled"] = Available, ["opt_in"] = Enabled, ["building"] = builder != null, ["jobs"] = jobs.Count, ["note"] = "Trusted full-privilege editor C#; not sandboxed; no automatic execution or rollback." };
        internal static JObject Run(string action, JObject a)
        {
            switch (action)
            {
                case "list": return new JObject { ["access"] = Summary(), ["jobs"] = new JArray(jobs.Properties().Select(p => View((JObject)p.Value)).Reverse()) };
                case "status": return View(Find(ToolCatalog.Required(a,"job_id")));
                case "compile": return Compile(a);
                case "execute": return Execute(a);
                case "discard": return Discard(a);
                default: throw new ArgumentException("Unknown editor code action");
            }
        }
        private static JObject Compile(JObject a)
        {
            RequireAccess();
            if (builder != null) throw new InvalidOperationException("Another snippet is compiling; inspect its job first");
            if (a["source"]?.Type != JTokenType.String) throw new ArgumentException("Provide complete C# source");
            string source = a.Value<string>("source");
            byte[] bytes = new UTF8Encoding(false).GetBytes(source);
            if (string.IsNullOrWhiteSpace(source) || bytes.Length > MaxSourceBytes) throw new ArgumentException("Source must be 1-65536 UTF-8 bytes");
            if (jobs.Count >= MaxJobs) throw new InvalidOperationException("Job history full; discard an old job before compiling another");
            string id = Guid.NewGuid().ToString("N");
            string folder = Folder(id);
            Directory.CreateDirectory(folder);
            using (var file = new FileStream(SourcePath(id),FileMode.CreateNew,FileAccess.Write,FileShare.None)) file.Write(bytes,0,bytes.Length);
            var job = new JObject { ["job_id"] = id, ["domain"] = Domain, ["state"] = "building", ["created_utc"] = Stamp(), ["source_sha256"] = UdonTools.Hash(bytes), ["source_path"] = SourcePath(id), ["diagnostics"] = new JArray() };
            jobs[id] = job; Save();
            try
            {
                // Unity compiles outside Assets; no AssetDatabase import or generated editor startup hook.
                builder = new AssemblyBuilder(DllPath(id), new[] { SourcePath(id) });
                builder.flags = AssemblyBuilderFlags.EditorAssembly;
                var defaults = builder.defaultReferences ?? Array.Empty<string>();
                var engineCore = typeof(UnityEngine.GameObject).Assembly.Location;
                var modularEngine = Path.GetFileName(engineCore) == "UnityEngine.CoreModule.dll" && File.Exists(engineCore);
                // A legacy aggregate and the runtime modules can define the same UnityEngine types.
                var exclusions = modularEngine ? defaults.Where(IsLegacyEngineReference).ToArray() : Array.Empty<string>();
                builder.excludeReferences = exclusions;
                var existingReferences = new System.Collections.Generic.HashSet<string>(
                    defaults.Except(exclusions).Where(File.Exists).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
                var engineModules = modularEngine
                    ? Directory.GetFiles(Path.GetDirectoryName(engineCore), "UnityEngine.*Module.dll")
                    : new[] { engineCore };
                builder.additionalReferences = new[] { typeof(UnityEditor.GameObjectUtility).Assembly.Location, typeof(UnityEditor.Editor).Assembly.Location }
                    .Concat(engineModules).Where(path => !string.IsNullOrEmpty(path) && File.Exists(path)
                        && existingReferences.Add(Path.GetFileName(path))).ToArray();
                job["excluded_legacy_references"] = new JArray(exclusions.Select(Path.GetFileName));
                job["additional_editor_references"] = new JArray(builder.additionalReferences.Select(Path.GetFileName));
                job["core_reference_candidates"] = new JArray(defaults.Concat(builder.additionalReferences).Where(path=>!string.IsNullOrEmpty(path)&&Path.GetFileName(path).EndsWith("CoreModule.dll",StringComparison.OrdinalIgnoreCase)).Select(path=>new JObject{["name"]=Path.GetFileName(path),["exists"]=File.Exists(path),["additional"]=builder.additionalReferences.Contains(path)})); Save();
                builder.buildFinished += (path, messages) => Completions.Enqueue(new Completion { Id = id, Messages = messages });
                if (!builder.Build()) throw new InvalidOperationException("Unity declined the assembly build");
            }
            catch (Exception e) { builder = null; Fail(job,"compile_failed",e.GetBaseException().Message); }
            return View(job);
        }
        private sealed class Completion { internal string Id; internal CompilerMessage[] Messages; }
        private static void Pump()
        {
            while (Completions.TryDequeue(out var result))
            {
                if (!(jobs[result.Id] is JObject job) || job.Value<string>("state") != "building") continue;
                builder = null;
                try
                {
                    var messages = result.Messages ?? Array.Empty<CompilerMessage>();
                    job["diagnostics"] = new JArray(messages.Take(40).Select(m => new JObject { ["type"] = m.type.ToString(), ["message"] = Clip(m.message,1000), ["file"] = Clip(m.file,500), ["line"] = m.line, ["column"] = m.column }));
                    job["diagnostic_count"] = messages.Length;
                    if (messages.Any(m => m.type == CompilerMessageType.Error)) { Fail(job,"compile_failed","Snippet compilation reported errors"); continue; }
                    if (UdonTools.Hash(ReadBounded(SourcePath(result.Id),MaxSourceBytes)) != job.Value<string>("source_sha256")) throw new IOException("Source changed while compiling");
                    job["dll_sha256"] = UdonTools.Hash(ReadBounded(DllPath(result.Id),MaxDllBytes));
                    job["state"] = "ready"; job["compiled_utc"] = Stamp(); Save();
                }
                catch (Exception e) { Fail(job,"compile_failed",e.GetBaseException().Message); }
            }
        }
        private static void Fail(JObject job,string state,string error)
        {
            job["state"] = state; job["error"] = Clip(error,2000); job["finished_utc"] = Stamp(); Save();
        }
        private static JObject Execute(JObject a)
        {
            RequireAccess();
            if (builder != null) throw new InvalidOperationException("Wait for current snippet compilation");
            string id = ToolCatalog.Required(a,"job_id"); var job = Find(id);
            if (job.Value<string>("state") != "ready" || job.Value<string>("domain") != Domain) throw new InvalidOperationException("Job is not ready in this domain; never retry a completed or interrupted invocation");
            if (a["confirm"]?.Type != JTokenType.Boolean || !a.Value<bool>("confirm")) throw new ArgumentException("Explicit confirm=true is required to execute a compiled job");
            if (ToolCatalog.Required(a,"expected_sha256") != job.Value<string>("source_sha256")) throw new ArgumentException("Source SHA256 mismatch");
            var dll = ReadBounded(DllPath(id),MaxDllBytes);
            if (UdonTools.Hash(dll) != job.Value<string>("dll_sha256") || UdonTools.Hash(ReadBounded(SourcePath(id),MaxSourceBytes)) != job.Value<string>("source_sha256"))
                throw new IOException("Job artifacts changed; discard and submit a new job");
            // Persist BEFORE loading an assembly or invoking code. A timeout is not proof of failure.
            job["state"] = "running"; job["started_utc"] = Stamp(); Save();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var assembly = System.Reflection.Assembly.Load(dll);
                var type = assembly.GetType("BridgeSnippet",true,false);
                var method = type.GetMethod("Run",BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly,null,Type.EmptyTypes,null);
                if (method == null || method.ReturnType != typeof(string) || method.ContainsGenericParameters) throw new InvalidOperationException("Expected public static string BridgeSnippet.Run() with no parameters");
                string output = (string)method.Invoke(null,null);
                job["state"] = "succeeded"; job["result"] = Clip(output,8192); job["finished_utc"] = Stamp();
            }
            catch (Exception e) { Fail(job,"execution_failed",e.GetBaseException().Message + " — partial side effects may remain; inspect before retrying"); }
            finally { job["elapsed_ms"] = watch.ElapsedMilliseconds; Save(); }
            return View(job);
        }
        private static JObject Discard(JObject a)
        {
            RequireAccess();
            string id = ToolCatalog.Required(a,"job_id"); var job = Find(id);
            string state = job.Value<string>("state");
            if (state == "building" || state == "running") throw new InvalidOperationException("Cannot discard an active job");
            // Forget history only. Do not recursively delete user-controlled directories.
            jobs.Remove(id); Save();
            return new JObject { ["job_id"] = id, ["discarded"] = true, ["note"] = "Artifacts remain in Library/ProjectBridge/CodeJobs until manually cleaned with Unity closed. Loaded assemblies remain until reload." };
        }
    }
}
