using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    internal static class PhysicsOps
    {
        const int MaxHits=256;
        static float Positive(JObject a,string name,float fallback,float max=10000f)
        {
            var x=a.Value<float?>(name)??fallback;
            if(float.IsNaN(x)||float.IsInfinity(x)||x<=0||x>max)throw new ArgumentException(name+" must be positive and at most "+max);
            return x;
        }
        static float Unit(JObject a,string name,float fallback)
        {
            float x=a.Value<float?>(name)??fallback;if(float.IsNaN(x)||float.IsInfinity(x)||x<0||x>1)throw new ArgumentException(name+" must be in [0,1]");return x;
        }
        static Vector3 Vec(JObject a,string name)
        {
            var v=ToolCatalog.Vector(a[name]);if(Mathf.Abs(v.x)>1000000||Mathf.Abs(v.y)>1000000||Mathf.Abs(v.z)>1000000)throw new ArgumentException(name+" outside supported coordinate range");return v;
        }
        static Vector3 Direction(JObject a)
        {
            var v=Vec(a,"direction");if(v.sqrMagnitude<1e-12f)throw new ArgumentException("direction cannot be zero");return v.normalized;
        }
        static Vector3 Extents(JObject a)
        {
            var v=Vec(a,"half_extents");if(v.x<=0||v.y<=0||v.z<=0||v.x>10000||v.y>10000||v.z>10000)throw new ArgumentException("half_extents must be positive and <=10000");return v;
        }
        static Quaternion Rotation(JObject a)=>a["rotation"]==null?Quaternion.identity:Quaternion.Euler(Vec(a,"rotation"));
        static JObject ColliderRow(Collider c)=>new JObject{["id"]=c.GetInstanceID(),["object_id"]=c.gameObject.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject),["scene"]=c.gameObject.scene.path,["type"]=c.GetType().FullName,["layer"]=c.gameObject.layer,["trigger"]=c.isTrigger,["enabled"]=c.enabled};
        static JObject HitRow(RaycastHit h)
        {
            var r=ColliderRow(h.collider);r["point"]=ToolCatalog.V(h.point);r["normal"]=ToolCatalog.V(h.normal);r["distance"]=h.distance;return r;
        }
        static JObject MaterialRow(PhysicMaterial m)=>m==null?new JObject{["material"]=JValue.CreateNull()}:new JObject{["material"]=EditorOps.Info(m),["dynamic_friction"]=m.dynamicFriction,["static_friction"]=m.staticFriction,["bounciness"]=m.bounciness,["friction_combine"]=m.frictionCombine.ToString(),["bounce_combine"]=m.bounceCombine.ToString()};
        static PhysicMaterialCombine Combine(JObject a,string key,PhysicMaterialCombine fallback)
        {
            if(a[key]==null)return fallback;
            if(!Enum.TryParse(a.Value<string>(key),false,out PhysicMaterialCombine v)||!Enum.IsDefined(typeof(PhysicMaterialCombine),v))throw new ArgumentException("Unsupported combine mode");return v;
        }
        static JObject JointRow(Joint j)=>new JObject{["id"]=j.GetInstanceID(),["object_id"]=j.gameObject.GetInstanceID(),["type"]=j.GetType().FullName,["connected_body_id"]=j.connectedBody==null?0:j.connectedBody.GetInstanceID(),["anchor"]=ToolCatalog.V(j.anchor),["axis"]=ToolCatalog.V(j.axis),["connected_anchor"]=ToolCatalog.V(j.connectedAnchor),["auto_configure_connected_anchor"]=j.autoConfigureConnectedAnchor,["enable_collision"]=j.enableCollision,["enable_preprocessing"]=j.enablePreprocessing,["break_force"]=float.IsInfinity(j.breakForce)?JValue.CreateNull():new JValue(j.breakForce),["break_torque"]=float.IsInfinity(j.breakTorque)?JValue.CreateNull():new JValue(j.breakTorque)};
        static JObject JointAction(string action,JObject a)
        {
            int id=ToolCatalog.RequiredId(a,"id");
            if(action=="joint_inspect"){var j=ToolCatalog.FindComponent(id) as Joint;if(j==null)throw new ArgumentException("Joint component ID required");return JointRow(j);}
            ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");
            Joint existing=null;GameObject go;Type type=null;
            if(action=="joint_add")
            {
                go=ToolCatalog.FindObject(id);if(go.GetComponent<Rigidbody>()==null)throw new ArgumentException("Target requires an existing Rigidbody");
                switch(ToolCatalog.Required(a,"joint_type")){case "fixed":type=typeof(FixedJoint);break;case "hinge":type=typeof(HingeJoint);break;case "spring":type=typeof(SpringJoint);break;default:throw new ArgumentException("Unsupported joint type");}
                if(go.GetComponents(type).Length!=0)throw new ArgumentException("Matching joint already present; configure by component ID");
            }
            else{existing=ToolCatalog.FindComponent(id) as Joint;if(existing==null)throw new ArgumentException("Joint component ID required");go=existing.gameObject;}
            if(PrefabUtility.IsPartOfPrefabInstance(go))throw new ArgumentException("Joint authoring does not edit prefab instances");
            Rigidbody connected=null;bool setConnected=a["connected_body_id"]!=null;
            if(setConnected&&a.Value<int>("connected_body_id")!=0)
            {
                connected=ToolCatalog.FindComponent(a.Value<int>("connected_body_id")) as Rigidbody;
                if(connected==null||connected.gameObject==go||connected.gameObject.scene!=go.scene)throw new ArgumentException("Require a different Rigidbody in the same scene");
            }
            Vector3? anchor=a["anchor"]==null?(Vector3?)null:Vec(a,"anchor");
            Vector3? axis=a["axis"]==null?(Vector3?)null:Vec(a,"axis");
            if(axis.HasValue&&axis.Value.sqrMagnitude<1e-12f)throw new ArgumentException("Joint axis cannot be zero");
            Vector3? connectedAnchor=a["connected_anchor"]==null?(Vector3?)null:Vec(a,"connected_anchor");
            if(connectedAnchor.HasValue&&a.Value<bool?>("auto_configure_connected_anchor")!=false)throw new ArgumentException("Explicit connected_anchor requires auto_configure_connected_anchor=false");
            float? force=a["break_force"]==null?(float?)null:Positive(a,"break_force",1,1e9f);
            float? torque=a["break_torque"]==null?(float?)null:Positive(a,"break_torque",1,1e9f);
            return EditorOps.Atomic("TP-MCP joint",()=>{
                var j=existing??(Joint)Undo.AddComponent(go,type);
                if(j==null)throw new InvalidOperationException("Joint creation failed");
                Undo.RecordObject(j,"Configure joint");
                if(setConnected)j.connectedBody=connected;
                if(anchor.HasValue)j.anchor=anchor.Value;
                if(axis.HasValue)j.axis=axis.Value.normalized;
                if(a["auto_configure_connected_anchor"]!=null)j.autoConfigureConnectedAnchor=a.Value<bool>("auto_configure_connected_anchor");
                if(connectedAnchor.HasValue)j.connectedAnchor=connectedAnchor.Value;
                if(force.HasValue)j.breakForce=force.Value;if(torque.HasValue)j.breakTorque=torque.Value;
                if(a["enable_collision"]!=null)j.enableCollision=a.Value<bool>("enable_collision");
                if(a["enable_preprocessing"]!=null)j.enablePreprocessing=a.Value<bool>("enable_preprocessing");
                EditorOps.Dirty(j);return JointRow(j);
            });
        }
        internal static JObject Run(string action,JObject a)
        {
            if(action.StartsWith("joint_",StringComparison.Ordinal))return JointAction(action,a);
            if(action=="material_create")
            {
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required for new asset");
                string path=EditorOps.AssetPath(a,"path",".physicMaterial",true);
                float dynamicFriction=Unit(a,"dynamic_friction",.6f),staticFriction=Unit(a,"static_friction",.6f),bounce=Unit(a,"bounciness",0);
                var friction=Combine(a,"friction_combine",PhysicMaterialCombine.Average);var bounceCombine=Combine(a,"bounce_combine",PhysicMaterialCombine.Average);
                var m=new PhysicMaterial(System.IO.Path.GetFileNameWithoutExtension(path)){dynamicFriction=dynamicFriction,staticFriction=staticFriction,bounciness=bounce,frictionCombine=friction,bounceCombine=bounceCombine};
                AssetDatabase.CreateAsset(m,path);AssetDatabase.SaveAssetIfDirty(m);return MaterialRow(m);
            }
            if(action=="material_inspect"||action=="material_assign")
            {
                var c=ToolCatalog.FindComponent(ToolCatalog.RequiredId(a,"id")) as Collider;if(c==null)throw new ArgumentException("Collider component ID required");
                if(action=="material_inspect")return MaterialRow(c.sharedMaterial);
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");
                bool clear=a.Value<bool?>("clear_material")==true;if(clear==(a["path"]!=null))throw new ArgumentException("Choose path or clear_material=true");
                var m=clear?null:EditorOps.Load<PhysicMaterial>(a,"path");
                return EditorOps.Atomic("TP-MCP collider material",()=>{Undo.RecordObject(c,"Assign collider material");c.sharedMaterial=m;EditorOps.Dirty(c);return MaterialRow(c.sharedMaterial);});
            }
            if(action=="layer_matrix")
            {
                var rows=new JArray();for(int i=0;i<32;i++){var enabled=new JArray();for(int j=0;j<32;j++)if(!Physics.GetIgnoreLayerCollision(i,j))enabled.Add(j);rows.Add(new JObject{["layer"]=i,["name"]=LayerMask.LayerToName(i),["collides_with"]=enabled});}
                return new JObject{["layers"]=rows,["note"]="Current Unity 3D global collision matrix; per-collider overrides and SDK player rules may differ."};
            }
            if(EditorApplication.isCompiling||EditorApplication.isUpdating||PlayTransitions.Pending)throw new InvalidOperationException("Wait for stable editor or Play Mode");
            var scene=SceneManager.GetActiveScene();if(!scene.IsValid()||!scene.isLoaded||EditorSceneManager.IsPreviewScene(scene)||ToolCatalog.IsNdmfPreviewScene(scene))throw new InvalidOperationException("Require a loaded normal active scene");
            var physics=scene.GetPhysicsScene();if(!physics.IsValid())throw new InvalidOperationException("No valid 3D physics scene");
            int mask=a.Value<int?>("layer_mask")??Physics.DefaultRaycastLayers;
            var triggers=a.Value<bool?>("include_triggers")==true?QueryTriggerInteraction.Collide:QueryTriggerInteraction.Ignore;
            // Update transform synchronization only; never simulate or move objects.
            Physics.SyncTransforms();
            var result=new JObject{["action"]=action,["scene"]=scene.path,["domain"]=BridgeServer.Domain,["scene_token"]=BridgeServer.SceneToken,["layer_mask"]=mask,["include_triggers"]=triggers==QueryTriggerInteraction.Collide,["playing"]=EditorApplication.isPlaying,["scope"]="active scene physics world; additive scenes may share this world"};
            if(action=="overlap_sphere"||action=="overlap_box"||action=="overlap_capsule"||action=="player_clearance")
            {
                var buffer=new Collider[MaxHits];int n;
                if(action=="overlap_sphere")n=physics.OverlapSphere(Vec(a,"origin"),Positive(a,"radius",.2f),buffer,mask,triggers);
                else if(action=="overlap_box")n=physics.OverlapBox(Vec(a,"origin"),Extents(a),buffer,Rotation(a),mask,triggers);
                else if(action=="overlap_capsule")n=physics.OverlapCapsule(Vec(a,"point_a"),Vec(a,"point_b"),Positive(a,"radius",.2f),buffer,mask,triggers);
                else
                {
                    var foot=Vec(a,"origin");float radius=Positive(a,"radius",.2f,10),height=Positive(a,"height",1.7f,20);
                    if(height<2*radius)throw new ArgumentException("height must be at least twice radius");
                    // A small configurable floor clearance avoids false obstruction on the standing surface.
                    float skin=a.Value<float?>("floor_clearance")??.02f;if(float.IsNaN(skin)||float.IsInfinity(skin)||skin<0||skin>1)throw new ArgumentException("floor_clearance must be 0–1 m");
                    var p0=foot+Vector3.up*(radius+skin);var p1=foot+Vector3.up*(height-radius+skin);
                    n=physics.OverlapCapsule(p0,p1,radius,buffer,mask,triggers);
                    result["height"]=height;result["radius"]=radius;result["floor_clearance"]=skin;result["clear"]=n==0;
                    result["note"]="Configurable upright capsule approximation, not actual VRChat avatar dimensions, navmesh, or walkability guarantee.";
                }
                result["hit_count"]=n;result["saturated"]=n==MaxHits;
                result["hits"]=new JArray(buffer.Take(n).Where(c=>c!=null).OrderBy(c=>c.GetInstanceID()).Take(ToolCatalog.Limit(a,50,MaxHits)).Select(ColliderRow));
                return result;
            }
            RaycastHit hit;bool found;float distance=Positive(a,"distance",100,10000);var direction=Direction(a);
            switch(action)
            {
                case "raycast":found=physics.Raycast(Vec(a,"origin"),direction,out hit,distance,mask,triggers);break;
                case "sphere_cast":found=physics.SphereCast(Vec(a,"origin"),Positive(a,"radius",.2f),direction,out hit,distance,mask,triggers);break;
                case "box_cast":found=physics.BoxCast(Vec(a,"origin"),Extents(a),direction,out hit,Rotation(a),distance,mask,triggers);break;
                case "capsule_cast":found=physics.CapsuleCast(Vec(a,"point_a"),Vec(a,"point_b"),Positive(a,"radius",.2f),direction,out hit,distance,mask,triggers);break;
                default:throw new ArgumentException("Unknown physics action");
            }
            result["hit"]=found;result["nearest"]=found&&hit.collider!=null?(JToken)HitRow(hit):JValue.CreateNull();
            result["note"]="Closest hit only; casts may omit colliders already overlapping the initial shape. Use overlap first.";
            return result;
        }
    }
}
