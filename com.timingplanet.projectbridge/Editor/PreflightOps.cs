using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    internal static class PreflightOps
    {
        internal static JObject Run(JObject a)
        {
            var scene=SceneManager.GetActiveScene();var objects=ToolCatalog.Objects().ToArray();var issues=new JArray();
            void Issue(string severity,string code,string message,GameObject go=null){var issue=new JObject{["severity"]=severity,["code"]=code,["message"]=message};if(go!=null){issue["id"]=go.GetInstanceID();issue["path"]=ToolCatalog.HierarchyPath(go);}issues.Add(issue);}
            var type=VrchatTools.FindType("VRC.SDK3.Components.VRCSceneDescriptor","VRC.SDKBase.VRC_SceneDescriptor");var avatarType=VrchatTools.FindType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor");
            string kind=a.Value<string>("kind")??"world";var descriptorType=kind=="world"?type:avatarType;var descriptors=descriptorType==null?Array.Empty<Component>():objects.SelectMany(go=>go.GetComponents(descriptorType)).Where(c=>c!=null).ToArray();
            if(descriptorType==null)Issue("error","sdk_missing","Required SDK descriptor API unavailable");
            else if(kind=="world"&&descriptors.Length!=1)Issue("error","descriptor_count","World requires one scene descriptor; found "+descriptors.Length);
            else if(kind=="avatar"&&descriptors.Length==0)Issue("error","descriptor_count","No avatar descriptor in active scene");
            if(string.IsNullOrEmpty(scene.path)||scene.isDirty)Issue("warning","unsaved_scene","Save or review active scene before SDK build");if(SceneManager.sceneCount>1)Issue("warning","multiple_scenes","Multiple loaded scenes; only active scene scanned");
            var compilation=BridgeLogs.Compilation();if(EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)Issue("error","editor_busy","Return to idle Edit Mode before SDK build");
            if((compilation.Value<int?>("error_count")??0)>0)Issue("error","compiler_errors","Last observed compiler diagnostics include errors");else if(compilation.Value<string>("state")!="finished")Issue("warning","compilation_unverified","No finished compilation observed; inspect Unity console");
            foreach(var descriptor in descriptors){if(!descriptor.gameObject.activeInHierarchy)Issue("warning","inactive_descriptor","Descriptor is inactive",descriptor.gameObject);if(kind=="world"){
                var spawns=new SerializedObject(descriptor).FindProperty("spawns");if(spawns==null||!spawns.isArray)Issue("warning","spawn_schema_unknown","SDK spawn field unavailable; inspect manually",descriptor.gameObject);
                else{if(spawns.arraySize==0)Issue("warning","no_spawns","No explicit spawns configured; verify SDK fallback",descriptor.gameObject);var seen=new System.Collections.Generic.HashSet<int>();for(int i=0;i<spawns.arraySize;i++){var t=spawns.GetArrayElementAtIndex(i).objectReferenceValue as Transform;if(t==null)Issue("error","missing_spawn","Null spawn reference at index "+i,descriptor.gameObject);else if(t.gameObject.scene!=scene)Issue("error","external_spawn","Spawn points outside active scene",descriptor.gameObject);else if(!seen.Add(t.GetInstanceID()))Issue("warning","duplicate_spawn","Repeated spawn reference",descriptor.gameObject);}}
            }else{
                if(descriptor.GetComponent<Animator>()==null)Issue("error","avatar_animator_missing","Avatar root Animator missing",descriptor.gameObject);
                var audit=VrcCreation.AuditExpressions(descriptor);
                foreach(var item in (JArray)audit["issues"])Issue("warning",item.Value<string>("code"),item.ToString(Newtonsoft.Json.Formatting.None),descriptor.gameObject);
                if(audit.Value<bool>("truncated"))Issue("warning","expression_audit_truncated","Expression menu traversal capped; inspect remaining menus",descriptor.gameObject);
            }}
            var udon=VrchatTools.FindType("VRC.Udon.UdonBehaviour");var pickup=VrchatTools.FindType("VRC.SDK3.Components.VRCPickup","VRC.SDKBase.VRC_Pickup");var sync=VrchatTools.FindType("VRC.SDK3.Components.VRCObjectSync");
            foreach(var go in objects){int missing=GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);if(missing>0)Issue("error","missing_script",missing+" missing script component(s)",go);
                foreach(var renderer in go.GetComponents<Renderer>())if(renderer.sharedMaterials.Any(m=>m==null))Issue("warning","missing_material","Renderer has null material slot",go);
                if(kind=="world"){
                    if((pickup!=null&&go.GetComponent(pickup)!=null)||(sync!=null&&go.GetComponent(sync)!=null)){if(go.GetComponent<Rigidbody>()==null)Issue("warning","missing_rigidbody","Pickup or Object Sync has no local Rigidbody",go);}
                    if(udon!=null)foreach(var c in go.GetComponents(udon)){var so=new SerializedObject(c);var source=so.FindProperty("programSource");var program=so.FindProperty("serializedProgramAsset");if(source!=null&&program!=null&&source.objectReferenceValue==null&&program.objectReferenceValue==null)Issue("warning","missing_udon_program","Both known Udon program references are null",go);}
                }
            }
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200),errors=issues.Count(i=>i.Value<string>("severity")=="error");return new JObject{["kind"]=kind,["scene"]=scene.path,["build_target"]=EditorUserBuildSettings.activeBuildTarget.ToString(),["descriptor_count"]=descriptors.Length,["objects_scanned"]=objects.Length,["error_count"]=errors,["warning_count"]=issues.Count-errors,["total"]=issues.Count,["offset"]=offset,["issues"]=new JArray(issues.Skip(offset).Take(limit)),["status"]=errors>0?"issues_found":"no_blockers_detected_by_local_checks",["official_sdk_validation"]=false,["note"]="Read-only TP-MCP heuristic checks, not SDK validation or permission to upload. Open VRChat SDK Control Panel > Builder for authoritative validation and Build & Test. No build or upload started."};
        }
    }
}
