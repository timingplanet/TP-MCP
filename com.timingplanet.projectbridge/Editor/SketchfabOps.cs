using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    // Metadata discovery and optional personal-token authentication; no model archives or asset writes.
    internal static class SketchfabOps
    {
        const string Api="https://api.sketchfab.com/v3/";
        const string Credit="Models provided by Sketchfab";
        const int MaxBytes=4*1024*1024;
        static string Pref=>"TimingPlanet.ProjectBridge."+Application.dataPath+".sketchfab";
        internal static bool Enabled { get=>EditorPrefs.GetBool(Pref,false); set=>EditorPrefs.SetBool(Pref,value); }
        sealed class Job { internal string Id,Kind,State="running",Error; internal Task<JObject> Task; internal JObject Result; }
        static readonly List<Job> Jobs=new List<Job>();
        static DateTime lastRequest=DateTime.MinValue;
        static string Clip(string s,int max)=>s==null?null:s.Length>max?s.Substring(0,max):s;
        internal static JObject Summary()=>new JObject{["provider"]="Sketchfab",["credit"]=Credit,["enabled"]=Enabled,["website"]="https://sketchfab.com/",["token_configured"]=!string.IsNullOrEmpty(SketchfabCredential.Get()),["capability"]="public or authenticated metadata discovery; downloads and imports not implemented",["job_scope"]="current Unity domain"};
        static string Uid(string s){if(!Regex.IsMatch(s??"",@"\A[0-9a-fA-F]{32}\z"))throw new ArgumentException("Expected a 32-character Sketchfab model UID");return s;}
        static string SafeLink(string value){return Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&(uri.Host=="sketchfab.com"||uri.Host=="www.sketchfab.com"||uri.Host=="creativecommons.org"||uri.Host=="www.creativecommons.org")&&string.IsNullOrEmpty(uri.UserInfo)?uri.AbsoluteUri:null;}
        static JObject Fetch(string relative,string token)
        {
            var request=(HttpWebRequest)WebRequest.Create(Api+relative);request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;request.UserAgent="TP-MCP/"+BridgeServer.Version+" (TimingPlanet)";request.Accept="application/json";if(!string.IsNullOrEmpty(token))request.Headers[HttpRequestHeader.Authorization]="Token "+token;
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidOperationException("Unexpected Sketchfab response: "+response.StatusCode);
                if(response.ContentLength>MaxBytes)throw new InvalidOperationException("Sketchfab response too large");
                using(var stream=response.GetResponseStream())using(var memory=new MemoryStream()){
                    var bytes=new byte[8192];int n;while((n=stream.Read(bytes,0,bytes.Length))>0){if(memory.Length+n>MaxBytes)throw new InvalidOperationException("Sketchfab response too large");memory.Write(bytes,0,n);}
                    return JObject.Parse(Encoding.UTF8.GetString(memory.ToArray()));
                }
            }
        }
        static string ModelPage(JObject raw,string uid){var page=SafeLink(raw.Value<string>("viewerUrl"));return page!=null&&!page.Contains("/none-")?page:"https://sketchfab.com/3d-models/"+uid;}
        internal static JObject Model(JObject raw)
        {
            string uid=Uid(raw.Value<string>("uid"));var license=raw["license"] as JObject;var user=raw["user"] as JObject;
            return new JObject{["uid"]=uid,["name"]=Clip(raw.Value<string>("name"),300),["creator"]=Clip(user?.Value<string>("displayName")??user?.Value<string>("username"),300),["creator_url"]=SafeLink(user?.Value<string>("profileUrl")),["page"]=ModelPage(raw,uid),["downloadable"]=raw.Value<bool?>("isDownloadable"),["license"]=new JObject{["label"]=Clip(license?.Value<string>("label"),200),["slug"]=Clip(license?.Value<string>("slug"),100),["url"]=SafeLink(license?.Value<string>("url"))},["license_status"]=license==null?"unknown; inspect original model page":"provider metadata; review terms before reuse",["face_count"]=raw.Value<long?>("faceCount"),["vertex_count"]=raw.Value<long?>("vertexCount"),["credit"]=Credit};
        }
        static JObject Search(string query,int count,string cursor,bool downloadable,string token)
        {
            var raw=Fetch("search?type=models"+(downloadable?"&downloadable=true":"")+"&q="+Uri.EscapeDataString(query)+"&count="+count+(cursor==null?"":"&cursor="+Uri.EscapeDataString(cursor)),token);
            if(!(raw["results"] is JArray rows))throw new InvalidOperationException("Sketchfab response lacks model results");
            // Never follow provider URLs. Extract the opaque cursor only from the expected endpoint.
            string next=null;if(Uri.TryCreate(raw.Value<string>("next"),UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Host=="api.sketchfab.com"&&uri.AbsolutePath.TrimEnd('/')=="/v3/search")foreach(var field in uri.Query.TrimStart('?').Split('&'))if(field.StartsWith("cursor=",StringComparison.Ordinal))next=Uri.UnescapeDataString(field.Substring(7));
            return new JObject{["query"]=query,["limit"]=count,["downloadable_only"]=downloadable,["items"]=new JArray(rows.OfType<JObject>().Where(x=>Regex.IsMatch(x.Value<string>("uid")??"",@"\A[0-9a-fA-F]{32}\z")).Take(count).Select(Model)),["next_cursor"]=next==cursor?null:next,["credit"]=Credit,["note"]="Review license and creator attribution on the model page. No download is performed."};
        }
        static void Poll(){foreach(var j in Jobs.Where(x=>x.State=="running"&&x.Task.IsCompleted)){if(j.Task.Status==TaskStatus.RanToCompletion){j.Result=j.Task.Result;j.State="ready";}else{var ex=j.Task.Exception?.GetBaseException();var web=ex as WebException;var response=web?.Response as HttpWebResponse;j.Error=response!=null?"Sketchfab HTTP "+(int)response.StatusCode+"; check token, network permissions and service availability":"Sketchfab request failed or response was invalid; check connectivity and retry after two seconds";response?.Dispose();j.State="failed";}j.Task=null;}}
        static JObject View(Job j)=>new JObject{["job_id"]=j.Id,["kind"]=j.Kind,["state"]=j.State,["error"]=j.Error,["result"]=j.Result?.DeepClone(),["credit"]=Credit};
        static JObject Start(string kind,Func<JObject> work){if(Jobs.Any(j=>j.State=="running"))throw new InvalidOperationException("A Sketchfab request is already running; poll its job");if(DateTime.UtcNow-lastRequest<TimeSpan.FromSeconds(2))throw new InvalidOperationException("Wait two seconds between Sketchfab requests");while(Jobs.Count>=16)Jobs.RemoveAt(0);lastRequest=DateTime.UtcNow;var j=new Job{Id=Guid.NewGuid().ToString("N"),Kind=kind,Task=Task.Run(work)};Jobs.Add(j);return View(j);}
        internal static JObject Run(string action,JObject a)
        {
            Poll();if(action=="status")return Summary();if(action=="jobs")return new JObject{["jobs"]=new JArray(Jobs.Select(View)),["credit"]=Credit};if(action=="job"){var id=ToolCatalog.Required(a,"job_id");return View(Jobs.FirstOrDefault(j=>j.Id==id)??throw new ArgumentException("Unknown job in current domain"));}
            if(!Enabled)throw new InvalidOperationException("Enable Sketchfab discovery in TP-MCP > Permissions first");
            string token=SketchfabCredential.Get();
            if(action=="auth_test"){if(string.IsNullOrEmpty(token))throw new InvalidOperationException("Configure personal API token in the local TP-MCP dashboard first");return Start(action,()=>{Fetch("me",token);return new JObject{["authenticated"]=true,["note"]="Data API token accepted; this does not establish Download API access."};});}
            if(action=="info"){string uid=Uid(ToolCatalog.Required(a,"uid"));return Start(action,()=>Model(Fetch("models/"+uid,token)));}
            if(action=="search"){string query=ToolCatalog.Required(a,"query").Trim();if(query.Length==0||query.Length>200)throw new ArgumentException("Query must contain 1–200 characters");string cursor=a.Value<string>("cursor");int count=a.Value<int?>("limit")??20;if(count<1||count>24)throw new ArgumentException("limit must be 1–24");bool downloadable=a.Value<bool?>("downloadable")??true;
                if(cursor!=null&&(cursor.Length==0||cursor.Length>512||cursor.Any(char.IsControl)||!Jobs.Any(j=>j.State=="ready"&&j.Kind=="search"&&j.Result.Value<string>("next_cursor")==cursor&&j.Result.Value<string>("query")==query&&j.Result.Value<int>("limit")==count&&j.Result.Value<bool>("downloadable_only")==downloadable)))throw new ArgumentException("Invalid or expired cursor; use next_cursor from a recent search with identical query, limit and downloadable filter");
                return Start(action,()=>Search(query,count,cursor,downloadable,token));}
            throw new ArgumentException("Unknown Sketchfab action");
        }
    }
}
