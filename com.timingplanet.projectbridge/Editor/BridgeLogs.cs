using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    [InitializeOnLoad]
    internal static class BridgeLogs
    {
        private static readonly Queue<JObject> Logs = new Queue<JObject>();
        private static readonly string Generation = System.Guid.NewGuid().ToString("N");
        private static long sequence;
        private const string ExplicitKey = "TimingPlanet.ProjectBridge.ExplicitCompile.v1";
        private static JObject explicitJob;
        private const string CompileKey = "TimingPlanet.ProjectBridge.Compilation";
        private static readonly JArray Diagnostics = new JArray();
        private static int errorCount, warningCount;
        private const string EventWarningKey = "TimingPlanet.ProjectBridge.EventWarnings.v1";
        private static bool capturingEventWarning;
        internal static JArray EventSystemWarnings()
        {
            try { return JArray.Parse(SessionState.GetString(EventWarningKey,"[]")); }
            catch { return new JArray(); }
        }
        private static void SaveEventWarnings(JArray history)
        {
            while(history.Count>12) history.RemoveAt(0);
            SessionState.SetString(EventWarningKey,history.ToString(Newtonsoft.Json.Formatting.None));
        }
        private static JObject EventSnapshot()
        {
            try { return new JObject { ["utc"]=System.DateTime.UtcNow.ToString("o"), ["playing"]=EditorApplication.isPlaying, ["frame"]=Time.frameCount, ["systems"]=RuntimeOps.EventSystems() }; }
            catch(System.Exception e) { return new JObject { ["snapshot_error"]=Trim(e.GetBaseException().Message,500) }; }
        }
        private static void RecordEventWarning(string message,string stack)
        {
            if(capturingEventWarning) return;
            capturingEventWarning=true;
            try
            {
                string id=System.Guid.NewGuid().ToString("N");
                var history=EventSystemWarnings();
                history.Add(new JObject { ["id"]=id,["generation"]=Generation,["utc"]=System.DateTime.UtcNow.ToString("o"),["message"]=Trim(message,500),["stack"]=Trim(stack,4000),["at_warning"]=EventSnapshot(),["prior_trace"]=new JArray(EventSystemTrace().Reverse().Take(6).Reverse().Select(x=>x.DeepClone())) });
                SaveEventWarnings(history);
                EditorApplication.delayCall += () => {
                    if(capturingEventWarning)return;
                    capturingEventWarning=true;
                    try { var current=EventSystemWarnings(); var row=current.OfType<JObject>().FirstOrDefault(x=>x.Value<string>("id")==id); if(row!=null){row["deferred_snapshot"]=EventSnapshot();SaveEventWarnings(current);} }
                    catch(System.Exception) { /* Diagnostic collection must never interrupt editor startup. */ }
                    finally { capturingEventWarning=false; }
                };
            }
            catch(System.Exception) { /* Best-effort diagnostics; original Console message remains. */ }
            finally { capturingEventWarning=false; }
        }
        private const string EventTraceKey="TimingPlanet.ProjectBridge.EventTrace.v1";
        private static double eventTraceUntil;
        private static string lastSystems;
        internal static JArray EventSystemTrace(){try{return JArray.Parse(SessionState.GetString(EventTraceKey,"[]"));}catch{return new JArray();}}
        private static void TraceEventSystems(string phase,bool force=false)
        {
            try{
                var snapshot=EventSnapshot();var systems=snapshot["systems"]?.ToString(Newtonsoft.Json.Formatting.None);
                if(!force&&systems==lastSystems)return;lastSystems=systems;
                snapshot["phase"]=phase;snapshot["generation"]=Generation;
                var trace=EventSystemTrace();trace.Add(snapshot);while(trace.Count>32)trace.RemoveAt(0);
                SessionState.SetString(EventTraceKey,trace.ToString(Newtonsoft.Json.Formatting.None));
            }catch(System.Exception){/* Diagnostics must not affect Play Mode. */}
        }
        private static void TraceUpdate(){if(EditorApplication.timeSinceStartup<eventTraceUntil)TraceEventSystems("startup_update");}
        static BridgeLogs()
        {
            Application.logMessageReceived += Capture;
            try { explicitJob=JObject.Parse(SessionState.GetString(ExplicitKey,"{}")); } catch { explicitJob=new JObject(); }
            if(explicitJob.Value<string>("state")=="queued") EditorWake.RequestDeferred();
            else if(ExplicitPending) FinishExplicit("interrupted_by_reload");
            AssemblyReloadEvents.beforeAssemblyReload += ()=>{if(ExplicitPending && explicitJob.Value<string>("state")!="queued") FinishExplicit("interrupted_by_reload");};
            EditorApplication.playModeStateChanged += state=>{
                if(state==PlayModeStateChange.ExitingEditMode||state==PlayModeStateChange.EnteredPlayMode)eventTraceUntil=EditorApplication.timeSinceStartup+3;
                else eventTraceUntil=0;
                TraceEventSystems(state.ToString(),true);
            };
            EditorApplication.update+=TraceUpdate;
            if(EditorApplication.isPlayingOrWillChangePlaymode){eventTraceUntil=EditorApplication.timeSinceStartup+3;EditorApplication.delayCall+=()=>TraceEventSystems("domain_start",true);}
            CompilationPipeline.compilationStarted += _ => { Diagnostics.Clear(); errorCount = warningCount = 0; Store("compiling"); if(explicitJob.Value<string>("state")=="dispatched"){explicitJob["state"]="compiling_observed";SaveExplicit();} };
            CompilationPipeline.assemblyCompilationFinished += (assembly, messages) =>
            {
                foreach (var m in messages) { if (m.type == CompilerMessageType.Error) errorCount++; else if (m.type == CompilerMessageType.Warning) warningCount++; if (Diagnostics.Count < 300) Diagnostics.Add(new JObject { ["assembly"] = assembly, ["type"] = m.type.ToString(), ["message"] = Trim(m.message, 4000), ["file"] = m.file, ["line"] = m.line, ["column"] = m.column }); }
                Store("compiling");
            };
            CompilationPipeline.compilationFinished += _ => { Store("finished"); if(explicitJob.Value<string>("state")=="compiling_observed"){explicitJob["error_count"]=errorCount;explicitJob["warning_count"]=warningCount;FinishExplicit(errorCount>0?"compilation_errors_observed":"compilation_finished_observed");} };
        }
        private static bool ExplicitPending => explicitJob!=null && new[]{"queued","dispatched","compiling_observed"}.Contains(explicitJob.Value<string>("state"));
        private static void SaveExplicit()=>SessionState.SetString(ExplicitKey,explicitJob.ToString(Newtonsoft.Json.Formatting.None));
        private static void FinishExplicit(string state){explicitJob["state"]=state;explicitJob["finished_utc"]=System.DateTime.UtcNow.ToString("o");SaveExplicit();}
        internal static JObject ExplicitStatus(string id){if(id!=null&&id!=explicitJob.Value<string>("job_id"))throw new System.ArgumentException("Unknown or superseded compile job ID");return (JObject)explicitJob.DeepClone();}
        internal static JObject RequestExplicitCompile()
        {
            if(ExplicitPending)throw new System.InvalidOperationException("An explicit compile request is pending; inspect project.compile_status");
            string id=System.Guid.NewGuid().ToString("N");explicitJob=new JObject{["job_id"]=id,["scheduled"]=true,["state"]="queued",["requested_utc"]=System.DateTime.UtcNow.ToString("o"),["note"]="Unity compilation callbacks are global observations after dispatch, not proof of causal attribution or successful domain reload. "+DeveloperWorkflowPolicy.CompilerScopeWarning+""};SaveExplicit();
            EditorWake.RequestDeferred(); return ExplicitStatus(id);
        }
        internal static bool NeedsPump => ExplicitPending;
        internal static void PumpExplicit()
        {
            if(explicitJob.Value<string>("state")!="queued"){TrackExplicit();return;}
            if(DeveloperWorkflowPolicy.TryUtcTimestamp(explicitJob.Value<string>("requested_utc"),out var created)&&(System.DateTime.UtcNow-created.ToUniversalTime()).TotalSeconds>=120){FinishExplicit("queue_expired");return;}
            // Leave the scheduling response time to reach its client before compilation.
            if(DeveloperWorkflowPolicy.TryUtcTimestamp(explicitJob.Value<string>("requested_utc"),out var queuedAt) && (System.DateTime.UtcNow-queuedAt.ToUniversalTime()).TotalSeconds<1)return;
            try{ToolCatalog.Write();if(!BridgeServer.AllowSourceWrites)throw new System.InvalidOperationException("Source permission revoked before compilation");if(TestRunnerOps.BlocksRemote||ScriptImports.HasPending||UdonIntegration.CompileScheduled||Lightmapping.isRunning||EnvironmentOps.NativeBakePending||PlayTransitions.Pending||EditorApplication.isCompiling||EditorApplication.isUpdating)return;MarkRequested();explicitJob["state"]="dispatched";explicitJob["dispatched_utc"]=System.DateTime.UtcNow.ToString("o");SaveExplicit();CompilationPipeline.RequestScriptCompilation();}
            catch(System.Exception e){explicitJob["error"]=Trim(e.GetBaseException().Message,1000);FinishExplicit("request_failed");}
        }
        private static void TrackExplicit()
        {
            if(!ExplicitPending||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            string stamp=explicitJob.Value<string>("dispatched_utc")??explicitJob.Value<string>("requested_utc");
            if(DeveloperWorkflowPolicy.TryUtcTimestamp(stamp,out var since)&&(System.DateTime.UtcNow-since.ToUniversalTime()).TotalSeconds>=30)FinishExplicit("idle_without_terminal_event");
        }
        internal static void MarkRequested() { Diagnostics.Clear(); errorCount = warningCount = 0; Store("requested"); }
        private static void Store(string state) => SessionState.SetString(CompileKey, new JObject { ["state"] = state, ["observed_utc"] = System.DateTime.UtcNow.ToString("o"), ["diagnostics"] = Diagnostics.DeepClone(), ["error_count"] = errorCount, ["warning_count"] = warningCount, ["possibly_truncated"] = errorCount + warningCount > Diagnostics.Count }.ToString(Newtonsoft.Json.Formatting.None));
        internal static JObject Compilation() { try { return JObject.Parse(SessionState.GetString(CompileKey, "{\"state\":\"not_observed\",\"diagnostics\":[]}")); } catch { return new JObject { ["state"] = "unavailable" }; } }
        private static void Capture(string message, string stack, LogType type)
        {
            if (Logs.Count >= 200) Logs.Dequeue(); Logs.Enqueue(new JObject { ["sequence"] = ++sequence, ["utc"] = System.DateTime.UtcNow.ToString("o"), ["type"] = type.ToString(), ["message"] = Trim(message, 4000), ["stack"] = Trim(stack, 4000) });
            if(type==LogType.Warning && message!=null && message.IndexOf("There can be only one active Event System",System.StringComparison.OrdinalIgnoreCase)>=0) RecordEventWarning(message,stack);
        }
        internal static JObject Mark() => new JObject { ["generation"] = Generation, ["sequence"] = sequence };
        internal static JObject Since(string generation, long after, int limit)
        {
            if (generation != Generation) throw new System.ArgumentException("Log generation changed after domain reload; create a new marker. Prior runtime logs are unavailable.");
            if (after < 0 || after > sequence) throw new System.ArgumentException("Invalid log sequence.");
            long first = Logs.Count == 0 ? sequence + 1 : Logs.Peek().Value<long>("sequence");
            var matches = Logs.Where(x=>x.Value<long>("sequence") > after).Take(limit+1).ToArray();
            var page = matches.Take(limit).ToArray();
            return new JObject { ["generation"] = Generation, ["sequence"] = page.Length == 0 ? after : page.Last().Value<long>("sequence"), ["gap"] = after < first-1, ["more"] = matches.Length > limit, ["logs"] = new JArray(page.Select(x=>x.DeepClone())) };
        }
        private static string Trim(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0,n);
        internal static JArray Read(int count) => new JArray(Logs.Skip(System.Math.Max(0, Logs.Count - count)).Select(x => x.DeepClone()));
    }
}
