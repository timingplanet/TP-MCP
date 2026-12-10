using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    internal static class ScenarioOps
    {
        const string Key="TimingPlanet.ProjectBridge.Scenario.v1";
        static JObject job;
        static bool ticking;
        static double nextTick;
        static JObject Job
        {
            get
            {
                if(job!=null)return job;
                try{job=JObject.Parse(SessionState.GetString(Key,"{}"));}catch{job=new JObject();}
                if(new[]{"queued","running"}.Contains(job.Value<string>("state")))Finish("interrupted_unknown","Domain changed; remaining steps will not execute.");
                return job;
            }
        }
        static ScenarioOps(){EditorApplication.playModeStateChanged+=s=>{if(Active&&s==PlayModeStateChange.ExitingPlayMode)Finish("interrupted_unknown","Play session ended; remaining steps not executed.");};}
        internal static bool Active=>new[]{"queued","running"}.Contains(Job.Value<string>("state"));
        static string Stamp()=>DateTime.UtcNow.ToString("o");
        static void Save()=>SessionState.SetString(Key,Job.ToString(Newtonsoft.Json.Formatting.None));
        static void Finish(string state,string note){Job["state"]=state;Job["note"]=note;Job["finished_utc"]=Stamp();Save();}
        static JObject View()=> (JObject)Job.DeepClone();
        static int Seconds(JObject step)
        {
            int n=step.Value<int?>("timeout_seconds")??15;if(n<1||n>60)throw new ArgumentException("Step timeout_seconds must be 1–60");return n;
        }
        internal static JObject RuntimeArgs(JObject step)
        {
            var args=(JObject)((JObject)step["arguments"]).DeepClone();
            string action=step.Value<string>("action");args["action"]=action=="wait_until"?"observe":action=="udon_event"?"send_event":action;
            if(action=="teleport_local_player"&&args["confirm"]==null)args["confirm"]=true;
            if(action=="udon_event")args["verify_export"]=true;
            return args;
        }
        internal static string StepTool(string action)=>action=="interact"||action=="udon_event"?"udon_behaviour":"runtime_test";
        internal static void ValidateStep(JObject step)
        {
            if(step==null||step.Properties().Any(p=>!new[]{"action","arguments","timeout_seconds"}.Contains(p.Name)))throw new ArgumentException("Each step requires action and arguments; optional timeout_seconds");
            if(step["action"]?.Type!=JTokenType.String||!(step["arguments"] is JObject args))throw new ArgumentException("Invalid scenario step");
            if(step["timeout_seconds"]!=null&&step["timeout_seconds"].Type!=JTokenType.Integer)throw new ArgumentException("timeout_seconds must be an integer");
            Seconds(step);
            string action=step.Value<string>("action");
            if(!new[]{"teleport_local_player","click_button","observe","wait_until","interact","udon_event"}.Contains(action))throw new ArgumentException("Unsupported scenario step: "+action);
            if(args["action"]!=null)throw new ArgumentException("Do not supply nested action");
            if(action=="interact"&&args["event"]!=null)throw new ArgumentException("interact uses the standard Interact event; omit event");
            var validated=RuntimeArgs(step);
            if(action=="teleport_local_player"){if(validated["expected_domain"]==null)validated["expected_domain"]=BridgeServer.Domain;if(validated["expected_scene_token"]==null)validated["expected_scene_token"]=BridgeServer.SceneToken;}
            ToolCatalog.ValidateBuiltInCall(StepTool(action),validated);
            if(StepTool(action)=="udon_behaviour"){ToolCatalog.RequiredId(args,"id");if(action=="udon_event")ToolCatalog.Required(args,"event");if(args.Properties().Any(p=>p.Name!="id"&&p.Name!="event"))throw new ArgumentException("Udon scenario steps accept only id and event");}
            if((action=="observe"||action=="wait_until")&&args["expected"]==null&&args["min"]==null&&args["max"]==null&&args.Value<string>("kind")!="moved")throw new ArgumentException("Observation step must contain an assertion");
            if(action=="teleport_local_player"&&args["confirm"]!=null&&args.Value<bool?>("confirm")!=true)throw new ArgumentException("Teleport step cannot explicitly refuse confirmation");
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="status")return View();
            if(action=="cancel")
            {
                if(!BridgeServer.AllowWrites||a.Value<bool?>("confirm")!=true||!Active||Job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id"))throw new ArgumentException("Confirm cancellation of the exact active scenario");
                Finish("canceled","No further steps will run; prior runtime changes remain.");return View();
            }
            ToolCatalog.Write(true);
            if(action!="start"||!EditorApplication.isPlaying||!EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isPaused||PlayTransitions.Pending)throw new InvalidOperationException("Start requires stable unpaused Play Mode");
            if(a.Value<bool?>("confirm")!=true||a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)throw new ArgumentException("Confirm and supply current domain and scene token");
            if(Active||TestRunnerOps.Active)throw new InvalidOperationException("A test or scenario is already active");
            if(!(a["steps"] is JArray steps)||steps.Count<1||steps.Count>32)throw new ArgumentException("Provide 1–32 steps");
            foreach(var step in steps)ValidateStep(step as JObject);
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["state"]="queued",["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,["requested_utc"]=Stamp(),["step_index"]=0,["steps"]=steps.DeepClone(),["results"]=new JArray()};
            Save();EditorWake.RequestDeferred();return View();
        }
        internal static void Tick()
        {
            if(ticking||!Active)return;
            EditorWake.RequestDeferred();
            if(EditorApplication.timeSinceStartup<nextTick)return;
            nextTick=EditorApplication.timeSinceStartup+.1;
            ticking=true;
            try
            {
                if(Job.Value<string>("domain")!=BridgeServer.Domain||Job.Value<string>("scene_token")!=BridgeServer.SceneToken||!EditorApplication.isPlaying||!EditorApplication.isPlayingOrWillChangePlaymode||PlayTransitions.Pending)
                {Finish("interrupted_unknown","Scene, domain or Play Mode changed");return;}
                string interruption=!BridgeServer.AllowWrites?"write_permission_revoked":EditorApplication.isCompiling?"editor_compiling":EditorApplication.isUpdating?"asset_import_in_progress":EditorApplication.isPaused?"playback_paused":null;
                if(interruption!=null){Job["interruption_reason"]=interruption;Job["dispatch_pending"]=Job["dispatching_step"]!=null;Finish("interrupted_unknown",interruption+"; remaining steps will not execute. Review completed results before starting a new scenario.");return;}
                if(ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,180)){Finish("timed_out","Scenario exceeded 180 seconds");return;}
                if(Job.Value<string>("state")=="queued")
                {
                    if(!ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,.25))return;
                    Job["state"]="running";Save();
                }
                int i=Job.Value<int>("step_index");var step=(JObject)((JArray)Job["steps"])[i];string action=step.Value<string>("action");
                if(Job["step_started_utc"]==null){Job["step_started_utc"]=Stamp();Save();}
                // Mark before invocation; no reentrant or post-reload replay of a mutation.
                JObject result;bool passed;
                if(action=="teleport_local_player"&&Job.Value<int?>("dispatching_step")==i)
                {
                    result=ToolCatalog.Call("runtime_test",new JObject{["action"]="local_player_position"}) as JObject;
                    if(result==null)throw new InvalidOperationException("Unexpected player position response");
                    var target=ToolCatalog.Vector(step["arguments"]["position"]);
                    var actual=ToolCatalog.Vector(result["position"]);
                    result["distance_m"]=Vector3.Distance(target,actual);passed=result.Value<float>("distance_m")<=.1f;
                    if(!passed&&!ScriptImports.Expired(Job.Value<string>("step_started_utc"),DateTime.UtcNow,Seconds(step)))return;
                }
                else
                {
                    if(action!="wait_until"){Job["dispatching_step"]=i;Save();}
                    var runtimeArgs=RuntimeArgs(step);
                    if(action=="teleport_local_player"){
                        if(runtimeArgs["expected_domain"]==null)runtimeArgs["expected_domain"]=Job.Value<string>("domain");
                        if(runtimeArgs["expected_scene_token"]==null)runtimeArgs["expected_scene_token"]=Job.Value<string>("scene_token");
                    }
                    result=ToolCatalog.Call(StepTool(action),runtimeArgs) as JObject;
                    if(result==null)throw new InvalidOperationException("Unexpected runtime response");
                    bool assertion=action=="wait_until"||action=="observe";
                    passed=!assertion||result.Value<bool?>("passed")==true;
                    if(StepTool(action)=="udon_behaviour")passed=result.Value<bool?>("dispatched")==true;
                    if(action=="teleport_local_player"){passed=result.Value<bool?>("verified")==true;if(!passed)return;}
                    if(action=="wait_until"&&!passed&&!ScriptImports.Expired(Job.Value<string>("step_started_utc"),DateTime.UtcNow,Seconds(step)))return;
                }
                ((JArray)Job["results"]).Add(new JObject{["index"]=i,["action"]=action,["passed"]=passed,["observed"]=result.DeepClone()});
                Job.Remove("dispatching_step");Job.Remove("step_started_utc");Job["step_index"]=i+1;Save();
                if(!passed){Finish(action=="wait_until"?"timed_out":"failed","Step assertion not satisfied");return;}
                if(i+1==((JArray)Job["steps"]).Count)Finish("passed","All requested steps and assertions completed; no multiplayer guarantee.");
            }
            catch(Exception e){Finish("failed","Step failed; inspect prior effects: "+e.GetBaseException().Message);}
            finally{ticking=false;}
        }
    }
}
