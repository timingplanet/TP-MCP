using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    // Main-thread, time-sliced saved AssetDatabase observations. Never starts imports or writes assets.
    internal static class DependencyScan
    {
        const string Key="TimingPlanet.ProjectBridge.DependencyScan.v1";
        static JObject job;
        static string[] candidates;
        static readonly List<JObject> matches=new List<JObject>();
        static int cursor;
        static double started,nextSave;
        static bool ticking;
        static JObject Job
        {
            get
            {
                if(job!=null)return job;
                try{job=JObject.Parse(SessionState.GetString(Key,"{}"));}catch{job=new JObject();}
                if(job.Value<string>("state")=="running"||job.Value<string>("state")=="queued")Finish("interrupted","Editor domain changed; scan not resumed");
                return job;
            }
        }
        static DependencyScan(){EditorApplication.projectChanged+=()=>{if(Active)Finish("interrupted","Project changed during scan; start a fresh scan");else if(Job.Value<string>("state")=="completed"&&Job.Value<string>("domain")==BridgeServer.Domain)Finish("stale","Project changed after completion; retained results are historical. Start a fresh scan.");};}
        internal static bool Active=>Job.Value<string>("state")=="running"||Job.Value<string>("state")=="queued";
        static void Save()=>SessionState.SetString(Key,Job.ToString(Newtonsoft.Json.Formatting.None));
        static void Finish(string state,string note)
        {
            Job["state"]=state;Job["note"]=note;Job["finished_utc"]=DateTime.UtcNow.ToString("o");Save();candidates=null;
        }
        static JObject View(JObject a)
        {
            var r=(JObject)Job.DeepClone();
            if(a["job_id"]!=null&&a.Value<string>("job_id")!=r.Value<string>("job_id"))throw new ArgumentException("Scan job ID changed");
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,200,1000);
            r["offset"]=offset;r["references"]=new JArray(matches.Skip(offset).Take(limit).Select(x=>x.DeepClone()));
            r["results_available_in_domain"]=matches.Count;r["next_offset"]=offset+r["references"].Count();
            r["results_retained"]=r.Value<string>("domain")==BridgeServer.Domain;
            r["stale"]=r.Value<string>("state")=="stale"||!r.Value<bool>("results_retained");
            r["complete"]=r.Value<string>("state")=="completed"&&r.Value<bool>("results_retained");
            r["note_scope"]="Saved direct or transitive Assets dependencies; no package dependents, dirty edits or dynamic references. Not a transactional snapshot. Results retained only in this domain; completed results become stale on project change. Progress is live in this domain and periodically persisted.";
            return r;
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="reverse_scan_status")return View(a);
            if(action=="reverse_scan_cancel")
            {
                if(!Active||a.Value<string>("job_id")!=Job.Value<string>("job_id"))throw new ArgumentException("Exact active scan job ID required");
                Finish("canceled","Stopped before scanning remaining candidates");return View(a);
            }
            if(Active)throw new InvalidOperationException("A reverse scan is already active; inspect reverse_scan_status");
            AssetWorkflow.StableInspection();
            string path=EditorOps.AssetPath(a,"path",null),guid=AssetDatabase.AssetPathToGUID(path);
            if(string.IsNullOrEmpty(guid)||AssetDatabase.IsValidFolder(path)||AssetDatabase.LoadMainAssetAtPath(path)==null)throw new ArgumentException("Existing single asset required");
            candidates=AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&p!=path&&!AssetDatabase.IsValidFolder(p)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            if(candidates.Length>100000){candidates=null;throw new InvalidOperationException("Scan exceeds 100000 asset bound");}
            matches.Clear();cursor=0;started=EditorApplication.timeSinceStartup;nextSave=started+.5;
            job=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["state"]="queued",["domain"]=BridgeServer.Domain,["path"]=path,["guid"]=guid,["recursive"]=a.Value<bool?>("recursive")==true,["candidate_total"]=candidates.Length,["scanned"]=0,["match_count"]=0,["requested_utc"]=DateTime.UtcNow.ToString("o")};
            Save();EditorWake.RequestDeferred();return View(new JObject());
        }
        internal static void Tick()
        {
            if(ticking||!Active)return;
            EditorWake.RequestDeferred();
            if(EditorApplication.timeSinceStartup-started>180){Finish("timed_out","Scan exceeded 180 seconds; partial results only");return;}
            if(EditorApplication.isPlayingOrWillChangePlaymode||PlayTransitions.Pending){Finish("interrupted","Play Mode transition");return;}
            if(EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            ticking=true;
            try
            {
                string path=Job.Value<string>("path");
                if(AssetDatabase.AssetPathToGUID(path)!=Job.Value<string>("guid")||candidates==null){Finish("interrupted","Target identity changed");return;}
                Job["state"]="running";var clock=System.Diagnostics.Stopwatch.StartNew();int count=0;
                while(cursor<candidates.Length&&count<128&&(count==0||clock.Elapsed.TotalMilliseconds<8))
                {
                    string candidate=candidates[cursor];count++;
                    string guid=AssetDatabase.AssetPathToGUID(candidate);
                    if(string.IsNullOrEmpty(guid)){Finish("interrupted","Candidate disappeared during scan; start a fresh scan");return;}
                    if(AssetDatabase.GetDependencies(candidate,Job.Value<bool>("recursive")).Contains(path))
                        matches.Add(new JObject{["path"]=candidate,["guid"]=guid});
                    cursor++;Job["scanned"]=cursor;Job["match_count"]=matches.Count;
                    if(!Active)return;
                }
                Job["scanned"]=cursor;Job["match_count"]=matches.Count;
                if(cursor==candidates.Length)Finish("completed","All captured candidate paths scanned");
                else if(EditorApplication.timeSinceStartup>=nextSave){nextSave=EditorApplication.timeSinceStartup+.5;Save();}
            }
            catch(Exception e){Finish("failed","Partial scan: "+e.GetBaseException().Message);}
            finally{ticking=false;}
        }
    }
}
