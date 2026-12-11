using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    [InitializeOnLoad]
    internal static class BridgeServer
    {
        internal const string Version = "1.1.0-beta.7";
        private static readonly string Pref = "TimingPlanet.ProjectBridge." + Application.dataPath + ".";
        private static readonly ConcurrentQueue<Work> Queue = new ConcurrentQueue<Work>();
        private static HttpListener listener;
        private static int generation;
        private static int pending;
        private static int activeHandlers;
        private const int MaxActiveHandlers = 96;
        private const int MaxBodyBytes = 1048576;
        private static readonly TimeSpan BodyDeadline = TimeSpan.FromSeconds(10);
        private static string token;
        private static bool desired, shuttingDown;
        private static int acceptFailedEpoch;
        private static int consecutiveFailures;
        private static double nextStart, nextHealth;
        internal static readonly string Domain = Guid.NewGuid().ToString("N");
        // Main-thread scene identity, intentionally distinct from the editor domain.
        internal static string SceneToken { get; private set; }=Guid.NewGuid().ToString("N");
        internal static void InvalidateSceneToken()=>SceneToken=Guid.NewGuid().ToString("N");
        private const string LifecycleKey = "TimingPlanet.ProjectBridge.Lifecycle.v1";
        private const string ReceiptKey = "TimingPlanet.ProjectBridge.OperationReceipts.v1";
        static OperationJournal receipts;
        static string receiptJson="[]";
        static void PublishReceiptSnapshot()=>Volatile.Write(ref receiptJson,Receipts.Serialize());
        // Worker-thread read only; SessionState and the mutable journal stay on Unity main thread.
        internal static JObject CachedOperationStatus(string id)
        {
            var snapshot=new OperationJournal(Volatile.Read(ref receiptJson));
            var result=id==null?new JObject{["receipts"]=snapshot.Recent(Domain),["note"]="Bounded cached receipts; absence is not evidence of cancellation."}:snapshot.Status(id,Domain);
            result["cached"]=true;result["domain"]=Domain;return result;
        }
        static OperationJournal Receipts=>receipts??(receipts=new OperationJournal(SessionState.GetString(ReceiptKey,"[]")));
        internal static JObject OperationStatus(string id)=>id==null?new JObject{["receipts"]=Receipts.Recent(Domain),["note"]="Newest first; bounded editor-session receipts. Missing receipt is not evidence of cancellation."}:Receipts.Status(id,Domain);
        internal static bool BeginOperation(string id)
        {
            if(!Receipts.Begin(id,Domain))return false;
            SessionState.SetString(ReceiptKey,Receipts.Serialize());PublishReceiptSnapshot();
            return true;
        }
        internal static void FinishOperation(string id,bool error)
        {
            Receipts.Finish(id,error);PublishReceiptSnapshot();SessionState.SetString(ReceiptKey,Receipts.Serialize());
        }
        private static string healthJson = "{}";
        private static string transitionJson = "{}";
        internal static void PublishTransition(JObject job) => Volatile.Write(ref transitionJson, job.ToString(Formatting.None));
        internal static JObject HealthSnapshot()
        {
            var result = JObject.Parse(Volatile.Read(ref healthJson));
            result["play_transition_last_observed"] = JObject.Parse(Volatile.Read(ref transitionJson));
            double? age = DeveloperWorkflowPolicy.TryUtcTimestamp(result.Value<string>("heartbeat_utc"), out var heartbeat) ? (double?)Math.Max(0,(DateTime.UtcNow-heartbeat.ToUniversalTime()).TotalSeconds) : null;
            result["heartbeat_age_seconds"] = age.HasValue ? new JValue(age.Value) : JValue.CreateNull();
            result["snapshot_stale"] = !age.HasValue || age.Value > 3;
            result["transport_reachable"] = true; result["queue_pending_now"] = Volatile.Read(ref pending);
            result["active_http_handlers"] = Volatile.Read(ref activeHandlers); result["http_handler_limit"] = MaxActiveHandlers;
            result["note"] = "Cached editor observations only. A stale heartbeat may mean a modal dialog, compilation or package processing; cause and current editor state are unknown. Inspect Unity locally; do not replay a mutation.";
            return result;
        }
        private static int busySnapshot;
        // Main-thread-only evidence; worker threads touch only the Interlocked counters.
        private static readonly LatencyWindow QueueWait = new LatencyWindow(64);
        private static readonly LatencyWindow DispatchTime = new LatencyWindow(64);
        private static int canceledBeforeStart, unknownAfterStart;
        private static bool draining;
        private static JArray lifecycle;
        internal static bool DesiredRunning => desired;
        internal static JObject Recovery()
        {
            return new JObject { ["domain"] = Domain, ["running"] = Running, ["desired_running"] = desired,
                ["auto_restart"] = AutoStart, ["status"] = Status, ["consecutive_failures"] = consecutiveFailures,
                ["events"] = Lifecycle().DeepClone() };
        }
        private static JArray Lifecycle()
        {
            if (lifecycle != null) return lifecycle;
            try { return lifecycle = JArray.Parse(SessionState.GetString(LifecycleKey, "[]")); }
            catch { return lifecycle = new JArray(); }
        }
        private static void Record(string state, string detail = null)
        {
            var events = Lifecycle();
            events.Add(new JObject { ["utc"] = DateTime.UtcNow.ToString("o"), ["domain"] = Domain, ["state"] = state, ["detail"] = detail });
            while (events.Count > 24) events.RemoveAt(0);
            try { SessionState.SetString(LifecycleKey, events.ToString(Formatting.None)); } catch { /* Diagnostics must not prevent recovery. */ }
            if (state == "reload_begin" || state == "listening" || (state == "start_failed" && consecutiveFailures == 1))
                Debug.Log("[TP-MCP] " + state + (detail == null ? "" : ": " + detail));
        }
        private static void PublishHealth()
        {
            bool busy = EditorApplication.isCompiling || EditorApplication.isUpdating;
            Volatile.Write(ref busySnapshot, busy ? 1 : 0);
            var snapshot = Recovery();
            snapshot["version"] = Version; snapshot["scene_token"]=SceneToken; snapshot["project_folder"] = ProjectFolder; snapshot["listener_port"] = Port; snapshot["heartbeat_utc"] = DateTime.UtcNow.ToString("o");
            snapshot["compiling"] = EditorApplication.isCompiling; snapshot["importing"] = EditorApplication.isUpdating;
            snapshot["pending"] = Volatile.Read(ref pending);
            snapshot["script_imports"]=ScriptImports.Diagnostics();
            snapshot["catalog"]=ToolCatalog.CatalogSummary();
            snapshot["dependency_scan_active"]=DependencyScan.Active;snapshot["runtime_benchmark_active"]=RuntimeBenchmark.Active;
            snapshot["deferred_pump"]=new JObject{["last_attempt_utc"]=lastDeferredUtc,["last_blocker"]=lastDeferredBlocker,["attempts"]=deferredAttempts,["cursor"]=deferredCursor};
            snapshot["playing_last_observed"] = EditorApplication.isPlaying;
            snapshot["changing_mode_last_observed"] = EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode;
            snapshot["queue_wait_ms"] = QueueWait.ToJson();
            snapshot["dispatch_time_ms"] = DispatchTime.ToJson();
            snapshot["dispatch_note"]="Main-thread RPC duration includes tool and receipt handling; excludes HTTP transfer. An individual synchronous native call cannot be preempted by the queue budget.";
            snapshot["editor_wake"] = EditorWake.Describe();
            snapshot["canceled_before_start"] = Volatile.Read(ref canceledBeforeStart);
            snapshot["result_unknown_after_start"] = Volatile.Read(ref unknownAfterStart);
            Volatile.Write(ref healthJson, snapshot.ToString(Formatting.None));
        }
        internal static string ProjectFolder => Path.GetFileName(Path.GetDirectoryName(Application.dataPath));
        internal static string Status { get; private set; } = "Stopped";
        internal static bool Running { get { try { return listener != null && listener.IsListening; } catch (ObjectDisposedException) { return false; } } }
        internal static int Port { get => EditorPrefs.GetInt(Pref + "port", 8765); set => EditorPrefs.SetInt(Pref + "port", value); }
        internal static bool AutoStart { get => EditorPrefs.GetBool(Pref + "auto", true); set => EditorPrefs.SetBool(Pref + "auto", value); }
        internal static bool AllowWrites { get => EditorPrefs.GetBool(Pref + "write", true); set => EditorPrefs.SetBool(Pref + "write", value); }
        internal static bool AllowSourceWrites { get => EditorPrefs.GetBool(Pref + "source", false); set => EditorPrefs.SetBool(Pref + "source", value); }
        internal static bool AllowPackageChanges { get => EditorPrefs.GetBool(Pref + "packages",false); set => EditorPrefs.SetBool(Pref + "packages",value); }
        internal static bool AllowExistingProjectScripts { get => EditorPrefs.GetBool(Pref + "wide_source", false); set => EditorPrefs.SetBool(Pref + "wide_source", value); }
        internal static string Endpoint => "http://127.0.0.1:" + Port + "/mcp/" + token + "/";
        static BridgeServer()
        {
            token = EditorPrefs.GetString(Pref + "token", "");
            if (token.Length != 32) { token = Guid.NewGuid().ToString("N"); EditorPrefs.SetString(Pref + "token", token); }
            desired = AutoStart;PublishReceiptSnapshot();
            Record("domain_loaded", desired ? "Auto restart enabled" : "Auto restart disabled");
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (scene,mode)=>InvalidateSceneToken();
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += scene=>InvalidateSceneToken();
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += (oldScene,newScene)=>InvalidateSceneToken();
            EditorApplication.update += Pump;
            EditorWake.Initialize(() => { TickServer(); DrainQueue("wake"); PumpAutomation(); PumpDeferred(); });
            AssemblyReloadEvents.beforeAssemblyReload += BeforeReload;
            EditorApplication.quitting += BeforeQuit;
            // Update is the durable startup/retry path; delayCall alone can fail or run too early.
            EditorApplication.delayCall += TickServer;
        }
        internal static void RotateToken()
        {
            bool restart = desired || Running; CloseListener(); token = Guid.NewGuid().ToString("N"); EditorPrefs.SetString(Pref + "token", token); if (restart) Start();
        }
        internal static void Start()
        {
            if (shuttingDown) return;
            desired = true; nextStart = 0; consecutiveFailures = 0;
            TickServer();
        }
        private static void TickServer()
        {
            if (shuttingDown) return;
            double now = EditorApplication.timeSinceStartup;
            if (listener != null && (!Running || Volatile.Read(ref acceptFailedEpoch) == Volatile.Read(ref generation)))
            {
                Record("listener_lost"); CloseListener(); nextStart = now + 0.5;
            }
            if (desired && !Running && !EditorApplication.isCompiling && !EditorApplication.isUpdating && now >= nextStart) TryStart(now);
            if (now >= nextHealth) { nextHealth = now + 0.5; PublishHealth(); }
        }
        private static void TryStart(double now)
        {
            if (Port < 1024 || Port > 65535) { Status = "Choose a port between 1024 and 65535."; nextStart = now + 5; return; }
            HttpListener next = null;
            try
            {
                next = new HttpListener(); next.Prefixes.Add("http://127.0.0.1:" + Port + "/"); next.Start();
                listener = next; int epoch = Interlocked.Increment(ref generation); string path = "/mcp/" + token; int port = Port;
                Status = "Listening on loopback"; consecutiveFailures = 0;
                Record("listening"); PublishHealth();
                _ = Accept(next, epoch, path, port);
            }
            catch (Exception e)
            {
                try { next?.Close(); } catch { }
                listener = null; consecutiveFailures++;
                double delay = Math.Min(5, Math.Pow(2, Math.Min(3, consecutiveFailures - 1)));
                nextStart = now + delay; Status = "Start failed on port "+Port+"; check other Unity listeners or stop and choose another port. Retrying: " + e.GetBaseException().Message;
                Record("start_failed", e.GetType().Name + ": " + e.GetBaseException().Message);
            }
        }
        internal static void Stop() { desired = false; CloseListener(); Record("manual_stop"); PublishHealth(); }
        private static void BeforeReload() { shuttingDown = true; Record("reload_begin"); if(receipts!=null)SessionState.SetString(ReceiptKey,receipts.Serialize()); EditorWake.StopDeferred(); CloseListener(); }
        private static void BeforeQuit() { shuttingDown = true; EditorWake.StopDeferred(); CloseListener(); }
        private static void CloseListener()
        {
            Interlocked.Increment(ref generation);
            var old = listener; listener = null; try { old?.Close(); } catch { }
            while (Queue.TryDequeue(out var work)) { Interlocked.Decrement(ref pending); work.Cancel(); }
            Status = "Stopped";
        }
        private static async Task Accept(HttpListener server, int epoch, string path, int port)
        {
            try
            {
                while (server.IsListening)
                {
                    var context = await server.GetContextAsync().ConfigureAwait(false);
                    // Bound worker allocation before Task.Run. Existing editor queue limit remains independent.
                    if (Interlocked.Increment(ref activeHandlers) > MaxActiveHandlers)
                    {
                        Interlocked.Decrement(ref activeHandlers);
                        try { context.Response.Abort(); } catch { }
                        continue;
                    }
                    _ = Task.Run(async () =>
                    {
                        try { await Handle(context, epoch, path, port).ConfigureAwait(false); }
                        finally { Interlocked.Decrement(ref activeHandlers); }
                    });
                }
            }
            catch { /* Expected when the listener is closed; watchdog checks the epoch. */ }
            finally
            {
                int prior;
                do { prior = Volatile.Read(ref acceptFailedEpoch); if (prior >= epoch) break; }
                while (Interlocked.CompareExchange(ref acceptFailedEpoch, epoch, prior) != prior);
            }
        }
        private static async Task Handle(HttpListenerContext c, int epoch, string path, int port)
        {
            try
            {
                var req = c.Request;
                string rejected = RequestGuard.Reject(req.RemoteEndPoint?.Address, req.Headers["Host"], req.Headers["Origin"], port);
                if (rejected != null) { Reply(c, 403, RequestGuard.Body(rejected, port)); return; }
                if (req.Url.AbsolutePath.TrimEnd('/') == path + "/health" && req.HttpMethod == "GET")
                {
                    if (epoch != Volatile.Read(ref generation)) { Reply(c, 503, null); return; }
                    // Immutable snapshot only: no Unity API calls on HTTP worker threads.
                    Reply(c, 200, HealthSnapshot()); return;
                }
                if (req.Url.AbsolutePath.TrimEnd('/') != path) { Reply(c, 404, null); return; }
                if (req.HttpMethod != "POST") { c.Response.Headers["Allow"] = "POST"; Reply(c, 405, null); return; }
                if (!RequestGuard.IsJsonContentType(req.ContentType)) { Reply(c, 415, null); return; }
                if (req.ContentLength64 > MaxBodyBytes) { Reply(c, 413, null); return; }
                if (epoch != Volatile.Read(ref generation)) { Reply(c, 503, null); return; }
                string body;
                try { body = await RequestGuard.ReadBody(req.InputStream, MaxBodyBytes, BodyDeadline).ConfigureAwait(false); }
                catch (TimeoutException) { try { c.Response.Abort(); } catch { } return; }
                catch (InvalidDataException) { Reply(c, 413, null); return; }
                catch (DecoderFallbackException) { Reply(c, 400, Rpc.Error(null, -32700, "Invalid UTF-8 request")); return; }
                JObject message;
                try
                {
                    using (var reader = new JsonTextReader(new StringReader(body)) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 })
                    {
                        message = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                        if (reader.Read()) throw new JsonReaderException("Trailing JSON content");
                    }
                }
                catch { Reply(c, 400, Rpc.Error(null, -32700, "Invalid JSON object")); return; }
                if (message["jsonrpc"]?.Type != JTokenType.String || message.Value<string>("jsonrpc") != "2.0" || message["method"]?.Type != JTokenType.String) { Reply(c, 400, Rpc.Error(message["id"], -32600, "Invalid request")); return; }
                string method = message.Value<string>("method");
                if (message["params"] != null && !(message["params"] is JObject)) { Reply(c, 400, Rpc.Error(message["id"], -32602, "params must be an object")); return; }
                if (epoch != Volatile.Read(ref generation)) { Reply(c, 503, Rpc.Error(message["id"], -32000, "Editor restarting; reconnect")); return; }
                if (message["id"] == null) { Reply(c, 202, null); return; }
                if (message["id"].Type != JTokenType.String && message["id"].Type != JTokenType.Integer) { Reply(c, 400, Rpc.Error(null, -32600, "Invalid request ID")); return; }
                if (method == "initialize" || method == "ping") { Reply(c, 200, Rpc.Handle(message)); return; }
                string receipt=null;
                if(method=="tools/call")try{receipt=OperationJournal.PrepareCall(message["params"] as JObject,Guid.NewGuid().ToString("N"));}
                catch(ArgumentException e){Reply(c,200,Rpc.Error(message["id"],-32602,e.Message));return;}
                if (method == "tools/call" && message["params"] is JObject parameters && parameters["name"]?.Type == JTokenType.String && parameters.Value<string>("name") == "project" && parameters["arguments"] is JObject arguments && arguments.Count == 1 && arguments["action"]?.Type == JTokenType.String && arguments.Value<string>("action") == "health") { Reply(c, 200, Rpc.Health(message["id"])); return; }
                if(method=="tools/call"&&message["params"] is JObject rp&&rp["name"]?.Type==JTokenType.String&&rp.Value<string>("name")=="project"&&rp["arguments"] is JObject ra&&ra["action"]?.Type==JTokenType.String&&ra.Value<string>("action")=="operation_status"&&
                    (ra.Count==1||(ra.Count==2&&ra["operation_id"]?.Type==JTokenType.String)))
                {
                    string lookup=ra.Value<string>("operation_id");if(lookup!=null&&!OperationJournal.ValidId(lookup)){Reply(c,200,Rpc.Error(message["id"],-32602,"Invalid operation_id"));return;}
                    Reply(c,200,Rpc.Receipt(message["id"],lookup));return;
                }
                if (Volatile.Read(ref busySnapshot) != 0) { EditorWake.Request(); Reply(c, 200, Rpc.TransportError(message["id"], -32000, "Editor last observed compiling/importing; request not executed. Requested fresh main-thread wake. Poll project.health heartbeat and compilation/importing flags.",receipt,"not_dispatched")); return; }
                if (Interlocked.Increment(ref pending) > 64) { Interlocked.Decrement(ref pending); Reply(c, 503, Rpc.TransportError(message["id"], -32000, "Editor queue full",receipt,"not_dispatched")); return; }
                var work = new Work(message, epoch); Queue.Enqueue(work);
                EditorWake.Request(); // event-driven; Pump on EditorApplication.update remains the fallback
                var done = await Task.WhenAny(work.Result.Task, Task.Delay(5000)).ConfigureAwait(false);
                if (done != work.Result.Task && work.Cancel())
                { Interlocked.Increment(ref canceledBeforeStart); Reply(c, 200, Rpc.TransportError(message["id"], -32000, "Editor busy; request canceled before execution. Use project.health for cached transition/heartbeat; inspect Unity for modal dialogs. Retry reads when ready.",receipt,"canceled_before_execution")); return; }
                if (done != work.Result.Task)
                {
                    done = await Task.WhenAny(work.Result.Task, Task.Delay(25000)).ConfigureAwait(false);
                    if (done != work.Result.Task) { Interlocked.Increment(ref unknownAfterStart);
                        string recovery=OperationJournal.ValidId(receipt)?" Query project.operation_status with operation_id="+receipt+".":"";
                        Reply(c, 200, Rpc.TransportError(message["id"], -32000, "Operation already started; result unknown. Inspect state before retrying."+recovery,receipt,"started_outcome_unknown")); return; }
                }
                Reply(c, 200, await work.Result.Task.ConfigureAwait(false));
            }
            catch { try { c.Response.Abort(); } catch { } }
        }
        private static void Reply(HttpListenerContext c, int status, JObject payload)
        {
            var response = c.Response; response.StatusCode = status; response.KeepAlive = false;
            response.Headers["Cache-Control"] = "no-store";
            if (payload == null) { response.ContentLength64 = 0; response.Close(); return; }
            byte[] bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            response.ContentType = "application/json"; response.ContentLength64 = bytes.Length; response.OutputStream.Write(bytes, 0, bytes.Length); response.Close();
        }
        private static void Pump()
        {
            TickServer();
            DrainQueue("update");
            PumpAutomation();
            PumpDeferred();
        }
        private static bool pumpingAutomation;
        private static void PumpAutomation()
        {
            if(shuttingDown||draining||pumpingDeferred||pumpingAutomation)return;
            pumpingAutomation=true;
            try{DeveloperPackages.Tick();ScenarioOps.Tick();TestRunnerOps.Tick();DependencyScan.Tick();RuntimeBenchmark.Tick();}
            catch(Exception e){Debug.LogException(e);}
            finally{pumpingAutomation=false;}
        }
        private static bool pumpingDeferred;
        private static int deferredCursor,deferredAttempts;
        private static string lastDeferredUtc,lastDeferredBlocker;
        private static void PumpDeferred()
        {
            if (shuttingDown || draining || pumpingDeferred || pumpingAutomation) return;
            ScriptImports.Sweep();
            pumpingDeferred = true;
            try
            {
                if (!ScriptImports.NeedsPump && !BridgeLogs.NeedsPump && !PolyHavenOps.NeedsPump && !OptionalLightingOps.NeedsPump && !UdonIntegration.CompileScheduled) return;
                EditorWake.RequestDeferred();
                EditorApplication.QueuePlayerLoopUpdate();
                deferredAttempts++;lastDeferredUtc=DateTime.UtcNow.ToString("o");
                lastDeferredBlocker=EditorApplication.isCompiling?"compiling":EditorApplication.isUpdating?"importing":EditorApplication.isPlayingOrWillChangePlaymode?"play_mode":PlayTransitions.Pending?"play_transition":null;
                if(lastDeferredBlocker!=null)return;
                // One deferred operation at a time, outside RPC dispatch. Recheck on the next wake.
                for(int i=0;i<5;i++)
                {
                    int next=deferredCursor; deferredCursor=(deferredCursor+1)%5;
                    if(next==0&&ScriptImports.NeedsPump){ScriptImports.Pump();break;}
                    if(next==1&&BridgeLogs.NeedsPump){BridgeLogs.PumpExplicit();break;}
                    if(next==2&&PolyHavenOps.NeedsPump){PolyHavenOps.Pump();break;}
                    if(next==3&&OptionalLightingOps.NeedsPump){OptionalLightingOps.Pump();break;}
                    if(next==4&&UdonIntegration.CompileScheduled){UdonIntegration.PumpCompile();break;}
                }
            }
            catch (Exception e) { Debug.LogException(e); }
            finally { pumpingDeferred = false; }
        }
        // Main thread only: EditorApplication.update or the EditorWake main-thread callback.
        // The reentrancy guard prevents a nested drain if a tool pumps editor callbacks.
        private static void DrainQueue(string source)
        {
            if (shuttingDown || draining || pumpingAutomation || pumpingDeferred) return;
            draining = true;
            try
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                var slice=System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 4 && (i==0||slice.Elapsed.TotalMilliseconds<8) && !EditorApplication.isCompiling && !EditorApplication.isUpdating && Queue.TryDequeue(out var work); i++)
                {
                    Interlocked.Decrement(ref pending);
                    if (work.Epoch != Volatile.Read(ref generation)) { work.Cancel(); continue; }
                    if (!work.Begin()) continue;
                    QueueWait.Add(work.WaitedMilliseconds(), source);
                    var dispatch=System.Diagnostics.Stopwatch.StartNew();
                    try { work.Result.TrySetResult(Rpc.Handle(work.Message)); }
                    catch (Exception e) { work.Result.TrySetResult(Rpc.Error(work.Message["id"], -32603, e.Message)); }
                    finally { DispatchTime.Add(dispatch.Elapsed.TotalMilliseconds,source); }
                }
            }
            finally { draining = false; }
            // Yield between slices rather than monopolizing a frame; request one coalesced wake if work remains.
            if(!Queue.IsEmpty&&!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&!shuttingDown)EditorWake.Request();
        }
        private sealed class Work
        {
            private int state;
            internal readonly JObject Message; internal readonly int Epoch;
            internal readonly TaskCompletionSource<JObject> Result = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            private readonly long enqueued = System.Diagnostics.Stopwatch.GetTimestamp();
            internal Work(JObject message, int epoch) { Message = message; Epoch = epoch; }
            internal double WaitedMilliseconds() => (System.Diagnostics.Stopwatch.GetTimestamp() - enqueued) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            internal bool Begin() => Interlocked.CompareExchange(ref state, 1, 0) == 0;
            internal bool Cancel() { if (Interlocked.CompareExchange(ref state, 2, 0) != 0) return false; Result.TrySetResult(Rpc.TransportError(Message["id"], -32000, "Editor stopped or reloading; request canceled",(Message["params"]?["_meta"] as JObject)?.Value<string>("timingplanet/operation_id"),"canceled_before_execution")); return true; }
        }
    }
}
