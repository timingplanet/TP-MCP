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
        // Pure request normalization. A caller-supplied ID survives a transport timeout.
        // Extension argument schemas remain owned by the extension; use MCP metadata there.
        internal static string PrepareCall(JObject parameters,string generated)
        {
            if(parameters==null||parameters["name"]?.Type!=JTokenType.String)return null;
            string name=parameters.Value<string>("name");var args=parameters["arguments"] as JObject;
            var meta=parameters["_meta"] as JObject;
            if(parameters["_meta"]!=null&&meta==null)throw new ArgumentException("_meta must be an object");
            var metadata=meta?["timingplanet/operation_id"];
            var explicitArg=name.StartsWith("ext_",StringComparison.Ordinal)?null:args?["request_id"];
            string ReadId(JToken value)
            {
                if(value==null)return null;
                if(value.Type!=JTokenType.String||!ValidId(value.Value<string>()))throw new ArgumentException("request_id/operation ID must be 32 lowercase hexadecimal characters");
                return value.Value<string>();
            }
            string fromMeta=ReadId(metadata),fromArg=ReadId(explicitArg);
            if(fromMeta!=null&&fromArg!=null&&fromMeta!=fromArg)throw new ArgumentException("Conflicting operation IDs");
            bool query=name=="project"&&args?["action"]?.Type==JTokenType.String&&
                new[]{"operation_status","health","schema","status","context"}.Contains(args.Value<string>("action"));
            if(query&&(fromMeta!=null||fromArg!=null))throw new ArgumentException("Receipt/status queries do not accept a new operation ID; use operation_id to inspect a receipt");
            if(explicitArg!=null)args.Remove("request_id");
            string id=fromMeta??fromArg??(query?null:generated);
            if(id==null)return null;
            if(!ValidId(id))throw new ArgumentException("Invalid generated operation ID");
            if(meta==null){meta=new JObject();parameters["_meta"]=meta;}
            meta["timingplanet/operation_id"]=id;return id;
        }
        internal string Serialize()=>entries.ToString(Formatting.None);
        JObject Find(string id)=>entries.OfType<JObject>().LastOrDefault(e=>e.Value<string>("operation_id")==id);
        internal JObject Status(string id,string domain)
        {
            if(!ValidId(id))throw new ArgumentException("operation_id must be 32 lowercase hexadecimal characters");
            var found=Find(id);
            if(found==null)return new JObject{["operation_id"]=id,["state"]="unknown",["note"]="No retained receipt. It may be queued, evicted, or never received. Do not infer that the request did not execute."};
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
