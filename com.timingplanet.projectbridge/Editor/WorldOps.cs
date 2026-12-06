using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    internal static class WorldOps
    {
        private static Type Pickup => VrchatTools.FindType("VRC.SDK3.Components.VRCPickup","VRC.SDKBase.VRC_Pickup");
        private static Type Sync => VrchatTools.FindType("VRC.SDK3.Components.VRCObjectSync");
        private static Type Udon => VrchatTools.FindType("VRC.Udon.UdonBehaviour");
        private static Type Descriptor => VrchatTools.FindType("VRC.SDK3.Components.VRCSceneDescriptor","VRC.SDKBase.VRC_SceneDescriptor");
        private static GameObject ActiveObject(int id)
        {
            var go=ToolCatalog.FindObject(id);
            if(go.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Object must belong to the active scene");
            return go;
        }
        private static Component Get(GameObject go,Type type)=>type==null?null:go.GetComponent(type);
        private static JObject Ref(Component c)=>c==null?null:new JObject{["id"]=c.GetInstanceID(),["type"]=c.GetType().FullName};
        private static JObject PickupInfo(GameObject go)
        {
            var rb=go.GetComponent<Rigidbody>(); var pickup=Get(go,Pickup); var sync=Get(go,Sync);
            var colliders=go.GetComponents<Collider>(); var warnings=new JArray();
            if(pickup!=null && rb==null)warnings.Add("Pickup is missing a Rigidbody on the same object.");
            if(pickup!=null && !colliders.Any(c=>c.enabled&&!c.isTrigger))warnings.Add("Pickup has no enabled non-trigger collider on the same object; inspect interaction in VRChat.");
            if(pickup!=null && sync==null)warnings.Add("No Object Sync: movement is local unless another system synchronizes it.");
            if(sync!=null && rb==null)warnings.Add("Object Sync has no Rigidbody; verify intended physics configuration.");
            return new JObject{["id"]=go.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(go),["pickup"]=Ref(pickup),["object_sync"]=Ref(sync),["rigidbody"]=rb==null?null:new JObject{["id"]=rb.GetInstanceID(),["mass"]=rb.mass,["gravity"]=rb.useGravity,["kinematic"]=rb.isKinematic},["colliders"]=new JArray(colliders.Select(c=>new JObject{["id"]=c.GetInstanceID(),["type"]=c.GetType().Name,["enabled"]=c.enabled,["trigger"]=c.isTrigger})),["warnings"]=warnings};
        }
        private static JObject UdonInfo(Component c)
        {
            var so=new SerializedObject(c); var source=so.FindProperty("programSource");var program=so.FindProperty("serializedProgramAsset");
            var sync=so.FindProperty("SyncMethod")??so.FindProperty("syncMethod")??so.FindProperty("_syncMethod");
            string mode=null;
            if(sync!=null&&sync.propertyType==SerializedPropertyType.Enum&&sync.enumValueIndex>=0&&sync.enumValueIndex<sync.enumNames.Length)mode=sync.enumNames[sync.enumValueIndex];
            return new JObject{["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject),["program_source"]=AssetDatabase.GetAssetPath(source?.objectReferenceValue),["program_source_field_available"]=source!=null,["compiled_asset"]=AssetDatabase.GetAssetPath(program?.objectReferenceValue),["compiled_asset_field_available"]=program!=null,["serialized_sync_mode"]=mode,["sync_field"]=sync?.propertyPath,["sync_raw_integer"]=sync!=null&&sync.propertyType==SerializedPropertyType.Integer?(JToken)new JValue(sync.intValue):JValue.CreateNull()};
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action=="audit")
            {
                var objects=ToolCatalog.Objects().ToArray();
                int limit=ToolCatalog.Limit(a,100,300),offset=Math.Max(0,a.Value<int?>("offset")??0);
                var physical=objects.Where(go=>Get(go,Pickup)!=null||Get(go,Sync)!=null).ToArray();
                var behaviours=Udon==null?new Component[0]:objects.SelectMany(go=>go.GetComponents(Udon)).Where(c=>c!=null).ToArray();
                return new JObject{["pickup_api_available"]=Pickup!=null,["object_sync_api_available"]=Sync!=null,["udon_api_available"]=Udon!=null,["physical_total"]=physical.Length,["udon_total"]=behaviours.Length,["offset"]=offset,["limit"]=limit,["physical"]=new JArray(physical.Skip(offset).Take(limit).Select(PickupInfo)),["udon"]=new JArray(behaviours.Skip(offset).Take(limit).Select(UdonInfo)),["note"]="Static scene inspection only. Unknown serialized sync modes are not inferred; ownership, latency and late-join behavior require multiplayer testing."};
            }
            if(action=="inspect_pickup")return PickupInfo(ActiveObject(a.Value<int>("id")));
            if(action=="set_spawns")return SetSpawns(a);
            if(action!="configure_pickup")throw new ArgumentException("Unknown world networking action");
            ToolCatalog.Write(); var target=ActiveObject(a.Value<int>("id"));
            if(Pickup==null||!typeof(Component).IsAssignableFrom(Pickup)||Pickup.IsAbstract)throw new InvalidOperationException("VRChat Pickup API unavailable");
            bool networked=a.Value<bool?>("networked")??true;
            if(networked&&(Sync==null||!typeof(Component).IsAssignableFrom(Sync)||Sync.IsAbstract))throw new InvalidOperationException("VRChat Object Sync API unavailable");
            float? mass=a["mass"]==null?(float?)null:EditorOps.Number(a["mass"]);
            if(mass.HasValue&&mass.Value<=0)throw new ArgumentException("Mass must be positive");
            bool? gravity=a.Value<bool?>("gravity"),kinematic=a.Value<bool?>("kinematic");
            return EditorOps.Atomic("Configure VRChat pickup",()=>{
                var rb=target.GetComponent<Rigidbody>();
                if(rb==null) { Undo.AddComponent<Rigidbody>(target); rb=target.GetComponent<Rigidbody>(); }
                if(rb==null)throw new InvalidOperationException("Rigidbody creation failed");
                if(target.GetComponent<Collider>()==null) { Undo.AddComponent<BoxCollider>(target); if(target.GetComponent<Collider>()==null)throw new InvalidOperationException("Collider creation failed"); }
                if(Get(target,Pickup)==null) { Undo.AddComponent(target,Pickup); if(Get(target,Pickup)==null)throw new InvalidOperationException("Pickup creation failed"); }
                if(networked&&Get(target,Sync)==null) { Undo.AddComponent(target,Sync); if(Get(target,Sync)==null)throw new InvalidOperationException("Object Sync creation failed"); }
                Undo.RecordObject(rb,"Configure pickup physics");if(mass.HasValue)rb.mass=mass.Value;if(gravity.HasValue)rb.useGravity=gravity.Value;if(kinematic.HasValue)rb.isKinematic=kinematic.Value;
                EditorOps.Dirty(rb);var result=PickupInfo(target);result["note"]="Existing components and colliders retained. networked=false does not remove existing Object Sync. Validate in VRChat.";return result;
            });
        }
        // This narrow SDK operation is the only special-case array resize; generic protected fields stay protected.
        internal static void WriteSpawnArray(Component descriptor,Transform[] targets)
        {
            if(!VrchatTools.IsWorldDescriptor(descriptor)||descriptor.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Active scene VRChat descriptor required");
            var so=new SerializedObject(descriptor);var spawns=so.FindProperty("spawns");
            if(spawns==null||!spawns.isArray)throw new InvalidOperationException("SDK spawn array not available");
            // Record before editing, then reacquire each element and verify committed references.
            Undo.RegisterCompleteObjectUndo(descriptor,"Configure world spawns");
            spawns.arraySize=targets.Length;
            for(int i=0;i<targets.Length;i++)
            {
                var slot=spawns.GetArrayElementAtIndex(i);
                if(slot==null||slot.propertyType!=SerializedPropertyType.ObjectReference)throw new InvalidOperationException("Unexpected SDK spawn field");
                slot.objectReferenceValue=targets[i];
            }
            so.ApplyModifiedProperties();
            var actual=new SerializedObject(descriptor).FindProperty("spawns");
            if(actual==null||actual.arraySize!=targets.Length)throw new InvalidOperationException("SDK rejected spawn array size");
            for(int i=0;i<targets.Length;i++)
                if(actual.GetArrayElementAtIndex(i).objectReferenceValue!=targets[i])throw new InvalidOperationException("SDK rejected spawn reference at index "+i);
            EditorOps.Dirty(descriptor);
        }
        internal static JObject SetSpawns(JObject a)
        {
            ToolCatalog.Write();int id=ToolCatalog.RequiredId(a,"id");
            var selected=EditorUtility.InstanceIDToObject(id);
            var descriptor=selected as Component;
            if(selected is GameObject owner)
            {
                var matches=owner.GetComponents<Component>().Where(VrchatTools.IsWorldDescriptor).ToArray();
                if(matches.Length==1)descriptor=matches[0];
            }
            if(!VrchatTools.IsWorldDescriptor(descriptor)||descriptor.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Use the active-scene world descriptor component ID or its unique owning GameObject ID from vrchat_world.inspect");
            var ids=a["spawn_ids"] as JArray;
            if(ids==null||ids.Count<1||ids.Count>64||ids.Any(i=>i.Type!=JTokenType.Integer))throw new ArgumentException("Supply 1–64 spawn GameObject IDs");
            var targets=ids.Values<int>().Select(ActiveObject).ToArray();
            if(targets.Distinct().Count()!=targets.Length)throw new ArgumentException("Duplicate spawn objects");
            if(targets.Any(g=>!g.activeInHierarchy))throw new ArgumentException("Spawn objects must be active in hierarchy");
            var so=new SerializedObject(descriptor);var spawns=so.FindProperty("spawns");
            if(spawns==null||!spawns.isArray)throw new InvalidOperationException("SDK spawn array not available");
            if(a.Value<bool?>("replace")!=true&&spawns.arraySize>0)throw new InvalidOperationException("Existing spawn list: inspect first and explicitly pass replace=true");
            return EditorOps.Atomic("Configure world spawns",()=>{
                WriteSpawnArray(descriptor,targets.Select(g=>g.transform).ToArray());
                return new JObject{["descriptor_id"]=descriptor.GetInstanceID(),["spawns"]=new JArray(targets.Select(ToolCatalog.ObjectInfo)),["verified"]=true};
            });
        }
    }
}
