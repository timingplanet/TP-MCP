using System;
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
                if(state=="searching"||state=="search_timeout_waiting"||state=="planned"||state=="queued"){job["state"]="canceled_before_dispatch";job["note"]="Domain changed; plan not reusable.";Save();}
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
            var registry=p.registry;
            return p.source==PackageSource.Registry&&registry!=null&&DeveloperWorkflowPolicy.IsOfficialRegistry(registry.isDefault,registry.url);
        }
        static JObject Row(PackageInfo p)=>new JObject{["name"]=p.name,["version"]=p.version,["source"]=p.source.ToString(),["official_registry"]=Official(p),["protected"]=Protected(p.name),["dependencies"]=new JArray(p.dependencies.Select(d=>new JObject{["name"]=d.name,["version"]=d.version}))};
        static void Permit(bool clean)
        {
            if(!BridgeServer.AllowPackageChanges||!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable package changes, scene writes and source edits locally");
            if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending||OptionalLightingOps.BlocksWrites()||ScriptImports.HasPending||TestRunnerOps.BlocksRemote||ScenarioOps.Active)throw new InvalidOperationException("Wait for idle Edit Mode, imports and bakes");
            if(clean&&Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(s=>s.isDirty||string.IsNullOrEmpty(s.path)))throw new InvalidOperationException("Save all open scenes before package changes");
        }
        static void AvailableForPlan()
        {
            Permit(false);
            if(IsActive||Job.Value<string>("state")=="searching"||Job.Value<string>("state")=="search_timeout_waiting"||Job.Value<string>("state")=="interrupted_unknown")throw new InvalidOperationException("Inspect existing package job first");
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
                if((add!=null&&!add.IsCompleted)||(remove!=null&&!remove.IsCompleted))throw new InvalidOperationException("UPM request still active; wait for completion");
                if(Job.Value<string>("state")!="interrupted_unknown"||Job.Value<string>("job_id")!=ToolCatalog.Required(a,"job_id")||a.Value<bool?>("confirm")!=true)throw new ArgumentException("Inspect the exact interrupted job and acknowledge with confirm=true");
                if(!EditorUtility.DisplayDialog("Review interrupted package change","Inspect Unity Package Manager, installed versions and Console first. Acknowledge unknown outcome? No request will be replayed.","Reviewed","Cancel"))throw new InvalidOperationException("Review canceled");
                add=null;remove=null;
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
        static bool ticking;
        internal static void Tick()
        {
            if(ticking)return;ticking=true;
            try
            {
                string state=Job.Value<string>("state");
                if(state=="queued"||state=="searching"||state=="dispatched")EditorWake.RequestDeferred();
                if(state=="searching"&&ScriptImports.Expired(Job.Value<string>("requested_utc"),DateTime.UtcNow,120)&&search!=null&&!search.IsCompleted)
                {
                    Finish("search_timeout_waiting","Registry search timed out; waiting for Unity to finish the outstanding request. Do not start another package operation.");return;
                }
                if(state=="search_timeout_waiting")
                {
                    if(search!=null&&!search.IsCompleted){EditorWake.RequestDeferred();return;}
                    search=null;Finish("failed","Expired registry search discarded. Start a new review.");return;
                }
                if(state=="searching"&&search!=null&&search.IsCompleted)
                {
                    var request=search;search=null;
                    if(request.Status!=StatusCode.Success){Finish("failed",request.Error?.message??"Registry search failed");return;}
                    var matches=request.Result.Where(p=>p.name==Job.Value<string>("package")&&p.version==Job.Value<string>("version")).ToArray();
                    if(matches.Length!=1||!Official(matches[0]))throw new InvalidOperationException("Exact official Unity registry version not verified");
                    var match=matches[0];
                    // Unity's compatible version inventory is authoritative for declared Unity compatibility.
                    var compatible=match.versions?.compatible;
                    if(compatible==null||!compatible.Contains(match.version))throw new InvalidOperationException("Requested version not listed as compatible with installed Unity");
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
                    // Local recovery copies; never include manifest contents or credentials in RPC output.
                    var backup=Path.Combine(ProjectRoot,"Library","ProjectBridge","PackageBackups",Job.Value<string>("job_id"));
                    Directory.CreateDirectory(backup);
                    foreach(string file in new[]{Manifest,Vpm,Path.Combine(ProjectRoot,"Packages","packages-lock.json")})
                        if(File.Exists(file))File.Copy(file,Path.Combine(backup,Path.GetFileName(file)),false);
                    if(Job.Value<string>("snapshot")!=Snapshot())throw new InvalidOperationException("Package graph changed during backup");
                    Job["backup_created"]=true;Job["state"]="dispatched";Job["dispatch_utc"]=Stamp();Save();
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
            finally{ticking=false;}
        }
    }
}
