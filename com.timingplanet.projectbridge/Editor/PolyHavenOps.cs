using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    // No Unity APIs are called by network workers. Verified downloads survive domain reload;
    // no partial network download is ever written into Assets.
    internal static class PolyHavenOps
    {
        private const string Api = "https://api.polyhaven.com/";
        private const string Credit = "Powered by Poly Haven";
        private const long MaxBytes = 96L * 1024 * 1024;
        private const int MaxMetadata = 16 * 1024 * 1024;
        private const string AssetRoot = "Assets/TP-MCP/PolyHaven";
        private static readonly string[] DownloadHosts = { "dl.polyhaven.org", "dl.polyhaven.com", "cdn.polyhaven.com" };
        private static readonly Dictionary<string, JObject> CatalogCache = new Dictionary<string, JObject>();
        private static readonly Dictionary<string, DateTime> CacheTime = new Dictionary<string, DateTime>();
        private static readonly List<Job> Jobs = new List<Job>();
        private static string Pref => "TimingPlanet.ProjectBridge." + Application.dataPath + ".polyhaven";
        internal static bool Enabled { get => EditorPrefs.GetBool(Pref, false); set => EditorPrefs.SetBool(Pref, value); }
        private sealed class Result
        {
            internal JObject Data;
            internal Dictionary<string, byte[]> Payload;
        }
        private sealed class Job
        {
            internal string Id, Kind, State = "running", Error;
            internal DateTime QueuedAt;
            internal Task<Result> Task;
            internal JObject Data;
            internal Dictionary<string, byte[]> Payload;
        }
        internal static JObject Summary() => new JObject {
            ["provider"]="Poly Haven", ["credit"]=Credit, ["enabled"]=Enabled,
            ["license"]="CC0", ["website"]="https://polyhaven.com/", ["max_download_bytes"]=MaxBytes,
            ["resolutions"]=new JArray("1k","2k"), ["job_scope"]="verified staged downloads survive domain reload; interrupted imports are never replayed"
        };
        private const string ReloadKey = "TimingPlanet.ProjectBridge.PolyHaven.Reload.v1";
        private static string StageRoot => Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "TPMCP-PolyHaven");
        static PolyHavenOps()
        {
            RestoreDownload();
            AssemblyReloadEvents.beforeAssemblyReload += SaveDownload;
        }
        internal static bool NeedsPump => Jobs.Any(j => j.State=="running" || j.State=="import_queued");
        internal static void Pump()
        {
            Poll();
            var j=Jobs.FirstOrDefault(x=>x.State=="import_queued");
            if(j==null || (DateTime.UtcNow-j.QueuedAt).TotalSeconds<1)return;
            try { RequireImport(); Import(j); }
            catch(Exception e) { j.State="import_failed"; j.Error=e.Message; j.Payload=null; }
        }
        // Persist only the bounded, verified download and its job ID across a Unity domain reload.
        // Running network jobs and partially executed imports are never automatically replayed.
        private static void SaveDownload()
        {
            Poll();
            var j=Jobs.LastOrDefault(x=>x.Kind=="download"||x.Kind=="acquire");
            if(j==null)return;
            var record=new JObject { ["id"]=j.Id,["state"]=j.State,["data"]=j.Data?.DeepClone(),["error"]=j.Error };
            string stage=null;
            try
            {
                if(j.Payload!=null && (j.State=="ready"||j.State=="import_queued"))
                {
                    stage=Guid.NewGuid().ToString("N");
                    string dir=Path.Combine(StageRoot,stage); Directory.CreateDirectory(dir);
                    var files=(JArray)j.Data["files"];
                    if(files.Count>32 || j.Payload.Values.Sum(b=>(long)b.Length)>MaxBytes)throw new IOException("Staged download exceeds bounds");
                    for(int i=0;i<files.Count;i++)
                    {
                        var bytes=j.Payload[SafeRelative(files[i].Value<string>("path"))];
                        if(bytes.LongLength!=files[i].Value<long>("bytes")||Sha256(bytes)!=files[i].Value<string>("sha256"))throw new IOException("Staged payload integrity failure");
                        using(var f=new FileStream(Path.Combine(dir,i+".bin"),FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
                    }
                    record["stage"]=stage;
                }
                else if(j.State=="running"||j.State=="importing") { record["state"]="import_failed"; record["error"]="Interrupted by reload; inspect job and any partial destination before retrying."; }
            }
            catch(Exception e) { record["state"]="import_failed"; record["error"]="Could not preserve staged download: "+e.Message; if(stage!=null)CleanStage(stage); }
            SessionState.SetString(ReloadKey,record.ToString(Newtonsoft.Json.Formatting.None));
        }
        private static void CleanStage(string stage)
        {
            if(!Regex.IsMatch(stage??"", @"\A[a-f0-9]{32}\z"))return;
            try { string dir=Path.Combine(StageRoot,stage); if(!Directory.Exists(dir))return; for(int i=0;i<32;i++)File.Delete(Path.Combine(dir,i+".bin")); Directory.Delete(dir,false); } catch { /* Leave unexpected files untouched. */ }
        }
        private static void RestoreDownload()
        {
            string json=SessionState.GetString(ReloadKey,""); if(string.IsNullOrEmpty(json))return;
            SessionState.EraseString(ReloadKey);
            Job j=null; string stage=null;
            try
            {
                var record=JObject.Parse(json); stage=record.Value<string>("stage");
                j=new Job { Id=record.Value<string>("id"),Kind="download",State=record.Value<string>("state"),Data=record["data"] as JObject,Error=record.Value<string>("error"),QueuedAt=DateTime.UtcNow };
                Jobs.Add(j);
                if(j.State!="ready"&&j.State!="import_queued")return;
                if(!Regex.IsMatch(stage??"", @"\A[a-f0-9]{32}\z"))throw new IOException("Missing staged download");
                var files=(JArray)j.Data["files"]; if(files.Count>32)throw new IOException("Too many staged files");
                var payload=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase); long total=0;
                for(int i=0;i<files.Count;i++)
                {
                    string path=Path.Combine(StageRoot,stage,i+".bin"); long length=files[i].Value<long>("bytes");
                    if(length<=0||length>MaxBytes-total||new FileInfo(path).Length!=length)throw new IOException("Staged payload size mismatch");
                    var bytes=File.ReadAllBytes(path); if(bytes.LongLength!=length||Sha256(bytes)!=files[i].Value<string>("sha256"))throw new IOException("Staged payload integrity failure");
                    total+=length; payload.Add(SafeRelative(files[i].Value<string>("path")),bytes);
                }
                j.Payload=payload;
                if(j.State=="import_queued")EditorWake.RequestDeferred();
            }
            catch(Exception e) { if(j!=null){j.State="import_failed";j.Error="Reload recovery failed: "+e.Message;j.Payload=null;} }
            finally { if(stage!=null)CleanStage(stage); }
        }
        private static void RequireNetwork() { if (!Enabled) throw new InvalidOperationException("Enable Poly Haven network access in TP-MCP > Control Center > Permissions first."); }
        private static void RequireImport() { RequireNetwork(); ToolCatalog.Write(); if (EditorApplication.isUpdating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Wait for idle Edit Mode before importing."); }
        private static string Slug(string value)
        {
            if (!Regex.IsMatch(value ?? "", @"\A[a-z0-9][a-z0-9_-]{0,99}\z")) throw new ArgumentException("Invalid Poly Haven asset ID");
            return value;
        }
        private static string Type(JObject a) => a.Value<string>("asset_type") ?? "textures";
        private static string Resolution(JObject a) => a.Value<string>("resolution") ?? "1k";
        private static bool Confirm(JObject a) => a.Value<bool?>("confirm") == true;
        private static void Poll()
        {
            foreach (var j in Jobs.Where(x => x.State == "running" && x.Task.IsCompleted))
            {
                if (j.Task.Status == TaskStatus.RanToCompletion)
                {
                    var result = j.Task.Result; j.Data = result.Data; j.Payload = result.Payload; j.State = "ready";if(j.Kind=="acquire"){j.Kind="download";j.State="import_queued";j.QueuedAt=DateTime.UtcNow;EditorWake.RequestDeferred();}
                }
                else { j.Error = j.Task.Exception?.GetBaseException().Message ?? "Network job interrupted"; j.State = "failed"; }
                j.Task = null;
            }
        }
        internal static JObject CompactDownloadResult(JObject data)
        {
            if(data==null)return null;
            var result=(JObject)data.DeepClone();
            if(result["files"] is JArray files){result["file_count"]=files.Count;result.Remove("files");}
            return result;
        }
        private static JObject View(Job j,bool full=false,bool inventory=false)
        {
            JObject result=null;
            if(full||!inventory)
                result=full||j.Kind!="download"?(JObject)j.Data?.DeepClone():CompactDownloadResult(j.Data);
            else if(j.Data!=null)
            {
                result=new JObject();
                foreach(string key in new[]{"asset_id","asset_type","resolution","destination","partial_destination","total_bytes","note","warnings","provenance_path"})
                    if(j.Data[key]!=null)result[key]=j.Data[key].DeepClone();
            }
            return new JObject{["job_id"]=j.Id,["kind"]=j.Kind,["state"]=j.State,["credit"]=Credit,["error"]=j.Error,["result"]=result,["staged_bytes"]=j.Payload?.Values.Sum(b=>(long)b.Length)??0};
        }
        private static Job Find(JObject a)
        {
            string id = ToolCatalog.Required(a,"job_id");
            return Jobs.FirstOrDefault(j=>j.Id==id) ?? throw new ArgumentException("Unknown job in current domain; inspect jobs or start a new request.");
        }
        private static JObject Start(string kind, Func<Result> work)
        {
            if (Jobs.Any(j=>j.State=="running")) throw new InvalidOperationException("A Poly Haven network job is already running; poll jobs first.");
            while (Jobs.Count >= 16)
            {
                var old = Jobs.FirstOrDefault(j=>j.Payload==null && j.State!="running");
                if(old==null)throw new InvalidOperationException("Discard an inactive job first."); Jobs.Remove(old);
            }
            var job = new Job { Id=Guid.NewGuid().ToString("N"), Kind=kind, Task=Task.Run(work) };
            Jobs.Add(job); EditorWake.RequestDeferred(); return View(job);
        }
        internal static JObject Run(string action, JObject a)
        {
            Poll();
            if(action=="status")return Summary();
            if(action=="jobs")return new JObject{["credit"]=Credit,["jobs"]=new JArray(Jobs.Select(j=>View(j,a.Value<string>("response_detail")=="full",true)))};
            if(action=="job")return View(Find(a),a.Value<string>("response_detail")=="full");
            if(action=="discard") { var j=Find(a); if(j.State=="running"||j.State=="import_queued"||j.State=="importing")throw new InvalidOperationException("Wait for the running job to finish."); Jobs.Remove(j); return new JObject{["discarded"]=true,["job_id"]=j.Id}; }
            RequireNetwork();
            if(action=="search")
            {
                string type=Type(a), query=(a.Value<string>("query")??"").Trim().ToLowerInvariant();
                if(query.Length>100)throw new ArgumentException("Query exceeds 100 characters");
                int limit=ToolCatalog.Limit(a,20,100), offset=a.Value<int?>("offset")??0;
                if(offset<0 || offset>10000)throw new ArgumentException("Invalid offset");
                return Start("search",()=>new Result{Data=Search(type,query,offset,limit)});
            }
            if(action=="info" || action=="plan")
            {
                string id=Slug(ToolCatalog.Required(a,"asset_id")), type=Type(a), res=Resolution(a);
                return Start(action,()=>new Result{Data=action=="info"?Info(id):Plan(id,type,res)});
            }
            if(action=="acquire")
            {
                RequireImport();if(!Confirm(a))throw new ArgumentException("confirm=true required for planning, downloading and importing the specified asset");
                if(Jobs.Any(j=>j.Payload!=null||j.State=="importing"||j.State=="import_queued"))throw new InvalidOperationException("Import or discard the existing staged download first.");
                string id=Slug(ToolCatalog.Required(a,"asset_id")),type=Type(a),res=Resolution(a);
                return Start("acquire",()=>Download(Plan(id,type,res)));
            }
            if(action=="download")
            {
                RequireImport(); if(!Confirm(a))throw new ArgumentException("Review a ready plan first; confirm=true is required.");
                var plan=Find(a); if(plan.Kind!="plan"||plan.State!="ready")throw new ArgumentException("Use a ready plan job ID.");
                if(Jobs.Any(j=>j.Payload!=null))throw new InvalidOperationException("Import or discard the existing staged download first.");
                var snapshot=(JObject)plan.Data.DeepClone();
                return Start("download",()=>Download(snapshot));
            }
            if(action=="import")
            {
                RequireImport(); if(!Confirm(a))throw new ArgumentException("confirm=true required to import staged assets.");
                var j=Find(a); if(j.Kind!="download"||j.State!="ready"||j.Payload==null)throw new ArgumentException("Use a ready download job ID.");
                j.State="import_queued"; j.QueuedAt=DateTime.UtcNow;
                EditorWake.RequestDeferred();
                return View(j,a.Value<string>("response_detail")=="full");
            }
            throw new ArgumentException("Unknown Poly Haven action");
        }
        private static Uri ValidUrl(string value, bool api)
        {
            if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||
                !(api?uri.Host=="api.polyhaven.com":DownloadHosts.Contains(uri.Host,StringComparer.OrdinalIgnoreCase)))throw new InvalidOperationException("Unexpected Poly Haven HTTPS host or URL");
            return uri;
        }
        private static byte[] Fetch(string url, long max, bool api, Stopwatch budget)
        {
            Uri uri=ValidUrl(url,api);
            if(max<1||max>MaxBytes)throw new ArgumentException("Invalid download size limit");
            // Follow only explicitly allowlisted HTTPS redirects. No cookies or credentials.
            for(int redirects=0;redirects<=3;redirects++)
            {
                if(budget.Elapsed.TotalSeconds>120)throw new TimeoutException("Poly Haven job exceeded time budget");
                var req=(HttpWebRequest)WebRequest.Create(uri); req.UserAgent="TP-MCP/"+BridgeServer.Version; req.AllowAutoRedirect=false;
                req.Timeout=15000; req.ReadWriteTimeout=15000; req.AutomaticDecompression=DecompressionMethods.None;
                using(var response=(HttpWebResponse)req.GetResponse())
                {
                    int status=(int)response.StatusCode;
                    if(status>=300 && status<400)
                    {
                        string location=response.Headers["Location"]; if(string.IsNullOrEmpty(location))throw new InvalidOperationException("Redirect missing location");
                        uri=ValidUrl(new Uri(uri,location).AbsoluteUri,api); continue;
                    }
                    if(status!=200)throw new InvalidOperationException("Unexpected HTTP status "+status);
                    if(response.ContentLength>max)throw new InvalidOperationException("Response exceeds byte limit");
                    using(var stream=response.GetResponseStream())using(var output=new MemoryStream())
                    {
                        byte[] buffer=new byte[65536]; int read;
                        while((read=stream.Read(buffer,0,buffer.Length))>0)
                        {
                            if(budget.Elapsed.TotalSeconds>120)throw new TimeoutException("Poly Haven job exceeded time budget");
                            if(output.Length+read>max)throw new InvalidOperationException("Response exceeds byte limit"); output.Write(buffer,0,read);
                        }
                        return output.ToArray();
                    }
                }
            }
            throw new InvalidOperationException("Too many redirects");
        }
        private static JObject Get(string endpoint, Stopwatch budget) => JObject.Parse(Encoding.UTF8.GetString(Fetch(Api+endpoint,MaxMetadata,true,budget)));
        private static JObject Info(string id)
        {
            var result=Get("info/"+id,Stopwatch.StartNew());
            return new JObject{["asset_id"]=id,["credit"]=Credit,["license"]="CC0",["page_url"]="https://polyhaven.com/a/"+id,["metadata"]=result};
        }
        private static JObject Search(string type,string query,int offset,int limit)
        {
            if(!CatalogCache.TryGetValue(type,out var catalog)||DateTime.UtcNow-CacheTime[type]>TimeSpan.FromMinutes(10))
            { catalog=Get("assets?t="+type,Stopwatch.StartNew()); CatalogCache[type]=catalog; CacheTime[type]=DateTime.UtcNow; }
            string[] terms=query.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
            var matches=catalog.Properties().Where(p=>p.Value is JObject && Regex.IsMatch(p.Name,@"\A[a-z0-9][a-z0-9_-]{0,99}\z"))
                .Where(p=>terms.All(term=>(p.Name+" "+p.Value["name"]+" "+p.Value["tags"]+" "+p.Value["categories"]+" "+p.Value["category"]).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
                .OrderByDescending(p=>p.Value.Value<long?>("download_count")??0).ThenBy(p=>p.Name,StringComparer.Ordinal).ToArray();
            return new JObject{["credit"]=Credit,["license"]="CC0",["asset_type"]=type,["query"]=query,["limit"]=limit,["total"]=matches.Length,["offset"]=offset,["results"]=new JArray(matches.Skip(offset).Take(limit).Select(p=>new JObject{
                ["asset_id"]=p.Name,["name"]=p.Value["name"]?.DeepClone(),["page_url"]="https://polyhaven.com/a/"+p.Name,["thumbnail_url"]=p.Value["thumbnail_url"]?.DeepClone(),["categories"]=p.Value["categories"]?.DeepClone(),["authors"]=p.Value["authors"]?.DeepClone(),["max_resolution"]=p.Value["max_resolution"]?.DeepClone()}))};
        }
        private static string SafeRelative(string path)
        {
            if(string.IsNullOrEmpty(path)||path.Length>200||path.Contains("\\")||path.Split('/').Any(p=>!Regex.IsMatch(p,@"\A[a-zA-Z0-9_-][a-zA-Z0-9_.-]*\z")||p.EndsWith(".")||Regex.IsMatch(p.Split('.')[0],@"\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z",RegexOptions.IgnoreCase)))throw new InvalidOperationException("Unsafe dependency path");
            if(!new[]{".jpg",".jpeg",".png",".exr",".hdr",".fbx"}.Contains(Path.GetExtension(path).ToLowerInvariant()))throw new InvalidOperationException("Unsupported dependency file type"); return path;
        }
        private static void Add(JArray files,JObject record,string path,string role)
        {
            if(record==null)throw new InvalidOperationException("Requested format is not available: "+role);
            string url=record.Value<string>("url"), md5=record.Value<string>("md5"); long size=record.Value<long?>("size")??0;
            ValidUrl(url,false); path=SafeRelative(path);
            if(size<=0||size>MaxBytes||!Regex.IsMatch(md5??"",@"\A[0-9a-fA-F]{32}\z"))throw new InvalidOperationException("Missing or invalid file integrity metadata: "+role);
            if(files.Any(f=>string.Equals(f.Value<string>("path"),path,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Duplicate destination path");
            files.Add(new JObject{["path"]=path,["role"]=role,["url"]=url,["bytes"]=size,["md5"]=md5.ToLowerInvariant()});
        }
        private static JObject Format(JToken tree,string res,params string[] formats)
        {
            var level=(tree as JObject)?.GetValue(res,StringComparison.OrdinalIgnoreCase) as JObject; if(level==null)return null;
            foreach(string ext in formats)if(level.GetValue(ext,StringComparison.OrdinalIgnoreCase) is JObject f)return f; return null;
        }
        private static string FileName(JObject file) => SafeRelative(Path.GetFileName(ValidUrl(file.Value<string>("url"),false).AbsolutePath));
        private static JObject TextureMap(JObject tree,string res,params string[] aliases)
        {
            foreach(var alias in aliases)
            {
                var file=Format(tree.GetValue(alias,StringComparison.OrdinalIgnoreCase),res,"png","jpg","jpeg","exr");
                if(file!=null)return file;
            }
            return null;
        }
        private static JObject MapInventory(JObject tree,string res)
        {
            var output=new JObject();
            foreach(var map in tree.Properties().Take(40))
            {
                var levels=map.Value as JObject;
                var formats=levels?.GetValue(res,StringComparison.OrdinalIgnoreCase) as JObject;
                output[map.Name]=new JObject{["resolutions"]=new JArray(levels?.Properties().Select(p=>p.Name).Take(20).ToArray()??Array.Empty<string>()),["formats_at_requested_resolution"]=new JArray(formats?.Properties().Select(p=>p.Name).Take(20).ToArray()??Array.Empty<string>())};
            }
            return output;
        }
        private static JObject Plan(string id,string type,string res)
        {
            var clock=Stopwatch.StartNew(); var info=Get("info/"+id,clock); var tree=Get("files/"+id,clock); var files=new JArray();
            if(type=="hdris")
            {
                var f=Format(tree["hdri"],res,"hdr","exr"); if(f==null)throw new InvalidOperationException("Requested HDRI resolution not available"); Add(files,f,FileName(f),"hdri");
            }
            else if(type=="textures")
            {
                var maps=new Dictionary<string,string[]>{
                    ["diff"]=new[]{"diff","diffuse","albedo","base_color","basecolor","base colour","base color"},
                    ["nor_gl"]=new[]{"nor_gl","normal_gl","normal_opengl","normal opengl","normal (opengl)"},
                    ["ao"]=new[]{"ao","ambient_occlusion","ambient occlusion"},
                    ["rough"]=new[]{"rough","roughness"},["metal"]=new[]{"metal","metallic","metalness"},
                    ["disp"]=new[]{"disp","displacement","height"}};
                foreach(var map in maps)
                { var f=TextureMap(tree,res,map.Value); if(f!=null)Add(files,f,FileName(f),map.Key); }
                if(!files.Any(f=>f.Value<string>("role")=="diff"))throw new InvalidOperationException("No supported diffuse map at "+res+"; available map keys, resolutions and formats: "+MapInventory(tree,res).ToString(Newtonsoft.Json.Formatting.None));
            }
            else if(type=="models")
            {
                var f=Format(tree["fbx"],res,"fbx"); if(f==null)throw new InvalidOperationException("No native FBX at requested resolution; glTF/Blend/USD import is not supported in this version");
                Add(files,f,FileName(f),"model");
                if(f["include"] is JObject includes)foreach(var dep in includes.Properties())
                { string relative=SafeRelative(dep.Name); if(Path.GetExtension(relative).Equals(".fbx",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Nested FBX dependencies are unsupported"); Add(files,dep.Value as JObject,relative,"model_dependency"); }
            }
            else throw new ArgumentException("Unsupported asset type");
            long total=files.Sum(f=>f.Value<long>("bytes")); if(files.Count>32||total>MaxBytes)throw new InvalidOperationException("Plan exceeds file count or 96 MiB limit; select lower resolution");
            return new JObject{["asset_id"]=id,["asset_type"]=type,["resolution"]=res,["credit"]=Credit,["license"]="CC0",["page_url"]="https://polyhaven.com/a/"+id,["authors"]=info["authors"]?.DeepClone(),["files"]=files,["total_bytes"]=total,["destination"]=AssetRoot+"/"+id+"_"+res,["note"]="Review this plan before download. No files written yet."};
        }
        private static string Md5(byte[] data) { using(var hash=MD5.Create())return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant(); }
        private static string Sha256(byte[] data) { using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant(); }
        private static Result Download(JObject plan)
        {
            var payload=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase); var clock=Stopwatch.StartNew();
            foreach(var f in (JArray)plan["files"])
            {
                long length=f.Value<long>("bytes"); var data=Fetch(f.Value<string>("url"),length,false,clock);
                if(data.LongLength!=length||Md5(data)!=f.Value<string>("md5"))throw new InvalidOperationException("File size/checksum mismatch: "+f.Value<string>("path"));
                f["sha256"]=Sha256(data); payload.Add(f.Value<string>("path"),data);
            }
            plan["note"]="All planned files verified; staged in memory. Import explicitly in idle Edit Mode."; return new Result{Data=plan,Payload=payload};
        }
        private static void EnsureFolder(string path)
        {
            if(AssetDatabase.IsValidFolder(path))return;
            string parent=Path.GetDirectoryName(path).Replace('\\','/'); EnsureFolder(parent);
            if(Directory.Exists(Full(path))||File.Exists(Full(path))||File.Exists(Full(path)+".meta"))throw new InvalidOperationException("Existing path is not a registered Unity folder: "+path);
            string guid=AssetDatabase.CreateFolder(parent,Path.GetFileName(path));
            if(string.IsNullOrEmpty(guid)||AssetDatabase.GUIDToAssetPath(guid)!=path)throw new InvalidOperationException("Cannot create exact folder: "+path);
        }
        private static string Full(string path) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath),path));
        private static JObject Import(Job j)
        {
            var plan=j.Data; string dest=plan.Value<string>("destination");
            EditorOps.AssetPath(new JObject{["path"]=dest},"path",null);
            if(Directory.Exists(Full(dest))||File.Exists(Full(dest))||File.Exists(Full(dest)+".meta"))throw new InvalidOperationException("Destination already exists; inspect existing assets. No overwrite: "+dest);
            foreach(var f in (JArray)plan["files"])
            { var bytes=j.Payload[SafeRelative(f.Value<string>("path"))]; if(bytes.LongLength!=f.Value<long>("bytes")||Sha256(bytes)!=f.Value<string>("sha256"))throw new InvalidOperationException("Staged payload integrity failure"); }
            j.State="importing";
            var imported=new JArray(); var warnings=new JArray();
            try
            {
                EnsureFolder(AssetRoot);
                // New destination only, never overwrite. Write files before asking Unity to import.
                AssetDatabase.DisallowAutoRefresh();
                try
                {
                    if(Directory.Exists(Full(dest))||File.Exists(Full(dest))||File.Exists(Full(dest)+".meta"))throw new IOException("Destination appeared during import");
                    Directory.CreateDirectory(Full(dest));
                    foreach(var pair in j.Payload)
                    {
                        string path=dest+"/"+SafeRelative(pair.Key); EditorOps.AssetPath(new JObject{["path"]=path},"path",null);
                        Directory.CreateDirectory(Path.GetDirectoryName(Full(path)));
                        using(var output=new FileStream(Full(path),FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(pair.Value,0,pair.Value.Length);
                    }
                    var provenance=(JObject)plan.DeepClone(); provenance["imported_utc"]=DateTime.UtcNow.ToString("o");
                    var record=Encoding.UTF8.GetBytes(provenance.ToString()); using(var output=new FileStream(Full(dest+"/TPMCP-provenance.json"),FileMode.CreateNew))output.Write(record,0,record.Length);
                }
                finally{AssetDatabase.AllowAutoRefresh();}
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var textures=new Dictionary<string,Texture2D>();
                foreach(var f in (JArray)plan["files"])
                {
                    string path=dest+"/"+f.Value<string>("path"), role=f.Value<string>("role");
                    if(AssetImporter.GetAtPath(path) is TextureImporter ti)
                    {
                        if(role=="nor_gl")ti.textureType=TextureImporterType.NormalMap;
                        else if(new[]{"ao","rough","metal","disp","hdri"}.Contains(role))ti.sRGBTexture=false;
                        ti.maxTextureSize=plan.Value<string>("resolution")=="1k"?1024:2048; ti.SaveAndReimport();
                        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path); if(texture!=null)textures[role]=texture;
                    }
                    var asset=AssetDatabase.LoadMainAssetAtPath(path); if(asset==null)throw new InvalidOperationException("Unity did not load: "+path); else imported.Add(EditorOps.Info(asset));
                }
                string type=plan.Value<string>("asset_type");
                if(type=="textures")
                {
                    try{Texture2D Map(string role)=>textures.TryGetValue(role,out var tex)?tex:null;
                        var reconstructed=MaterialReconstruction.Create(dest+"/TPMCP-material.mat",Map("diff"),Map("nor_gl"),Map("ao"),Map("rough"),Map("metal"));
                        j.Data["material_reconstruction"]=reconstructed;foreach(var path in reconstructed["created_paths"].Values<string>()){var asset=AssetDatabase.LoadMainAssetAtPath(path);if(asset!=null)imported.Add(EditorOps.Info(asset));}
                        if(textures.ContainsKey("disp"))warnings.Add("Displacement retained separately; no automatic parallax or geometric displacement.");
                    }catch(Exception ex){warnings.Add("PBR material reconstruction failed; imported source maps retained: "+ex.Message);}
                }
                else if(type=="hdris")
                {
                    var shader=Shader.Find("Skybox/Panoramic");
                    if(shader==null||!textures.ContainsKey("hdri"))warnings.Add("Skybox not generated: shader or primary texture missing");
                    else{var material=new Material(shader);material.SetTexture("_MainTex",textures["hdri"]);if(material.HasProperty("_Mapping"))material.SetFloat("_Mapping",1);if(material.HasProperty("_ImageType"))material.SetFloat("_ImageType",0);
                        string materialPath=dest+"/TPMCP-material.mat";if(File.Exists(Full(materialPath))||File.Exists(Full(materialPath)+".meta")){Object.DestroyImmediate(material);throw new IOException("Material destination already exists");}AssetDatabase.CreateAsset(material,materialPath);AssetDatabase.SaveAssetIfDirty(material);imported.Add(EditorOps.Info(material));}
                }
                else
                {
                    try{var reconstructed=MaterialReconstruction.TryModel(dest,(JArray)plan["files"],warnings);if(reconstructed!=null){j.Data["material_reconstruction"]=reconstructed;foreach(var path in reconstructed["material_result"]["created_paths"].Values<string>().Concat(new[]{reconstructed["prefab_result"]["prefab"].Value<string>("path")})){var asset=AssetDatabase.LoadMainAssetAtPath(path);if(asset!=null)imported.Add(EditorOps.Info(asset));}}else warnings.Add("Original FBX retains Unity default material mapping; use model_materials for explicit assignments.");}
                    catch(Exception ex){warnings.Add("Model reconstruction failed; original FBX retained. Inspect partial generated assets before retrying: "+ex.Message);}
                }
                j.State=warnings.Count==0?"imported":"imported_with_warnings"; j.Data["imported_assets"]=imported; j.Data["warnings"]=warnings; j.Data["provenance_path"]=dest+"/TPMCP-provenance.json";
                j.Data["note"]="Import completed; inspect warnings. No scene placement or lighting changes performed.";
            }
            catch(Exception e){j.State="import_failed";j.Error=e.Message;j.Data["partial_destination"]=dest;j.Data["imported_assets"]=imported;j.Data["warnings"]=warnings;j.Data["note"]="Inspect partial destination manually; no automatic deletion or retry.";}
            finally{j.Payload=null;}
            return View(j);
        }
    }
}
