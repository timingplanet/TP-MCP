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
        internal sealed class CollisionGeometry
        {
            internal readonly Vector3[] Vertices;internal readonly int[] Triangles;internal readonly string Fingerprint;
            internal CollisionGeometry(Vector3[] vertices,int[] triangles)
            {
                Vertices=vertices;Triangles=triangles;
                using(var stream=new System.IO.MemoryStream())using(var writer=new System.IO.BinaryWriter(stream))
                {writer.Write(vertices.Length);foreach(var v in vertices){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}writer.Write(triangles.Length);foreach(int i in triangles)writer.Write(i);writer.Flush();Fingerprint=UdonTools.Hash(stream.ToArray());}
            }
            internal bool Matches(Mesh mesh)=>mesh!=null&&mesh.isReadable&&mesh.vertexCount==Vertices.Length&&mesh.subMeshCount==1&&mesh.GetTopology(0)==MeshTopology.Triangles&&mesh.vertices.SequenceEqual(Vertices)&&mesh.GetIndices(0).SequenceEqual(Triangles);
        }
        internal static bool HasAuthoredMesh(GameObject go)=>MeshType!=null&&go.GetComponents(MeshType).Count(c=>c!=null)==1;
        // Read authored positions and face triangles, never rebuild or alter a source prefab.
        internal static CollisionGeometry ReadCollisionGeometry(GameObject go)
        {
            var type=MeshType;if(type==null)return null;var components=go.GetComponents(type).Where(c=>c!=null).ToArray();if(components.Length==0)return null;if(components.Length!=1)throw new InvalidOperationException("Ambiguous ProBuilder mesh");var c=components[0];
            int vertexCount=(int)Get(c,"vertexCount"),triangleCount=(int)Get(c,"triangleCount");if(vertexCount<3||vertexCount>100000||triangleCount<1||triangleCount>100000)throw new InvalidOperationException("ProBuilder geometry exceeds collider limits");
            var vertices=Positions(c);var triangles=Faces(c).SelectMany(Indices).ToArray();
            if(vertices.Length!=vertexCount||triangles.Length!=triangleCount*3||triangles.Any(i=>i<0||i>=vertices.Length)||vertices.Any(v=>float.IsNaN(v.x)||float.IsNaN(v.y)||float.IsNaN(v.z)||float.IsInfinity(v.x)||float.IsInfinity(v.y)||float.IsInfinity(v.z)))throw new InvalidOperationException("Invalid ProBuilder collision geometry");
            return new CollisionGeometry(vertices,triangles);
        }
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
        static JObject EdgePage(Component c,JObject a){var rows=Edges(c);var positions=Positions(c);int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["revision"]=Revision(c),["total"]=rows.Count,["offset"]=offset,["items"]=new JArray(rows.Select((r,i)=>new{Row=r,Index=i}).Skip(offset).Take(ToolCatalog.Limit(a,50,200)).Select(x=>new JObject{["index"]=x.Index,["vertices"]=new JArray(x.Row.A,x.Row.B),["faces"]=new JArray(x.Row.Faces),["shared_vertices"]=new JArray(x.Row.SharedA,x.Row.SharedB),["endpoints_local"]=new JArray(ToolCatalog.V(positions[x.Row.A]),ToolCatalog.V(positions[x.Row.B])),["boundary"]=x.Row.Faces.Count==1,["length_local"]=Vector3.Distance(positions[x.Row.A],positions[x.Row.B])}).Select(row=>ToolCatalog.ProjectFields(row,a,new[]{"index","faces","endpoints_local","boundary"},"index"))),["note"]="One edge per shared vertex pair; indices only valid for this revision."};}
        static int[] Selection(JObject a,string key,int count)
        {
            if(!(a[key] is JArray arr)||arr.Count==0||arr.Count>4096||arr.Any(x=>x.Type!=JTokenType.Integer))throw new ArgumentException(key+" requires 1–4096 integer indices");
            var ids=arr.Values<int>().ToArray();if(ids.Distinct().Count()!=ids.Length||ids.Any(i=>i<0||i>=count))throw new ArgumentException("Duplicate or out-of-range "+key);return ids;
        }
        static float Number(JObject a,string key,float fallback,float min,float max){float n=a[key]==null?fallback:EditorOps.Number(a[key]);if(float.IsNaN(n)||float.IsInfinity(n)||n<min||n>max)throw new ArgumentException(key+" out of range: "+min+" to "+max);return n;}
        static int Count(JObject a,string key,int fallback,int min,int max){int n=a.Value<int?>(key)??fallback;if(n<min||n>max)throw new ArgumentException(key+" out of range: "+min+" to "+max);return n;}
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
        static JObject MutationInfo(Component c,JObject a)
        {
            if(a.Value<string>("response_detail")=="full")return Info(c);
            var faces=Faces(c);return new JObject{["object"]=ToolCatalog.ObjectMutation(c.gameObject,a),["component_id"]=c.GetInstanceID(),["vertices"]=Positions(c).Length,["faces"]=faces.Length,["triangles"]=faces.Sum(f=>Indices(f).Length/3),["revision"]=Revision(c)};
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
        // Each face owns its vertex indices, while coincident positions are shared by ProBuilder.
        // This preserves editable quads and supports an explicit inside surface without degenerate pole faces.
        internal static void RevolvedGeometry(Vector2[] profile,int segments,bool inward,List<Vector3> vertices,List<int[]> triangles,bool closed=false)
        {
            if(profile==null||profile.Length<2||profile.Length>64||segments<3||segments>64)throw new ArgumentException("Invalid revolved mesh dimensions");
            for(int j=0;j<profile.Length;j++)
            {
                var p=profile[j];if(float.IsNaN(p.x)||float.IsInfinity(p.x)||float.IsNaN(p.y)||float.IsInfinity(p.y)||p.x<0||p.x>500||Mathf.Abs(p.y)>1000)throw new ArgumentException("Lathe radius must be 0–500 and height -1000–1000");
                if(j>0&&((!closed&&p.y<profile[j-1].y)||Vector2.Distance(p,profile[j-1])<.000001f||(p.x==0&&profile[j-1].x==0)))throw new ArgumentException("Profile must run bottom to top, with distinct points and no consecutive axis points");
            }
            if(closed)
            {
                if(profile.Length<3||profile.Any(v=>v.x<=0))throw new ArgumentException("Closed lathe requires 3–64 points with strictly positive radii");
                float area=0;for(int j=0;j<profile.Length;j++){var a=profile[j];var b=profile[(j+1)%profile.Length];area+=a.x*b.y-b.x*a.y;}
                if(area<0)profile=profile.Reverse().ToArray();
                TriangulateProfile(profile); // validates simplicity, winding and nondegeneracy
            }
            Vector3 At(Vector2 p,int index)
            {
                float angle=(index%segments)*2*Mathf.PI/segments;return new Vector3(p.x*Mathf.Cos(angle),p.y,p.x*Mathf.Sin(angle));
            }
            void Face(Vector3[] points,int[] indices)
            {
                int start=vertices.Count;vertices.AddRange(points);
                if(inward)Array.Reverse(indices);triangles.Add(indices.Select(x=>x+start).ToArray());
            }
            for(int j=0;j<(closed?profile.Length:profile.Length-1);j++)for(int i=0;i<segments;i++)
            {
                var next=profile[(j+1)%profile.Length];var a=At(profile[j],i);var b=At(next,i);var c=At(next,i+1);var d=At(profile[j],i+1);
                if(profile[j].x==0)Face(new[]{a,b,c},new[]{0,1,2});
                else if(next.x==0)Face(new[]{a,b,d},new[]{0,1,2});
                else Face(new[]{a,b,c,d},new[]{0,1,2,0,2,3});
            }
        }
        internal static Vector2[] HemisphereProfile(float radius,int rings)
        {
            if(radius<.001f||radius>500||rings<2||rings>32)throw new ArgumentException("Invalid hemisphere radius or rings");
            return Enumerable.Range(0,rings+1).Select(i=>i==rings?new Vector2(0,radius):new Vector2(radius*Mathf.Cos(i*Mathf.PI/(2*rings)),radius*Mathf.Sin(i*Mathf.PI/(2*rings)))).ToArray();
        }
        static Component Revolved(JObject a,string shape)
        {
            Vector2[] profile;
            if(shape=="hemisphere")profile=HemisphereProfile(Number(a,"radius",.5f,.001f,500),Count(a,"rings",12,2,32));
            else
            {
                if(!(a["profile"] is JArray input)||input.Count<2||input.Count>64)throw new ArgumentException("Lathe requires 2–64 [radius,y] points");
                profile=input.Select(row=>{if(!(row is JArray pair)||pair.Count!=2)throw new ArgumentException("Each profile point is [radius,y]");return new Vector2(EditorOps.Number(pair[0]),EditorOps.Number(pair[1]));}).ToArray();
            }
            bool closed=a.Value<bool?>("closed_profile")??false;if(closed&&shape!="lathe")throw new ArgumentException("closed_profile applies only to lathe");
            int segments=Count(a,"segments",32,3,64);string side=a.Value<string>("faces")??"outward";
            var positions=new List<Vector3>();var triangles=new List<int[]>();int outside=0;
            if(side!="inward"){RevolvedGeometry(profile,segments,false,positions,triangles,closed);outside=triangles.Count;}
            if(side!="outward")RevolvedGeometry(profile,segments,true,positions,triangles,closed);
            return CustomMesh(positions,triangles,i=>i<outside?1:2);
        }
        static Component CustomMesh(List<Vector3> positions,List<int[]> triangles,Func<int,int> smoothing)
        {
            if(positions.Count<3||positions.Count>40000||triangles.Count<1||triangles.Count>12000)throw new ArgumentException("Generated geometry exceeds mesh bounds");
            var faceType=Need("Face");var constructor=faceType.GetConstructor(new[]{typeof(IEnumerable<int>)})??faceType.GetConstructor(new[]{typeof(int[])});
            if(constructor==null)throw new InvalidOperationException("Installed ProBuilder Face constructor unavailable");
            var faces=Array.CreateInstance(faceType,triangles.Count);
            for(int i=0;i<triangles.Count;i++)
            {
                var face=constructor.Invoke(new object[]{triangles[i]});
                // Separate inward and outward normal groups so coincident sides do not cancel.
                Set(face,"smoothingGroup",smoothing(i));faces.SetValue(face,i);
            }
            var result=Invoke(Need("ProBuilderMesh"),null,"Create",positions.ToArray(),faces) as Component;
            if(result==null)throw new InvalidOperationException("ProBuilder custom mesh creation failed");
            return result;
        }
        static float Cross2(Vector2 a,Vector2 b,Vector2 c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
        static bool OnSegment(Vector2 a,Vector2 b,Vector2 p)=>Mathf.Abs(Cross2(a,b,p))<1e-8f&&p.x>=Mathf.Min(a.x,b.x)-1e-6f&&p.x<=Mathf.Max(a.x,b.x)+1e-6f&&p.y>=Mathf.Min(a.y,b.y)-1e-6f&&p.y<=Mathf.Max(a.y,b.y)+1e-6f;
        static bool Intersects(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            float ab=Cross2(a,b,c),ac=Cross2(a,b,d),cd=Cross2(c,d,a),ce=Cross2(c,d,b);
            return ((ab>0&&ac<0||ab<0&&ac>0)&&(cd>0&&ce<0||cd<0&&ce>0))||OnSegment(a,b,c)||OnSegment(a,b,d)||OnSegment(c,d,a)||OnSegment(c,d,b);
        }
        // Deterministic ear clipping for simple, planar, counter-clockwise polygons.
        // Reject degenerate or self-intersecting profiles rather than generate broken caps.
        internal static int[] TriangulateProfile(Vector2[] profile)
        {
            int n=profile.Length;if(n<3||n>64)throw new ArgumentException("Profile requires 3–64 points without repeated endpoint");
            float area=0;
            for(int i=0;i<n;i++)
            {
                var a=profile[i];var b=profile[(i+1)%n];
                if(float.IsNaN(a.x)||float.IsInfinity(a.x)||float.IsNaN(a.y)||float.IsInfinity(a.y)||Mathf.Abs(a.x)>10000||Mathf.Abs(a.y)>10000||Vector2.Distance(a,b)<.0001f)throw new ArgumentException("Profile points must be finite, bounded and distinct");
                area+=a.x*b.y-b.x*a.y;
                if(Mathf.Abs(Cross2(profile[(i+n-1)%n],a,b))<1e-8f)throw new ArgumentException("Remove collinear profile points");
                for(int j=i+1;j<n;j++){if(j==i+1||(i==0&&j==n-1))continue;if(Intersects(a,b,profile[j],profile[(j+1)%n]))throw new ArgumentException("Profile self-intersects");}
            }
            if(area<=1e-8f)throw new ArgumentException("Profile must be counter-clockwise with nonzero area");
            var live=Enumerable.Range(0,n).ToList();var triangles=new List<int>();
            while(live.Count>3)
            {
                bool clipped=false;
                for(int i=0;i<live.Count;i++)
                {
                    int a=live[(i+live.Count-1)%live.Count],b=live[i],c=live[(i+1)%live.Count];
                    if(Cross2(profile[a],profile[b],profile[c])<=1e-8f)continue;
                    if(live.Any(p=>p!=a&&p!=b&&p!=c&&Cross2(profile[a],profile[b],profile[p])>=-1e-8f&&Cross2(profile[b],profile[c],profile[p])>=-1e-8f&&Cross2(profile[c],profile[a],profile[p])>=-1e-8f))continue;
                    triangles.AddRange(new[]{a,b,c});live.RemoveAt(i);clipped=true;break;
                }
                if(!clipped)throw new ArgumentException("Could not triangulate profile; simplify the polygon");
            }
            triangles.AddRange(live);return triangles.ToArray();
        }
        static Vector3 Centroid(Vector3[] points)=>points.Aggregate(Vector3.zero,(sum,p)=>sum+p)/points.Length;
        static int[] SectionCap(Vector3[] points,Vector3 forward)
        {
            var center=Centroid(points);Vector3 normal=Vector3.zero;
            for(int i=0;i<points.Length;i++)normal+=Vector3.Cross(points[i]-center,points[(i+1)%points.Length]-center);
            if(normal.sqrMagnitude<1e-12f||Vector3.Dot(normal,forward)<=0)throw new ArgumentException("Loft section must be wound toward the next station");
            normal.Normalize();var x=(points[1]-points[0]).normalized;var y=Vector3.Cross(normal,x).normalized;
            float extent=points.Max(p=>Vector3.Distance(p,center));
            if(points.Any(p=>Mathf.Abs(Vector3.Dot(p-center,normal))>Mathf.Max(.0001f,extent*.0001f)))throw new ArgumentException("Loft sections must be planar");
            return TriangulateProfile(points.Select(p=>new Vector2(Vector3.Dot(p-center,x),Vector3.Dot(p-center,y))).ToArray());
        }
        internal static void LoftGeometry(Vector3[][] sections,bool caps,List<Vector3> vertices,List<int[]> faces)
        {
            if(sections.Length<2||sections.Length>64||sections[0].Length<3||sections[0].Length>64||sections.Any(s=>s.Length!=sections[0].Length))throw new ArgumentException("Loft needs 2–64 sections with matching 3–64 vertex counts");
            if(sections.Any(s=>s.Any(p=>Mathf.Abs(p.x)>10000||Mathf.Abs(p.y)>10000||Mathf.Abs(p.z)>10000||float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z))))throw new ArgumentException("Section positions out of bounds");
            int count=sections[0].Length;var centers=sections.Select(Centroid).ToArray();var capIndices=new int[sections.Length][];
            for(int i=0;i<sections.Length;i++)
            {
                var forward=i==0?centers[1]-centers[0]:i==sections.Length-1?centers[i]-centers[i-1]:centers[i+1]-centers[i-1];
                if(forward.sqrMagnitude<1e-8f)throw new ArgumentException("Loft stations must have distinct centers and consistent direction");
                capIndices[i]=SectionCap(sections[i],forward);
            }
            void Add(Vector3[] points,int[] indices)
            {
                for(int i=0;i<indices.Length;i+=3)if(Vector3.Cross(points[indices[i+1]]-points[indices[i]],points[indices[i+2]]-points[indices[i]]).sqrMagnitude<1e-14f)throw new ArgumentException("Generated face is degenerate");
                int start=vertices.Count;vertices.AddRange(points);faces.Add(indices.Select(i=>i+start).ToArray());
            }
            for(int s=0;s<sections.Length-1;s++)for(int i=0;i<count;i++)
            {
                int j=(i+1)%count;var a=sections[s][i];var b=sections[s][j];var c=sections[s+1][j];var d=sections[s+1][i];
                if(Vector3.Dot(Vector3.Cross(b-a,c-a),Vector3.Cross(c-a,d-a))<0)throw new ArgumentException("Loft side twists or crosses; add intermediate stations");
                Add(new[]{a,b,c,d},new[]{0,1,2,0,2,3});
            }
            if(caps)
            {
                var start=(int[])capIndices[0].Clone();Array.Reverse(start);Add(sections[0],start);
                Add(sections[sections.Length-1],capIndices[sections.Length-1]);
            }
        }
        internal static Vector3[][] SweepSections(Vector2[] profile,Vector3[] path,Vector3 up)
        {
            TriangulateProfile(profile);if(path.Length<2||path.Length>64)throw new ArgumentException("Sweep needs 2–64 path points");
            var directions=new Vector3[path.Length-1];
            for(int i=0;i<directions.Length;i++){var delta=path[i+1]-path[i];if(delta.sqrMagnitude<1e-8f)throw new ArgumentException("Sweep path points must differ");directions[i]=delta.normalized;}
            Vector3 tangent=directions[0],right=Vector3.Cross(up,tangent);
            if(right.sqrMagnitude<1e-8f)throw new ArgumentException("up must not be parallel to the first path direction; choose another up vector");
            right.Normalize();var sections=new Vector3[path.Length][];
            for(int i=0;i<path.Length;i++)
            {
                var next=i==0?directions[0]:i==path.Length-1?directions[i-1]:directions[i-1]+directions[i];
                if(next.sqrMagnitude<.0001f)throw new ArgumentException("Sweep path reverses direction; add intermediate stations");next.Normalize();
                right=Quaternion.FromToRotation(tangent,next)*right;right=(right-Vector3.Dot(right,next)*next).normalized;
                var vertical=Vector3.Cross(next,right).normalized;var center=path[i];
                sections[i]=profile.Select(p=>center+right*p.x+vertical*p.y).ToArray();tangent=next;
            }
            return sections;
        }
        static Component Swept(JObject a,string shape)
        {
            if(a["faces"]!=null)throw new ArgumentException("faces applies only to hemisphere and lathe");
            Vector3[][] sections;
            if(shape=="sweep")
            {
                if(!(a["profile"] is JArray profile)||profile.Count<3||profile.Count>64||!(a["path_points"] is JArray path)||path.Count<2||path.Count>64)throw new ArgumentException("Sweep requires 3–64 profile points and 2–64 path_points");
                var polygon=profile.Select(row=>{if(!(row is JArray p)||p.Count!=2)throw new ArgumentException("Sweep profile point is [x,y]");return new Vector2(EditorOps.Number(p[0]),EditorOps.Number(p[1]));}).ToArray();
                sections=SweepSections(polygon,path.Select(ToolCatalog.Vector).ToArray(),a["up"]==null?Vector3.up:ToolCatalog.Vector(a["up"]));
            }
            else
            {
                if(!(a["sections"] is JArray input)||input.Count<2||input.Count>64)throw new ArgumentException("Loft requires 2–64 matching sections");
                sections=input.Select(s=>{if(!(s is JArray points)||points.Count<3||points.Count>64)throw new ArgumentException("Loft section needs 3–64 XYZ points");return points.Select(ToolCatalog.Vector).ToArray();}).ToArray();
            }
            bool caps=a.Value<bool?>("caps")??true;var vertices=new List<Vector3>();var faces=new List<int[]>();LoftGeometry(sections,caps,vertices,faces);
            return CustomMesh(vertices,faces,i=>0);
        }
        static void Smooth(Component c,JObject a)
        {
            if(a["smoothing_angle"]==null)return;
            float angle=Number(a,"smoothing_angle",30,0,180);
            var faces=Faces(c);
            if(angle==0){foreach(var f in faces)Set(f,"smoothingGroup",0);return;}
            if(a.Value<string>("faces")!="both"){Invoke(Need("Smoothing"),null,"ApplySmoothingGroups",c,TypedFaces(faces),angle);return;}
            // Generated revolved shells have matching outward/inward halves. Apply native smoothing
            // separately, and give each positive smoothing group a distinct ID across both halves.
            if(faces.Length%2!=0)throw new InvalidOperationException("Unexpected double-sided face topology");
            int half=faces.Length/2,nextGroup=1;
            var sides=new[]{faces.Take(half).ToArray(),faces.Skip(half).ToArray()};
            var groupSets=new List<int[]>();
            foreach(var side in sides)
            {
                Invoke(Need("Smoothing"),null,"ApplySmoothingGroups",c,TypedFaces(side),angle);
                groupSets.Add(side.Select(f=>Convert.ToInt32(Get(f,"smoothingGroup"))).ToArray());
            }
            for(int sideIndex=0;sideIndex<sides.Length;sideIndex++)
            {
                var side=sides[sideIndex];var groups=groupSets[sideIndex];
                var map=new Dictionary<int,int>();
                for(int i=0;i<side.Length;i++)
                {
                    int group=groups[i];if(group<=0||group>=25&&group<=42){Set(side[i],"smoothingGroup",0);continue;}
                    if(!map.TryGetValue(group,out int mapped)){if(nextGroup==25)nextGroup=43;mapped=nextGroup++;map.Add(group,mapped);}
                    Set(side[i],"smoothingGroup",mapped);
                }
            }
        }
        static void MetricUV(Component c,JObject a)
        {
            string projection=a.Value<string>("uv_projection")??"planar";
            if(projection!="planar"){AngularUV(c,a,projection);return;}
            if(a["uv_tile_m"]==null){if(a["uv_space"]!=null||a["uv_projection"]!=null)throw new ArgumentException("Planar UV projection requires uv_tile_m");return;}
            float tile=Number(a,"uv_tile_m",1,.001f,10000);bool world=a.Value<string>("uv_space")=="world";
            var positions=Positions(c);if(world)positions=positions.Select(c.transform.TransformPoint).ToArray();
            var values=new Vector2[positions.Length];var used=new bool[positions.Length];var faces=Faces(c);
            foreach(var f in faces)
            {
                var indices=Indices(f);if(indices.Length<3)throw new InvalidOperationException("Face has no triangle");
                Vector3 normal=Vector3.zero;for(int i=0;i+2<indices.Length;i+=3)normal+=Vector3.Cross(positions[indices[i+1]]-positions[indices[i]],positions[indices[i+2]]-positions[indices[i]]);
                if(normal.sqrMagnitude<1e-12f)throw new ArgumentException("Degenerate face in metric UV projection");
                normal.Normalize();var abs=new Vector3(Mathf.Abs(normal.x),Mathf.Abs(normal.y),Mathf.Abs(normal.z));
                int axis=abs.x>=abs.y&&abs.x>=abs.z?0:abs.y>=abs.z?1:2;
                foreach(int i in indices)
                {
                    var p=positions[i];var uv=(axis==0?new Vector2(p.z,p.y):axis==1?new Vector2(p.x,p.z):new Vector2(p.x,p.y))/tile;
                    if(used[i]&&(values[i]-uv).sqrMagnitude>1e-8f)throw new ArgumentException("Shared raw vertex needs distinct face UVs; use independent face vertices");
                    used[i]=true;values[i]=uv;
                }
                Set(f,"manualUV",true);
            }
            Set(c,"textures",values);
        }
        // Angular UVs use the bounds center and +Y axis. U wraps at the negative X seam;
        // unwrap per face and interpolate longitude at poles rather than crossing the texture.
        static void AngularUV(Component c,JObject a,string projection)
        {
            if(a["uv_tile_m"]!=null)throw new ArgumentException("Angular UVs are normalized; omit uv_tile_m");
            var positions=Positions(c);if(a.Value<string>("uv_space")=="world")positions=positions.Select(c.transform.TransformPoint).ToArray();
            if(positions.Length==0)throw new ArgumentException("Empty UV mesh");
            var bounds=new Bounds(positions[0],Vector3.zero);foreach(var p in positions)bounds.Encapsulate(p);
            var values=new Vector2[positions.Length];var used=new bool[positions.Length];
            foreach(var f in Faces(c))
            {
                var ids=Indices(f).Distinct().ToArray();var local=new Vector2[ids.Length];var pole=new bool[ids.Length];
                for(int j=0;j<ids.Length;j++)
                {
                    var p=positions[ids[j]]-bounds.center;float radial=Mathf.Sqrt(p.x*p.x+p.z*p.z);pole[j]=radial<1e-6f;
                    float u=Mathf.Atan2(p.z,p.x)/(2*Mathf.PI)+.5f;
                    float v=projection=="spherical"?(p.sqrMagnitude<1e-12f?.5f:Mathf.Asin(Mathf.Clamp(p.y/p.magnitude,-1,1))/Mathf.PI+.5f):(bounds.size.y<1e-6f?.5f:p.y/bounds.size.y+.5f);
                    local[j]=new Vector2(u,v);
                }
                var nonPole=Enumerable.Range(0,ids.Length).Where(j=>!pole[j]).ToArray();
                if(nonPole.Length>0)
                {
                    float min=nonPole.Min(j=>local[j].x),max=nonPole.Max(j=>local[j].x);
                    if(max-min>.5f)foreach(int j in nonPole)if(local[j].x<.5f)local[j].x+=1;
                    float average=nonPole.Average(j=>local[j].x);
                    for(int j=0;j<ids.Length;j++)if(pole[j])local[j].x=average;
                }
                for(int j=0;j<ids.Length;j++)
                {
                    int i=ids[j];if(used[i]&&(values[i]-local[j]).sqrMagnitude>1e-8f)throw new ArgumentException("Angular UV seam requires independent face vertices; use editable face-local geometry");
                    used[i]=true;values[i]=local[j];
                }
                Set(f,"manualUV",true);
            }
            Set(c,"textures",values);
        }
        static bool ConfigureCreationCollider(Component c,JObject a)
        {
            var go=c.gameObject;
            if(a.Value<string>("collider")=="none"){foreach(var collider in go.GetComponents<Collider>())Undo.DestroyObjectImmediate(collider);return false;}
            var filter=go.GetComponent<MeshFilter>();var mesh=filter==null?null:filter.sharedMesh;
            if(mesh==null||mesh.vertexCount<3)throw new InvalidOperationException("Generated mesh unavailable for collision");
            var existing=go.GetComponent<Collider>();
            if(existing==null){existing=Undo.AddComponent<MeshCollider>(go);if(existing==null)throw new InvalidOperationException("Collider creation failed");}
            if(existing is MeshCollider mc){Undo.RecordObject(mc,"Assign generated mesh collider");mc.sharedMesh=mesh;if(mc.sharedMesh!=mesh)throw new InvalidOperationException("Collider mesh assignment failed");EditorOps.Dirty(mc);}
            if(!existing.enabled)throw new InvalidOperationException("Generated collider is disabled");
            return true;
        }
        // Conservative workload estimate for bulk creation, not a final vertex count.
        internal static long EstimateCreationWork(JObject a)
        {
            string shape=ToolCatalog.Required(a,"shape");long work;
            switch(shape)
            {
                case "hemisphere":work=4L*Count(a,"segments",32,3,64)*Count(a,"rings",12,2,32)*(a.Value<string>("faces")=="both"?2:1);break;
                case "lathe":work=4L*Count(a,"segments",32,3,64)*Math.Max(1,((a["profile"] as JArray)?.Count??64)-(a.Value<bool?>("closed_profile")==true?0:1))*(a.Value<string>("faces")=="both"?2:1);break;
                case "sweep":work=4L*((a["profile"] as JArray)?.Count??64)*Math.Max(1,((a["path_points"] as JArray)?.Count??64)-1)+128;break;
                case "loft":
                    var sections=a["sections"] as JArray;int stations=sections?.Count??64;
                    int points=sections!=null&&sections.Count>0&&sections[0] is JArray first?first.Count:64;
                    work=4L*points*Math.Max(1,stations-1)+128;break;
                case "plane":long cuts=Count(a,"cuts",0,0,32)+2;work=4*cuts*cuts;break;
                case "cylinder":case "pipe":work=8L*Count(a,"segments",16,3,64)*(Count(a,"cuts",0,0,32)+3)*(shape=="pipe"?2:1);break;
                case "cone":case "arch":work=24L*Count(a,"segments",16,3,64);break;
                case "stairs":work=32L*Count(a,"segments",8,1,64);break;
                case "icosphere":work=60L<<(2*Count(a,"cuts",1,0,3));break;
                default:work=64;break;
            }
            return a["bevel_width"]==null?work:work*4;
        }
        static Component Generate(JObject a)
        {
            var shape=ToolCatalog.Required(a,"shape");if(a["closed_profile"]!=null&&shape!="lathe")throw new ArgumentException("closed_profile applies only to lathe");if(shape=="hemisphere"||shape=="lathe")return Revolved(a,shape);if(shape=="sweep"||shape=="loft")return Swept(a,shape);var size=Size(a);var pivot=EnumValue("PivotLocation","Center");var generator=Need("ShapeGenerator");object[] args;string method;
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
            return EditorOps.Atomic("TP-MCP create ProBuilder shape",()=>{var c=Generate(a);var go=c.gameObject;Undo.RegisterCreatedObjectUndo(go,"Create ProBuilder shape");if(pivotMode=="arc_center")ApplyArchPivot(c,a);go.name=name;if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent ProBuilder shape");ToolCatalog.Place(go.transform,pos,rot,a);ToolCatalog.ApplyScale(go.transform,scale,a);if(mat!=null)Call(c,"SetMaterial",TypedFaces(Faces(c)),mat);if(a.Value<string>("collider")=="none")Set(c,"userCollisions",true);if(a["bevel_width"]!=null){if(a.Value<string>("faces")=="both")throw new ArgumentException("Bevel on coincident double-sided shells is unsupported");float width=Number(a,"bevel_width",.01f,.0001f,100);var edges=Edges(c).Where(e=>e.Faces.Count==2).ToArray();if(edges.Length==0)throw new ArgumentException("No manifold edges to bevel");var beveled=Op("Bevel","BevelEdges",c,TypedEdges(edges),width) as ICollection;if(beveled==null||beveled.Count==0)throw new InvalidOperationException("Native bevel produced no faces");}Smooth(c,a);MetricUV(c,a);Rebuild(c);bool hasCollider=ConfigureCreationCollider(c,a);if(a.Value<string>("response_detail")!="full")return new JObject{["object"]=ToolCatalog.ObjectMutation(go,a),["component_id"]=c.GetInstanceID(),["faces"]=Faces(c).Length,["collider"]=hasCollider};var result=Info(c);result["collider"]=hasCollider;string shape=ToolCatalog.Required(a,"shape");result["pivot_mode"]=pivotMode;result["dimension_contract"]=shape=="hemisphere"?"radius defines open hemisphere above Y=0; size ignored":shape=="lathe"?"profile radius and Y define the revolved surface; size ignored":shape=="sweep"||shape=="loft"?"profile/path or sections define mesh-local geometry; size ignored":shape=="arch"?"radius and angle determine XY profile; size.z is depth; size.x/y ignored":shape=="icosphere"?"radius determines all dimensions; size ignored":new[]{"cylinder","cone","pipe"}.Contains(shape)?"radius determines XZ; size.y is height; size.x/z ignored":shape=="plane"?"size.x/z determine plane dimensions; size.y ignored":"size sets local mesh dimensions";return result;});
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
                void Piece(string name,Vector3 dimensions,Vector3 center,Material mat){var c=Generate(new JObject{["shape"]="cube",["size"]=ToolCatalog.V(dimensions)});var go=c.gameObject;Undo.RegisterCreatedObjectUndo(go,"Create room piece");go.name=name;Undo.SetTransformParent(go.transform,root.transform,"Parent room piece");go.transform.localPosition=center;go.transform.localRotation=Quaternion.identity;go.transform.localScale=Vector3.one;if(mat!=null)Call(c,"SetMaterial",TypedFaces(Faces(c)),mat);Rebuild(c);if(collision&&go.GetComponent<Collider>()==null){var box=Undo.AddComponent<BoxCollider>(go);if(box==null)throw new InvalidOperationException("Room collider creation failed");box.center=Vector3.zero;box.size=dimensions;EditorOps.Dirty(box);}if(!collision)foreach(var collider in go.GetComponents<Collider>())Undo.DestroyObjectImmediate(collider);pieces.Add(MutationInfo(c,a));}
                Piece("Floor",new Vector3(size.x+2*t,t,size.z+2*t),new Vector3(0,-t/2,0),floor);
                if(a.Value<bool?>("ceiling")==true)Piece("Ceiling",new Vector3(size.x+2*t,t,size.z+2*t),new Vector3(0,size.y+t/2,0),material);
                void Wall(string side,bool alongX,float depth,float length){Vector3 At(float along,float y)=>alongX?new Vector3(along,y,depth):new Vector3(depth,y,along);Vector3 Dim(float w,float h)=>alongX?new Vector3(w,h,t):new Vector3(t,h,w);
                    if(side!=opening){Piece(side,Dim(length,size.y),At(0,size.y/2),material);return;}float wing=(length-doorWidth)/2;Piece(side+" Left",Dim(wing,size.y),At(-(doorWidth+wing)/2,size.y/2),material);Piece(side+" Right",Dim(wing,size.y),At((doorWidth+wing)/2,size.y/2),material);Piece(side+" Header",Dim(doorWidth,size.y-doorHeight),At(0,(size.y+doorHeight)/2),material);}
                Wall("north",true,(size.z+t)/2,size.x+2*t);Wall("south",true,-(size.z+t)/2,size.x+2*t);Wall("east",false,(size.x+t)/2,size.z);Wall("west",false,-(size.x+t)/2,size.z);
                EditorOps.Dirty(root.transform);return new JObject{["root"]=ToolCatalog.ObjectMutation(root,a),["pieces"]=pieces,["interior_size"]=ToolCatalog.V(size),["door_wall"]=opening,["colliders_requested"]=collision,["note"]="Native independent editable ProBuilder cubes, not a merged/welded mesh. Dimensions in room-local units; ancestor scaling affects world size. Verify UVs and collisions in Play Mode."};
            });
        }
        static JObject Page(Component c,JObject a,bool facePage)
        {
            int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,50,200);var positions=Positions(c);var faces=Faces(c);var rows=new JArray();
            if(facePage){for(int i=offset;i<faces.Length&&rows.Count<limit;i++){var ids=Indices(faces[i]);var unique=ids.Distinct().ToArray();var center=unique.Aggregate(Vector3.zero,(sum,n)=>sum+positions[n])/Math.Max(1,unique.Length);Vector3 normal=Vector3.zero;for(int j=0;j+2<ids.Length;j+=3)normal+=Vector3.Cross(positions[ids[j+1]]-positions[ids[j]],positions[ids[j+2]]-positions[ids[j]]);rows.Add(new JObject{["index"]=i,["vertices"]=new JArray(unique),["triangles"]=ids.Length/3,["center_local"]=ToolCatalog.V(center),["normal_local"]=ToolCatalog.V(normal.normalized),["material_slot"]=Convert.ToInt32(Get(faces[i],"submeshIndex")),["smoothing_group"]=Convert.ToInt32(Get(faces[i],"smoothingGroup")),["manual_uv"]=Convert.ToBoolean(Get(faces[i],"manualUV"))});}}
            else for(int i=offset;i<positions.Length&&rows.Count<limit;i++)rows.Add(new JObject{["index"]=i,["local"]=ToolCatalog.V(positions[i]),["world"]=ToolCatalog.V(c.transform.TransformPoint(positions[i]))});
            var compact=facePage?new[]{"index","center_local","normal_local","material_slot"}:new[]{"index","local"};
            return new JObject{["revision"]=Revision(c),["total"]=facePage?faces.Length:positions.Length,["offset"]=offset,["items"]=new JArray(rows.OfType<JObject>().Select(row=>ToolCatalog.ProjectFields(row,a,compact,"index")))};
        }
        internal static JToken Run(string action,JObject a)
        {
            if(action=="status")return Status();Need("ProBuilderMesh");
            if(action=="create")return Create(a);if(action=="create_room")return Room(a);
            if(action=="list"){var all=ToolCatalog.Objects().Select(g=>g.GetComponent(MeshType)).Where(c=>c!=null).ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["total"]=all.Length,["offset"]=offset,["items"]=new JArray(all.Skip(offset).Take(ToolCatalog.Limit(a,50,100)).Select(c=>new JObject{["id"]=c.gameObject.GetInstanceID(),["component_id"]=c.GetInstanceID(),["path"]=ToolCatalog.HierarchyPath(c.gameObject)}))};}
            var mesh=Resolve(a);if(action=="inspect")return Info(mesh);if(action=="faces"||action=="vertices")return Page(mesh,a,action=="faces");if(action=="edges")return EdgePage(mesh,a);
            ToolCatalog.Write();if(action!="mesh_collider"||a["expected_revision"]!=null)RequireRevision(mesh,a);var faces=Faces(mesh);var positions=Positions(mesh);int[] ids=null;Array selected=null;int[] vertices=null;
            if(new[]{"extrude","delete_faces","reverse_faces","triangulate","detach_faces","set_face_material","set_face_color","set_smoothing","select_faces","auto_uv","connect_faces"}.Contains(action)){bool all=(action=="set_smoothing"&&a["smoothing_angle"]!=null||action=="auto_uv"&&(a["uv_tile_m"]!=null||a["uv_projection"]!=null))&&a["face_indices"]==null;ids=all?Enumerable.Range(0,faces.Length).ToArray():Selection(a,"face_indices",faces.Length);selected=TypedFaces(ids.Select(i=>faces[i]));}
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
                    case "set_smoothing":{if(a["smoothing_angle"]!=null){if(a["smoothing_group"]!=null)throw new ArgumentException("Choose smoothing_angle or smoothing_group");Invoke(Need("Smoothing"),null,"ApplySmoothingGroups",mesh,selected,Number(a,"smoothing_angle",30,0,180));}else{int group=Count(a,"smoothing_group",0,0,255);foreach(var i in ids)Set(faces[i],"smoothingGroup",group);}break;}
                    case "auto_uv":if(a["uv_tile_m"]!=null||a["uv_projection"]!=null){if(a["face_indices"]!=null)throw new ArgumentException("Metric UV projection applies to the entire mesh; omit face_indices");MetricUV(mesh,a);}else foreach(var i in ids)Set(faces[i],"manualUV",false);break;
                    case "move_vertices":{var delta=ToolCatalog.Vector(a["delta"]);if(ToolCatalog.WorldSpace(a)){if(Mathf.Abs(mesh.transform.localToWorldMatrix.determinant)<1e-8f)throw new ArgumentException("Cannot transform delta through a degenerate mesh transform");delta=mesh.transform.InverseTransformVector(delta);if(float.IsNaN(delta.x)||float.IsInfinity(delta.x)||float.IsNaN(delta.y)||float.IsInfinity(delta.y)||float.IsNaN(delta.z)||float.IsInfinity(delta.z))throw new ArgumentException("World delta not representable");}var expanded=new HashSet<int>(vertices);foreach(var group in (IEnumerable)Get(mesh,"sharedVertices")){var members=((IEnumerable)group).Cast<int>().ToArray();if(members.Any(expanded.Contains))expanded.UnionWith(members);}foreach(int i in expanded)positions[i]+=delta;Set(mesh,"positions",positions);break;}
                    case "select_faces":Call(mesh,"SetSelectedFaces",selected);SelectionActive(mesh);return Info(mesh);
                    case "select_vertices":Call(mesh,"SetSelectedVertices",vertices);SelectionActive(mesh);return Info(mesh);
                    case "clear_selection":Call(mesh,"SetSelectedVertices",Array.Empty<int>());return Info(mesh);
                    case "rebuild":break;
                    case "mesh_collider":{var filter=mesh.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)throw new InvalidOperationException("No generated mesh");if(a.Value<bool?>("convex")==true&&faces.Sum(f=>Indices(f).Length/3)>255)throw new ArgumentException("Convex collider may exceed Unity triangle limit; simplify the mesh first");var collider=mesh.GetComponent<MeshCollider>();if(collider==null)collider=Undo.AddComponent<MeshCollider>(mesh.gameObject);if(collider==null)throw new InvalidOperationException("Collider creation failed");Undo.RecordObject(collider,"Configure mesh collider");collider.sharedMesh=filter.sharedMesh;collider.convex=a.Value<bool?>("convex")??false;EditorOps.Dirty(collider);return MutationInfo(mesh,a);}
                    default:throw new ArgumentException("Unknown ProBuilder action");
                }
                Rebuild(mesh);var info=MutationInfo(mesh,a);if(new[]{"bevel_edges","bridge_edges","connect_edges","connect_faces"}.Contains(action)&&info.Value<string>("revision")==a.Value<string>("expected_revision"))throw new InvalidOperationException("Topology edit produced no observable change");return info;
            });
        }
        static void SelectionActive(Component c){UnityEditor.Selection.activeGameObject=c.gameObject;SceneView.RepaintAll();}
    }
}
