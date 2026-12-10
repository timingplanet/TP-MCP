using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    internal static class UdonTools
    {
        internal static string Hash(byte[] data) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant(); }
        internal static string Resolve(string path, bool write)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.Contains("\\") || path.Split('/').Any(s => !DeveloperWorkflowPolicy.SafeAssetSegment(s))) throw new ArgumentException("Use a safe Assets-relative .cs path");
            if (write && !path.StartsWith("Assets/ProjectBridge/", StringComparison.Ordinal) && !BridgeServer.AllowExistingProjectScripts) throw new ArgumentException("Writes limited to Assets/ProjectBridge/ unless wider project script access is enabled in Control Center");
            var root = Path.GetFullPath(Application.dataPath); var full = Path.GetFullPath(Path.Combine(root, path.Substring(7)));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new ArgumentException("Path outside Assets");
            // Refuse links/junctions rather than follow them outside the project.
            for (string current = full; current != null; current = Path.GetDirectoryName(current)) { if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new ArgumentException("Linked paths are not supported"); if (current == root) break; }
            return full;
        }
        private static void EnsureFolder(string path)
        {
            if(path=="Assets" || AssetDatabase.IsValidFolder(path))return;
            string parent=Path.GetDirectoryName(path).Replace('\\','/'); EnsureFolder(parent);
            if(Directory.Exists(Path.Combine(Path.GetDirectoryName(Application.dataPath),path))) { AssetDatabase.Refresh(); if(!AssetDatabase.IsValidFolder(path)) throw new InvalidOperationException("Existing folder is not imported: "+path); return; }
            string guid=AssetDatabase.CreateFolder(parent,Path.GetFileName(path)); if(string.IsNullOrEmpty(guid)||AssetDatabase.GUIDToAssetPath(guid)!=path)throw new InvalidOperationException("Could not create exact script folder: "+path);
        }
        internal static JObject Run(string action, JObject a)
        {
            if (action == "inspect")
            {
                var paths = AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => { var script = AssetDatabase.LoadAssetAtPath<MonoScript>(p); var type = script == null ? null : script.GetClass(); while (type != null) { if (type.FullName == "UdonSharp.UdonSharpBehaviour") return true; type = type.BaseType; } return false; }).Take(300);
                return new JObject { ["sdk_detected"] = VrchatTools.FindType("UdonSharp.UdonSharpBehaviour") != null, ["compiled_scripts"] = new JArray(paths), ["scene_behaviours"] = new JArray(ToolCatalog.Objects().SelectMany(go => go.GetComponents<Component>()).Where(c => c != null && c.GetType().Name == "UdonBehaviour").Take(300).Select(c => new JObject { ["id"] = c.GetInstanceID(), ["object_id"] = c.gameObject.GetInstanceID(), ["name"] = c.gameObject.name })) };
            }
            if(action=="jobs") return ScriptImports.List();
            if(action=="cancel_job") return ScriptImports.Cancel(a);
            if(action=="templates") return UdonTemplates.Describe();
            string path = ToolCatalog.Required(a, "path");
            if (action == "status") return ScriptImports.Status(path);
            if(action=="cleanup_preview"||action=="cleanup")return UdonIntegration.Cleanup(a,action=="cleanup_preview");
            bool write = action != "read"; string full = Resolve(path, write);
            if (action == "reimport") { ToolCatalog.Write(); if (!BridgeServer.AllowSourceWrites) throw new InvalidOperationException("Enable source edits in Control Center"); if (!File.Exists(full)) throw new ArgumentException("Script not found on disk"); return ScriptImports.Enqueue(path, true); }
            if (action == "read") { if (!File.Exists(full)) throw new ArgumentException("Script not found"); if (new FileInfo(full).Length > 524288) throw new ArgumentException("Script too large"); var bytes = File.ReadAllBytes(full); using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true)) return new JObject { ["path"] = path, ["source"] = reader.ReadToEnd(), ["sha256"] = Hash(bytes) }; }
            ToolCatalog.Write(); if (!BridgeServer.AllowSourceWrites) throw new InvalidOperationException("Enable source edits explicitly in Project Bridge Control Center."); if (VrchatTools.FindType("UdonSharp.UdonSharpBehaviour") == null) throw new InvalidOperationException("UdonSharp is not installed");
            if(action!="create"&&action!="update")throw new ArgumentException("Unsupported source action: "+action);
            ScriptImports.CheckSourceWrite(path);
            string source = a.Value<string>("source");
            if (source == null && action == "create") { string name = a.Value<string>("class_name") ?? Path.GetFileNameWithoutExtension(path); if (!Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$") || name != Path.GetFileNameWithoutExtension(path)) throw new ArgumentException("Class name must match filename"); source = UdonTemplates.Source(a.Value<string>("template") ?? "interact",name); }
            if (string.IsNullOrWhiteSpace(source) || Encoding.UTF8.GetByteCount(source) > 524288) throw new ArgumentException("Missing or oversized source");
            byte[] data = new UTF8Encoding(false).GetBytes(source); string backup = null;
            if (action == "create") { EnsureFolder(Path.GetDirectoryName(path).Replace('\\','/')); using (var output = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None)) output.Write(data, 0, data.Length); }
            else
            {
                if (!File.Exists(full)) throw new ArgumentException("Script does not exist"); if (new FileInfo(full).Length > 524288) throw new ArgumentException("Script too large"); var old = File.ReadAllBytes(full); if (!string.Equals(Hash(old), ToolCatalog.Required(a, "expected_sha256"), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Script changed; read again before updating");
                var backupRoot = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library", "ProjectBridgeBackups"); Directory.CreateDirectory(backupRoot); backup = Path.Combine(backupRoot, Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N") + ".bak"); File.WriteAllBytes(backup, old);
                string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp"; try { File.WriteAllBytes(temp, data); if (Hash(File.ReadAllBytes(full)) != Hash(old)) throw new InvalidOperationException("Script changed during update"); File.Replace(temp, full, null); } finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            JObject result;
            try { result=ScriptImports.Enqueue(path,newSource:action=="create"); }
            catch(Exception e) {
                return new JObject { ["path"]=path, ["status"]="source_written_import_unconfirmed", ["sha256"]=Hash(data),
                    ["source_written"]=true, ["backup"]=backup==null?JValue.CreateNull():new JValue(backup),
                    ["error"]=e.GetBaseException().Message, ["note"]="Source changed on disk. Inspect status before explicitly reimporting; do not repeat the write." };
            }
            result["backup"] = backup == null ? JValue.CreateNull() : new JValue(backup); result["source_written"] = true; return result;
        }
    }
}
