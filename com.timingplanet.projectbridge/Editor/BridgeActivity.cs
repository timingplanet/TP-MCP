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
        internal static JArray Read(){try{return JArray.Parse(SessionState.GetString(Key,"[]"));}catch{return new JArray();}}
        internal static void Record(string tool,string action,bool ok,long ms,string operationId=null)
        {
            try { var rows=Read();rows.Insert(0,new JObject{["utc"]=DateTime.UtcNow.ToString("o"),["tool"]=tool,["action"]=action??"",["ok"]=ok,["ms"]=ms,["operation_id"]=OperationJournal.ValidId(operationId)?new JValue(operationId):JValue.CreateNull()});while(rows.Count>60)rows.RemoveAt(rows.Count-1);SessionState.SetString(Key,rows.ToString(Newtonsoft.Json.Formatting.None)); }catch { /* Telemetry never changes tool outcome. */ }
        }
        internal static void Clear()=>SessionState.EraseString(Key);
    }
}
