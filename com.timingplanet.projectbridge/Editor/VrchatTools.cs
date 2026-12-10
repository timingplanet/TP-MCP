using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class VrchatTools
    {
        internal static Type FindType(params string[] names)
        {
            foreach (var name in names) foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) { var type = assembly.GetType(name, false); if (type != null) return type; }
            return null;
        }
        private static IEnumerable<Component> Components() => ToolCatalog.Objects().SelectMany(go => go.GetComponents<Component>()).Where(c => c != null);
        private static bool Named(Component c, params string[] names) => names.Contains(c.GetType().Name);
        internal static bool IsWorldDescriptor(Component c)
        {
            if(c==null)return false;
            for(var type=c.GetType();type!=null;type=type.BaseType)
                if(type.FullName=="VRC.SDK3.Components.VRCSceneDescriptor"||type.FullName=="VRC.SDKBase.VRC_SceneDescriptor")return true;
            return false;
        }
        private static bool Descriptor(Component c) => IsWorldDescriptor(c);
        private static bool AvatarDescriptor(Component c) => Named(c, "VRCAvatarDescriptor");
        private static JObject Summary(Component c) => new JObject { ["id"] = c.GetInstanceID(), ["object_id"] = c.gameObject.GetInstanceID(), ["name"] = c.gameObject.name, ["type"] = c.GetType().FullName };
        private static JObject WorldDescriptor(Component c)
        {
            var so = new SerializedObject(c); var spawns = so.FindProperty("spawns"); var list = new JArray();
            if (spawns != null && spawns.isArray) for (int i = 0; i < Math.Min(spawns.arraySize, 200); i++) { var t = spawns.GetArrayElementAtIndex(i).objectReferenceValue as Transform; list.Add(t == null ? JValue.CreateNull() : (JToken)ToolCatalog.ObjectInfo(t.gameObject)); }
            var result = Summary(c); result["spawns"] = list; result["spawn_property_available"] = spawns != null && spawns.isArray; result["serialized"] = ToolCatalog.ComponentInfo(c); return result;
        }
        internal static JObject World(string action, JObject a)
        {
            var all = Components().ToArray(); var descriptors = all.Where(Descriptor).ToArray();
            if (action == "inspect") return new JObject { ["descriptors"] = new JArray(descriptors.Select(WorldDescriptor)), ["mirrors"] = new JArray(all.Where(c => Named(c, "VRCMirrorReflection", "VRC_MirrorReflection")).Take(300).Select(Summary)), ["pickups"] = new JArray(all.Where(c => Named(c, "VRCPickup", "VRC_Pickup")).Take(300).Select(Summary)), ["udon_behaviours"] = new JArray(all.Where(c => Named(c, "UdonBehaviour")).Take(300).Select(Summary)), ["object_syncs"] = new JArray(all.Where(c => Named(c, "VRCObjectSync")).Take(300).Select(Summary)), ["event_systems"] = new JArray(all.Where(c=>c.GetType().FullName=="UnityEngine.EventSystems.EventSystem").Select(Summary)), ["warnings"] = new JArray((descriptors.Length == 1 ? new string[0] : new[] { "Expected one world descriptor in active scene; found " + descriptors.Length }).Concat(all.Count(c=>c.GetType().FullName=="UnityEngine.EventSystems.EventSystem" && c.gameObject.activeInHierarchy && c is Behaviour b && b.enabled)>1 ? new[]{"Multiple enabled EventSystems in active scene; inspect before removing one."}:new string[0])) };
            if(action=="set_spawns")return WorldOps.SetSpawns(a);
            ToolCatalog.Write();
            var pos = a["position"] == null ? Vector3.zero : ToolCatalog.Vector(a["position"]); var rot = a["rotation"] == null ? Vector3.zero : ToolCatalog.Vector(a["rotation"]);
            if (action == "add_spawn")
            {
                if(a["scale"]!=null||a["material_path"]!=null)throw new ArgumentException("Scale and material are mirror-only inputs");
                var spawnParent=a["parent_id"]==null?null:ToolCatalog.FindObject(a.Value<int>("parent_id")).transform;
                if(spawnParent!=null&&spawnParent.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())throw new ArgumentException("Spawn parent must be in active scene");
                var d = a["id"] != null ? ToolCatalog.FindComponent(a.Value<int>("id")) : descriptors.Length == 1 ? descriptors[0] : null;
                if (d == null || !Descriptor(d) || d.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene()) throw new ArgumentException("Provide a world descriptor component ID from the active scene");
                var so = new SerializedObject(d); var spawns = so.FindProperty("spawns"); if (spawns == null || !spawns.isArray) throw new InvalidOperationException("SDK spawn property not supported; nothing changed");
                Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Bridge add world spawn");
                try { var go = new GameObject(ToolCatalog.CreationName(a.Value<string>("name") ?? "Spawn Point",spawnParent,a)); Undo.RegisterCreatedObjectUndo(go, "Create spawn"); if(spawnParent!=null)Undo.SetTransformParent(go.transform,spawnParent,"Parent spawn"); ToolCatalog.Place(go.transform,pos,rot,a); go.transform.localScale=Vector3.one; var existing=Enumerable.Range(0,spawns.arraySize).Select(i=>spawns.GetArrayElementAtIndex(i).objectReferenceValue as Transform); WorldOps.WriteSpawnArray(d,existing.Concat(new[]{go.transform}).ToArray()); Undo.CollapseUndoOperations(group); return WorldDescriptor(d); }
                catch { Undo.RevertAllDownToGroup(group); throw; }
            }
            var parent = a["parent_id"] == null ? null : ToolCatalog.FindObject(a.Value<int>("parent_id")).transform;
            if(parent!=null && parent.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene())throw new ArgumentException("Mirror parent must be in active scene");
            var scale=a["scale"]==null?Vector3.one:ToolCatalog.Vector(a["scale"]);
            if(scale.x<=0||scale.y<=0||scale.z<=0)throw new ArgumentException("Mirror scale must be positive");
            Material material=null;
            if(a["material_path"]!=null){material=AssetDatabase.LoadAssetAtPath<Material>(ToolCatalog.Required(a,"material_path"));if(material==null)throw new ArgumentException("Mirror material not found");}
            var mirror = FindType("VRC.SDK3.Components.VRCMirrorReflection",  "VRC.SDKBase.VRC_MirrorReflection");
            if (mirror == null || mirror.IsAbstract || !typeof(Component).IsAssignableFrom(mirror)) throw new InvalidOperationException("VRChat mirror component not found; install Worlds SDK");
            Undo.IncrementCurrentGroup(); int mirrorGroup = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Bridge create mirror");
            try { string name=ToolCatalog.CreationName(a.Value<string>("name") ?? "VRChat Mirror",parent,a); var go = GameObject.CreatePrimitive(PrimitiveType.Quad); Undo.RegisterCreatedObjectUndo(go, "Create mirror quad"); go.name = name; if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent mirror"); ToolCatalog.Place(go.transform,pos,rot,a); ToolCatalog.ApplyScale(go.transform,scale,a); if(material!=null){var renderer=go.GetComponent<MeshRenderer>();Undo.RecordObject(renderer,"Assign mirror material");renderer.sharedMaterial=material;EditorOps.Dirty(renderer);} var c = Undo.AddComponent(go, mirror); if (c == null) throw new InvalidOperationException("Could not add mirror component"); EditorSceneManager.MarkSceneDirty(go.scene); Undo.CollapseUndoOperations(mirrorGroup); var result = ToolCatalog.ObjectInfo(go); result["material_path"]=AssetDatabase.GetAssetPath(material); result["note"] = material==null?"Mirror component created, not a verified reflection. Assign a VRChat-compatible mirror material (e.g. FX/MirrorReflection if installed), check the quad faces the viewer, and verify in VRChat Build & Test.":"Selected material assigned; check the quad faces the viewer and verify shader compatibility and reflection in VRChat Build & Test."; return result; }
            catch { Undo.RevertAllDownToGroup(mirrorGroup); throw; }
        }
        internal static JObject Avatar(JObject a)
        {
            var all = Components().ToArray(); var descriptors = all.Where(AvatarDescriptor).ToArray();
            if (a["id"] != null) { var d = ToolCatalog.FindComponent(a.Value<int>("id")); if (!AvatarDescriptor(d)) throw new ArgumentException("Not an avatar descriptor"); descriptors = new[] { d }; }
            return new JObject { ["avatars"] = new JArray(descriptors.Select(d => { var children = d.GetComponentsInChildren<Component>(true).Where(c => c != null).ToArray(); var result = Summary(d); result["descriptor"] = ToolCatalog.ComponentInfo(d); result["physbones"] = new JArray(children.Where(c => Named(c, "VRCPhysBone", "VRCPhysBoneCollider")).Take(300).Select(Summary)); result["contacts"] = new JArray(children.Where(c => Named(c, "VRCContactSender", "VRCContactReceiver")).Take(300).Select(Summary)); result["animators"] = new JArray(children.OfType<Animator>().Take(100).Select(c => { var info = Summary(c); info["controller"] = c.runtimeAnimatorController == null ? "" : AssetDatabase.GetAssetPath(c.runtimeAnimatorController); return info; })); return result; })) };
        }
    }
}
