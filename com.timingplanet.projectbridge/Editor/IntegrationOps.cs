using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TimingPlanet.ProjectBridge
{
    // Optional integrations: package-backed inspection and native Unity placement; no private build hooks.
    internal static class IntegrationOps
    {
        static readonly Dictionary<string,string> Packages=new Dictionary<string,string>{{"modular_avatar","nadena.dev.modular-avatar"},{"vrcfury","com.vrcfury.vrcfury"},{"audiolink","com.llealloo.audiolink"},{"ndmf","nadena.dev.ndmf"},{"light_volumes","red.sim.lightvolumes"},{"vizvid","idv.jlchntoz.vvmw"}};
        static string Package(JObject a){string key=ToolCatalog.Required(a,"integration");if(!Packages.TryGetValue(key,out string id))throw new ArgumentException("Unknown integration");return id;}
        static string Root(string id)=>"Packages/"+id+"/";
        static bool Installed(string id)=>UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Any(p=>p.name==id);
        static string ScriptPath(MonoBehaviour component){var script=MonoScript.FromMonoBehaviour(component);return script==null?"":AssetDatabase.GetAssetPath(script);}
        internal static JArray Status(){var installed=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();return new JArray(Packages.Select(pair=>{var p=installed.FirstOrDefault(x=>x.name==pair.Value);return new JObject{["integration"]=pair.Key,["package"]=pair.Value,["installed"]=p!=null,["version"]=p?.version};}));}
        static JObject Page(IEnumerable<JObject> rows,JObject a){var list=rows.ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);return new JObject{["total"]=list.Length,["offset"]=offset,["items"]=new JArray(list.Skip(offset).Take(ToolCatalog.Limit(a,50,200)))};}
        static FieldInfo Field(Type type,string name){return type.GetField(name,BindingFlags.Instance|BindingFlags.Public)??throw new InvalidOperationException("Installed Modular Avatar API does not expose public field: "+name);}
        static object EnumField(FieldInfo field,string name){if(!field.FieldType.IsEnum||!Enum.GetNames(field.FieldType).Contains(name))throw new InvalidOperationException("Installed Modular Avatar API does not support "+field.Name+"="+name);return Enum.Parse(field.FieldType,name);}
        static JObject MergeAnimator(JObject a)
        {
            ToolCatalog.Write();if(!Installed(Packages["modular_avatar"]))throw new InvalidOperationException("Install Modular Avatar through VCC first");
            if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review controller and confirm=true to add a merge animator");
            var go=ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id"));var type=VrchatTools.FindType("nadena.dev.modular_avatar.core.ModularAvatarMergeAnimator");var descriptor=VrchatTools.FindType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor");
            if(type==null||descriptor==null||!typeof(Component).IsAssignableFrom(type))throw new InvalidOperationException("Modular Avatar or SDK avatar API unavailable");
            bool insideAvatar=false;for(var t=go.transform;t!=null;t=t.parent)if(t.GetComponent(descriptor)!=null){insideAvatar=true;break;}if(!insideAvatar)throw new ArgumentException("Target must be inside an avatar hierarchy");
            if(go.GetComponent(type)!=null)throw new InvalidOperationException("Merge Animator already exists; inspect it instead of replacing it");
            var controller=EditorOps.Load<RuntimeAnimatorController>(a,"path");var animator=Field(type,"animator");if(!animator.FieldType.IsInstanceOfType(controller))throw new ArgumentException("Controller type not accepted by installed Modular Avatar");
            var layer=Field(type,"layerType");var pathMode=Field(type,"pathMode");var mergeMode=Field(type,"mergeAnimatorMode");var delete=Field(type,"deleteAttachedAnimator");if(delete.FieldType!=typeof(bool))throw new InvalidOperationException("Unsupported deleteAttachedAnimator field");
            object layerValue=EnumField(layer,a.Value<string>("layer")??"FX"),pathValue=EnumField(pathMode,a.Value<string>("path_mode")??"Relative"),mergeValue=EnumField(mergeMode,"Append");
            return EditorOps.Atomic("TP-MCP add MA Merge Animator",()=>{var c=Undo.AddComponent(go,type);if(c==null)throw new InvalidOperationException("Could not add Modular Avatar Merge Animator");Undo.RecordObject(c,"Configure merge animator");animator.SetValue(c,controller);layer.SetValue(c,layerValue);pathMode.SetValue(c,pathValue);mergeMode.SetValue(c,mergeValue);delete.SetValue(c,false);EditorOps.Dirty(c);return new JObject{["component_id"]=c.GetInstanceID(),["object_id"]=go.GetInstanceID(),["controller"]=AssetDatabase.GetAssetPath(controller),["layer"]=layerValue.ToString(),["path_mode"]=pathValue.ToString(),["merge_mode"]="Append",["delete_attached_animator"]=false,["note"]="Authored configuration only; build-time merge not verified"};});
        }
        // VizVid stores flattened parallel arrays. Only append a complete playlist to
        // a verified package proxy; never relax generic Udon protected-field rules.
        static SerializedProperty PlaylistArray(SerializedObject so,string name)
        {
            var p=so.FindProperty(name);
            if(p==null||!p.isArray||p.propertyType==SerializedPropertyType.String)
                throw new InvalidOperationException("Unsupported installed VizVid playlist layout: "+name);
            return p;
        }
        static SerializedProperty Element(SerializedProperty array,int i,SerializedPropertyType type)
        {
            var p=array.GetArrayElementAtIndex(i);
            if(p==null||p.propertyType!=type)throw new InvalidOperationException("Unsupported VizVid element type: "+array.name);
            return p;
        }
        static SerializedProperty UrlElement(SerializedProperty array,int i)
        {
            var p=array.GetArrayElementAtIndex(i)?.FindPropertyRelative("url");
            if(p==null||p.propertyType!=SerializedPropertyType.String)throw new InvalidOperationException("Unsupported VizVid VRCUrl layout: "+array.name);
            return p;
        }
        internal static string PlaylistUrl(string value)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>2048||value.Any(char.IsControl)||!Uri.TryCreate(value,UriKind.Absolute,out var uri)||
                (uri.Scheme!="https"&&uri.Scheme!="http")||string.IsNullOrEmpty(uri.Host)||!string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException("Playlist URLs must be HTTP(S), without credentials, at most 2048 characters");
            return value;
        }
        static string PlaylistText(string value,string field)
        {
            if(string.IsNullOrWhiteSpace(value)||value.Length>256||value.Any(char.IsControl))
                throw new ArgumentException(field+" must contain 1–256 non-control characters");
            return value;
        }
        static bool IsVizVidFrontend(Component c)=>c is MonoBehaviour mb&&c.GetType().FullName=="JLChnToZ.VRC.VVMW.FrontendHandler"&&
            ScriptPath(mb).StartsWith(Root(Packages["vizvid"]),StringComparison.Ordinal)&&UdonIntegration.IsProxy(c);
        static Component ResolveVizVidFrontend(int id)
        {
            var obj=EditorUtility.InstanceIDToObject(id);
            if(obj is Component direct&&IsVizVidFrontend(direct))return direct;
            var go=obj as GameObject??(obj as Component)?.gameObject;
            if(go==null||EditorUtility.IsPersistent(go)||go.scene!=SceneManager.GetActiveScene())
                throw new ArgumentException("Resolve an exact active-scene VizVid GameObject path or FrontendHandler component ID");
            for(var t=go.transform;t!=null;t=t.parent)
            {
                var matches=t.GetComponentsInChildren<MonoBehaviour>(true).Where(IsVizVidFrontend).Take(2).ToArray();
                if(matches.Length==1)return matches[0];
                if(matches.Length>1)throw new ArgumentException("Multiple VizVid FrontendHandlers in scope; select an exact handler ID or a narrower player root");
            }
            throw new ArgumentException("No VizVid FrontendHandler found in this hierarchy; select a player root or exact handler ID");
        }
        static JObject VizVidPlaylist(string action,JObject a)
        {
            if(!Installed(Packages["vizvid"]))throw new InvalidOperationException("VizVid is not registered");
            var c=ResolveVizVidFrontend(ToolCatalog.RequiredId(a,"id"));
            var scene=SceneManager.GetActiveScene();
            if(!(c is MonoBehaviour mb)||c.GetType().FullName!="JLChnToZ.VRC.VVMW.FrontendHandler"||
                !ScriptPath(mb).StartsWith(Root(Packages["vizvid"]),StringComparison.Ordinal)||!UdonIntegration.IsProxy(c)||
                c.gameObject.scene!=scene||EditorSceneManagerIsUnsafe(scene))
                throw new ArgumentException("Select a live VizVid FrontendHandler proxy in the normal active scene");
            var backing=UdonIntegration.Backing(c);
            if(backing==null||backing.gameObject.scene!=scene)throw new InvalidOperationException("VizVid proxy backing is missing");
            using(var so=new SerializedObject(c))
            {
                var titles=PlaylistArray(so,"playListTitles");var offsets=PlaylistArray(so,"playListUrlOffsets");
                var urls=PlaylistArray(so,"playListUrls");var quest=PlaylistArray(so,"playListUrlsQuest");
                var entries=PlaylistArray(so,"playListEntryTitles");var players=PlaylistArray(so,"playListPlayerIndex");
                var ios=so.FindProperty("playListUrlsIOS");
                int count=titles.arraySize,total=urls.arraySize;
                if(count>128||total>8192||offsets.arraySize!=count||quest.arraySize!=total||entries.arraySize!=total||players.arraySize!=total||
                    (count==0&&total!=0)||(ios!=null&&(!ios.isArray||(ios.arraySize!=0&&ios.arraySize!=total))))
                    throw new InvalidOperationException("Existing VizVid arrays are inconsistent or exceed bounds; use its playlist editor first");
                var rows=new JArray();int previous=0;
                for(int i=0;i<count;i++)
                {
                    int offset=Element(offsets,i,SerializedPropertyType.Integer).intValue;
                    int next=i+1<count?Element(offsets,i+1,SerializedPropertyType.Integer).intValue:total;
                    if((i==0&&offset!=0)||offset<previous||next<offset||next>total)throw new InvalidOperationException("Existing playlist offsets are inconsistent");
                    rows.Add(new JObject{["name"]=Element(titles,i,SerializedPropertyType.String).stringValue,["entries"]=next-offset});
                    previous=offset;
                }
                var core=so.FindProperty("core")?.objectReferenceValue as Component;
                if(core==null||core.gameObject.scene!=scene)throw new InvalidOperationException("VizVid core reference is missing or outside active scene");
                using(var coreSo=new SerializedObject(core))
                {
                    var handlers=coreSo.FindProperty("playerHandlers");
                    if(handlers==null||!handlers.isArray||handlers.arraySize<1||handlers.arraySize>255)
                        throw new InvalidOperationException("Installed VizVid player array is unavailable");
                    var playerRows=new JArray();
                    for(int i=0;i<handlers.arraySize;i++)
                    {
                        var handler=Element(handlers,i,SerializedPropertyType.ObjectReference).objectReferenceValue as Component;
                        if(handler==null){playerRows.Add(new JObject{["index"]=i+1,["available"]=false});continue;}
                        using(var handlerSo=new SerializedObject(handler))
                        {
                            var label=handlerSo.FindProperty("playerName");
                            playerRows.Add(new JObject{["index"]=i+1,["available"]=true,["name"]=label!=null&&label.propertyType==SerializedPropertyType.String?label.stringValue:handler.gameObject.name});
                        }
                    }
                    var result=new JObject{["id"]=c.GetInstanceID(),["playlists"]=rows,["entry_count"]=total,["players"]=playerRows,["ios_array_present"]=ios!=null};
                    if(action=="vizvid_playlist_inspect")return result;
                    ToolCatalog.Write();
                    if(a.Value<bool?>("confirm")!=true||string.IsNullOrEmpty(scene.path)||a.Value<string>("expected_scene")!=scene.path)
                        throw new ArgumentException("Append requires confirm=true and exact saved active scene path");
                    string name=PlaylistText(ToolCatalog.Required(a,"name"),"Playlist name");
                    if(rows.Any(row=>string.Equals(row.Value<string>("name"),name,StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("Playlist name already exists; append refuses replacement");
                    if(!(a["entries"] is JArray input)||input.Count<1||input.Count>128||count>=128||total+input.Count>8192)
                        throw new ArgumentException("Append 1–128 entries within total playlist limits");
                    // Validate each value and backend before touching serialized arrays.
                    var values=input.Select(row=>{
                        string title=PlaylistText(row.Value<string>("title"),"Entry title"),url=PlaylistUrl(row.Value<string>("url"));
                        string mobile=PlaylistUrl(row.Value<string>("quest_url")??url),apple=PlaylistUrl(row.Value<string>("ios_url")??mobile);
                        if(row["ios_url"]!=null&&(ios==null||(total>0&&ios.arraySize==0)))throw new ArgumentException("This installed playlist layout cannot accept an explicit iOS URL");
                        int index=row.Value<int>("player_index");
                        if(index<1||index>handlers.arraySize||Element(handlers,index-1,SerializedPropertyType.ObjectReference).objectReferenceValue==null)
                            throw new ArgumentException("Select an available one-based player index from vizvid_playlist_inspect");
                        return new{title,url,mobile,apple,index};
                    }).ToArray();
                    bool writeIos=ios!=null&&(total==0||ios.arraySize==total);
                    return EditorOps.Atomic("TP-MCP append VizVid playlist",()=>{
                        titles.arraySize=count+1;offsets.arraySize=count+1;
                        Element(titles,count,SerializedPropertyType.String).stringValue=name;
                        Element(offsets,count,SerializedPropertyType.Integer).intValue=total;
                        int end=total+values.Length;urls.arraySize=end;quest.arraySize=end;entries.arraySize=end;players.arraySize=end;
                        if(writeIos)ios.arraySize=end;
                        for(int i=0;i<values.Length;i++)
                        {
                            int n=total+i;var v=values[i];
                            UrlElement(urls,n).stringValue=v.url;UrlElement(quest,n).stringValue=v.mobile;
                            if(writeIos)UrlElement(ios,n).stringValue=v.apple;
                            Element(entries,n,SerializedPropertyType.String).stringValue=v.title;
                            Element(players,n,SerializedPropertyType.Integer).intValue=v.index;
                        }
                        Undo.RecordObjects(new UnityEngine.Object[]{c,backing},"Append VizVid playlist");
                        so.ApplyModifiedProperties();
                        UdonIntegration.SyncProxy(c,backing);
                        return new JObject{["id"]=c.GetInstanceID(),["playlist"]=name,["playlist_index"]=count+1,["added"]=values.Length,["entry_count"]=end,["note"]="Appended serialized playlist; existing playlists, default selection and playback settings unchanged. Playback requires VRChat verification."};
                    });
                }
            }
        }
        static bool EditorSceneManagerIsUnsafe(Scene scene)=>!scene.IsValid()||!scene.isLoaded||
            UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene)||ToolCatalog.IsNdmfPreviewScene(scene)||
            UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage()!=null;
        internal static JToken Run(string action,JObject a)
        {
            if(action=="status")return new JObject{["integrations"]=Status(),["note"]="Optional packages are not installed automatically"};
            if(action=="ma_merge_animator")return MergeAnimator(a);
            if(action=="vizvid_playlist_inspect"||action=="vizvid_playlist_append")return VizVidPlaylist(action,a);
            if(action.StartsWith("lighting_",StringComparison.Ordinal)||action.StartsWith("bakery_",StringComparison.Ordinal))return OptionalLightingOps.Run(action,a);
            string id=Package(a);if(!Installed(id))throw new InvalidOperationException("Optional package not installed: "+id);
            if(action=="components"){
                IEnumerable<GameObject> scope=a["id"]==null?ToolCatalog.Objects():ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"id")).GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject);
                return Page(scope.SelectMany(g=>g.GetComponents<MonoBehaviour>()).Where(c=>c!=null).Select(c=>new{Component=c,Path=ScriptPath(c)}).Where(c=>c.Path.StartsWith(Root(id),StringComparison.Ordinal)).Select(c=>new JObject{["id"]=c.Component.GetInstanceID(),["object_id"]=c.Component.gameObject.GetInstanceID(),["type"]=c.Component.GetType().FullName,["script"]=c.Path,["hierarchy_path"]=ToolCatalog.HierarchyPath(c.Component.gameObject),["enabled"]=c.Component.enabled}),a);
            }
            if(action=="prefabs")return Page(AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith(Root(id),StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.Ordinal).Select(p=>new JObject{["path"]=p,["guid"]=AssetDatabase.AssetPathToGUID(p)}),a);
            if(action=="place_prefab"){
                ToolCatalog.Write();if(a.Value<bool?>("confirm")!=true)throw new ArgumentException("Review package prefab then confirm=true");string path=ToolCatalog.Required(a,"path");
                if(!path.StartsWith(Root(id),StringComparison.Ordinal)||path.Contains("..")||path.Contains("\\")||!path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)||!AssetDatabase.GetAllAssetPaths().Contains(path))throw new ArgumentException("Select an exact path from this integration's prefabs action");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(prefab==null||!PrefabUtility.IsPartOfPrefabAsset(prefab))throw new ArgumentException("Package prefab not found");
                var parent=a["parent_id"]==null?null:ToolCatalog.FindObject(ToolCatalog.RequiredId(a,"parent_id")).transform;
                var pos=a["position"]==null?(Vector3?)null:ToolCatalog.Vector(a["position"]);var rot=a["rotation"]==null?(Vector3?)null:ToolCatalog.Vector(a["rotation"]);var scale=a["scale"]==null?(Vector3?)null:ToolCatalog.Vector(a["scale"]);
                string name=ToolCatalog.CreationName(a.Value<string>("name")??prefab.name,parent,a);
                return EditorOps.Atomic("TP-MCP place integration prefab",()=>{var go=PrefabUtility.InstantiatePrefab(prefab,parent==null?SceneManager.GetActiveScene():parent.gameObject.scene) as GameObject;if(go==null)throw new InvalidOperationException("Prefab instantiation failed");Undo.RegisterCreatedObjectUndo(go,"Place package prefab");if(parent!=null)Undo.SetTransformParent(go.transform,parent,"Parent package prefab");go.name=name;go.transform.localPosition=prefab.transform.localPosition;go.transform.localRotation=prefab.transform.localRotation;go.transform.localScale=prefab.transform.localScale;ToolCatalog.Place(go.transform,pos,rot,a);if(scale.HasValue)ToolCatalog.ApplyScale(go.transform,scale.Value,a);EditorOps.Dirty(go.transform);var result=ToolCatalog.ObjectInfo(go);result["source_prefab"]=path;return result;});
            }
            throw new ArgumentException("Unknown integration action");
        }
    }
}
