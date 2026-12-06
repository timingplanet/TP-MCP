using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    // Optional package adapter. Only named public ProBuilder APIs are invoked.
    internal static class ProBuilderOps
    {
        const string Prefix = "UnityEngine.ProBuilder.";
        static Type MeshType => VrchatTools.FindType(Prefix + "ProBuilderMesh");
        static Type Need(string name) => VrchatTools.FindType(Prefix + name) ?? throw new InvalidOperationException("ProBuilder API unavailable: " + name + ". Install a compatible ProBuilder 5.x package through Package Manager.");
        static object EnumValue(string type, string value) => Enum.Parse(Need(type), value);
        static object Get(object o, string name) => (o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) ?? throw new InvalidOperationException("ProBuilder property unavailable: " + name)).GetValue(o);
        static void Set(object o, string name, object value) => (o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) ?? throw new InvalidOperationException("ProBuilder property unavailable: " + name)).SetValue(o, value);
        static object Invoke(Type type, object target, string name, params object[] args)
        {
            var methods = type.GetMethods(BindingFlags.Public | (target == null ? BindingFlags.Static : BindingFlags.Instance)).Where(m => m.Name == name && !m.ContainsGenericParameters).Where(m => { var p=m.GetParameters(); return p.Length==args.Length && p.Select((v,i)=>args[i]!=null && v.ParameterType.IsInstanceOfType(args[i])).All(v=>v); }).ToArray();
            if(methods.Length!=1)throw new InvalidOperationException("Unsupported or ambiguous ProBuilder API: " + type.Name + "." + name);
            try { return methods[0].Invoke(target,args); }
            catch(TargetInvocationException ex) { throw new InvalidOperationException("ProBuilder " + name + ": " + (ex.InnerException?.Message ?? ex.Message),ex); }
        }
        static object Call(object target,string name,params object[] args)=>Invoke(target.GetType(),target,name,args);
        static object Op(string type,string name,params object[] args)=>Invoke(Need("MeshOperations."+type),null,name,args);
        static object[] Faces(Component c)=>((IEnumerable)Get(c,"faces")).Cast<object>().ToArray();
        static Vector3[] Positions(Component c)=>((IEnumerable<Vector3>)Get(c,"positions")).ToArray();
        static int[] Indices(object face)=>((IEnumerable<int>)Get(face,"indexes")).ToArray();
        static Array TypedFaces(IEnumerable<object> faces){var list=faces.ToArray();var arr=Array.CreateInstance(Need("Face"),list.Length);for(int i=0;i<list.Length;i++)arr.SetValue(list[i],i);return arr;}
        sealed class EdgeRow { internal object Edge; internal int A,B,SharedA,SharedB; internal readonly List<int> Faces=new List<int>(); }
        static List<EdgeRow> Edges(Component c)
        {
            var shared=new Dictionary<int,int>();int groupIndex=0;
            foreach(var group in (IEnumerable)Get(c,"sharedVertices")){foreach(int index in (IEnumerable)group)shared[index]=groupIndex;groupIndex++;}
            var edgeType=Need("Edge");var af=edgeType.GetField("a");var bf=edgeType.GetField("b");if(af==null||bf==null)throw new InvalidOperationException("ProBuilder Edge fields unavailable");
            var list=new List<EdgeRow>();var map=new Dictionary<string,EdgeRow>();var faces=Faces(c);
            for(int i=0;i<faces.Length;i++)foreach(var edge in (IEnumerable)Get(faces[i],"edges")){
                int a=(int)af.GetValue(edge),b=(int)bf.GetValue(edge);if(!shared.TryGetValue(a,out int x)||!shared.TryGetValue(b,out int y))throw new InvalidOperationException("ProBuilder shared vertex mapping incomplete");
                string key=Math.Min(x,y)+":"+Math.Max(x,y);if(!map.TryGetValue(key,out var row)){row=new EdgeRow{Edge=edge,A=a,B=b,SharedA=x,SharedB=y};map.Add(key,row);list.Add(row);}if(!row.Faces.Contains(i))row.Faces.Add(i);
            }return list;
        }
        static Array TypedEdges(IEnumerable<EdgeRow> rows){var list=rows.ToArray();var array=Array.CreateInstance(Need("Edge"),list.Length);for(int i=0;i<list.Length;i++)array.SetValue(list[i].Edge,i);return array;}
        static JObject EdgePage(Component c,JObject a){var rows=Edges(c);var positions=Positions(c);int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["revision"]=Revision(c),["total"]=rows.Count,["offset"]=offset,["items"]=new JArray(rows.Select((r,i)=>new{Row=r,Index=i}).Skip(offset).Take(ToolCatalog.Limit(a,50,200)).Select(x=>new JObject{["index"]=x.Index,["vertices"]=new JArray(x.Row.A,x.Row.B),["faces"]=new JArray(x.Row.Faces),["shared_vertices"]=new JArray(x.Row.SharedA,x.Row.SharedB),["endpoints_local"]=new JArray(ToolCatalog.V(positions[x.Row.A]),ToolCatalog.V(positions[x.Row.B])),["boundary"]=x.Row.Faces.Count==1,["length_local"]=Vector3.Distance(positions[x.Row.A],positions[x.Row.B])})),["note"]="One edge per shared vertex pair; indices only valid for this revision."};}
        static int[] Selection(JObject a,string key,int count)
        {
            if(!(a[key] is JArray arr)||arr.Count==0||arr.Count>4096||arr.Any(x=>x.Type!=JTokenType.Integer))throw new ArgumentException(key+" requires 1–4096 integer indices");
            var ids=arr.Values<int>().ToArray();if(ids.Distinct().Count()!=ids.Length||ids.Any(i=>i<0||i>=count))throw new ArgumentException("Duplicate or out-of-range "+key);return ids;
        }
        static float Number(JObject a,string key,float fallback,float min,float max){float n=a[key]==null?fallback:EditorOps.Number(a[key]);if(float.IsNaN(n)||float.IsInfinity(n)||n<min||n>max)throw new ArgumentException(key+" out of range: "+min+" to "+max);return n;}
        static int Count(JObject a,string key,int fallback,int min,int max){int n=a.Value<int?>(key)??fallback;if(n<min||n>max)throw new ArgumentException(key+" out of range");return n;}
        static Vector3 Size(JObject a){var v=a["size"]==null?Vector3.one:ToolCatalog.Vector(a["size"]);if(v.x<0.001f||v.y<0.001f||v.z<0.001f||v.x>1000||v.y>1000||v.z>1000)throw new ArgumentException("size axes must be 0.001–1000");return v;}
        static Vector3 Vector(JObject a,string key,Vector3 fallback)=>a[key]==null?fallback:ToolCatalog.Vector(a[key]);
        internal static JObject Status()
        {
            var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="com.unity.probuilder");
            return new JObject{["available"]=MeshType!=null,["version"]=package?.version,["target_api"]="5.2 public API; other versions require verification",["installation"]="Window > Package Manager > Unity Registry > ProBuilder",["optional"]=true};
        }
        static Component Resolve(JObject a)
        {
            var go=ToolCatalog.UiObject(ToolCatalog.RequiredId(a,"id"));var c=go.GetComponent(Need("ProBuilderMesh"));if(c==null)throw new ArgumentException("Object has no ProBuilderMesh: "+go.name);return c;
        }
        static string Revision(Component c)
        {
            var data=new JObject{["id"]=c.GetInstanceID(),["positions"]=new JArray(Positions(c).Select(ToolCatalog.V)),["faces"]=new JArray(Faces(c).Select(f=>new JObject{["indices"]=new JArray(Indices(f)),["slot"]=Convert.ToInt32(Get(f,"submeshIndex")),["smoothing"]=Convert.ToInt32(Get(f,"smoothingGroup")),["manual_uv"]=Convert.ToBoolean(Get(f,"manualUV"))}))};
            data["shared_vertices"]=new JArray(((IEnumerable)Get(c,"sharedVertices")).Cast<object>().Select(g=>new JArray(((IEnumerable)g).Cast<int>())));
            var mesh=c.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh!=null&&mesh.isReadable){data["colors"]=new JArray(mesh.colors32.Select(v=>new JArray(v.r,v.g,v.b,v.a)));data["uv0"]=new JArray(mesh.uv.Select(v=>new JArray(v.x,v.y)));}
            var renderer=c.GetComponent<MeshRenderer>(); if(renderer!=null)data["material_ids"]=new JArray(renderer.sharedMaterials.Select(m=>m==null?0:m.GetInstanceID()));
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(data.ToString(Formatting.None)))).Replace("-","").ToLowerInvariant();
        }
        static JObject Info(Component c)
        {
            var positions=Positions(c);var faces=Faces(c);var r=c.GetComponent<MeshRenderer>();var filter=c.GetComponent<MeshFilter>();
            return new JObject{["object"]=ToolCatalog.ObjectInfo(c.gameObject),["component_id"]=c.GetInstanceID(),["vertices"]=positions.Length,["faces"]=faces.Length,["triangles"]=faces.Sum(f=>Indices(f).Length/3),["revision"]=Revision(c),["materials"]=new JArray(r==null?Array.Empty<string>():r.sharedMaterials.Select(m=>m==null?null:AssetDatabase.GetAssetPath(m)).ToArray()),["material_slots"]=new JArray(r==null?Array.Empty<JObject>():r.sharedMaterials.Select(m=>new JObject{["name"]=m==null?null:m.name,["path"]=m==null?null:AssetDatabase.GetAssetPath(m),["shader"]=m==null||m.shader==null?null:m.shader.name,["shader_supported"]=UsableMaterial(m)}).ToArray()),["mesh_bounds"]=filter!=null&&filter.sharedMesh!=null?new JObject{["center"]=ToolCatalog.V(filter.sharedMesh.bounds.center),["size"]=ToolCatalog.V(filter.sharedMesh.bounds.size)}:null,["revision_scope"]="Positions, face topology, face slot/smoothing/manual UV, generated readable mesh colors/UV0 and renderer material assignments; not selection, transforms, collider or every internal ProBuilder field. No-op edits may retain revision.",["note"]="Face and raw vertex indices are not permanent. Reinspect after topology changes."};
        }
        static void RequireRevision(Component c,JObject a){if(!string.Equals(ToolCatalog.Required(a,"expected_revision"),Revision(c),StringComparison.Ordinal))throw new InvalidOperationException("Mesh revision changed; inspect again before editing");}
        static void Rebuild(Component c){Call(c,"ToMesh",MeshTopology.Triangles);Call(c,"Refresh",EnumValue("RefreshMask","All"));EditorOps.Dirty(c);var r=c.GetComponent<MeshRenderer>();if(r!=null)EditorOps.Dirty(r);var filter=c.GetComponent<MeshFilter>();if(filter!=null)EditorOps.Dirty(filter);}
        static void Record(Component c)
        {
            // Do not edit persisted mesh assets or prefab instances through this adapter.
            if(PrefabUtility.IsPartOfPrefabInstance(c))throw new InvalidOperationException("Unpack or duplicate the prefab as a standalone editable ProBuilder object first");
            var filter=c.GetComponent<MeshFilter>();var mesh=filter==null?null:filter.sharedMesh;
            if(mesh!=null&&EditorUtility.IsPersistent(mesh))throw new InvalidOperationException("Persistent mesh assets are not edited by TP-MCP");
            if(mesh!=null&&Resources.FindObjectsOfTypeAll<MeshFilter>().Any(f=>f!=null&&f!=filter&&f.sharedMesh==mesh))throw new InvalidOperationException("Shared mesh detected; make mesh unique in ProBuilder first");
            Undo.RegisterCompleteObjectUndo(c,"Edit ProBuilder mesh");if(mesh!=null)Undo.RegisterCompleteObjectUndo(mesh,"Edit generated mesh");foreach(var other in c.GetComponents<Component>())if(other!=null&&other!=c&&(other is MeshRenderer||other is MeshFilter||other is Collider))Undo.RegisterCompleteObjectUndo(other,"Edit ProBuilder mesh");
        }
        static Component Generate(JObject a)
        {
            var shape=ToolCatalog.Required(a,"shape");var size=Size(a);var pivot=EnumValue("PivotLocation","Center");var generator=Need("ShapeGenerator");object[] args;string method;
            switch(shape){
                case "cube":method="GenerateCube";args=new object[]{pivot,size};break;
                case "prism":method="GeneratePrism";args=new object[]{pivot,size};break;
                case "stairs":method="GenerateStair";args=new object[]{pivot,size,Count(a,"segments",8,1,64),true};break;
                case "plane":method="GeneratePlane";args=new object[]{pivot,size.x,size.z,Count(a,"cuts",0,0,32),Count(a,"cuts",0,0,32),EnumValue("Axis","Up")};break;
                case "cylinder":method="GenerateCylinder";args=new object[]{pivot,Count(a,"segments",16,3,64),Number(a,"radius",0.5f,0.001f,500),size.y,Count(a,"cuts",0,0,32),-1};break;
                case "cone":method="GenerateCone";args=new object[]{pivot,Number(a,"radius",0.5f,0.001f,500),size.y,Count(a,"segments",16,3,64)};break;
                case "pipe":{float radius=Number(a,"radius",0.5f,0.002f,500);method="GeneratePipe";args=new object[]{pivot,radius,size.y,Number(a,"thickness",radius/4,0.001f,radius-0.001f),Count(a,"segments",16,3,64),Count(a,"cuts",0,0,32)};break;}
                case "arch":{float radius=Number(a,"radius",1,0.002f,500);method="GenerateArch";args=new object[]{pivot,Number(a,"angle",180,1,360),radius,Number(a,"thickness",radius/4,0.001f,radius-0.001f),size.z,Count(a,"segments",16,3,64),true,true,true,true,true};break;}
                case "icosphere":method="GenerateIcosahedron";args=new object[]{pivot,Number(a,"radius",0.5f,0.001f,500),Count(a,"cuts",1,0,3),true,true};break;
                default:throw new ArgumentException("Unknown ProBuilder shape");
            }
            var result=Invoke(generator,null,method,args) as Component;if(result==null)throw new InvalidOperationException("ProBuilder shape creation failed");return result;
        }
        static bool UsableMaterial(Material m)=>m!=null&&m.shader!=null&&m.shader.isSupported&&m.shader.name!="Hidden/InternalErrorShader";
        static Material ShapeMaterial(JObject a,string key,Material fallback=null)
        {
            if(a[key]!=null){var explicitMaterial=EditorOps.Load<Material>(a,key);if(!UsableMaterial(explicitMaterial))throw new ArgumentException("Unsupported or missing shader on material: "+AssetDatabase.GetAssetPath(explicitMaterial));return explicitMaterial;}
            if(UsableMaterial(fallback))return fallback;
            var pipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var material=pipeline!=null?pipeline.defaultMaterial:AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");
            if(!UsableMaterial(material))throw new InvalidOperationException("No supported default material; supply material_path explicitly");return material;
        }
        static void ApplyArchPivot(Component c,JObject a)
        {
            // ProBuilder 5.2 GenerateArch creates its radial profile around world XY zero,
            // then moves its pivot while preserving the generated world geometry.
            // Verify the invariant rather than assuming a different package version behaves identically.
            float radius=Number(a,"radius",1,0.002f,500);
            float inner=radius-Number(a,"thickness",radius/4,0.001f,radius-0.001f);
            float depth=Size(a).z;
            var world=Positions(c).Select(v=>c.transform.TransformPoint(v)).ToArray();
            float tolerance=Mathf.Max(0.0001f,radius*0.0001f);
            if(world.Length==0||world.Any(v=>{
                float radial=Mathf.Sqrt(v.x*v.x+v.y*v.y);
                return Mathf.Min(Mathf.Abs(radial-radius),Mathf.Abs(radial-inner))>tolerance ||
                    Mathf.Min(Mathf.Abs(v.z),Mathf.Abs(v.z-depth))>Mathf.Max(0.0001f,depth*0.0001f);
            }))throw new InvalidOperationException("Installed ProBuilder arch geometry differs from the verified radial profile; use bounds_center instead");
            var center=new Vector3(0,0,depth/2);
            Set(c,"positions",world.Select(v=>v-center).ToArray());
            c.transform.position=center;
        }
        static JObject Create(JObject a)
        {
            ToolCatalog.Write();int parentId=a.Value<int?>("parent_id")??0;var parent=parentId==0?null:ToolCatalog.FindObject(parentId).transform;
            if(parent!=null&&parent.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Parent must belong to active scene");
            var pos=Vector(a,"position",Vector3.zero);var rot=Vector(a,"rotation",Vector3.zero);var scale=Vector(a,"scale",Vector3.one);
            string pivotMode=a.Value<string>("pivot_mode")??"bounds_center";
            if(pivotMode=="arc_center"&&ToolCatalog.Required(a,"shape")!="arch")throw new ArgumentException("arc_center is only supported for arch shapes");
            Material mat=ShapeMaterial(a,"material_path");
            string name=ToolCatalog.CreationName(a.Value<string>("name")??a.Value<string>("shape")??"ProBuilder Mesh",parent,a);
            return EditorOps.Atomic("TP-MCP create ProBuilder shape",()=>{var c=Generate(a);var go=c.gameObject;Undo.RegisterCreatedObjectUndo(go,"Create ProBuilder shape");if(pivotMode=="arc_center")ApplyArchPivot(c,a);go.name=name;if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent ProBuilder shape");ToolCatalog.Place(go.transform,pos,rot,a);ToolCatalog.ApplyScale(go.transform,scale,a);if(mat!=null)Call(c,"SetMaterial",TypedFaces(Faces(c)),mat);Rebuild(c);if(a.Value<string>("response_detail")!="full")return new JObject{["object"]=ToolCatalog.ObjectMutation(go,a),["component_id"]=c.GetInstanceID(),["faces"]=Faces(c).Length};var result=Info(c);string shape=ToolCatalog.Required(a,"shape");result["pivot_mode"]=pivotMode;result["dimension_contract"]=shape=="arch"?"radius and angle determine XY profile; size.z is depth; size.x/y ignored":shape=="icosphere"?"radius determines all dimensions; size ignored":new[]{"cylinder","cone","pipe"}.Contains(shape)?"radius determines XZ; size.y is height; size.x/z ignored":shape=="plane"?"size.x/z determine plane dimensions; size.y ignored":"size sets local mesh dimensions";return result;});
        }
        // Interior dimensions, floor top at Y=0; wall thickness extends outward.
        static JObject Room(JObject a)
        {
            ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("confirm=true required");var size=Size(a);float t=Number(a,"thickness",.2f,.01f,10);if(size.x<.2f||size.y<.2f||size.z<.2f)throw new ArgumentException("Room interior dimensions must be >=0.2");
            string opening=a.Value<string>("door_wall")??"none";bool doorway=opening!="none";float doorWidth=Number(a,"door_width",1,.1f,100),doorHeight=Number(a,"door_height",2,.1f,100);
            if(doorway&&(doorWidth>=(opening=="north"||opening=="south"?size.x:size.z)-.02f||doorHeight>=size.y-.01f))throw new ArgumentException("Door opening must fit inside selected wall with side and top margins");
            var parent=a["parent_id"]==null?null:ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"parent_id")).transform;if(parent!=null&&parent.gameObject.scene!=SceneManager.GetActiveScene())throw new ArgumentException("Parent must be in active scene");
            var pos=Vector(a,"position",Vector3.zero);var rot=Vector(a,"rotation",Vector3.zero);var material=ShapeMaterial(a,"material_path");var floor=ShapeMaterial(a,"floor_material_path",material);bool collision=a.Value<bool?>("colliders")??true;
            return EditorOps.Atomic("TP-MCP create editable room",()=>{
                var root=new GameObject(ToolCatalog.CreationName(a.Value<string>("name")??"ProBuilder Room",parent,a));Undo.RegisterCreatedObjectUndo(root,"Create room root");if(parent!=null)Undo.SetTransformParent(root.transform,parent,"Parent room");ToolCatalog.Place(root.transform,pos,rot,a);root.transform.localScale=Vector3.one;
                var pieces=new JArray();
                void Piece(string name,Vector3 dimensions,Vector3 center,Material mat){var c=Generate(new JObject{["shape"]="cube",["size"]=ToolCatalog.V(dimensions)});var go=c.gameObject;Undo.RegisterCreatedObjectUndo(go,"Create room piece");go.name=name;Undo.SetTransformParent(go.transform,root.transform,"Parent room piece");go.transform.localPosition=center;go.transform.localRotation=Quaternion.identity;go.transform.localScale=Vector3.one;if(mat!=null)Call(c,"SetMaterial",TypedFaces(Faces(c)),mat);Rebuild(c);if(collision&&go.GetComponent<Collider>()==null){var box=Undo.AddComponent<BoxCollider>(go);if(box==null)throw new InvalidOperationException("Room collider creation failed");box.center=Vector3.zero;box.size=dimensions;EditorOps.Dirty(box);}if(!collision)foreach(var collider in go.GetComponents<Collider>())Undo.DestroyObjectImmediate(collider);pieces.Add(Info(c));}
                Piece("Floor",new Vector3(size.x+2*t,t,size.z+2*t),new Vector3(0,-t/2,0),floor);
                if(a.Value<bool?>("ceiling")==true)Piece("Ceiling",new Vector3(size.x+2*t,t,size.z+2*t),new Vector3(0,size.y+t/2,0),material);
                void Wall(string side,bool alongX,float depth,float length){Vector3 At(float along,float y)=>alongX?new Vector3(along,y,depth):new Vector3(depth,y,along);Vector3 Dim(float w,float h)=>alongX?new Vector3(w,h,t):new Vector3(t,h,w);
                    if(side!=opening){Piece(side,Dim(length,size.y),At(0,size.y/2),material);return;}float wing=(length-doorWidth)/2;Piece(side+" Left",Dim(wing,size.y),At(-(doorWidth+wing)/2,size.y/2),material);Piece(side+" Right",Dim(wing,size.y),At((doorWidth+wing)/2,size.y/2),material);Piece(side+" Header",Dim(doorWidth,size.y-doorHeight),At(0,(size.y+doorHeight)/2),material);}
                Wall("north",true,(size.z+t)/2,size.x+2*t);Wall("south",true,-(size.z+t)/2,size.x+2*t);Wall("east",false,(size.x+t)/2,size.z);Wall("west",false,-(size.x+t)/2,size.z);
                EditorOps.Dirty(root.transform);return new JObject{["root"]=ToolCatalog.ObjectInfo(root),["pieces"]=pieces,["interior_size"]=ToolCatalog.V(size),["door_wall"]=opening,["colliders_requested"]=collision,["note"]="Native independent editable ProBuilder cubes, not a merged/welded mesh. Dimensions in room-local units; ancestor scaling affects world size. Verify UVs and collisions in Play Mode."};
            });
        }
        static JObject Page(Component c,JObject a,bool facePage)
        {
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);var positions=Positions(c);var faces=Faces(c);var rows=new JArray();
            if(facePage){for(int i=offset;i<faces.Length&&rows.Count<limit;i++){var ids=Indices(faces[i]);var unique=ids.Distinct().ToArray();var center=unique.Aggregate(Vector3.zero,(sum,n)=>sum+positions[n])/Math.Max(1,unique.Length);Vector3 normal=Vector3.zero;for(int j=0;j+2<ids.Length;j+=3)normal+=Vector3.Cross(positions[ids[j+1]]-positions[ids[j]],positions[ids[j+2]]-positions[ids[j]]);rows.Add(new JObject{["index"]=i,["vertices"]=new JArray(unique),["triangles"]=ids.Length/3,["center_local"]=ToolCatalog.V(center),["normal_local"]=ToolCatalog.V(normal.normalized),["material_slot"]=Convert.ToInt32(Get(faces[i],"submeshIndex")),["smoothing_group"]=Convert.ToInt32(Get(faces[i],"smoothingGroup")),["manual_uv"]=Convert.ToBoolean(Get(faces[i],"manualUV"))});}}
            else for(int i=offset;i<positions.Length&&rows.Count<limit;i++)rows.Add(new JObject{["index"]=i,["local"]=ToolCatalog.V(positions[i]),["world"]=ToolCatalog.V(c.transform.TransformPoint(positions[i]))});
            return new JObject{["revision"]=Revision(c),["total"]=facePage?faces.Length:positions.Length,["offset"]=offset,["items"]=rows};
        }
        internal static JToken Run(string action,JObject a)
        {
            if(action=="status")return Status();Need("ProBuilderMesh");
            if(action=="create")return Create(a);if(action=="create_room")return Room(a);
            if(action=="list"){var all=ToolCatalog.Objects().Select(g=>g.GetComponent(MeshType)).Where(c=>c!=null).ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["total"]=all.Length,["offset"]=offset,["items"]=new JArray(all.Skip(offset).Take(ToolCatalog.Limit(a,50,100)).Select(c=>new JObject{["id"]=c.gameObject.GetInstanceID(),["component_id"]=c.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject)}))};}
            var mesh=Resolve(a);if(action=="inspect")return Info(mesh);if(action=="faces"||action=="vertices")return Page(mesh,a,action=="faces");if(action=="edges")return EdgePage(mesh,a);
            ToolCatalog.Write();if(action!="mesh_collider"||a["expected_revision"]!=null)RequireRevision(mesh,a);var faces=Faces(mesh);var positions=Positions(mesh);int[] ids=null;Array selected=null;int[] vertices=null;
            if(new[]{"extrude","delete_faces","reverse_faces","triangulate","detach_faces","set_face_material","set_face_color","set_smoothing","select_faces","auto_uv","connect_faces"}.Contains(action)){ids=Selection(a,"face_indices",faces.Length);selected=TypedFaces(ids.Select(i=>faces[i]));}
            if(action=="move_vertices"||action=="select_vertices")vertices=Selection(a,"vertex_indices",positions.Length);
            EdgeRow[] chosenEdges=null;Array typedEdges=null;
            if(new[]{"bevel_edges","bridge_edges","connect_edges","select_edges"}.Contains(action)){
                var rows=Edges(mesh);chosenEdges=Selection(a,"edge_indices",rows.Count).Select(i=>rows[i]).ToArray();typedEdges=TypedEdges(chosenEdges);
                if(action=="bridge_edges"){
                    if(chosenEdges.Length!=2||chosenEdges.Any(e=>e.Faces.Count!=1))throw new ArgumentException("Bridge requires exactly two boundary edges, each with one adjacent face; inspect edges again");
                    if(chosenEdges[0].Faces[0]==chosenEdges[1].Faces[0])throw new ArgumentException("Bridge edges belong to the same face ("+chosenEdges[0].Faces[0]+"); choose open edges on distinct faces facing a gap");
                    if(chosenEdges.Any(e=>Vector3.Distance(positions[e.A],positions[e.B])<1e-6f))throw new ArgumentException("Bridge requires nondegenerate boundary edges");
                }
                if(action=="bevel_edges"&&chosenEdges.Any(e=>e.Faces.Count!=2))throw new ArgumentException("Bevel requires manifold edges with two adjacent faces");
                if(action=="connect_edges"&&chosenEdges.Length<2)throw new ArgumentException("Connect requires at least two edges");
            }
            if(new[]{"bevel_edges","bridge_edges","connect_edges","connect_faces"}.Contains(action)&&a.Value<bool?>("confirm")!=true)throw new ArgumentException("Topology edits require confirm=true");
            if(action=="delete_faces"&&ids.Length==faces.Length)throw new ArgumentException("Use gameobject.delete to remove the entire mesh");
            if(action=="delete_faces"&&a.Value<bool?>("confirm")!=true)throw new ArgumentException("delete_faces requires confirm=true");
            return EditorOps.Atomic("TP-MCP ProBuilder "+action,()=>{
                Record(mesh);
                switch(action){
                    case "bevel_edges":{float amount=Number(a,"distance",0.05f,0.0001f,100);var result=Op("Bevel","BevelEdges",mesh,typedEdges,amount) as ICollection;if(result==null||result.Count==0)throw new InvalidOperationException("Bevel returned no faces");break;}
                    case "bridge_edges":if(Op("AppendElements","Bridge",mesh,chosenEdges[0].Edge,chosenEdges[1].Edge,false)==null)throw new InvalidOperationException("Native ProBuilder Bridge returned no face for boundary edges "+string.Join(",",a["edge_indices"].Values<int>())+" on adjacent faces "+chosenEdges[0].Faces[0]+" and "+chosenEdges[1].Faces[0]+". Select open edges facing an empty gap on distinct faces; existing connections or incompatible topology may prevent bridging. No nonmanifold override; Undo rollback requested.");break;
                    case "connect_edges":if(Op("ConnectElements","Connect",mesh,typedEdges)==null)throw new InvalidOperationException("Connect returned no result");break;
                    case "connect_faces":{var result=Op("ConnectElements","Connect",mesh,selected) as Array;if(result==null||result.Length==0)throw new InvalidOperationException("Connect returned no faces");break;}
                    case "select_edges":Call(mesh,"SetSelectedEdges",typedEdges);SelectionActive(mesh);return Info(mesh);
                    case "extrude":{float d=Number(a,"distance",0.25f,-100,100);if(Mathf.Abs(d)<0.0001f)throw new ArgumentException("Nonzero distance required");var result=Op("ExtrudeElements","Extrude",mesh,selected,EnumValue("ExtrudeMethod","FaceNormal"),d) as Array;if(result==null||result.Length==0)throw new InvalidOperationException("Extrusion returned no faces");break;}
                    case "delete_faces":Op("DeleteElements","DeleteFaces",mesh,selected);break;
                    case "reverse_faces":foreach(var i in ids)Call(faces[i],"Reverse");break;
                    case "triangulate":Op("SurfaceTopology","ToTriangles",mesh,selected);break;
                    case "detach_faces":Op("ExtrudeElements","DetachFaces",mesh,selected,true);break;
                    case "set_face_material":Call(mesh,"SetMaterial",selected,EditorOps.Load<Material>(a,"material_path"));break;
                    case "set_face_color":{var color=EditorOps.ColorValue(a["color"]);foreach(var i in ids)Call(mesh,"SetFaceColor",faces[i],color);break;}
                    case "set_smoothing":{int group=Count(a,"smoothing_group",0,0,255);foreach(var i in ids)Set(faces[i],"smoothingGroup",group);break;}
                    case "auto_uv":foreach(var i in ids)Set(faces[i],"manualUV",false);break;
                    case "move_vertices":{var delta=ToolCatalog.Vector(a["delta"]);if(ToolCatalog.WorldSpace(a)){if(Mathf.Abs(mesh.transform.localToWorldMatrix.determinant)<1e-8f)throw new ArgumentException("Cannot transform delta through a degenerate mesh transform");delta=mesh.transform.InverseTransformVector(delta);if(float.IsNaN(delta.x)||float.IsInfinity(delta.x)||float.IsNaN(delta.y)||float.IsInfinity(delta.y)||float.IsNaN(delta.z)||float.IsInfinity(delta.z))throw new ArgumentException("World delta not representable");}var expanded=new HashSet<int>(vertices);foreach(var group in (IEnumerable)Get(mesh,"sharedVertices")){var members=((IEnumerable)group).Cast<int>().ToArray();if(members.Any(expanded.Contains))expanded.UnionWith(members);}foreach(int i in expanded)positions[i]+=delta;Set(mesh,"positions",positions);break;}
                    case "select_faces":Call(mesh,"SetSelectedFaces",selected);SelectionActive(mesh);return Info(mesh);
                    case "select_vertices":Call(mesh,"SetSelectedVertices",vertices);SelectionActive(mesh);return Info(mesh);
                    case "clear_selection":Call(mesh,"SetSelectedVertices",Array.Empty<int>());return Info(mesh);
                    case "rebuild":break;
                    case "mesh_collider":{var filter=mesh.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("No generated mesh");if(a.Value<bool?>("convex")==true&&faces.Sum(f=>Indices(f).Length/3)>255)throw new ArgumentException("Convex collider may exceed Unity triangle limit; simplify the mesh first");var collider=mesh.GetComponent<MeshCollider>();if(collider==null)collider=Undo.AddComponent<MeshCollider>(mesh.gameObject);if(collider==null)throw new InvalidOperationException("Collider creation failed");Undo.RecordObject(collider,"Configure mesh collider");collider.sharedMesh=filter.sharedMesh;collider.convex=a.Value<bool?>("convex")??false;EditorOps.Dirty(collider);return Info(mesh);}
                    default:throw new ArgumentException("Unknown ProBuilder action");
                }
                Rebuild(mesh);var info=Info(mesh);if(new[]{"bevel_edges","bridge_edges","connect_edges","connect_faces"}.Contains(action)&&info.Value<string>("revision")==a.Value<string>("expected_revision"))throw new InvalidOperationException("Topology edit produced no observable change");return info;
            });
        }
        static void SelectionActive(Component c){UnityEditor.Selection.activeGameObject=c.gameObject;SceneView.RepaintAll();}
    }
}
