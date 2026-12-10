using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class UdonIntegration
    {
        private static Type Base => VrchatTools.FindType("UdonSharp.UdonSharpBehaviour");
        internal static bool IsProxy(Component c) => Base != null && Base.IsInstanceOfType(c);
        private static Type RequireType(string name) => VrchatTools.FindType(name) ?? throw new InvalidOperationException("Missing SDK API: " + name);
        private static object Invoke(Type type, string name, params object[] args)
        {
            var methods=type.GetMethods(BindingFlags.Public|BindingFlags.Static).Where(m=>m.Name==name&&!m.IsGenericMethodDefinition).OrderBy(m=>m.GetParameters().Length);
            foreach(var m in methods) { var p=m.GetParameters(); if(p.Length<args.Length || p.Skip(args.Length).Any(x=>!x.IsOptional))continue; if(args.Where((x,i)=>x!=null&&!p[i].ParameterType.IsInstanceOfType(x)).Any())continue; var all=new object[p.Length]; Array.Copy(args,all,args.Length); for(int i=args.Length;i<p.Length;i++)all[i]=p[i].DefaultValue; return m.Invoke(null,all); }
            throw new InvalidOperationException("SDK API unavailable: "+type.FullName+"."+name);
        }
        private static Type Utility => RequireType("UdonSharpEditor.UdonSharpEditorUtility");
        internal static bool IsProxyType(Type type) => Base != null && Base.IsAssignableFrom(type);
        internal static Component AddProxy(GameObject go, Type type)
        {
            var undoType=RequireType("UdonSharpEditor.UdonSharpUndo");
            var method=undoType.GetMethods(BindingFlags.Public|BindingFlags.Static).FirstOrDefault(m=>m.Name=="AddComponent"&&m.IsGenericMethodDefinition&&m.GetGenericArguments().Length==1&&m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType==typeof(GameObject));
            if(method==null)throw new InvalidOperationException("SDK undoable AddComponent API unavailable");
            var proxy=method.MakeGenericMethod(type).Invoke(null,new object[]{go}) as Component; if(proxy==null)throw new InvalidOperationException("SDK did not return a proxy");
            return proxy;
        }
        internal static void SyncProxy(Component proxy, Component backing)
        {
            Invoke(Utility,"CopyProxyToUdon",proxy);
            EditorOps.Dirty(proxy);
            EditorOps.Dirty(backing);
        }
        internal static Component Backing(Component proxy) => Invoke(Utility,"GetBackingUdonBehaviour",proxy) as Component;
        // Inspect the serialized program rather than assuming a public C# method is an Udon export.
        internal static string ValidateEvent(Component backing,string evt)
        {
            string[] exports=null;
            try
            {
                var serialized=new SerializedObject(backing);
                var asset=serialized.FindProperty("serializedProgramAsset")?.objectReferenceValue;
                if(asset==null)
                {
                    var source=serialized.FindProperty("programSource")?.objectReferenceValue;
                    if(source!=null)asset=source.GetType().GetMethod("GetSerializedProgramAsset",Type.EmptyTypes)?.Invoke(source,null) as Object;
                }
                var retrieve=asset==null?null:asset.GetType().GetMethod("RetrieveProgram",Type.EmptyTypes);
                var program=retrieve?.Invoke(asset,null);
                if(program!=null)
                {
                    var entryProperty=program.GetType().GetProperty("EntryPoints") ?? program.GetType().GetInterfaces().Select(t=>t.GetProperty("EntryPoints")).FirstOrDefault(p=>p!=null);
                    var entries=entryProperty?.GetValue(program,null);
                    if(entries!=null)
                    {
                        var method=entries.GetType().GetMethod("GetExportedSymbols",Type.EmptyTypes) ?? entries.GetType().GetInterfaces().Select(t=>t.GetMethod("GetExportedSymbols",Type.EmptyTypes)).FirstOrDefault(m=>m!=null);
                        if(method?.Invoke(entries,null) is System.Collections.IEnumerable symbols)exports=symbols.Cast<object>().OfType<string>().ToArray();
                    }
                }
            }
            catch(Exception) { return "unverified_sdk_inspection_failed"; }
            if(exports==null)return "unverified_program_unavailable";
            if(!exports.Contains(evt,StringComparer.Ordinal))throw new ArgumentException("Udon event not exported: "+evt+". Available: "+string.Join(", ",exports.Take(30)));
            return "verified_export";
        }
        internal static JObject Run(string action,JObject a)
        {
            if(Base==null)throw new InvalidOperationException("Install VRChat Worlds SDK / UdonSharp first");
            if(action=="compile") { ToolCatalog.Write(); var type=RequireType("UdonSharp.UdonSharpProgramAsset"); EditorApplication.delayCall+=()=>{try{Invoke(type,"CompileAllCsPrograms",true);}catch(Exception e){Debug.LogError("Project Bridge Udon compile: "+e.GetBaseException().Message);}};return new JObject{["scheduled"]=true,["note"]="Inspect console for actual compiler result."}; }
            if(action=="interact") { ToolCatalog.Write(true); if(!EditorApplication.isPlaying||EditorApplication.isPaused||PlayTransitions.Pending)throw new InvalidOperationException("Interact requires stable unpaused Play Mode");var c=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id"));var b=IsProxy(c)?Backing(c):c;if(b==null||b.GetType().FullName!="VRC.Udon.UdonBehaviour"||!b.gameObject.activeInHierarchy||!(b is Behaviour behaviour)||!behaviour.enabled)throw new ArgumentException("Active enabled UdonBehaviour required");var method=b.GetType().GetMethod("Interact",BindingFlags.Public|BindingFlags.Instance,null,Type.EmptyTypes,null);if(method==null)throw new InvalidOperationException("Installed SDK does not expose public Interact()");method.Invoke(b,null);return new JObject{["dispatched"]=true,["note"]="Called UdonBehaviour.Interact directly; not a physics raycast or proof of player input or gameplay effects."}; }
            if(action=="send_event") { ToolCatalog.Write(true); if(!EditorApplication.isPlaying)throw new InvalidOperationException("Udon events may only run in Play Mode");var c=ToolCatalog.FindComponent(a.Value<int>("id"));var b=IsProxy(c)?Backing(c):c;if(b==null||b.GetType().FullName!="VRC.Udon.UdonBehaviour")throw new ArgumentException("Udon behaviour ID required");string evt=ToolCatalog.Required(a,"event");string validation=a.Value<bool?>("verify_export")==true?ValidateEvent(b,evt):"not_requested";var method=b.GetType().GetMethod("SendCustomEvent",new[]{typeof(string)});if(method==null)throw new InvalidOperationException("SendCustomEvent unavailable");method.Invoke(b,new object[]{evt});return new JObject{["dispatched"]=true,["event_validation"]=validation,["note"]="Event was dispatched, not a guarantee of gameplay effects."}; }
            if(action=="prepare"||action=="attach")
            {
                ToolCatalog.Write(); string sourcePath=ToolCatalog.Required(a,"path"); var status=ScriptImports.Status(sourcePath);
                if(status.Value<string>("status")!="compiled_type_available") { status["attached"]=false; status["next"]="Use udonsharp status; if file exists but MonoScript is missing after import settles, call udonsharp reimport once. Do not recreate or overwrite the script."; return status; }
                var script=AssetDatabase.LoadAssetAtPath<MonoScript>(sourcePath); var type=script.GetClass();
                var programType=RequireType("UdonSharp.UdonSharpProgramAsset"); var program=Invoke(programType,"GetProgramAssetForClass",type) as ScriptableObject;
                if(program==null)
                {
                    string path=System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(script),".asset").Replace('\\','/'); var input=new JObject{["path"]=path}; EditorOps.AssetPath(input,"path",".asset",true);
                    var asset=ScriptableObject.CreateInstance(programType); var field=programType.GetField("sourceCsScript",BindingFlags.Public|BindingFlags.Instance); if(field==null||!field.FieldType.IsAssignableFrom(typeof(MonoScript))) { Object.DestroyImmediate(asset); throw new InvalidOperationException("SDK sourceCsScript API unavailable"); }
                    field.SetValue(asset,script); AssetDatabase.CreateAsset(asset,path); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
                    EditorApplication.delayCall+=()=>{try{Invoke(programType,"CompileAllCsPrograms",true);}catch(Exception e){Debug.LogError("Project Bridge Udon compile: "+e.GetBaseException().Message);}};
                    return new JObject{["status"]="program_created",["path"]=path,["attached"]=false,["next"]="Wait for compilation and editor reconciliation, inspect console, then call attach again."};
                }
                if(action=="prepare")return new JObject{["status"]="program_exists",["program"]=EditorOps.Info(program)};
                var go=ToolCatalog.FindObject(a.Value<int>("id"));
                var existing=go.GetComponents(type).OfType<Component>().Where(c=>c!=null).ToArray();
                if(existing.Length>0) { var c=existing[0]; var b=Backing(c); if(b==null)throw new InvalidOperationException("Existing proxy has no backing UdonBehaviour; repair in SDK inspector before retrying"); return Details(c,b,true); }
                return EditorOps.Atomic("Attach UdonSharp",()=>{
                    var proxy=AddProxy(go,type);
                    var backing=Backing(proxy); if(backing==null)throw new InvalidOperationException("SDK did not create a backing UdonBehaviour");
                    var result=Details(proxy,backing,false); EditorOps.Dirty(proxy); EditorOps.Dirty(backing); return result;
                });
            }
            var target=ToolCatalog.FindComponent(a.Value<int>("id")); if(!IsProxy(target))throw new ArgumentException("Use UdonSharp proxy component ID, not backing UdonBehaviour ID"); var ub=Backing(target); if(ub==null)throw new InvalidOperationException("Proxy has no backing behaviour");
            if(action=="inspect") { Invoke(Utility,"CopyUdonToProxy",target); return Details(target,ub,true); }
            if(action!="set_fields") throw new ArgumentException("Unsupported Udon behaviour action: "+action);
            return EditorOps.Atomic("Set UdonSharp fields",()=>{
                Invoke(Utility,"CopyUdonToProxy",target); var values=a["fields"] as JObject ?? throw new ArgumentException("fields object required"); var so=new SerializedObject(target); Undo.RecordObjects(new Object[]{target,ub},"Set Udon fields");
                foreach(var item in values.Properties()) { var field=target.GetType().GetField(item.Name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); if(field==null||field.IsStatic||field.IsInitOnly||(!field.IsPublic&&!field.IsDefined(typeof(SerializeField),true))||field.IsNotSerialized)throw new ArgumentException("Not a serialized script field: "+item.Name); var p=so.FindProperty(item.Name); if(p==null||!p.editable)throw new ArgumentException("Field not editable: "+item.Name); try{ToolCatalog.AssignProperty(p,item.Value,field.FieldType);}catch(Exception e){throw new ArgumentException("Field "+item.Name+" ("+field.FieldType.Name+"): "+e.Message,e);} }
                so.ApplyModifiedProperties(); SyncProxy(target,ub); return Details(target,ub,true);
            });
        }
        internal static JToken ObserveVariable(int id,string name)
        {
            var proxy=ToolCatalog.FindComponent(id);
            if(!IsProxy(proxy))throw new ArgumentException("Use the live UdonSharp proxy component ID");
            var field=proxy.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public);
            if(field==null||field.IsStatic||field.IsNotSerialized||field.IsInitOnly||field.DeclaringType==Base)throw new ArgumentException("Require a public serialized script field: "+name);
            Type type=field.FieldType;
            if(type!=typeof(bool)&&type!=typeof(int)&&type!=typeof(float)&&type!=typeof(string))throw new ArgumentException("Observation supports Bool, Int32, Single and String fields");
            var ub=Backing(proxy);if(ub==null)throw new InvalidOperationException("Proxy has no backing behaviour");
            var read=ub.GetType().GetMethod("GetProgramVariable",new[]{typeof(string)});
            if(read==null)throw new InvalidOperationException("Public GetProgramVariable unavailable");
            object value=read.Invoke(ub,new object[]{name});
            if(value==null||value.GetType()!=type)throw new InvalidOperationException("Live program variable unavailable or type mismatch: "+name);
            if(value is float f&&(float.IsNaN(f)||float.IsInfinity(f)))throw new InvalidOperationException("Non-finite live variable");
            return new JValue(value);
        }
        private static JObject Details(Component proxy,Component backing,bool existed)
        {
            var so=new SerializedObject(backing); var p=so.FindProperty("programSource"); if(p==null||p.objectReferenceValue==null)throw new InvalidOperationException("Backing programSource is missing; inspect SDK program asset");
            return new JObject{["attached"]=true,["already_present"]=existed,["proxy"]=ToolCatalog.ComponentInfo(proxy),["backing_id"]=backing.GetInstanceID(),["program_path"]=AssetDatabase.GetAssetPath(p.objectReferenceValue),["note"]="Backing program is linked; verify Udon compilation and ClientSim/Build & Test."};
        }
    }
}
