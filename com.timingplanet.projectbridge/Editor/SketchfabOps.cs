using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    // Metadata discovery and explicitly authorized GLB download/import. Credentials remain local.
    internal static class SketchfabOps
    {
        const string Api="https://api.sketchfab.com/v3/";
        const string Credit="Models provided by Sketchfab";
        const int MaxBytes=4*1024*1024;
        const int MaxModelBytes=96*1024*1024;
        static string downloadAccessToken;
        internal static bool DownloadTokenConfigured=>!string.IsNullOrEmpty(downloadAccessToken);
        internal static void SetDownloadToken(string value){value=(value??"").Trim();if(value.Length<8||value.Length>4096||value.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c)))throw new ArgumentException("Enter a valid OAuth access token from an authorized Sketchfab application");downloadAccessToken=value;}
        internal static void ClearDownloadToken()=>downloadAccessToken=null;
        internal static bool ImporterInstalled()=>UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Any(p=>new[]{"com.unity.cloud.gltfast","com.atteneder.gltfast","org.khronos.unitygltf"}.Contains(p.name));
        // Credentials are selected locally and snapshotted before background work. No silent
        // fallback after a provider rejection, and no secrets in MCP parameters or result objects.
        internal static string SelectDownloadAuth(string mode,bool personal,bool oauth)
        {
            if(string.IsNullOrEmpty(mode)||mode=="auto")
            {
                if(personal)return "personal_token";
                if(oauth)return "oauth";
                throw new ArgumentException("Save your personal Sketchfab API token in the local dashboard first");
            }
            if(mode=="personal_token"&&personal||mode=="oauth"&&oauth)return mode;
            if(mode=="personal_token"||mode=="oauth")throw new ArgumentException("The selected credential is not configured in the local dashboard");
            throw new ArgumentException("auth_mode must be auto, personal_token or oauth");
        }
        internal static string AuthorizationHeader(string token,bool bearer)=>string.IsNullOrEmpty(token)?null:(bearer?"Bearer ":"Token ")+token;
        internal static bool DownloadCredentialConfigured=>!string.IsNullOrEmpty(SketchfabCredential.Get())||DownloadTokenConfigured;
        static string Pref=>"TimingPlanet.ProjectBridge."+Application.dataPath+".sketchfab";
        internal static bool Enabled { get=>EditorPrefs.GetBool(Pref,false); set=>EditorPrefs.SetBool(Pref,value); }
        sealed class Job { internal string Id,Kind,State="running",Error; internal Task<JObject> Task; internal JObject Result; internal byte[] Payload; }
        static readonly List<Job> Jobs=new List<Job>();
        static DateTime lastRequest=DateTime.MinValue;
        const string ReloadKey="TimingPlanet.ProjectBridge.Sketchfab.Reload.v1";
        static string StageRoot=>Path.Combine(Path.GetDirectoryName(Application.dataPath),"Library","TPMCP-Sketchfab");
        static SketchfabOps()
        {
            RestoreDownload();
            AssemblyReloadEvents.beforeAssemblyReload+=SaveDownload;
        }
        static string StagePath(string stage)
        {
            if(!Regex.IsMatch(stage??"",@"\A[a-f0-9]{32}\z"))throw new IOException("Invalid staged model ID");
            return Path.Combine(StageRoot,stage+".glb");
        }
        static void RejectLinkedStage(string path)
        {
            if((File.Exists(path)||Directory.Exists(path))&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked Sketchfab stage paths are unsupported");
        }
        static void CleanStage(string stage)
        {
            try{var path=StagePath(stage);RejectLinkedStage(StageRoot);RejectLinkedStage(path);File.Delete(path);}catch{ /* Leave unexpected paths untouched. */ }
        }
        internal static void VerifyStagedDownload(JObject data,byte[] bytes)
        {
            if(data==null||bytes==null||bytes.Length<24||bytes.Length>MaxModelBytes||data.Value<long?>("bytes")!=bytes.LongLength)
                throw new IOException("Staged GLB size mismatch");
            Uid(data.Value<string>("uid"));
            if(!SupportedLicense(data["license"]?.Value<string>("url"))||data.Value<bool?>("downloadable")!=true||string.IsNullOrWhiteSpace(data.Value<string>("creator")))
                throw new IOException("Staged download provenance is incomplete");
            using(var hash=System.Security.Cryptography.SHA256.Create())
            {
                var actual=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                if(actual!=data.Value<string>("sha256"))throw new IOException("Staged GLB integrity mismatch");
            }
            ValidateGlb(bytes);
        }
        // Preserve only completed reviewed payloads during a normal domain reload.
        // Credentials, signed URLs and in-flight network work are not persisted.
        static void SaveDownload()
        {
            JObject record=null;string stage=null;
            try
            {
                Poll();
                var j=Jobs.LastOrDefault(x=>x.Kind=="download"&&x.State=="ready"&&x.Payload!=null)
                    ??Jobs.LastOrDefault(x=>x.Kind=="download"&&(x.State=="running"||x.State=="importing"));
                if(j==null){SessionState.EraseString(ReloadKey);return;}
                record=new JObject{["id"]=j.Id,["state"]="interrupted",["error"]="Reload interrupted work; inspect any partial import before retrying"};
                if(j.State=="ready")
                {
                    VerifyStagedDownload(j.Result,j.Payload);
                    RejectLinkedStage(StageRoot);Directory.CreateDirectory(StageRoot);
                    stage=Guid.NewGuid().ToString("N");
                    using(var file=new FileStream(StagePath(stage),FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(j.Payload,0,j.Payload.Length);
                    record["state"]="ready";record["data"]=j.Result.DeepClone();record["stage"]=stage;record.Remove("error");
                }
                SessionState.SetString(ReloadKey,record.ToString(Newtonsoft.Json.Formatting.None));
            }
            catch
            {
                if(stage!=null)CleanStage(stage);
                if(record!=null)
                {
                    record.Remove("stage");record.Remove("data");record["state"]="interrupted";record["error"]="Could not preserve verified staged download during reload";
                    SessionState.SetString(ReloadKey,record.ToString(Newtonsoft.Json.Formatting.None));
                }
                else SessionState.EraseString(ReloadKey);
            }
        }
        static void RestoreDownload()
        {
            string json=SessionState.GetString(ReloadKey,"");if(string.IsNullOrEmpty(json))return;
            SessionState.EraseString(ReloadKey);
            Job j=null;string stage=null;
            try
            {
                var record=JObject.Parse(json);string id=record.Value<string>("id");stage=record.Value<string>("stage");
                if(!Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z"))throw new IOException("Invalid recovered job ID");
                j=new Job{Id=id,Kind="download",State="interrupted",Error=record.Value<string>("error")};
                Jobs.Add(j);
                if(record.Value<string>("state")!="ready")return;
                var path=StagePath(stage);RejectLinkedStage(StageRoot);RejectLinkedStage(path);
                var data=record["data"] as JObject;long size=data?.Value<long?>("bytes")??0;
                if(size<24||size>MaxModelBytes||new FileInfo(path).Length!=size)throw new IOException("Staged GLB size mismatch");
                var bytes=File.ReadAllBytes(path);VerifyStagedDownload(data,bytes);
                j.Result=data;j.Payload=bytes;j.State="ready";j.Error=null;
            }
            catch
            {
                if(j!=null){j.State="interrupted";j.Payload=null;j.Error="Staged download recovery failed integrity or provenance checks; no import was attempted";}
            }
            finally{if(stage!=null)CleanStage(stage);}
        }
        static string Clip(string s,int max)=>s==null?null:s.Length>max?s.Substring(0,max):s;
        internal static JObject Summary()=>new JObject{["provider"]="Sketchfab",["credit"]=Credit,["enabled"]=Enabled,["website"]="https://sketchfab.com/",["token_configured"]=!string.IsNullOrEmpty(SketchfabCredential.Get()),["download_oauth_configured"]=DownloadTokenConfigured,["download_credential_configured"]=DownloadCredentialConfigured,["download_auth_preference"]="personal_token first; optional OAuth",["gltf_importer_detected"]=ImporterInstalled(),["capability"]="metadata discovery; confirmed self-contained GLB download using a personal API token by default (optional OAuth); import through optional glTF importer; live provider qualification pending",["job_scope"]="Search/info jobs: current Unity domain. One completed staged download: normal domain reload in same editor process."};
        static string Uid(string s){if(!Regex.IsMatch(s??"",@"\A[0-9a-fA-F]{32}\z"))throw new ArgumentException("Expected a 32-character Sketchfab model UID");return s;}
        static string SafeLink(string value){return Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&(uri.Host=="sketchfab.com"||uri.Host=="www.sketchfab.com"||uri.Host=="creativecommons.org"||uri.Host=="www.creativecommons.org")&&string.IsNullOrEmpty(uri.UserInfo)?uri.AbsoluteUri:null;}
        static JObject Fetch(string relative,string token,bool bearer=false)
        {
            var request=(HttpWebRequest)WebRequest.Create(Api+relative);request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;request.UserAgent="TP-MCP/"+BridgeServer.Version+" (TimingPlanet)";request.Accept="application/json";if(!string.IsNullOrEmpty(token))request.Headers[HttpRequestHeader.Authorization]=AuthorizationHeader(token,bearer);
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidOperationException("Unexpected Sketchfab response: "+response.StatusCode);
                if(response.ContentLength>MaxBytes)throw new InvalidOperationException("Sketchfab response too large");
                using(var stream=response.GetResponseStream())using(var memory=new MemoryStream()){
                    var bytes=new byte[8192];int n;while((n=stream.Read(bytes,0,bytes.Length))>0){if(memory.Length+n>MaxBytes)throw new InvalidOperationException("Sketchfab response too large");memory.Write(bytes,0,n);}
                    return JObject.Parse(Encoding.UTF8.GetString(memory.ToArray()));
                }
            }
        }
        static string LicenseLink(string value)
        {
            // Older provider metadata may use HTTP for canonical Creative Commons licenses.
            // Normalize only the official CC host, without making an HTTP request.
            if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="http"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&uri.Query.Length==0&&uri.Fragment.Length==0&&(uri.Host=="creativecommons.org"||uri.Host=="www.creativecommons.org"))
                return new UriBuilder(uri){Scheme="https",Port=-1}.Uri.AbsoluteUri;
            return SafeLink(value);
        }
        static string ModelPage(JObject raw,string uid){var page=SafeLink(raw.Value<string>("viewerUrl"));return page!=null&&!page.Contains("/none-")?page:"https://sketchfab.com/3d-models/"+uid;}
        internal static JObject Model(JObject raw)
        {
            string uid=Uid(raw.Value<string>("uid"));var license=raw["license"] as JObject;var user=raw["user"] as JObject;
            return new JObject{["uid"]=uid,["name"]=Clip(raw.Value<string>("name"),300),["creator"]=Clip(user?.Value<string>("displayName")??user?.Value<string>("username"),300),["creator_url"]=SafeLink(user?.Value<string>("profileUrl")),["page"]=ModelPage(raw,uid),["downloadable"]=raw.Value<bool?>("isDownloadable"),["license"]=new JObject{["label"]=Clip(license?.Value<string>("label"),200),["slug"]=Clip(license?.Value<string>("slug"),100),["url"]=LicenseLink(license?.Value<string>("url"))},["license_status"]=license==null?"unknown; inspect original model page":"provider metadata; review terms before reuse",["face_count"]=raw.Value<long?>("faceCount"),["vertex_count"]=raw.Value<long?>("vertexCount"),["credit"]=Credit};
        }
        static JObject Search(string query,int count,string cursor,bool downloadable,string token)
        {
            var raw=Fetch("search?type=models"+(downloadable?"&downloadable=true":"")+"&q="+Uri.EscapeDataString(query)+"&count="+count+(cursor==null?"":"&cursor="+Uri.EscapeDataString(cursor)),token);
            if(!(raw["results"] is JArray rows))throw new InvalidOperationException("Sketchfab response lacks model results");
            // Never follow provider URLs. Extract the opaque cursor only from the expected endpoint.
            string next=null;if(Uri.TryCreate(raw.Value<string>("next"),UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Host=="api.sketchfab.com"&&uri.AbsolutePath.TrimEnd('/')=="/v3/search")foreach(var field in uri.Query.TrimStart('?').Split('&'))if(field.StartsWith("cursor=",StringComparison.Ordinal))next=Uri.UnescapeDataString(field.Substring(7));
            return new JObject{["query"]=query,["limit"]=count,["downloadable_only"]=downloadable,["items"]=new JArray(rows.OfType<JObject>().Where(x=>Regex.IsMatch(x.Value<string>("uid")??"",@"\A[0-9a-fA-F]{32}\z")).Take(count).Select(Model)),["next_cursor"]=next==cursor?null:next,["credit"]=Credit,["note"]="Review license and creator attribution on the model page. No download is performed."};
        }
        static void Poll()
        {
            foreach(var j in Jobs.Where(x=>x.State=="running"&&x.Task.IsCompleted))
            {
                if(j.Task.Status==TaskStatus.RanToCompletion)
                {
                    j.Result=j.Task.Result;
                    if(j.Kind=="download"){j.Payload=(byte[])((JValue)j.Result["_payload"]).Value;j.Result.Remove("_payload");}
                    j.State="ready";
                }
                else
                {
                    var ex=j.Task.Exception?.GetBaseException();var web=ex as WebException;var response=web?.Response as HttpWebResponse;
                    // Do not echo request URLs, signed credentials, raw provider error bodies or arbitrary exception text.
                    j.Error=response!=null?"Sketchfab HTTP "+(int)response.StatusCode+"; check token, network permissions and service availability":ex is SafeModelException?ex.Message:"Sketchfab request failed or response was invalid; check connectivity and retry after two seconds";
                    response?.Dispose();j.State="failed";
                }
                j.Task=null;
            }
        }
        static JObject View(Job j)=>new JObject{["job_id"]=j.Id,["kind"]=j.Kind,["state"]=j.State,["error"]=j.Error,["result"]=j.Result?.DeepClone(),["credit"]=Credit};
        static JObject Start(string kind,Func<JObject> work){if(Jobs.Any(j=>j.State=="running"))throw new InvalidOperationException("A Sketchfab request is already running; poll its job");if(DateTime.UtcNow-lastRequest<TimeSpan.FromSeconds(2))throw new InvalidOperationException("Wait two seconds between Sketchfab requests");while(Jobs.Count>=16){var old=Jobs.FirstOrDefault(x=>x.Payload==null&&x.State!="running");if(old==null)throw new InvalidOperationException("Discard staged model first");Jobs.Remove(old);}lastRequest=DateTime.UtcNow;var j=new Job{Id=Guid.NewGuid().ToString("N"),Kind=kind,Task=Task.Run(work)};Jobs.Add(j);return View(j);}
        sealed class SafeModelException:InvalidOperationException { internal SafeModelException(string message):base(message){} }
        internal static bool SupportedLicense(string value)
        {
            return Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&uri.Query.Length==0&&uri.Fragment.Length==0&&(uri.Host=="creativecommons.org"||uri.Host=="www.creativecommons.org")&&Regex.IsMatch(uri.AbsolutePath,@"\A/(licenses/by/(2\.0|2\.5|3\.0|4\.0)|publicdomain/zero/1\.0)/?\z");
        }
        static Uri SignedModelUrl(string value)
        {
            if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||uri.Host!="sketchfab-prod-media.s3.amazonaws.com"||!uri.AbsolutePath.StartsWith("/archives/",StringComparison.Ordinal)||!uri.AbsolutePath.EndsWith(".glb",StringComparison.OrdinalIgnoreCase))throw new SafeModelException("Unexpected Sketchfab GLB download host or path; no request was sent");
            return uri;
        }
        internal static JObject ValidateGlb(byte[] data)
        {
            if(data==null||data.Length<24||data.Length>MaxModelBytes)throw new SafeModelException("GLB exceeds supported bounds");
            using(var memory=new MemoryStream(data,false))using(var reader=new BinaryReader(memory))
            {
                if(reader.ReadUInt32()!=0x46546c67||reader.ReadUInt32()!=2||reader.ReadUInt32()!=(uint)data.Length)throw new SafeModelException("Invalid GLB 2.0 header");
                uint length=reader.ReadUInt32(),kind=reader.ReadUInt32();
                if(kind!=0x4e4f534a||length<2||length>MaxBytes||length%4!=0||length>memory.Length-memory.Position)throw new SafeModelException("Invalid or oversized GLB JSON chunk");
                JObject json;
                try{json=JObject.Parse(new UTF8Encoding(false,true).GetString(reader.ReadBytes((int)length)));}
                catch{throw new SafeModelException("Invalid GLB JSON");}
                if(json["asset"]?.Value<string>("version")!="2.0")throw new SafeModelException("Only glTF 2.0 assets supported");
                foreach(var property in json.Descendants().OfType<JProperty>())if(string.Equals(property.Name,"uri",StringComparison.OrdinalIgnoreCase))throw new SafeModelException("External and data URI resources are not accepted; use a self-contained GLB with buffer views");
                if(memory.Length-memory.Position<8)throw new SafeModelException("GLB binary chunk missing");
                uint binaryLength=reader.ReadUInt32(),binaryKind=reader.ReadUInt32();
                if(binaryKind!=0x004e4942||binaryLength%4!=0||binaryLength!=memory.Length-memory.Position)throw new SafeModelException("Invalid GLB binary chunk");
                if(!(json["buffers"] is JArray buffers)||buffers.Count!=1||buffers[0]["byteLength"]?.Type!=JTokenType.Integer||buffers[0].Value<long>("byteLength")<1||buffers[0].Value<long>("byteLength")>binaryLength)throw new SafeModelException("GLB must use one embedded binary buffer");
                return new JObject{["mesh_count"]=(json["meshes"] as JArray)?.Count??0,["node_count"]=(json["nodes"] as JArray)?.Count??0,["image_count"]=(json["images"] as JArray)?.Count??0};
            }
        }
        static JObject Download(string uid,string expectedLicense,string token,bool bearer)
        {
            var model=Model(Fetch("models/"+uid,token,bearer));
            string license=model["license"]?.Value<string>("url");
            if(model.Value<bool?>("downloadable")!=true||license!=expectedLicense||!SupportedLicense(license)||string.IsNullOrWhiteSpace(model.Value<string>("creator")))throw new SafeModelException("Model downloadability, reviewed license or creator changed; inspect metadata again");
            JObject raw;
            try{raw=Fetch("models/"+uid+"/download",token,bearer);}
            catch(WebException e) when(e.Response is HttpWebResponse response&&(response.StatusCode==HttpStatusCode.Unauthorized||response.StatusCode==HttpStatusCode.Forbidden))
            {
                int status=(int)response.StatusCode;response.Dispose();
                throw new SafeModelException("Sketchfab Download API returned HTTP "+status+" using "+(bearer?"OAuth":"personal API token")+". Check account permissions and model downloadability. No credential fallback or retry was attempted.");
            }
            var glb=raw["glb"] as JObject??throw new SafeModelException("Provider did not offer GLB; other archive formats are not yet supported");
            long length=glb.Value<long?>("size")??0;if(length<24||length>MaxModelBytes)throw new SafeModelException("GLB size unavailable or exceeds 96 MiB");
            var uri=SignedModelUrl(glb.Value<string>("url"));
            var request=(HttpWebRequest)WebRequest.Create(uri);request.AllowAutoRedirect=false;request.Timeout=15000;request.ReadWriteTimeout=15000;request.UserAgent="TP-MCP/"+BridgeServer.Version+" (TimingPlanet)";
            byte[] bytes;var clock=Stopwatch.StartNew();
            // A signed provider URL authorizes the CDN fetch; never forward the OAuth token or personal API token.
            using(var response=(HttpWebResponse)request.GetResponse())
            {
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>length)throw new SafeModelException("Unexpected GLB response size or status");
                using(var stream=response.GetResponseStream())using(var memory=new MemoryStream())
                {
                    var buffer=new byte[65536];int n;
                    while((n=stream.Read(buffer,0,buffer.Length))>0){if(clock.Elapsed.TotalSeconds>120||memory.Length+n>length)throw new SafeModelException("GLB download exceeded size or time limit");memory.Write(buffer,0,n);}
                    if(memory.Length!=length)throw new SafeModelException("Downloaded GLB size differs from provider metadata");bytes=memory.ToArray();
                }
            }
            var geometry=ValidateGlb(bytes);model["geometry"]=geometry;model["bytes"]=bytes.Length;
            using(var hash=System.Security.Cryptography.SHA256.Create())model["sha256"]=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            model["destination"]="Assets/TPMCP-Sketchfab/"+uid;model["attribution_required"]=true;model["note"]="Reviewed license and creator metadata retained. Include credits and changes in published work. Import with confirm=true.";
            model["_payload"]=new JValue(bytes);return model;
        }
        static JObject Import(Job j)
        {
            ToolCatalog.Write();if(!ImporterInstalled())throw new InvalidOperationException("Install a Unity 2022-compatible glTFast or UnityGLTF editor importer locally first; no package is installed automatically");
            var bytes=j.Payload;ValidateGlb(bytes);string uid=Uid(j.Result.Value<string>("uid"));string root="Assets/TPMCP-Sketchfab",dest=root+"/"+uid;
            EditorOps.AssetPath(new JObject{["path"]=dest},"path",null);
            if(Directory.Exists(dest)||File.Exists(dest)||File.Exists(dest+".meta"))throw new InvalidOperationException("Destination exists; inspect existing assets. No overwrite: "+dest);
            j.State="importing";
            try
            {
                if(!AssetDatabase.IsValidFolder(root))
                {
                    if(Directory.Exists(root)||File.Exists(root)||File.Exists(root+".meta"))throw new IOException("Sketchfab root is not a registered Assets folder");
                    string guid=AssetDatabase.CreateFolder("Assets","TPMCP-Sketchfab");
                    if(string.IsNullOrEmpty(guid)||AssetDatabase.GUIDToAssetPath(guid)!=root)throw new IOException("Cannot create exact Sketchfab root");
                }
                AssetDatabase.DisallowAutoRefresh();
                try
                {
                    if(Directory.Exists(dest)||File.Exists(dest)||File.Exists(dest+".meta"))throw new IOException("Destination appeared during import");
                    Directory.CreateDirectory(dest);
                    using(var file=new FileStream(dest+"/model.glb",FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes,0,bytes.Length);
                    var record=(JObject)j.Result.DeepClone();record["imported_utc"]=DateTime.UtcNow.ToString("o");record["changes"]="Converted/imported as Unity glTF asset; any later modifications must be credited as appropriate.";
                    byte[] provenance=Encoding.UTF8.GetBytes(record.ToString(Newtonsoft.Json.Formatting.Indented));
                    using(var file=new FileStream(dest+"/TPMCP-provenance.json",FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(provenance,0,provenance.Length);
                    byte[] credit=Encoding.UTF8.GetBytes(record.Value<string>("name")+" by "+record.Value<string>("creator")+"\n"+record.Value<string>("page")+"\nLicense: "+record["license"].Value<string>("url")+"\nModels provided by Sketchfab\nImported into Unity; document further modifications.\n");
                    using(var file=new FileStream(dest+"/ATTRIBUTION.txt",FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(credit,0,credit.Length);
                }
                finally{AssetDatabase.AllowAutoRefresh();}
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(dest+"/model.glb");
                if(asset==null)throw new InvalidOperationException("GLB retained, but installed importer did not produce a GameObject; inspect importer and console");
                j.Result["asset_path"]=dest+"/model.glb";j.Result["asset_guid"]=AssetDatabase.AssetPathToGUID(dest+"/model.glb");j.Result["attribution_path"]=dest+"/ATTRIBUTION.txt";j.Result["note"]="Imported asset available for prefab instantiation if importer exposes a prefab; verify shader compatibility, scale and credits.";j.State="imported";j.Payload=null;return View(j);
            }
            catch(Exception){j.State="import_failed";j.Payload=null;j.Error="Import failed or partially completed; inspect "+dest+" and Unity console before retrying";return View(j);}
        }
        internal static JObject Run(string action,JObject a)
        {
            Poll();if(action=="status")return Summary();if(action=="jobs")return new JObject{["jobs"]=new JArray(Jobs.Select(View)),["credit"]=Credit};if(action=="job"){var id=ToolCatalog.Required(a,"job_id");return View(Jobs.FirstOrDefault(j=>j.Id==id)??throw new ArgumentException("Unknown job; search/info jobs are domain-local, only a verified completed download survives normal reload"));}
            if(!Enabled)throw new InvalidOperationException("Enable Sketchfab discovery in TP-MCP > Permissions first");
            if(action=="discard"){string id=ToolCatalog.Required(a,"job_id");var j=Jobs.FirstOrDefault(x=>x.Id==id)??throw new ArgumentException("Unknown job");if(j.State=="running"||j.State=="importing")throw new InvalidOperationException("Wait for running job");Jobs.Remove(j);return new JObject{["discarded"]=true,["job_id"]=id};}
            if(action=="download")
            {
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review model page, creator and license; confirm=true required");
                string personal=SketchfabCredential.Get(),mode=SelectDownloadAuth(a.Value<string>("auth_mode"),!string.IsNullOrEmpty(personal),DownloadTokenConfigured);
                var info=Jobs.FirstOrDefault(x=>x.Id==ToolCatalog.Required(a,"job_id")&&x.Kind=="info"&&x.State=="ready")??throw new ArgumentException("Use a ready info job ID");
                string license=ToolCatalog.Required(a,"expected_license_url");
                if(info.Result["license"]?.Value<string>("url")!=license||!SupportedLicense(license)||info.Result.Value<bool?>("downloadable")!=true)throw new ArgumentException("Only reviewed downloadable CC BY/CC0 models with an exact supported license URL are accepted");
                if(Jobs.Any(x=>x.Payload!=null))throw new InvalidOperationException("Import or discard the staged model first");
                string uid=Uid(info.Result.Value<string>("uid")),credential=mode=="oauth"?downloadAccessToken:personal;
                return Start("download",()=>Download(uid,license,credential,mode=="oauth"));
            }
            if(action=="import")
            {
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required to import reviewed downloaded model");
                var j=Jobs.FirstOrDefault(x=>x.Id==ToolCatalog.Required(a,"job_id")&&x.Kind=="download"&&x.State=="ready"&&x.Payload!=null)??throw new ArgumentException("Use ready download job ID from sketchfab.jobs");
                return Import(j);
            }
            if(action=="download_auth_test")
            {
                string personal=SketchfabCredential.Get(),mode=SelectDownloadAuth(a.Value<string>("auth_mode"),!string.IsNullOrEmpty(personal),DownloadTokenConfigured);
                string credential=mode=="oauth"?downloadAccessToken:personal;
                return Start(action,()=>{Fetch("me",credential,mode=="oauth");return new JObject{["authenticated"]=true,["auth_mode"]=mode,["note"]="Credential accepted for account metadata. Only a successful reviewed model download establishes Download API access."};});
            }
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
