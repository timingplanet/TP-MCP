using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TimingPlanet.ProjectBridge
{
    internal static class AssetWorkflow
    {
        internal static bool Handles(string action)=>new[]{"dependencies","reverse_dependencies","subassets","move_preview","move","duplicate"}.Contains(action);
        internal static void Clean()
        {
            ToolCatalog.Write();
            if(Lightmapping.isRunning||EnvironmentOps.NativeBakePending||PrefabStageUtility.GetCurrentPrefabStage()!=null||ScriptImports.HasPending)
                throw new InvalidOperationException("Wait for lighting/imports and close Prefab Mode before asset edits");
            if(Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Any(s=>s.isDirty||string.IsNullOrEmpty(s.path))||EditorOps.DirtyAssets().Count>0)
                throw new InvalidOperationException("Save dirty scenes and assets explicitly before asset operations; no unrelated content was saved");
        }
        internal static string Revision(string path)
        {
            // Includes dependency state and raw file/meta hashes for reviewed mutations.
            if(!File.Exists(path)||!File.Exists(path+".meta"))throw new ArgumentException("Require an existing physical Assets file and metadata");
            if(new FileInfo(path).Length>268435456||new FileInfo(path+".meta").Length>1048576)throw new ArgumentException("Asset exceeds guarded revision size limit");
            return UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(UdonTools.Hash(File.ReadAllBytes(path))+":"+UdonTools.Hash(File.ReadAllBytes(path+".meta"))+":"+AssetDatabase.GetAssetDependencyHash(path)));
        }
        internal static JObject Identity(string path)=>new JObject{["path"]=path,["guid"]=AssetDatabase.AssetPathToGUID(path),["revision"]=Revision(path)};
        internal static void RequireRevision(JObject a,string path)
        {
            if(a.Value<bool?>("confirm")!=true||ToolCatalog.Required(a,"expected_guid")!=AssetDatabase.AssetPathToGUID(path)||ToolCatalog.Required(a,"expected_revision")!=Revision(path))
                throw new InvalidOperationException("Require confirm=true, expected_guid and expected_revision from current inspection");
        }
        internal static string Backup(string path)
        {
            var dir=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Library","ProjectBridge","AssetBackups",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);File.Copy(path,Path.Combine(dir,Path.GetFileName(path)),false);
            File.Copy(path+".meta",Path.Combine(dir,Path.GetFileName(path)+".meta"),false);
            return dir;
        }
        static string Existing(JObject a)
        {
            string path=EditorOps.AssetPath(a,"path",null);
            if(AssetDatabase.LoadMainAssetAtPath(path)==null||AssetDatabase.IsValidFolder(path))throw new ArgumentException("Existing single Assets file required");
            return path;
        }
        static bool Supported(string path)
        {
            // Deliberately exclude scripts, assemblies, Udon programs, scenes and arbitrary ScriptableObjects.
            var x=AssetDatabase.LoadMainAssetAtPath(path);var ext=Path.GetExtension(path).ToLowerInvariant();
            return (ext==".prefab"&&x is GameObject)||(ext==".mat"&&x is Material)||(ext==".anim"&&x is AnimationClip)||
                (ext==".controller"&&x is UnityEditor.Animations.AnimatorController)||(ext==".physicmaterial"&&x is PhysicMaterial)||
                (new[]{".png",".jpg",".jpeg",".tga",".exr",".hdr",".psd",".tif",".tiff",".bmp"}.Contains(ext)&&x is Texture)||
                (new[]{".wav",".ogg",".mp3",".aiff",".aif"}.Contains(ext)&&x is AudioClip)||
                (new[]{".fbx",".obj",".dae",".blend"}.Contains(ext)&&x is GameObject);
        }
        static JObject Row(string path)
        {
            var obj=AssetDatabase.LoadMainAssetAtPath(path);
            return new JObject{["path"]=path,["guid"]=AssetDatabase.AssetPathToGUID(path),["type"]=obj==null?null:obj.GetType().FullName};
        }
        internal static JObject Run(string action,JObject a)
        {
            string path=Existing(a);
            if(action=="dependencies")
            {
                bool recursive=a.Value<bool?>("recursive")==true;
                var paths=AssetDatabase.GetDependencies(path,recursive).Where(p=>p!=path).Distinct().OrderBy(p=>p,StringComparer.Ordinal).ToArray();
                int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,100,300);
                return new JObject{["asset"]=Row(path),["recursive"]=recursive,["total"]=paths.Length,["offset"]=offset,["dependencies"]=new JArray(paths.Skip(offset).Take(limit).Select(p=>new JObject{["path"]=p,["guid"]=AssetDatabase.AssetPathToGUID(p)})),["note"]="Saved AssetDatabase dependencies, not dynamic or string references."};
            }
            if(action=="reverse_dependencies")
            {
                var candidates=AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal)&&p!=path&&!AssetDatabase.IsValidFolder(p)).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
                int offset=Math.Max(0,a.Value<int?>("offset")??0),limit=ToolCatalog.Limit(a,100,200);
                string fingerprint=UdonTools.Hash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",candidates)));
                if(offset>0&&a.Value<string>("scan_token")!=fingerprint)throw new InvalidOperationException("Candidate inventory changed; restart at offset 0");
                var page=candidates.Skip(offset).Take(limit).ToArray();var refs=page.Where(p=>AssetDatabase.GetDependencies(p,a.Value<bool?>("recursive")==true).Contains(path)).ToArray();
                return new JObject{["asset"]=Row(path),["scan_token"]=fingerprint,["candidate_total"]=candidates.Length,["scanned"]=page.Length,["next_offset"]=offset+page.Length,["complete"]=offset+page.Length>=candidates.Length,["references"]=new JArray(refs.Select(Row)),["note"]="This page only. Finish all pages for a saved Assets inventory scan. Not a transactional snapshot; dynamic references, dirty content and package dependents are excluded."};
            }
            if(action=="subassets")
            {
                var rows=AssetDatabase.LoadAllAssetsAtPath(path).Where(x=>x!=null).Select(x=>{
                    bool ok=AssetDatabase.TryGetGUIDAndLocalFileIdentifier(x,out string guid,out long local);
                    return new JObject{["name"]=x.name,["type"]=x.GetType().FullName,["guid"]=ok?guid:null,["local_file_id"]=ok?new JValue(local):JValue.CreateNull(),["main_asset"]=AssetDatabase.IsMainAsset(x)};
                }).ToArray();int offset=Math.Max(0,a.Value<int?>("offset")??0);
                return new JObject{["asset"]=Identity(path),["total"]=rows.Length,["offset"]=offset,["objects"]=new JArray(rows.Skip(offset).Take(ToolCatalog.Limit(a,100,300)))};
            }
            if(!Supported(path))throw new ArgumentException("Move/copy supports individual prefabs, materials, clips, controllers, physics materials, common texture/audio/model files. Scripts, Udon programs, folders and scenes excluded");
            string dest=EditorOps.AssetPath(a,"destination",Path.GetExtension(path),true);
            var result=Identity(path);result["destination"]=dest;
            if(action=="move_preview")
            {
                string error=AssetDatabase.ValidateMoveAsset(path,dest);result["valid"]=string.IsNullOrEmpty(error);result["error"]=error;
                result["note"]="Move preserves GUID; string/path-based runtime lookups may break. Duplicate creates a new GUID and does not deep-copy dependencies. Confirm exact revision and destination.";return result;
            }
            Clean();RequireRevision(a,path);
            string guid=result.Value<string>("guid");
            string backup=Backup(path);result["backup_directory"]=backup;
            if(action=="move")
            {
                string error=AssetDatabase.ValidateMoveAsset(path,dest);if(!string.IsNullOrEmpty(error))throw new InvalidOperationException(error);
                error=AssetDatabase.MoveAsset(path,dest);if(!string.IsNullOrEmpty(error))throw new InvalidOperationException(error);
                if(AssetDatabase.AssetPathToGUID(dest)!=guid||AssetDatabase.GUIDToAssetPath(guid)!=dest)throw new InvalidOperationException("Move returned but GUID verification failed; inspect project and recovery copy. Do not retry blindly.");
                result["moved"]=true;result["guid_preserved"]=true;
            }
            else if(action=="duplicate")
            {
                if(!AssetDatabase.CopyAsset(path,dest))throw new InvalidOperationException("Unity copy failed");
                string newGuid=AssetDatabase.AssetPathToGUID(dest);if(string.IsNullOrEmpty(newGuid)||newGuid==guid)throw new InvalidOperationException("Copy outcome uncertain; inspect destination before retry");
                result["duplicated"]=true;result["new_guid"]=newGuid;
            }
            else throw new ArgumentException("Unknown asset workflow action");
            result["note"]="Asset filesystem operation is not Unity Undo. Local backup retained in Library; external backups recommended.";
            return result;
        }
    }
}
