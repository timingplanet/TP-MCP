using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    internal sealed class BridgeWindow : EditorWindow
    {
        [MenuItem("Tools/TP-MCP/Control Center")]
        private static void Open() => BridgeDashboard.Open();
        [MenuItem("Tools/TP-MCP/Classic Control Center")]
        private static void OpenClassic() { var window=GetWindow<BridgeWindow>("TP-MCP Classic");window.minSize=new Vector2(300,320); }
        [MenuItem("Tools/Project Bridge/Control Center")]
        private static void OpenLegacy() => Open();
        private void OnEnable(){titleContent=new GUIContent("TP-MCP Classic");}
        private void OnInspectorUpdate() => Repaint();
        private Vector2 scroll;
        private int tab;
        private bool approve;
        private string notice;
        private bool noticeError;
        private GUIStyle heading, subtitle, card, status;
        private void Styles()
        {
            if(heading!=null)return;
            heading=new GUIStyle(EditorStyles.boldLabel){fontSize=20,margin=new RectOffset(0,0,0,4)};
            subtitle=new GUIStyle(EditorStyles.miniLabel){wordWrap=true};
            card=new GUIStyle(EditorStyles.helpBox){padding=new RectOffset(12,12,10,10),margin=new RectOffset(0,0,5,8)};
            status=new GUIStyle(EditorStyles.boldLabel){fontSize=16};
        }
        private void OnGUI()
        {
            Styles();
            EditorGUILayout.BeginVertical(new GUIStyle{padding=new RectOffset(12,12,10,8)});
            EditorGUILayout.LabelField("TP-MCP Classic",heading);
            if(GUILayout.Button("Open new dashboard"))BridgeDashboard.Open();
            EditorGUILayout.LabelField("VRChat editor companion  /  "+BridgeServer.Version,subtitle);
            GUILayout.Space(8);
            int next=GUILayout.Toolbar(tab,new[]{"Home","Connect","Access","Activity"},GUILayout.Height(27));
            if(next!=tab){tab=next;scroll=Vector2.zero;notice=null;}
            GUILayout.Space(5);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            switch(tab){case 0:Home();break;case 1:Connections();break;case 2:Permissions();break;case 3:Activity();break;}
            if(!string.IsNullOrEmpty(notice))EditorGUILayout.HelpBox(notice,noticeError?MessageType.Error:MessageType.Info);
            EditorGUILayout.EndScrollView();
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField("TIMINGPLANET  /  MIT LICENSE",EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();
        }
        private void Begin(string title){EditorGUILayout.BeginVertical(card);EditorGUILayout.LabelField(title,EditorStyles.boldLabel);GUILayout.Space(4);}
        private void End()=>EditorGUILayout.EndVertical();
        private void Text(string value)=>EditorGUILayout.LabelField(value,EditorStyles.wordWrappedLabel);
        private void Notice(string value,bool error=false){notice=value;noticeError=error;}
        private void Copy(string value){EditorGUIUtility.systemCopyBuffer=value;Notice("Copied to clipboard.");}
        private void Home()
        {
            Begin("SERVER");
            var old=GUI.color;GUI.color=BridgeServer.Running?(EditorGUIUtility.isProSkin?new Color(.52f,.88f,.72f):new Color(.15f,.52f,.31f)):old;
            EditorGUILayout.LabelField(BridgeServer.Running?"Online":"Offline",status);GUI.color=old;
            Text(BridgeServer.Status);
            if(GUILayout.Button("Copy reload diagnostics"))Copy(BridgeServer.Recovery().ToString());
            EditorGUILayout.LabelField("Endpoint", "127.0.0.1:"+BridgeServer.Port);EditorGUILayout.LabelField("Available tools",ToolCatalog.Describe().Count.ToString());
            using(new EditorGUI.DisabledScope(BridgeServer.Running||BridgeServer.DesiredRunning)){int p=EditorGUILayout.DelayedIntField("Local port",BridgeServer.Port);if(p!=BridgeServer.Port){if(!BridgeServer.Running&&!BridgeServer.DesiredRunning&&p>=1024&&p<=65535){BridgeServer.Port=p;Notice("Port changed. Reconfigure clients.");}else Notice("Stop server and choose a port between 1024 and 65535.",true);}}
            if(GUILayout.Button(BridgeServer.DesiredRunning?"Stop server":"Start server",GUILayout.Height(30))){if(BridgeServer.DesiredRunning){BridgeServer.AutoStart=false;BridgeServer.Stop();}else{BridgeServer.AutoStart=true;BridgeServer.Start();}}
            bool auto=EditorGUILayout.ToggleLeft("Restart after Unity reload",BridgeServer.AutoStart);if(auto!=BridgeServer.AutoStart)BridgeServer.AutoStart=auto;End();
            Begin("EDITOR STATUS");Text(EditorApplication.isCompiling?"Compiling scripts":EditorApplication.isUpdating?"Importing assets":EditorApplication.isPlaying?"Play Mode":"Ready in Edit Mode");
            var compilation=BridgeLogs.Compilation();Text("Last compilation: "+compilation.Value<string>("state"));End();
            Begin("VRCHAT ENVIRONMENT");
            var project=ToolCatalog.Project("status");
            Text("Unity "+Application.unityVersion);Text("World SDK: "+(project.Value<bool>("world_sdk")?"Detected":"Not installed"));Text("Avatar SDK: "+(project.Value<bool>("avatar_sdk")?"Detected":"Not installed"));Text("UdonSharp: "+(project.Value<bool>("udonsharp")?"Detected":"Not installed"));
            Text("ClientSim API: "+(VrchatTools.FindType("VRC.SDK3.ClientSim.ClientSimMain", "VRC.SDK3.ClientSim.ClientSimMainBehaviour")!=null?"Detected":"Not detected"));
            Text("ProBuilder: "+(project["probuilder"].Value<bool>("available")?project["probuilder"].Value<string>("version")??"Detected":"Optional / not installed"));
            foreach(var p in (JArray)project["sdk_packages"])Text(p.Value<string>("name")+"  "+p.Value<string>("version"));End();
            Begin("INSTALLATION");
            var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="com.timingplanet.projectbridge");
            Text("Package source: "+(package==null?"Unknown":package.source.ToString()));
            Text("VPM manifest: "+(File.Exists(Path.Combine(Application.dataPath,"../Packages/vpm-manifest.json"))?"Present":"Not found"));
            if(GUILayout.Button("Copy setup diagnostics"))Copy(new JObject{["bridge_version"]=BridgeServer.Version,["unity"]=Application.unityVersion,["package_source"]=package==null?"unknown":package.source.ToString(),["server_running"]=BridgeServer.Running,["port"]=BridgeServer.Port,["sdk_packages"]=project["sdk_packages"].DeepClone(),["extension_tools"]=BridgeExtensions.Count}.ToString());
            End();
        }
        private void Connections()
        {
            Begin("CODEX");Text("Configure the desktop app or CLI directly. No CLI installation required. Existing config is backed up.");
            approve=EditorGUILayout.ToggleLeft("Automatically approve Bridge tools",approve);
            if(approve)EditorGUILayout.HelpBox("Codex may run all Bridge tools without asking. Unity access settings still apply. Only enable for trusted local development.",MessageType.Warning);
            if(GUILayout.Button("Configure Codex",GUILayout.Height(32))&&EditorUtility.DisplayDialog("Configure Codex?","Update the TP-MCP (legacy project-bridge) entry in your Codex configuration? This does not change other MCP servers. Close Codex first if possible."+(approve?" Automatic tool approval will be enabled.":""),"Configure","Cancel")){
                try{Notice(ClientConfig.Apply(BridgeServer.Endpoint,approve));}catch(Exception e){Notice(e.Message,true);}}
            if(GUILayout.Button("Copy TOML configuration"))Copy(ClientConfig.Entry(BridgeServer.Endpoint,approve));
            if(GUILayout.Button("Copy Codex CLI command"))Copy("codex mcp add project-bridge --url "+BridgeServer.Endpoint);End();
            Begin("OTHER CLIENTS");
            if(GUILayout.Button("Claude Code  /  Copy command"))Copy("claude mcp add --transport http project-bridge "+BridgeServer.Endpoint);
            if(GUILayout.Button("Cursor  /  Copy JSON"))Copy(new JObject{["mcpServers"]=new JObject{["project-bridge"]=new JObject{["url"]=BridgeServer.Endpoint}}}.ToString());
            if(GUILayout.Button("VS Code  /  Copy JSON"))Copy(new JObject{["servers"]=new JObject{["project-bridge"]=new JObject{["type"]="http",["url"]=BridgeServer.Endpoint}}}.ToString());End();
            Begin("LOCAL CONNECTION");Text("The endpoint contains a private access token. Never share it publicly.");if(GUILayout.Button("Copy MCP endpoint"))Copy(BridgeServer.Endpoint);
            if(GUILayout.Button("Rotate token")&&EditorUtility.DisplayDialog("Rotate access token?","All existing client configurations need updating.","Rotate","Cancel")){BridgeServer.RotateToken();Notice("Token rotated. Configure your clients again.");}End();
        }
        private void Permissions()
        {
            Begin("EDITOR ACCESS");Text("These permissions apply to every connected AI client, independently of its own approval settings.");
            bool writes=EditorGUILayout.ToggleLeft("Allow scene and asset operations",BridgeServer.AllowWrites);if(writes!=BridgeServer.AllowWrites)BridgeServer.AllowWrites=writes;
            using(new EditorGUI.DisabledScope(!BridgeServer.AllowWrites)){bool source=EditorGUILayout.ToggleLeft("Allow C# source edits",BridgeServer.AllowSourceWrites);if(source!=BridgeServer.AllowSourceWrites)BridgeServer.AllowSourceWrites=source;}
            using(new EditorGUI.DisabledScope(!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites)){bool wide=EditorGUILayout.ToggleLeft("Allow writes across Assets",BridgeServer.AllowExistingProjectScripts);if(wide!=BridgeServer.AllowExistingProjectScripts)BridgeServer.AllowExistingProjectScripts=wide;}
            Text("Source edits are restricted to Assets/ProjectBridge by default. C# can execute with your privileges after compilation. Use trusted clients and backups.");End();
            Begin("ONLINE ASSETS / POLY HAVEN");
            Text("Powered by Poly Haven — CC0 materials, HDRIs and models. Optional network access. Downloads require a reviewed plan and separate confirmation before importing.");
            bool poly=EditorGUILayout.ToggleLeft("Enable Poly Haven network access",PolyHavenOps.Enabled);
            if(poly!=PolyHavenOps.Enabled)PolyHavenOps.Enabled=poly;
            if(GUILayout.Button("Browse Poly Haven"))Application.OpenURL("https://polyhaven.com/");End();
            Begin("ADVANCED C# EXECUTION");
            EditorGUILayout.HelpBox("Full editor privileges, not sandboxed. Snippets can access files, assets, network and editor APIs. Only enable for trusted local AI. Resets on domain reload.",MessageType.Warning);
            using(new EditorGUI.DisabledScope(!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites))
            {
                bool enable=EditorGUILayout.ToggleLeft("Enable trusted C# execution (this domain)",AdvancedCode.Enabled);
                if(enable!=AdvancedCode.Enabled)
                {
                    if(!enable)AdvancedCode.Enabled=false;
                    else if(EditorUtility.DisplayDialog("Enable unrestricted editor code?","Compiled snippets run as you, may modify your project or other files, and cannot be forcibly stopped safely. Use a backup and trusted clients.","Enable for this domain","Cancel"))AdvancedCode.Enabled=true;
                }
            }
            Text(AdvancedCode.Available?"Enabled for trusted editor code.":"Disabled. Dedicated VRChat tools remain available.");End();
            Begin("INSTALLED TOOL EXTENSIONS");
            Text("Optional editor packages can expose additional MCP tools. Full editor privileges; not sandboxed. Enable only for trusted installed packages. Resets on domain reload.");
            using(new EditorGUI.DisabledScope(!BridgeServer.AllowWrites||!BridgeServer.AllowSourceWrites))
            {
                bool enable=EditorGUILayout.ToggleLeft("Expose installed extensions (this domain)",BridgeExtensions.Enabled);
                if(enable!=BridgeExtensions.Enabled)
                {
                    if(!enable)BridgeExtensions.Enabled=false;
                    else if(EditorUtility.DisplayDialog("Expose installed MCP extensions?","Installed editor code can modify files or the project. Reconnect your MCP client after changing the tool catalog.","Enable","Cancel"))BridgeExtensions.Enabled=true;
                }
            }
            Text("Available extension tools: "+BridgeExtensions.Count+". Reconnect client after changes.");
            foreach(string name in BridgeExtensions.Names)Text(name);
            foreach(string issue in BridgeExtensions.Issues)Text(issue);
            End();
        }
        private void Activity()
        {
            Begin("RECENT MCP CALLS");Text("Last 60 calls, retained across script reloads in this Unity session. Arguments and access tokens are not recorded.");
            if(GUILayout.Button("Clear activity"))BridgeActivity.Clear();
            foreach(var item in BridgeActivity.Read()){string when=item.Value<string>("utc");if(DateTime.TryParse(when,out var dt))when=dt.ToLocalTime().ToString("HH:mm:ss");Text(when+"  "+(item.Value<bool>("ok")?"OK":"ERROR")+"  "+item.Value<string>("tool")+" / "+item.Value<string>("action")+"  ("+item.Value<long>("ms")+" ms)");}End();
            Begin("EDITOR CODE JOBS");foreach(var job in (AdvancedCode.Run("list",new JObject())["jobs"] as JArray??new JArray()).Take(12))Text(job.Value<string>("job_id")+"  /  "+job.Value<string>("state"));End();
            Begin("SERVER LIFECYCLE");foreach(var item in (BridgeServer.Recovery()["events"] as JArray??new JArray()).Reverse().Take(12))Text(item.Value<string>("utc")+"  "+item.Value<string>("state")+"  "+item.Value<string>("detail"));End();
            Begin("COMPILATION");var compile=BridgeLogs.Compilation();Text(compile.Value<string>("state")??"Unknown");foreach(var d in (compile["diagnostics"] as JArray??new JArray()).Take(15))Text(d.Value<string>("type")+": "+d.Value<string>("message"));End();
        }
    }
}
