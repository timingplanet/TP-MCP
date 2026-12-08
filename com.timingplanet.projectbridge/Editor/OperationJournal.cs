using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    // Bounded main-thread receipt journal. No arguments, result content, credentials or URLs
    // are persisted. An absent/evicted receipt is never proof that an operation did not run.
    internal sealed class OperationJournal
    {
        const int Capacity=64;
        readonly JArray entries;
        internal OperationJournal(string persisted)
        {
            try { entries=JArray.Parse(persisted??"[]"); } catch { entries=new JArray(); }
            while(entries.Count>Capacity)entries.RemoveAt(0);
        }
        internal static bool ValidId(string id)=>id!=null&&id.Length==32&&id.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f');
        internal string Serialize()=>entries.ToString(Formatting.None);
        JObject Find(string id)=>entries.OfType<JObject>().LastOrDefault(e=>e.Value<string>("operation_id")==id);
        internal JObject Status(string id,string domain)
        {
            if(!ValidId(id))throw new ArgumentException("operation_id must be 32 lowercase hexadecimal characters");
            var found=Find(id);
            if(found==null)return new JObject{["operation_id"]=id,["state"]="unknown",["note"]="No retained receipt. Do not infer that the request did not execute."};
            var result=(JObject)found.DeepClone();
            if(result.Value<string>("state")=="started"&&result.Value<string>("domain")!=domain)result["state"]="interrupted_unknown";
            return result;
        }
        internal JArray Recent(string domain)=>new JArray(entries.OfType<JObject>().Reverse().Select(e=>Status(e.Value<string>("operation_id"),domain)));
        internal bool Begin(string id,string domain)
        {
            if(!ValidId(id))throw new ArgumentException("operation_id must be 32 lowercase hexadecimal characters");
            if(Find(id)!=null)return false;
            entries.Add(new JObject{["operation_id"]=id,["domain"]=domain,["state"]="started",["started_utc"]=DateTime.UtcNow.ToString("o")});
            while(entries.Count>Capacity)entries.RemoveAt(0);
            return true;
        }
        internal void Finish(string id,bool error)
        {
            var found=Find(id);
            if(found==null||found.Value<string>("state")!="started")throw new InvalidOperationException("Operation receipt missing or already finished");
            found["state"]=error?"returned_error":"returned_success";
            found["finished_utc"]=DateTime.UtcNow.ToString("o");
        }
    }
}
