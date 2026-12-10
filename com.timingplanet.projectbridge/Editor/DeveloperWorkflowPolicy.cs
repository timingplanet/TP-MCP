using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    // Pure, executable policy shared with portable regression tests.
    internal static class DeveloperWorkflowPolicy
    {
        internal const int ImportQueueSchema=2;
        internal static bool ActiveImportReceipt(string state,bool sameDomain,bool compileExpired)
            =>state=="queued"||state=="importing"||state=="awaiting_asset"||(state=="compile_requested"&&sameDomain&&!compileExpired);
        internal static bool SafeAssetSegment(string value)
        {
            if(string.IsNullOrEmpty(value)||value=="."||value==".."||value.EndsWith(".",StringComparison.Ordinal)||
                value.EndsWith(" ",StringComparison.Ordinal)||value.Any(c=>char.IsControl(c)||":*?\"<>|\\/".IndexOf(c)>=0))return false;
            string stem=value.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if(new[]{"CON","PRN","AUX","NUL","CONIN$","CONOUT$"}.Contains(stem))return false;
            return !(stem.Length==4&&(stem.StartsWith("COM",StringComparison.Ordinal)||stem.StartsWith("LPT",StringComparison.Ordinal))&&
                "123456789¹²³".IndexOf(stem[3])>=0);
        }
        internal static bool IsExternalCleanupReference(string candidate,IEnumerable<string> dependencies,ISet<string> reviewed)
            =>!reviewed.Contains(candidate)&&dependencies.Any(reviewed.Contains);
        internal static bool IsBlockingCleanupRelation(string relation)=>relation!="no_observed_dependency";
        // The SDK can compile and serialize other programs even when one script or scene was targeted.
        internal const string CompilerScopeWarning="Unity/UdonSharp compilation and Play Mode entry can invoke project-wide callbacks and serialize unrelated program assets. A disposable scene is not a project isolation boundary; use a separate project or backed-up clone for compiler QA.";
        internal static JObject ColliderAuditCounts(JObject[] rows)
        {
            var duplicatePaths=new HashSet<string>(rows.GroupBy(r=>r.Value<string>("object_path"),StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key),StringComparer.Ordinal);
            foreach(var row in rows){if(duplicatePaths.Contains(row.Value<string>("object_path")))row["skip_reason"]="ambiguous_path";else if(string.IsNullOrEmpty(row.Value<string>("skip_reason")))row["skip_reason"]=JValue.CreateNull();}
            return new JObject(rows.Where(r=>r["skip_reason"].Type!=JTokenType.Null).GroupBy(r=>r.Value<string>("skip_reason")).Select(g=>new JProperty(g.Key,g.Count())));
        }
        // Bottom-left pixel coordinates. Undo output flips then inverse clockwise rotation.
        internal static (int,int) FaceSourceCoordinate(int x,int y,int size,int rotate,bool flipX,bool flipY)
        {
            if(size<=0||x<0||y<0||x>=size||y>=size)throw new ArgumentOutOfRangeException("pixel");
            int last=size-1;if(flipX)x=last-x;if(flipY)y=last-y;
            switch(rotate){case 0:return(x,y);case 90:return(last-y,x);case 180:return(last-x,last-y);case 270:return(y,last-x);default:throw new ArgumentException("Invalid face rotation");}
        }
        internal static string RetireImportState(string state,int schema,bool hasDispatch,bool sameDomain,string requestedUtc,string assetWaitUtc,DateTime now)
        {
            if(state!="queued"&&state!="awaiting_asset"&&state!="importing")return null;
            if(schema!=ImportQueueSchema)
                return state=="queued"&&!hasDispatch?"upgrade_retired":"upgrade_interrupted";
            if(state=="importing"&&!sameDomain)return "import_interrupted";
            string timestamp=state=="awaiting_asset"?assetWaitUtc:requestedUtc;
            double timeout=state=="awaiting_asset"?30:120;
            if(state!="importing"&&(!DateTimeOffset.TryParse(timestamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var stamp)||
                (now.ToUniversalTime()-stamp.UtcDateTime).TotalSeconds>=timeout))
                return state=="queued"&&!hasDispatch?"queue_expired":"import_interrupted";
            return null;
        }
        internal static bool FallbackAllowed(string tool)
        {
            return tool!="project"&&tool!="batch"&&tool!="editor_code"&&!string.IsNullOrEmpty(tool);
        }
        // Length-prefixed fields avoid delimiter ambiguity; null and empty are distinct.
        internal static string ReviewToken(params string[] fields)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
            using(var sha=SHA256.Create())
            {
                writer.Write(fields.Length);
                foreach(var field in fields){writer.Write(field!=null);if(field!=null)writer.Write(field);}
                writer.Flush();return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        internal static bool PreservesIdentities(IReadOnlyDictionary<string,string> before,IReadOnlyDictionary<string,string> after)
        {
            if(before==null||after==null||before.Count==0)return false;
            foreach(var pair in before)
                if(string.IsNullOrEmpty(pair.Value)||!after.TryGetValue(pair.Key,out var value)||value!=pair.Value)return false;
            return true;
        }
        internal static bool ValidLodLevel(float height,float previous,float width)
            => !float.IsNaN(height)&&height>=0&&height<=1&&height<previous&&!float.IsNaN(width)&&width>=0&&width<=1;
        internal static bool AllowedOverridePath(string path)
        {
            if(string.IsNullOrEmpty(path)||path=="m_Script"||path=="m_Name"||path=="m_ObjectHideFlags"||path=="m_GameObject"||path=="m_Component")return false;
            return !path.StartsWith("m_Father",StringComparison.Ordinal)&&!path.StartsWith("m_Children",StringComparison.Ordinal)&&
                !path.StartsWith("m_Prefab",StringComparison.Ordinal)&&!path.StartsWith("m_CorrespondingSourceObject",StringComparison.Ordinal)&&
                !path.Contains(".Array.")&&!path.EndsWith(".Array",StringComparison.Ordinal);
        }
        internal static bool IsImporterGeneratedDirty(bool shaderOutput,bool fontAtlas,bool importerSettings)
            =>!importerSettings&&(shaderOutput||fontAtlas);
        internal static bool RelevantDirtyBlocks(bool target,bool dependency,bool generated)
            =>target||(dependency&&!generated);
        internal static double[] SortedFiniteSamples(IEnumerable<double> values)
            =>values.Where(x=>x>=0&&!double.IsNaN(x)&&!double.IsInfinity(x)).OrderBy(x=>x).ToArray();
        internal static double NearestRank(double[] sorted,double fraction)
        {
            if(sorted==null||sorted.Length==0||double.IsNaN(fraction)||fraction<0||fraction>1)throw new ArgumentException("Invalid percentile input");
            return sorted[Math.Max(0,(int)Math.Ceiling(fraction*sorted.Length)-1)];
        }
        internal static bool NearConfiguredFrameCap(int cap,double fps)
            =>cap>0&&fps>0&&!double.IsNaN(fps)&&!double.IsInfinity(fps)&&Math.Abs(fps-cap)<=Math.Max(1,cap*.02);
        internal static bool IsOfficialRegistry(bool isDefault,string url)
        {
            return isDefault&&Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&
                string.Equals(uri.Host,"packages.unity.com",StringComparison.OrdinalIgnoreCase)&&uri.IsDefaultPort&&
                string.IsNullOrEmpty(uri.UserInfo)&&string.IsNullOrEmpty(uri.Query)&&string.IsNullOrEmpty(uri.Fragment)&&uri.AbsolutePath=="/";
        }

        internal static bool CanReconcileNewSource(string state,bool sameHash,bool newSource,string originalDomain,string currentDomain,
            bool busy,bool concrete,bool importedTextMatches,bool compilerErrors,string compilationState,string requestedUtc,string observedUtc)
        {
            if(state!="queued"||!sameHash||!newSource||string.IsNullOrEmpty(originalDomain)||string.IsNullOrEmpty(currentDomain)||
                originalDomain==currentDomain||busy||!concrete||!importedTextMatches||compilerErrors||compilationState!="finished")return false;
            return DateTimeOffset.TryParse(requestedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var requested)&&
                DateTimeOffset.TryParse(observedUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var observed)&&observed>=requested;
        }
    }
}
