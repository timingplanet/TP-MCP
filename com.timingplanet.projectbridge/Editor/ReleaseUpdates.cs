using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace TimingPlanet.ProjectBridge
{
    // Public metadata only: no credentials, project data, automatic downloads or package writes.
    internal static class ReleaseUpdates
    {
        internal const string Repository = "https://github.com/TimingPlanet/TP-MCP";
        internal const string Listing = "https://timingplanet.github.io/TP-MCP/index.json";
        internal const string PreviewListing = "https://timingplanet.github.io/TP-MCP/preview/index.json";
        private const string Api = "https://api.github.com/repos/TimingPlanet/TP-MCP/releases?per_page=100";
        private const string Package = "com.timingplanet.projectbridge";
        private const string Pref = "TimingPlanet.ProjectBridge.updates.";
        private static Task<JArray> pending;
        private static JArray releases = new JArray();
        private static string state = "not_checked", error = "";
        private static DateTime lastAttempt = DateTime.MinValue;
        internal static bool Auto { get => EditorPrefs.GetBool(Pref+"auto",false); set => EditorPrefs.SetBool(Pref+"auto",value); }
        internal static bool Preview { get => EditorPrefs.GetBool(Pref+"preview",IsPreviewVersion(BridgeServer.Version)); set => EditorPrefs.SetBool(Pref+"preview",value); }
        private static readonly Regex Tag = new Regex(@"\Av?(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",RegexOptions.CultureInvariant);
        private static Match Parse(string s) => Tag.Match(s??"");
        private static bool Valid(Match m) => m.Success && (!m.Groups[4].Success || m.Groups[4].Value.Split('.').All(x=>!x.All(char.IsDigit)||x.Length==1||x[0]!='0'));
        internal static bool IsPreviewVersion(string version)
        {
            var m=Parse(version);return Valid(m)&&(m.Groups[1].Value=="0"||m.Groups[4].Success);
        }
        internal static int Compare(string a,string b)
        {
            var x=Parse(a);var y=Parse(b);if(!Valid(x)||!Valid(y))throw new ArgumentException("Unsupported release version");
            for(int i=1;i<=3;i++){int cmp=int.Parse(x.Groups[i].Value).CompareTo(int.Parse(y.Groups[i].Value));if(cmp!=0)return cmp;}
            if(x.Groups[4].Success!=y.Groups[4].Success)return x.Groups[4].Success?-1:1;
            if(!x.Groups[4].Success)return 0;
            var aa=x.Groups[4].Value.Split('.');var bb=y.Groups[4].Value.Split('.');
            for(int i=0;i<Math.Min(aa.Length,bb.Length);i++){
                bool an=aa[i].All(char.IsDigit),bn=bb[i].All(char.IsDigit);int cmp;
                if(an!=bn)cmp=an?-1:1;else if(an){cmp=aa[i].Length.CompareTo(bb[i].Length);if(cmp==0)cmp=string.CompareOrdinal(aa[i],bb[i]);}else cmp=string.CompareOrdinal(aa[i],bb[i]);
                if(cmp!=0)return cmp;
            }return aa.Length.CompareTo(bb.Length);
        }
        internal static JArray ParseReleases(JArray raw)
        {
            var list=new List<JObject>();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in raw.OfType<JObject>()){
                if(row.Value<bool?>("draft")!=false)continue;
                string tag=row.Value<string>("tag_name");var m=Parse(tag);if(!Valid(m))continue;
                string version=tag.TrimStart('v');string name=Package+"-"+version+".zip";
                var asset=(row["assets"] as JArray??new JArray()).OfType<JObject>().FirstOrDefault(x=>x.Value<string>("name")==name&&x.Value<string>("state")=="uploaded");
                string expected=Repository+"/releases/download/"+tag+"/"+name;
                if(asset==null||!string.Equals(asset.Value<string>("browser_download_url"),expected,StringComparison.OrdinalIgnoreCase)||!seen.Add(version))continue;
                string digest=asset.Value<string>("digest")??"";
                if(!Regex.IsMatch(digest,@"\Asha256:[0-9a-fA-F]{64}\z"))digest="";
                string notes=row.Value<string>("body")??"";if(notes.Length>12000)notes=notes.Substring(0,12000)+"\n[Truncated; see GitHub.]";
                list.Add(new JObject{["version"]=version,["tag"]=tag,["preview"]=row.Value<bool?>("prerelease")!=false||m.Groups[4].Success||m.Groups[1].Value=="0",["notes"]=notes,["page"]=Repository+"/releases/tag/"+tag,["asset"]=expected,["digest"]=digest,["size"]=asset.Value<long?>("size")??0});
            }
            list.Sort((a,b)=>Compare(b.Value<string>("version"),a.Value<string>("version")));return new JArray(list);
        }
        private static JArray Fetch()
        {
            var req=(HttpWebRequest)WebRequest.Create(Api);req.UserAgent="TP-MCP/"+BridgeServer.Version;req.Accept="application/vnd.github+json";req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;
            using(var response=(HttpWebResponse)req.GetResponse())using(var stream=response.GetResponseStream())using(var buffer=new MemoryStream()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("GitHub did not return release metadata.");
                var bytes=new byte[8192];int count;var watch=System.Diagnostics.Stopwatch.StartNew();
                while((count=stream.Read(bytes,0,bytes.Length))>0){if(buffer.Length+count>4*1024*1024||watch.Elapsed.TotalSeconds>25)throw new IOException("Release metadata exceeds update-check limits.");buffer.Write(bytes,0,count);}
                return ParseReleases(JArray.Parse(Encoding.UTF8.GetString(buffer.ToArray())));
            }
        }
        internal static void Poll()
        {
            if(pending==null||!pending.IsCompleted)return;
            if(pending.Status==TaskStatus.RanToCompletion){releases=pending.Result;state="checked";error="";}else{releases=new JArray();state="unavailable";error=pending.Exception?.GetBaseException().Message??"Check interrupted";}
            pending=null;
        }
        internal static void Check(bool manual)
        {
            Poll();if(pending!=null||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
            var now=DateTime.UtcNow;if(now-lastAttempt<(manual?TimeSpan.FromSeconds(15):TimeSpan.FromMinutes(60)))return;
            lastAttempt=now;state="checking";error="";releases=new JArray();pending=Task.Run(()=>Fetch());
        }
        internal static JObject Snapshot()
        {
            Poll();var visible=releases.OfType<JObject>().Where(x=>Preview||!x.Value<bool>("preview")).Select(x=>x.DeepClone());
            return new JObject{["state"]=state,["error"]=error,["last_attempt"]=lastAttempt==DateTime.MinValue?"":lastAttempt.ToString("u"),["releases"]=new JArray(visible)};
        }
        internal static bool Verify(string path,string digest)
        {
            if(!Regex.IsMatch(digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))throw new ArgumentException("No published SHA-256 available.");
            using(var input=File.OpenRead(path))using(var sha=SHA256.Create()){
                if(input.Length>128L*1024*1024)throw new IOException("Package exceeds verification size limit.");
                return string.Equals("sha256:"+BitConverter.ToString(sha.ComputeHash(input)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
