using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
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
                    if(source!=null)asset=source.GetType().GetMethod("GetSerializedUdonProgramAsset",Type.EmptyTypes)?.Invoke(source,null) as Object;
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
        const string CompileKey="TimingPlanet.ProjectBridge.UdonCompile.v1";
        static JObject compileJob;
        static JObject CompileJob
        {
            get
            {
                if(compileJob==null)
                {
                    try{compileJob=JObject.Parse(SessionState.GetString(CompileKey,"{}"));}
                    catch{compileJob=new JObject();}
                }
                var retired=DeveloperWorkflowPolicy.RetireUdonCompile(compileJob.Value<string>("state"),compileJob.Value<string>("domain")==BridgeServer.Domain,
                    ScriptImports.Expired(compileJob.Value<string>("requested_utc"),DateTime.UtcNow,120));
                if(retired!=null)FinishCompile(retired);
                return compileJob;
            }
        }
        static void SaveCompile()=>SessionState.SetString(CompileKey,compileJob.ToString(Newtonsoft.Json.Formatting.None));
        static void FinishCompile(string state){compileJob["state"]=state;compileJob["finished_utc"]=DateTime.UtcNow.ToString("o");SaveCompile();}
        internal static bool CompileScheduled=>new[]{"queued","dispatching"}.Contains(CompileJob.Value<string>("state"));
        internal static JObject CompileStatus()=>(JObject)CompileJob.DeepClone();
        static void RequireCompilerPermission()
        {
            ToolCatalog.Write();
            if(!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable source edits before project-wide Udon compilation");
            if(ScriptImports.HasPending||BridgeLogs.NeedsPump||TestRunnerOps.BlocksRemote||Lightmapping.isRunning||EnvironmentOps.NativeBakePending)
                throw new InvalidOperationException("Wait for script imports, tests and lighting before Udon compilation");
        }
        static bool ScheduleCompile(Type type)
        {
            if(CompileScheduled)return false;
            compileJob=new JObject{["job_id"]=Guid.NewGuid().ToString("N"),["domain"]=BridgeServer.Domain,["state"]="queued",
                ["requested_utc"]=DateTime.UtcNow.ToString("o"),["sdk_type"]=type.FullName,
                ["note"]="Project-wide SDK compile. Dispatch return is not proof of a successful Udon build. Inspect console; never replay interrupted_unknown automatically."};
            SaveCompile();EditorWake.RequestDeferred();return true;
        }
        // Called only by the shared main-thread deferred pump, outside RPC dispatch.
        internal static void PumpCompile()
        {
            var job=CompileJob;
            if(job.Value<string>("state")!="queued")return;
            // Let the scheduling response leave the server before invoking SDK code.
            if(!ScriptImports.Expired(job.Value<string>("requested_utc"),DateTime.UtcNow,1))return;
            try
            {
                RequireCompilerPermission();
                var type=RequireType(job.Value<string>("sdk_type"));
                job["state"]="dispatching";job["dispatched_utc"]=DateTime.UtcNow.ToString("o");SaveCompile();
                Invoke(type,"CompileAllCsPrograms",true);
                FinishCompile("dispatch_returned");
            }
            catch(Exception e)
            {
                bool dispatched=job.Value<string>("state")=="dispatching";
                job["error"]=e.GetBaseException().Message;
                FinishCompile(dispatched?"dispatch_failed_or_unknown":"rejected_before_dispatch");
                Debug.LogError("Project Bridge Udon compile not completed: "+e.GetBaseException().Message);
            }
        }
        internal static JObject Run(string action,JObject a)
        {
            if(Base==null)throw new InvalidOperationException("Install VRChat Worlds SDK / UdonSharp first");
            if(action=="compile") { RequireCompilerPermission(); var type=RequireType("UdonSharp.UdonSharpProgramAsset"); bool queued=ScheduleCompile(type);return new JObject{["scheduled"]=queued,["already_scheduled"]=!queued,["compile_job"]=CompileStatus(),["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning,["note"]="Inspect console for actual compiler result."}; }
            if(action=="interact") { ToolCatalog.Write(true); if(!EditorApplication.isPlaying||EditorApplication.isPaused||PlayTransitions.Pending)throw new InvalidOperationException("Interact requires stable unpaused Play Mode");var c=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id"));var b=IsProxy(c)?Backing(c):c;if(b==null||b.GetType().FullName!="VRC.Udon.UdonBehaviour"||!b.gameObject.activeInHierarchy||!(b is Behaviour behaviour)||!behaviour.enabled)throw new ArgumentException("Active enabled UdonBehaviour required");var method=b.GetType().GetMethod("Interact",BindingFlags.Public|BindingFlags.Instance,null,Type.EmptyTypes,null);if(method==null)throw new InvalidOperationException("Installed SDK does not expose public Interact()");method.Invoke(b,null);return new JObject{["dispatched"]=true,["note"]="Called UdonBehaviour.Interact directly; not a physics raycast or proof of player input or gameplay effects."}; }
            if(action=="send_event") { ToolCatalog.Write(true); if(!EditorApplication.isPlaying||EditorApplication.isPaused||PlayTransitions.Pending)throw new InvalidOperationException("Udon events require stable unpaused Play Mode");var c=ToolCatalog.FindComponent(a.Value<int>("id"));var b=IsProxy(c)?Backing(c):c;if(b==null||b.GetType().FullName!="VRC.Udon.UdonBehaviour")throw new ArgumentException("Udon behaviour ID required");string evt=ToolCatalog.Required(a,"event");string validation=a.Value<bool?>("verify_export")==true?ValidateEvent(b,evt):"not_requested";var method=b.GetType().GetMethod("SendCustomEvent",new[]{typeof(string)});if(method==null)throw new InvalidOperationException("SendCustomEvent unavailable");method.Invoke(b,new object[]{evt});return new JObject{["dispatched"]=true,["event_validation"]=validation,["note"]="Event was dispatched, not a guarantee of gameplay effects."}; }
            if(action=="prepare"||action=="attach")
            {
                ToolCatalog.Write();
                var go=action=="attach"?ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id")):null;
                string sourcePath=ToolCatalog.Required(a,"path"); var status=ScriptImports.Status(sourcePath);
                if(status.Value<string>("status")!="compiled_type_available") { status["attached"]=false; status["next"]="Use udonsharp status; if file exists but MonoScript is missing after import settles, call udonsharp reimport once. Do not recreate or overwrite the script."; return status; }
                var script=AssetDatabase.LoadAssetAtPath<MonoScript>(sourcePath); var type=script.GetClass();
                var programType=RequireType("UdonSharp.UdonSharpProgramAsset"); var program=Invoke(programType,"GetProgramAssetForClass",type) as ScriptableObject;
                if(program==null)
                {
                    RequireCompilerPermission();UdonTools.Resolve(sourcePath,true);
                    string path=System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(script),".asset").Replace('\\','/'); var input=new JObject{["path"]=path}; EditorOps.AssetPath(input,"path",".asset",true);
                    var asset=ScriptableObject.CreateInstance(programType); var field=programType.GetField("sourceCsScript",BindingFlags.Public|BindingFlags.Instance); if(field==null||!field.FieldType.IsAssignableFrom(typeof(MonoScript))) { Object.DestroyImmediate(asset); throw new InvalidOperationException("SDK sourceCsScript API unavailable"); }
                    field.SetValue(asset,script); AssetDatabase.CreateAsset(asset,path); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
                    bool scheduled=ScheduleCompile(programType);
                    return new JObject{["status"]="program_created",["path"]=path,["attached"]=false,["compile_scheduled"]=scheduled,["compile_job"]=CompileStatus(),["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning,["next"]="Wait for compilation and editor reconciliation, inspect console, then call attach again."};
                }
                if(action=="prepare")return new JObject{["status"]="program_exists",["program"]=EditorOps.Info(program)};
                var existing=go.GetComponents(type).OfType<Component>().Where(c=>c!=null).ToArray();
                if(existing.Length>1)throw new InvalidOperationException("Multiple matching Udon proxies; inspect and choose explicitly before attaching");
                if(existing.Length>0) { var c=existing[0]; var b=Backing(c); if(b==null)throw new InvalidOperationException("Existing proxy has no backing UdonBehaviour; repair in SDK inspector before retrying"); return Details(c,b,true); }
                return EditorOps.Atomic("Attach UdonSharp",()=>{
                    var proxy=AddProxy(go,type);
                    var backing=Backing(proxy); if(backing==null)throw new InvalidOperationException("SDK did not create a backing UdonBehaviour");
                    var result=Details(proxy,backing,false); EditorOps.Dirty(proxy); EditorOps.Dirty(backing); return result;
                });
            }
            var target=ToolCatalog.FindComponent(a.Value<int>("id")); if(!IsProxy(target))throw new ArgumentException("Use UdonSharp proxy component ID, not backing UdonBehaviour ID"); var ub=Backing(target); if(ub==null)throw new InvalidOperationException("Proxy has no backing behaviour");
            if(action=="inspect") { var details=Details(target,ub,true);details["note"]="Serialized proxy snapshot only; no CopyUdonToProxy mutation. Runtime scalar observations use runtime_test.observe.";return details; }
            if(action!="set_fields") throw new ArgumentException("Unsupported Udon behaviour action: "+action);
            return EditorOps.Atomic("Set UdonSharp fields",()=>{
                var values=a["fields"] as JObject ?? throw new ArgumentException("fields object required");Undo.RecordObjects(new Object[]{target,ub},"Set Udon fields");Invoke(Utility,"CopyUdonToProxy",target);var so=new SerializedObject(target);
                foreach(var item in values.Properties()) { var field=target.GetType().GetField(item.Name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); if(field==null||field.IsStatic||field.IsInitOnly||(!field.IsPublic&&!field.IsDefined(typeof(SerializeField),true))||field.IsNotSerialized)throw new ArgumentException("Not a serialized script field: "+item.Name); var p=so.FindProperty(item.Name); if(p==null||!p.editable)throw new ArgumentException("Field not editable: "+item.Name); try{ToolCatalog.AssignProperty(p,item.Value,field.FieldType);}catch(Exception e){throw new ArgumentException("Field "+item.Name+" ("+field.FieldType.Name+"): "+e.Message,e);} }
                so.ApplyModifiedProperties(); SyncProxy(target,ub); return Details(target,ub,true);
            });
        }
        // Use only the public non-refreshing UdonSharp getter. The ordinary SDK property
        // may generate files. Never infer ownership from a filename alone.
        internal static JObject Cleanup(JObject a,bool preview)
        {
            AssetWorkflow.StableInspection();
            if(!preview){ToolCatalog.Write();if(!BridgeServer.AllowSourceWrites)throw new InvalidOperationException("Enable source writes for Udon cleanup");}
            if(Lightmapping.isRunning||EnvironmentOps.NativeBakePending||ScriptImports.HasPending||BridgeLogs.NeedsPump||CompileScheduled||TestRunnerOps.BlocksRemote)
                throw new InvalidOperationException("Wait for lighting, compilation and tests before cleanup");
            string sourcePath=ToolCatalog.Required(a,"path");
            if(!sourcePath.StartsWith("Assets/ProjectBridge/",StringComparison.Ordinal))throw new ArgumentException("Cleanup limited to managed Assets/ProjectBridge scripts; broader source permission does not permit deletion");
            UdonTools.Resolve(sourcePath,false);
            var script=AssetDatabase.LoadAssetAtPath<MonoScript>(sourcePath);
            var type=script==null?null:script.GetClass();
            if(type==null||!IsProxyType(type)||type==Base||type.IsAbstract)throw new ArgumentException("Require a compiled concrete UdonSharp source");
            var programType=RequireType("UdonSharp.UdonSharpProgramAsset");
            var program=Invoke(programType,"GetProgramAssetForClass",type) as ScriptableObject;
            string programPath=program==null?null:AssetDatabase.GetAssetPath(program);
            if(program==null||program.GetType()!=programType||programPath!=Path.ChangeExtension(sourcePath,".asset")||AssetDatabase.LoadMainAssetAtPath(programPath)!=program)
                throw new InvalidOperationException("Require an exact same-stem main UdonSharp program asset; no guessed or arbitrary asset cleanup");
            var field=programType.GetField("sourceCsScript",BindingFlags.Public|BindingFlags.Instance);
            if(field==null||(field.GetValue(program) as MonoScript)!=script)throw new InvalidOperationException("Program source link could not be verified");
            string programGuid=AssetDatabase.AssetPathToGUID(programPath);
            if(string.IsNullOrEmpty(programGuid))throw new InvalidOperationException("Program GUID missing");
            var getter=programType.GetMethod("GetSerializedUdonProgramAsset",BindingFlags.Public|BindingFlags.Instance,null,Type.EmptyTypes,null);
            if(getter==null)throw new InvalidOperationException("Installed SDK lacks non-refreshing serialized-program getter; use manual cleanup");
            var generated=getter.Invoke(program,null) as Object;
            string generatedPath="Assets/SerializedUdonPrograms/"+programGuid+".asset";
            var paths=new List<string>{sourcePath,programPath};
            if(generated!=null)
            {
                if(AssetDatabase.GetAssetPath(generated)!=generatedPath||generated.name!=programGuid||AssetDatabase.LoadMainAssetAtPath(generatedPath)!=generated)
                    throw new InvalidOperationException("Generated program ownership or location is not canonical; use manual cleanup");
                paths.Add(generatedPath);
            }
            else if(File.Exists(generatedPath)||File.Exists(generatedPath+".meta")||AssetDatabase.LoadMainAssetAtPath(generatedPath)!=null)
                throw new InvalidOperationException("Unlinked generated program exists; use manual cleanup");
            foreach(var path in paths)EditorOps.AssetPath(new JObject{["path"]=path},"path",null);
            var identities=paths.Select(AssetWorkflow.Identity).ToArray();
            if(identities.Any(x=>string.IsNullOrEmpty(x.Value<string>("guid"))))throw new InvalidOperationException("Missing cleanup identity");
            string token=DeveloperWorkflowPolicy.ReviewToken(new[]{"udon-cleanup-v1",BridgeServer.Domain,BridgeServer.SceneToken}
                .Concat(identities.SelectMany(x=>new[]{x.Value<string>("path"),x.Value<string>("guid"),x.Value<string>("revision")})).ToArray());
            var result=new JObject{["preview"]=preview,["trashed"]=false,["assets"]=new JArray(identities),["plan_token"]=token,
                ["compiler_scope_warning"]=DeveloperWorkflowPolicy.CompilerScopeWarning,
                ["note"]="Saved Unity dependencies and live dirty objects are checked, not arbitrary C# type usage, reflection, strings or external runtime references. Review those manually. Backups are not Undo."};
            var scenes=Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Where(s=>!s.IsValid()||!s.isLoaded||EditorSceneManager.IsPreviewScene(s)||ToolCatalog.IsNdmfPreviewScene(s)||s.isDirty||string.IsNullOrEmpty(s.path)).ToArray();
            if(scenes.Length>0){result["blocked_by"]="dirty_or_non_normal_scenes";return result;}
            var dirty=EditorOps.DirtyObjects();
            if(dirty.Length>128){result["blocked_by"]="dirty_scan_limit";return result;}
            var evidence=new JArray();
            foreach(var d in dirty)foreach(var path in paths)evidence.Add(new JObject{["path"]=AssetDatabase.GetAssetPath(d),["target"]=path,["id"]=d.GetInstanceID(),["relation"]=EditorOps.DirtyRelation(d,path)});
            result["dirty_classification"]=evidence;
            if(evidence.Any(x=>DeveloperWorkflowPolicy.IsBlockingCleanupRelation(x.Value<string>("relation")))||
                (dirty.Length>0&&a.Value<bool?>("allow_unrelated_dirty")!=true)){result["blocked_by"]="dirty_assets";return result;}
            var reviewed=new HashSet<string>(paths,StringComparer.Ordinal);
            var candidates=AssetDatabase.GetAllAssetPaths().Where(x=>(x.StartsWith("Assets/",StringComparison.Ordinal)||x.StartsWith("Packages/",StringComparison.Ordinal))&&!reviewed.Contains(x)&&!AssetDatabase.IsValidFolder(x)).ToArray();
            if(candidates.Length>20000){result["blocked_by"]="reference_scan_limit";return result;}
            var references=candidates.Where(x=>DeveloperWorkflowPolicy.IsExternalCleanupReference(x,AssetDatabase.GetDependencies(x,false),reviewed)).Take(30).ToArray();
            result["references"]=new JArray(references);
            if(references.Length>0){result["blocked_by"]="saved_references";return result;}
            result["saved_reference_scan_clear"]=true;
            if(preview)return result;
            if(a.Value<bool?>("confirm")!=true||a.Value<bool?>("reviewed_code_references")!=true||ToolCatalog.Required(a,"plan_token")!=token)
                throw new InvalidOperationException("Require current cleanup plan_token, confirm=true and reviewed_code_references=true after manual code review");
            var backups=new JObject();
            var raw=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string path in paths)
            {
                backups[path]=AssetWorkflow.Backup(path);
                raw[path]=DeveloperWorkflowPolicy.ReviewToken(AssetWorkflow.FileHash(path),AssetWorkflow.FileHash(path+".meta"));
            }
            result["backups"]=backups;
            foreach(var id in identities)if(!JToken.DeepEquals(id,AssetWorkflow.Identity(id.Value<string>("path"))))
                throw new InvalidOperationException("Cleanup identity changed after backup; no trash attempted");
            foreach(string path in paths)
            {
                EditorOps.AssetPath(new JObject{["path"]=path},"path",null);
                if(!File.Exists(path)||!File.Exists(path+".meta")||
                    raw[path]!=DeveloperWorkflowPolicy.ReviewToken(AssetWorkflow.FileHash(path),AssetWorkflow.FileHash(path+".meta")))
                    throw new InvalidOperationException("Asset changed after backup; no trash attempted: "+path);
            }
            // Unity's group API reports failed paths. Never replay or roll back a partial result.
            var failed=new List<string>();bool accepted=false;
            try{accepted=AssetDatabase.MoveAssetsToTrash(paths.AsEnumerable().Reverse().ToArray(),failed);}
            catch(Exception e){result["error"]=e.GetBaseException().Message;}
            var remaining=paths.Where(path=>File.Exists(path)||File.Exists(path+".meta")||AssetDatabase.LoadMainAssetAtPath(path)!=null).ToArray();
            result["reported_failed_paths"]=new JArray(failed);
            result["moved"]=new JArray(paths.Where(path=>!remaining.Contains(path)));
            result["remaining"]=new JArray(remaining);
            result["trashed"]=accepted&&failed.Count==0&&remaining.Length==0&&result["error"]==null;
            result["outcome"]=result.Value<bool>("trashed")?"complete":"partial_or_unknown";
            result["note"]="Moved paths are observed absent from the project, not proof of OS trash retention; version control providers may differ. Keep verified backups.";
            return result;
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
            var read=DeveloperWorkflowPolicy.UdonVariableGetter(ub.GetType());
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
