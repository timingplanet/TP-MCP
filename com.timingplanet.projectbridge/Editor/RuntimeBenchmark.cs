using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using Unity.Profiling;

namespace TimingPlanet.ProjectBridge
{
    internal static class RuntimeBenchmark
    {
        const string Key="TimingPlanet.ProjectBridge.RuntimeBenchmark.v1";
        static JObject job;
        static double start,warmup;
        static int lastFrame=-1;
        static ulong lastTiming;
        static readonly FrameTiming[] timings=new FrameTiming[8];
        static readonly List<double> delta=new List<double>(),cpu=new List<double>(),gpu=new List<double>(),main=new List<double>(),render=new List<double>(),draws=new List<double>(),batches=new List<double>();
        static ProfilerRecorder drawRecorder,batchRecorder;
        static bool drawStarted,batchStarted,timingEnabled;
        static int firstSampleFrame,latestSampleFrame;
        static string timingError,drawError,batchError;
        static JObject Job
        {
            get
            {
                if(job!=null)return job;
                try{job=JObject.Parse(SessionState.GetString(Key,"{}"));}catch{job=new JObject();}
                if(job.Value<string>("state")=="running"){job["state"]="interrupted";job["note"]="Domain reloaded; no automatic replay";Save();}
                return job;
            }
        }
        static RuntimeBenchmark()
        {
            AssemblyReloadEvents.beforeAssemblyReload+=()=>{if(Active)Finish("interrupted","Domain reload");DisposeRecorders();};
            EditorApplication.quitting+=DisposeRecorders;
        }
        internal static bool Active=>Job.Value<string>("state")=="running";
        static void Save()=>SessionState.SetString(Key,Job.ToString(Newtonsoft.Json.Formatting.None));
        static void DisposeRecorders()
        {
            if(drawStarted){try{drawRecorder.Dispose();}catch{}drawStarted=false;}
            if(batchStarted){try{batchRecorder.Dispose();}catch{}batchStarted=false;}
        }
        static void Add(List<double> target,double value,bool allowZero=false)
        {
            if(target.Count<12000&&!double.IsInfinity(value)&&!double.IsNaN(value)&&(allowZero?value>=0:value>0))target.Add(value);
        }
        internal static JObject Stats(IEnumerable<double> values)
        {
            var v=DeveloperWorkflowPolicy.SortedFiniteSamples(values);
            if(v.Length==0)return new JObject{["samples"]=0,["available"]=false};
            double Percentile(double q)=>DeveloperWorkflowPolicy.NearestRank(v,q);
            return new JObject{["samples"]=v.Length,["available"]=true,["mean"]=v.Average(),["p50"]=Percentile(.5),["p95"]=Percentile(.95),["p99"]=Percentile(.99),["max"]=v[v.Length-1]};
        }
        internal static JObject DrawCoverage(IEnumerable<double> values,int frameSamples,int cap,double fps,int vsync)
        {
            var v=DeveloperWorkflowPolicy.SortedFiniteSamples(values);
            int positive=v.Count(x=>x>0),zero=v.Length-positive;
            bool nearCap=DeveloperWorkflowPolicy.NearConfiguredFrameCap(cap,fps);
            return new JObject{["draw_counter_samples"]=v.Length,["positive_draw_samples"]=positive,["zero_draw_samples"]=zero,["frame_interval_samples"]=frameSamples,
                ["positive_draw_fraction"]=v.Length==0?JValue.CreateNull():new JValue((double)positive/v.Length),
                ["rendering_evidence"]=v.Length==0?"unavailable":zero==0?"positive_draw_samples":positive==0?"no_positive_draw_samples":"mixed_positive_and_zero_draw_samples",
                ["near_configured_target_fps"]=nearCap,["configured_target_fps"]=cap,["vsync_count"]=vsync,
                ["note"]="Draw counter samples are not exact rendered-frame counts; editor views and counter timing may differ. Zero/mixed samples weaken GPU/render conclusions. Near target FPS suggests a possible cap, not proven headroom. No frame cap or VSync settings changed."};
        }
        static JObject Measurements()=>new JObject{["render_coverage"]=DrawCoverage(draws,delta.Count,Job.Value<int?>("target_frame_rate")??-1,delta.Count==0?0:1000/delta.Average(),Job.Value<int?>("vsync_count")??0),["positive_draw_calls_count"]=Stats(draws.Where(x=>x>0)),["frame_timing_feature_enabled"]=timingEnabled,["frame_timing_error"]=timingError,["draw_counter_error"]=drawError,["batch_counter_error"]=batchError,["sampled_frame_span"]=latestSampleFrame>=firstSampleFrame&&firstSampleFrame>=0?latestSampleFrame-firstSampleFrame+1:0,["frame_samples_capped"]=delta.Count>=12000,["frame_interval_ms"]=Stats(delta),["cpu_frame_ms"]=Stats(cpu),["gpu_frame_ms"]=Stats(gpu),["cpu_main_thread_ms"]=Stats(main),["cpu_render_thread_ms"]=Stats(render),["draw_calls_count"]=Stats(draws),["batches_count"]=Stats(batches),["editor_allocated_bytes"]=Profiler.GetTotalAllocatedMemoryLong(),["editor_reserved_bytes"]=Profiler.GetTotalReservedMemoryLong(),["mean_sampled_fps"]=delta.Count==0?JValue.CreateNull():new JValue(1000/delta.Average())};
        static void Finish(string state,string note)
        {
            Job["state"]=state;Job["note"]=note;Job["finished_utc"]=DateTime.UtcNow.ToString("o");
            try{Job["measurements"]=Measurements();Save();}finally{DisposeRecorders();}
        }
        static JObject View(JObject a)
        {
            if(a["job_id"]!=null&&a.Value<string>("job_id")!=Job.Value<string>("job_id"))throw new ArgumentException("Benchmark job changed");
            var r=(JObject)Job.DeepClone();
            if(Active){r["elapsed_seconds"]=EditorApplication.timeSinceStartup-start;r["measurements"]=Measurements();}
            r["scope_note"]="Unity Editor Play Mode samples on this computer, not headset or standalone VRChat performance; editor views, profiler and frame capture affect timings. Missing counters are unavailable, not zero. Sampling can skip frames; compare frame_interval_ms.samples with sampled_frame_span. Timing collection adds overhead; enable Frame Timing Stats locally if desired. No settings changed.";
            return r;
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="benchmark_status")return View(a);
            if(action=="benchmark_cancel")
            {
                if(!Active||a.Value<string>("job_id")!=Job.Value<string>("job_id"))throw new ArgumentException("Exact active benchmark ID required");
                Finish("canceled","Partial samples");return View(a);
            }
            if(Active)throw new InvalidOperationException("Benchmark already active");
            if(!EditorApplication.isPlaying||EditorApplication.isPaused||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending)
                throw new InvalidOperationException("Require stable unpaused Play Mode");
            if(a.Value<string>("expected_domain")!=BridgeServer.Domain||a.Value<string>("expected_scene_token")!=BridgeServer.SceneToken)throw new ArgumentException("Current expected_domain and expected_scene_token required");
            int seconds=a.Value<int?>("duration_seconds")??10;
            if(seconds<2||seconds>60)throw new ArgumentException("duration_seconds must be 2–60");
            delta.Clear();cpu.Clear();gpu.Clear();main.Clear();render.Clear();draws.Clear();batches.Clear();
            DisposeRecorders();lastFrame=-1;lastTiming=0;firstSampleFrame=latestSampleFrame=-1;start=EditorApplication.timeSinceStartup;warmup=start+1;
            timingError=drawError=batchError=null;
            try{timingEnabled=FrameTimingManager.IsFeatureEnabled();}catch(Exception e){timingEnabled=false;timingError=e.GetBaseException().Message;}
            try{drawRecorder=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);drawStarted=true;}catch(Exception e){drawError=e.GetBaseException().Message;}
            try{batchRecorder=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Batches Count",1);batchStarted=true;}catch(Exception e){batchError=e.GetBaseException().Message;}
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["state"]="running",["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,["duration_seconds"]=seconds,["warmup_seconds"]=1,["requested_utc"]=DateTime.UtcNow.ToString("o"),["device"]=SystemInfo.graphicsDeviceName,["graphics_api"]=SystemInfo.graphicsDeviceType.ToString(),["build_target"]=EditorUserBuildSettings.activeBuildTarget.ToString(),["unity_version"]=Application.unityVersion,["cpu"]=SystemInfo.processorType,["vsync_count"]=QualitySettings.vSyncCount,["target_frame_rate"]=Application.targetFrameRate,["quality_level"]=QualitySettings.GetQualityLevel()};
            Save();return View(new JObject());
        }
        internal static void Tick()
        {
            if(!Active)return;
            try
            {
                if(!EditorApplication.isPlaying||EditorApplication.isPaused||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending||Job.Value<string>("domain")!=BridgeServer.Domain||Job.Value<string>("scene_token")!=BridgeServer.SceneToken)
                {Finish("interrupted","Play Mode, scene or domain changed");return;}
                double now=EditorApplication.timeSinceStartup;
                if(now>=warmup+Job.Value<int>("duration_seconds")){Finish(delta.Count==0?"unavailable":"completed","Sampling window ended");return;}
                int frame=Time.frameCount;if(frame==lastFrame)return;lastFrame=frame;
                if(timingEnabled)try
                {
                FrameTimingManager.CaptureFrameTimings();
                uint n=FrameTimingManager.GetLatestTimings((uint)timings.Length,timings);
                // Consume only newer reported timing timestamps, in order; delayed frames from warmup are discarded.
                foreach(var t in timings.Take((int)n).OrderBy(t=>t.frameStartTimestamp))
                {
                    if(t.frameStartTimestamp==0||t.frameStartTimestamp<=lastTiming)continue;lastTiming=t.frameStartTimestamp;
                    if(now<warmup+.2)continue;
                    Add(cpu,t.cpuFrameTime);Add(gpu,t.gpuFrameTime);Add(main,t.cpuMainThreadFrameTime);Add(render,t.cpuRenderThreadFrameTime);
                }
                }catch(Exception e){timingEnabled=false;timingError=e.GetBaseException().Message;}
                if(now<warmup)return;
                if(firstSampleFrame<0)firstSampleFrame=frame;latestSampleFrame=frame;
                Add(delta,Time.unscaledDeltaTime*1000);
                if(drawStarted)try{if(drawRecorder.Valid&&drawRecorder.Count>0)Add(draws,drawRecorder.LastValue,true);}catch(Exception e){drawError=e.GetBaseException().Message;try{drawRecorder.Dispose();}catch{}drawStarted=false;}
                if(batchStarted)try{if(batchRecorder.Valid&&batchRecorder.Count>0)Add(batches,batchRecorder.LastValue,true);}catch(Exception e){batchError=e.GetBaseException().Message;try{batchRecorder.Dispose();}catch{}batchStarted=false;}
            }
            catch(Exception e){Finish("failed",e.GetBaseException().Message);}
        }
    }
}
