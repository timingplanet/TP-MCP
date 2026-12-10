using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace TimingPlanet.ProjectBridge
{
    internal static class BridgeActivity
    {
        private const string Key="TimingPlanet.ProjectBridge.Activity";
        static JArray cached;
        static JArray Rows(){if(cached!=null)return cached;try{return cached=JArray.Parse(SessionState.GetString(Key,"[]"));}catch{return cached=new JArray();}}
        internal static JArray Read()=>(JArray)Rows().DeepClone();
        internal static void Record(string tool,string action,bool ok,long ms,string operationId=null)
        {
            try { var rows=Rows();rows.Insert(0,new JObject{["utc"]=DateTime.UtcNow.ToString("o"),["tool"]=tool,["action"]=action??"",["ok"]=ok,["ms"]=ms,["operation_id"]=OperationJournal.ValidId(operationId)?new JValue(operationId):JValue.CreateNull()});while(rows.Count>60)rows.RemoveAt(rows.Count-1);SessionState.SetString(Key,rows.ToString(Newtonsoft.Json.Formatting.None)); }catch { /* Telemetry never changes tool outcome. */ }
        }
        internal static void Clear(){cached=new JArray();SessionState.EraseString(Key);}
    }
}
