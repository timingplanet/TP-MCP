using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    // Public proxy base is required by DispatchProxy's generated assembly.
    public class TestCallbackProxy : DispatchProxy
    {
        internal Action<string,object> Callback;
        protected override object Invoke(MethodInfo method,object[] args)
        {
            Callback?.Invoke(method.Name,args==null||args.Length==0?null:args[0]);return null;
        }
    }

    internal static class TestRunnerOps
    {
        const string Key="TimingPlanet.ProjectBridge.TestRunner.v1";
        const string Prefix="UnityEditor.TestTools.TestRunner.Api.";
        static JObject job;
        static ScriptableObject api;
        static object callback;
        static Type callbackType;
        static bool ticking;
        static string Stamp()=>DateTime.UtcNow.ToString("o");
        static JObject Job
        {
            get
            {
                if(job!=null)return job;
                try{job=JObject.Parse(SessionState.GetString(Key,"{}"));}catch{job=new JObject();}
                if(new[]{"queued","dispatching","running"}.Contains(job.Value<string>("state")))Finish("interrupted_unknown","Editor domain changed. Inspect Test Runner; never replay.");
                return job;
            }
        }
        internal static bool Active=>new[]{"queued","dispatching","running"}.Contains(Job.Value<string>("state"));
        static bool Unknown=>Job.Value<string>("state")=="interrupted_unknown";
        internal static bool BlocksRemote=>Active||Unknown;
        static void Save()=>SessionState.SetString(Key,Job.ToString(Newtonsoft.Json.Formatting.None));
        static void Finish(string state,string note){Job["state"]=state;Job["note"]=note;Job["finished_utc"]=Stamp();Save();}
        static Type Find(string name)=>VrchatTools.FindType(Prefix+name);
        static Type Require(string name)=>Find(name)??throw new InvalidOperationException("Unity Test Framework public API unavailable: "+name);
        static object Property(object value,string name)
        {
            if(value==null)return null;var t=value.GetType();
            var p=t.GetProperty(name,BindingFlags.Instance|BindingFlags.Public)??t.GetInterfaces().Select(i=>i.GetProperty(name)).FirstOrDefault(x=>x!=null);
            return p?.GetValue(value,null);
        }
        static string Clip(object value,int max=1024){string text=value?.ToString();return text==null?null:text.Length<=max?text:text.Substring(0,max);}
        static IEnumerable<object> Leaves(object root)
        {
            var stack=new Stack<object>();if(root!=null)stack.Push(root);int visited=0;
            while(stack.Count>0)
            {
                var node=stack.Pop();if(++visited>20000)throw new InvalidOperationException("Test tree exceeds inspection bound");
                var children=(Property(node,"Children") as IEnumerable)?.Cast<object>().Where(x=>x!=null).ToArray()??Array.Empty<object>();
                if(children.Length==0)yield return node;else foreach(var child in children.Reverse())stack.Push(child);
            }
        }
        static void Permit()
        {
            ToolCatalog.Write();
            if(!AdvancedCode.Available)throw new InvalidOperationException("Unity tests execute project code; enable trusted editor C# locally");
            if(ScriptImports.HasPending||ScenarioOps.Active||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending)throw new InvalidOperationException("Wait for scripts and scenarios to settle");
            if(Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(s=>s.isDirty||string.IsNullOrEmpty(s.path)))throw new InvalidOperationException("Save all loaded scenes before running tests");
        }
        static JObject View()
        {
            var v=(JObject)Job.DeepClone();v["available"]=Find("TestRunnerApi")!=null&&Find("ICallbacks")!=null;
            v["permission_enabled"]=AdvancedCode.Available;v["note_scope"]="Optional installed Unity Test Framework, Edit Mode only. Global callbacks require matching requested test names; not a substitute for live ClientSim.";
            return v;
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="status")return View();
            if(action=="acknowledge")
            {
                if(!Unknown||a.Value<string>("job_id")!=Job.Value<string>("job_id")||a.Value<bool?>("confirm")!=true)throw new ArgumentException("Require exact interrupted job and confirmation");
                if(!BridgeServer.AllowWrites||!AdvancedCode.Available||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Require idle Edit Mode and trusted test permission");
                // Exact confirmed API acknowledgement replaces the modal dialog.
                Cleanup();Finish("reviewed_unknown","Client acknowledged uncertain outcome; no success inferred.");return View();
            }
            if(action!="run")throw new ArgumentException("Unknown test runner action");
            Permit();if(Active||Unknown)throw new InvalidOperationException("Inspect existing test run first");
            if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Confirm selected project tests");
            if(!(a["test_names"] is JArray names)||names.Count<1||names.Count>32||names.Any(n=>n.Type!=JTokenType.String||string.IsNullOrWhiteSpace(n.Value<string>())||n.Value<string>().Length>512)||names.Values<string>().Distinct(StringComparer.Ordinal).Count()!=names.Count)throw new ArgumentException("Provide 1–32 unique exact full test names");
            Require("TestRunnerApi");Require("Filter");Require("ExecutionSettings");Require("ICallbacks");
            // Retire the preceding callback before a new job becomes visible. Even if
            // Unity's unregister fails, an old proxy must never act on the new job.
            Cleanup();
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["domain"]=BridgeServer.Domain,["state"]="queued",["requested_utc"]=Stamp(),["test_names"]=names.DeepClone()};
            Save();EditorWake.RequestDeferred();return View();
        }
        static void Cleanup()
        {
            if(callback is TestCallbackProxy proxy)proxy.Callback=null;
            if(api!=null&&callback!=null&&callbackType!=null)
                try{api.GetType().GetMethods().Single(m=>m.Name=="UnregisterCallbacks"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==1).MakeGenericMethod(callbackType).Invoke(api,new[]{callback});}catch(Exception e){Debug.LogWarning("TP-MCP test callback cleanup: "+e.GetBaseException().Message);}
            if(api!=null)UnityEngine.Object.DestroyImmediate(api);api=null;callback=null;callbackType=null;
        }
        static void OnCallback(string eventName,object result)
        {
            try
            {
                if(!Active)return;
                if(eventName=="RunStarted")
                {
                    if(Job.Value<string>("state")!="dispatching"){Finish("interrupted_unknown","Unexpected additional global test run callback");return;}
                    Job["state"]="running";Job["run_started_utc"]=Stamp();Save();return;
                }
                if(eventName!="RunFinished")return;
                if(Job.Value<string>("state")!="running"){Finish("interrupted_unknown","Run finished without a matching start callback");return;}
                var requested=((JArray)Job["test_names"]).Values<string>().ToArray();
                var rows=Leaves(result).Select(x=>new JObject{["name"]=Clip(Property(x,"FullName"),512),["status"]=Clip(Property(x,"TestStatus")),["message"]=Clip(Property(x,"Message")),["duration"]=Clip(Property(x,"Duration"))}).ToArray();
                var matching=rows.Where(x=>requested.Contains(x.Value<string>("name"),StringComparer.Ordinal)).ToArray();
                Job["results"]=new JArray(matching);
                if(rows.Length!=requested.Length||matching.Length!=requested.Length||matching.Select(x=>x.Value<string>("name")).Distinct(StringComparer.Ordinal).Count()!=requested.Length)
                {Finish("interrupted_unknown","Global callback results did not match exactly the requested test names; attribution uncertain.");return;}
                bool passed=matching.All(x=>x.Value<string>("status")=="Passed");
                Finish(passed?"passed":"failed","Observed exact selected test results. Skipped or inconclusive tests do not pass.");
            }
            catch(Exception e){Finish("interrupted_unknown","Callback inspection failed: "+e.GetBaseException().Message);}
        }
        internal static void Tick()
        {
            if(ticking)return;
            if(!Active){if(api!=null&&!Unknown)Cleanup();return;}
            EditorWake.RequestDeferred();ticking=true;
            try
            {
                if(ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,300)){Finish("interrupted_unknown","Test run timed out; inspect Unity Test Runner before acknowledging");return;}
                if(Job.Value<string>("state")!="queued")return;
                if(!ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,.5))return;
                Permit();
                var apiType=Require("TestRunnerApi");var filterType=Require("Filter");var settingsType=Require("ExecutionSettings");callbackType=Require("ICallbacks");
                var filter=Activator.CreateInstance(filterType);
                var mode=filterType.GetField("testMode")??throw new InvalidOperationException("Test mode field unavailable");
                mode.SetValue(filter,Enum.Parse(mode.FieldType,"EditMode"));
                (filterType.GetField("testNames")??throw new InvalidOperationException("Test names field unavailable")).SetValue(filter,((JArray)Job["test_names"]).Values<string>().ToArray());
                var filters=Array.CreateInstance(filterType,1);filters.SetValue(filter,0);
                var settings=Activator.CreateInstance(settingsType,new object[]{filters});
                api=ScriptableObject.CreateInstance(apiType);
                var create=typeof(DispatchProxy).GetMethods(BindingFlags.Public|BindingFlags.Static).Single(m=>m.Name=="Create"&&m.IsGenericMethodDefinition&&m.GetGenericArguments().Length==2&&m.GetParameters().Length==0);
                callback=create.MakeGenericMethod(callbackType,typeof(TestCallbackProxy)).Invoke(null,null);
                string callbackJobId=Job.Value<string>("job_id");
                ((TestCallbackProxy)callback).Callback=(eventName,result)=>{if(Job.Value<string>("job_id")==callbackJobId)OnCallback(eventName,result);};
                var register=apiType.GetMethods().Single(m=>m.Name=="RegisterCallbacks"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==2);
                var execute=apiType.GetMethod("Execute",new[]{settingsType})??throw new InvalidOperationException("TestRunnerApi.Execute unavailable");
                register.MakeGenericMethod(callbackType).Invoke(api,new object[]{callback,0});
                Job["state"]="dispatching";Job["dispatch_utc"]=Stamp();Save();
                Job["unity_run_id"]=execute.Invoke(api,new[]{settings})?.ToString();Save();
            }
            catch(Exception e){bool sent=Job.Value<string>("state")!="queued";Finish(sent?"interrupted_unknown":"failed",e.GetBaseException().Message);if(!sent)Cleanup();}
            finally{ticking=false;}
        }
    }
}
