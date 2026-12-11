using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TimingPlanet.ProjectBridge
{
    // UI-only facade: all mutations still go through the existing settings and asset job APIs.
    internal sealed class BridgeDashboard : EditorWindow
    {
        private static readonly string[] Pages = { "Overview", "Connections", "Tools", "Asset library", "Lighting", "Integrations", "Permissions", "Activity", "Updates", "Settings" };
        private static readonly string[] Categories = { "All", "Editor", "Worlds", "Avatars", "Assets", "Geometry", "Runtime", "Integrations", "Extensions" };
        [SerializeField] private string page = "Overview";
        [SerializeField] private string toolQuery = "", toolCategory = "All", selectedTool = "project";
        [SerializeField] private string assetQuery = "", assetType = "textures", resolution = "1k";
        [SerializeField] private string sketchQuery = "", assetProvider = "Poly Haven";
        private string sketchJob;
        private readonly Dictionary<string,bool> expandedDetails = new Dictionary<string,bool>();
        private EventCallback<GeometryChangedEvent> resizeCallback;
        private bool approve;
        private string selectedJob, notice, fingerprint;
        private bool noticeError, dark;
        private const float CompactWidth = 400f;
        private VisualElement nav, body, live, compactBar, noticeBar;
        private PopupField<string> compactPage;
        private ScrollView scroll;
        private Label headerState, noticeLabel;
        private IVisualElementScheduledItem ticker;
        private Color bg, panel, border, ink, muted, accent, good, warn, bad;

        [MenuItem("Tools/TP-MCP/Control Center")]
        internal static void Open()
        {
            var w = GetWindow<BridgeDashboard>("TP-MCP"); w.minSize = new Vector2(320, 340);
        }
        [MenuItem("Tools/Project Bridge/Control Center")]
        private static void OpenLegacy() => Open();
        private void OnDisable() { ticker?.Pause(); ticker = null; if(resizeCallback!=null)rootVisualElement.UnregisterCallback(resizeCallback);resizeCallback=null; }
        public void CreateGUI()
        {
            ticker?.Pause();
            if (!Pages.Contains(page)) page = Pages[0];
            if (assetProvider != "Poly Haven" && assetProvider != "Sketchfab") assetProvider = "Poly Haven";
            dark = EditorGUIUtility.isProSkin;
            bg = dark ? Hex(0x20242A) : Hex(0xE8EDF1); panel = dark ? Hex(0x2B3139) : Color.white;
            border = dark ? Hex(0x424B55) : Hex(0xCAD3DB); ink = dark ? Hex(0xE6EDF3) : Hex(0x25313C);
            muted = dark ? Hex(0xA6B3C0) : Hex(0x536677); accent = dark ? Hex(0x79D6C9) : Hex(0x176D66);
            good = dark ? Hex(0x91D6A9) : Hex(0x207442); warn = dark ? Hex(0xEDC282) : Hex(0x875413); bad = dark ? Hex(0xFFAAAA) : Hex(0xA52222);
            var root = rootVisualElement; if(resizeCallback!=null)root.UnregisterCallback(resizeCallback); root.Clear(); root.style.flexGrow = 1; root.style.backgroundColor = bg; root.style.color = ink;
            var head = Row(); Pad(head, 10); head.style.backgroundColor = panel; head.style.flexShrink = 0;
            head.style.borderBottomWidth=1; head.style.borderBottomColor=border;
            var brand = new VisualElement(); brand.style.flexGrow = 1; brand.style.minWidth = 0;
            brand.Add(LabelOf("TP-MCP", 17, accent, true)); head.Add(brand);
            var version=LabelOf(BridgeServer.Version,11,muted);version.style.marginRight=10;head.Add(version);
            headerState = LabelOf("", 11, good, true); headerState.style.alignSelf = Align.Center; head.Add(headerState); root.Add(head);
            compactBar = new VisualElement(); Pad(compactBar, 8); compactBar.style.backgroundColor = panel; compactBar.style.flexShrink = 0;
            compactPage = new PopupField<string>(Pages.ToList(), Array.IndexOf(Pages, page));
            compactPage.tooltip = "Choose a TP-MCP page"; compactPage.RegisterValueChangedCallback(evt => ShowPage(evt.newValue));
            StyleInput(compactPage); compactBar.Add(compactPage); root.Add(compactBar);
            var workspace = Row(); workspace.style.alignItems=Align.Stretch; workspace.style.flexGrow = 1; workspace.style.minHeight = 0; root.Add(workspace);
            var navScroll = new ScrollView(ScrollViewMode.Vertical); navScroll.style.flexShrink=0; navScroll.style.width=124; navScroll.style.backgroundColor=panel; navScroll.style.borderRightWidth=1;navScroll.style.borderRightColor=border; workspace.Add(navScroll);
            nav = new VisualElement(); nav.style.justifyContent=Justify.FlexStart; nav.style.flexGrow=1; Pad(nav, 7); navScroll.Add(nav);
            scroll = new ScrollView(ScrollViewMode.Vertical); scroll.style.flexGrow = 1; scroll.style.minWidth = 0; workspace.Add(scroll);
            body = new VisualElement(); body.style.minWidth = 0; Pad(body, 10); scroll.Add(body);
            noticeBar = Row(); Pad(noticeBar, 8); noticeBar.style.backgroundColor = panel; noticeBar.style.flexShrink = 0;
            noticeLabel = LabelOf("", 12, ink); noticeLabel.style.flexGrow = 1; noticeLabel.style.minWidth = 0; noticeBar.Add(noticeLabel);
            var dismiss = ButtonOf("Dismiss", () => { notice = null; UpdateNotice(); }); dismiss.style.marginLeft = 8; noticeBar.Add(dismiss); root.Add(noticeBar);
            var footer = Row(); Pad(footer, 5); footer.style.backgroundColor = panel; footer.style.flexShrink = 0;footer.style.borderTopWidth=1;footer.style.borderTopColor=border;
            var byline = LabelOf("TIMINGPLANET  /  MIT", 10, muted); byline.style.flexGrow = 1; footer.Add(byline);
            root.Add(footer);
            Action<float> responsive = width => {
                bool compact = width < CompactWidth;
                var mode = compact ? DisplayStyle.Flex : DisplayStyle.None;
                var sidebar = compact ? DisplayStyle.None : DisplayStyle.Flex;
                // Change layout without rebuilding a page or losing input focus.
                if (compactBar.style.display.value != mode) compactBar.style.display = mode;
                if (navScroll.style.display.value != sidebar) navScroll.style.display = sidebar;
                float navWidth=width<700?124:150;
                if(navScroll.style.width.value.value!=navWidth)navScroll.style.width=navWidth;
                Pad(body, 10);
            };
            resizeCallback=evt=>responsive(evt.newRect.width);root.RegisterCallback<GeometryChangedEvent>(resizeCallback);
            responsive(position.width);
            ShowPage(page); ticker = root.schedule.Execute(Tick).Every(1000); Tick();
        }
        private static Color Hex(int value) => new Color(((value >> 16) & 255) / 255f, ((value >> 8) & 255) / 255f, (value & 255) / 255f);
        private static void Pad(VisualElement v, int n) { v.style.paddingLeft=n; v.style.paddingRight=n; v.style.paddingTop=n; v.style.paddingBottom=n; }
        private static VisualElement Row() { var v=new VisualElement(); v.style.flexDirection=FlexDirection.Row; v.style.alignItems=Align.Center; return v; }
        private Label LabelOf(string text, int size, Color color, bool bold=false)
        {
            var l=new Label(text ?? "") { enableRichText=false }; l.style.fontSize=size; l.style.color=color; l.style.whiteSpace=WhiteSpace.Normal; l.style.flexShrink=1; l.style.minWidth=0;
            if(bold)l.style.unityFontStyleAndWeight=FontStyle.Bold; return l;
        }
        private void Text(VisualElement parent, string text, bool subtle=false) { if(string.IsNullOrWhiteSpace(text))return; var l=LabelOf(text,12,subtle?muted:ink); l.style.marginBottom=4; parent.Add(l); }
        private void AddField<T>(VisualElement parent, BaseField<T> field)
        {
            field.style.flexDirection=FlexDirection.Column; field.style.alignItems=Align.Stretch;
            field.style.marginLeft=0; field.style.marginRight=0; field.style.marginBottom=7;
            field.labelElement.style.minWidth=0; field.labelElement.style.width=StyleKeyword.Auto;
            field.labelElement.style.whiteSpace=WhiteSpace.Normal; field.labelElement.style.marginBottom=3;
            field.labelElement.style.color=muted;
            StyleInput(field); parent.Add(field);
        }
        // Keep Unity's native field behavior (keyboard, caret, menus, validation and disabled state).
        // Style only the input container, not the internal editable text/selection surfaces.
        private void StyleInput<T>(BaseField<T> field)
        {
            var input=field.Q<VisualElement>(className:"unity-base-field__input");
            if(input==null)return;
            input.style.backgroundColor=dark?Hex(0x202830):Hex(0xF0F4F7);
            input.style.color=ink; input.style.minWidth=0; input.style.minHeight=24;
            input.style.borderTopLeftRadius=4; input.style.borderTopRightRadius=4;
            input.style.borderBottomLeftRadius=4; input.style.borderBottomRightRadius=4;
            Outline(input,border,1);
            field.RegisterCallback<FocusInEvent>(_=>Outline(input,accent,1));
            field.RegisterCallback<FocusOutEvent>(_=>Outline(input,border,1));
            var label=input.Q<TextElement>(className:"unity-base-popup-field__text");
            if(label!=null)label.style.color=ink;
        }
        private void StyleToggle(Toggle toggle)
        {
            toggle.style.marginBottom=5; toggle.style.minHeight=22;
            toggle.labelElement.style.whiteSpace=WhiteSpace.Normal;
            toggle.labelElement.style.minWidth=0; toggle.labelElement.style.flexShrink=1;
            toggle.labelElement.style.color=ink;
        }
        private Foldout Details(VisualElement parent,string name)
        { var key=page+"/"+name; var fold=new Foldout{text=name,value=expandedDetails.TryGetValue(key,out bool open)&&open}; fold.RegisterValueChangedCallback(evt=>expandedDetails[key]=evt.newValue); fold.style.marginTop=5; parent.Add(fold); return fold; }
        private VisualElement Card(VisualElement parent, string title)
        {
            var v=new VisualElement(); v.style.backgroundColor=panel; Pad(v,8); v.style.marginBottom=7;
            Outline(v,border,1);
            v.style.borderTopLeftRadius=6; v.style.borderTopRightRadius=6; v.style.borderBottomLeftRadius=6; v.style.borderBottomRightRadius=6;
            v.style.minWidth=0; parent.Add(v);
            var label=LabelOf(title,13,ink,true);label.style.marginBottom=4;v.Add(label);return v;
        }
        private static void Outline(VisualElement v,Color color,float width)
        {
            v.style.borderTopWidth=width;v.style.borderBottomWidth=width;v.style.borderLeftWidth=width;v.style.borderRightWidth=width;
            v.style.borderTopColor=color;v.style.borderBottomColor=color;v.style.borderLeftColor=color;v.style.borderRightColor=color;
        }
        private Button ButtonOf(string name, Action action, bool primary=false)
        {
            var b=new Button(()=>Run(action)) { text=name }; b.style.minHeight=25; b.style.flexShrink=1; b.style.marginTop=2; b.style.marginBottom=2; b.style.marginLeft=0; b.style.marginRight=0; b.style.whiteSpace=WhiteSpace.Normal;
            var fill=primary?(dark?Hex(0x176A60):Hex(0xC9EAE2)):(dark?Hex(0x303B46):Hex(0xF0F4F7));
            b.style.backgroundColor=fill;b.style.color=primary&&dark?Color.white:ink;
            b.style.borderTopWidth=1;b.style.borderBottomWidth=1;b.style.borderLeftWidth=1;b.style.borderRightWidth=1;
            b.style.borderTopColor=border;b.style.borderBottomColor=border;b.style.borderLeftColor=border;b.style.borderRightColor=border;
            b.style.borderTopLeftRadius=5;b.style.borderTopRightRadius=5;b.style.borderBottomLeftRadius=5;b.style.borderBottomRightRadius=5;
            b.RegisterCallback<MouseEnterEvent>(_=>{if(b.enabledInHierarchy)b.style.backgroundColor=Color.Lerp(fill,accent,.18f);});b.RegisterCallback<MouseLeaveEvent>(_=>b.style.backgroundColor=fill);
            return b;
        }
        private void Run(Action action) { try { action(); } catch(Exception ex) { Notify(ex.GetBaseException().Message,true); } }
        private void Notify(string message,bool error=false) { notice=message; noticeError=error; UpdateNotice(); }
        private void UpdateNotice() { if(noticeLabel==null)return; noticeLabel.text=notice??"";noticeLabel.style.color=noticeError?bad:good;if(noticeBar!=null)noticeBar.style.display=string.IsNullOrEmpty(notice)?DisplayStyle.None:DisplayStyle.Flex; }
        private void Copy(string value) { EditorGUIUtility.systemCopyBuffer=value; Notify("Copied to clipboard."); }
        private void ToggleOf(VisualElement parent,string text,bool value,Action<bool> setter,bool enabled=true)
        { var t=new Toggle(text);StyleToggle(t);t.SetValueWithoutNotify(value);t.SetEnabled(enabled); t.RegisterValueChangedCallback(evt=>{Run(()=>setter(evt.newValue));RefreshPage();});parent.Add(t); }
        private void ShowPage(string value)
        {
            if(!Pages.Contains(value))return;
            if(page!=value)approve=false;
            page=value;notice=null;nav.Clear();compactPage?.SetValueWithoutNotify(page);
            foreach(string name in Pages){
                string group=name=="Overview"?"WORKSPACE":name=="Asset library"?"CREATE":name=="Permissions"?"MANAGE":null;
                if(group!=null){
                    if(name!="Overview"){var line=new VisualElement();line.style.height=1;line.style.backgroundColor=border;line.style.marginTop=6;line.style.marginBottom=6;nav.Add(line);}
                    var section=LabelOf(group,10,muted,true);section.style.marginTop=4;section.style.marginBottom=3;nav.Add(section);}
                string target=name;bool active=target==page;var fill=active?(dark?Hex(0x35484D):Hex(0xD5E8E5)):Color.clear;
                var b=new Button(()=>Run(()=>ShowPage(target))){text=name};b.style.color=ink;b.style.fontSize=12;b.style.unityTextAlign=TextAnchor.MiddleLeft;
                b.style.paddingLeft=6;b.style.minHeight=25;b.style.marginTop=1;b.style.marginBottom=1;b.style.marginLeft=0;b.style.marginRight=0;b.style.whiteSpace=WhiteSpace.Normal;
                Outline(b,Color.clear,0);b.style.borderLeftWidth=active?2:0;b.style.borderLeftColor=accent;
                b.style.backgroundColor=fill;if(active)b.style.unityFontStyleAndWeight=FontStyle.Bold;
                b.RegisterCallback<MouseEnterEvent>(_=>b.style.backgroundColor=dark?Hex(0x36434B):Hex(0xDCE8EA));b.RegisterCallback<MouseLeaveEvent>(_=>b.style.backgroundColor=fill);
                nav.Add(b);}
            scroll.scrollOffset=Vector2.zero; RefreshPage();
        }
        private void RefreshPage()
        {
            if(body==null)return;body.Clear();fingerprint=null;live=null;
            var heading=LabelOf(page,17,ink,true);heading.style.marginBottom=5;body.Add(heading); UpdateNotice();
            try { switch(page) {case "Overview": Overview();break;case "Connections": Connections();break;case "Tools": Tools();break;case "Asset library": Assets();break;case "Lighting": Lighting();break;case "Integrations": Integrations();break;case "Permissions": Permissions();break;case "Activity": Activity();break;case "Updates": Updates();break;case "Settings": Settings();break;} }
            catch(Exception ex){Notify(ex.GetBaseException().Message,true);} Tick();
        }
        private void Tick()
        {
            if(headerState==null)return;headerState.text=BridgeServer.Running?"● Online":BridgeServer.DesiredRunning?"● Recovering":"○ Offline";headerState.style.color=BridgeServer.Running?good:BridgeServer.DesiredRunning?warn:muted;
            if(ReleaseUpdates.Auto) ReleaseUpdates.Check(false);
            if(live==null)return;
            try {
                if(page=="Overview") { var snap=new JObject{["status"]=BridgeServer.Status,["running"]=BridgeServer.Running,["desired"]=BridgeServer.DesiredRunning,["port"]=BridgeServer.Port,["auto"]=BridgeServer.AutoStart,["compiling"]=EditorApplication.isCompiling,["updating"]=EditorApplication.isUpdating,["playing"]=EditorApplication.isPlaying,["compilation"]=BridgeLogs.Compilation()["state"]?.DeepClone(),["tools"]=ToolCatalog.CatalogSummary().Value<int>("built_in_count")+ToolCatalog.CatalogSummary().Value<int>("extension_count"),["sdk_packages"]=new JArray(UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Where(p=>p.name.StartsWith("com.vrchat.",StringComparison.Ordinal)||p.name.IndexOf("udonsharp",StringComparison.OrdinalIgnoreCase)>=0).Select(p=>new JObject{["name"]=p.name,["version"]=p.version}))}; if(Changed(snap)) RenderOverview(snap); }
                else if(page=="Activity") { var data=new JObject{["calls"]=BridgeActivity.Read(),["receipts"]=BridgeServer.OperationStatus(null)["receipts"],["recovery"]=BridgeServer.Recovery(),["compile"]=BridgeLogs.Compilation(),["code"]=AdvancedCode.Run("list",new JObject())["jobs"]?.DeepClone(),["imports"]=ScriptImports.LocalRecords()}; if(Changed(data))RenderActivity(data); }
                else if(page=="Asset library"&&assetProvider=="Poly Haven") { var data=PolyHavenOps.Run("jobs",new JObject{["response_detail"]="full"}); data["network_enabled"]=PolyHavenOps.Enabled;data["can_import"]=CanImportAssets();if(Changed(data)) RenderJobs((JArray)data["jobs"]); }
                else if(page=="Asset library"&&assetProvider=="Sketchfab") { var data=SketchfabOps.Run("jobs",new JObject()); data["network_enabled"]=SketchfabOps.Enabled;if(Changed(data))RenderSketchfab((JArray)data["jobs"]); }
                else if(page=="Updates") { var data=ReleaseUpdates.Snapshot(); if(Changed(data)) RenderUpdates(data); }
            } catch(Exception ex){ Notify(ex.GetBaseException().Message,true); }
        }
        private bool Changed(JToken data) { string next=data.ToString(Newtonsoft.Json.Formatting.None);if(next==fingerprint)return false;fingerprint=next;return true; }
        private void Overview(){Text(body,"Connect your AI assistant to this Unity project.",true);
            var setup=Card(body,"Get started");
            setup.Add(ButtonOf("Configure a client",()=>ShowPage("Connections"),true));setup.Add(ButtonOf("Review permissions",()=>ShowPage("Permissions")));
            live=new VisualElement();body.Add(live);}
        private void RenderOverview(JObject p)
        {
            live.Clear();var summary=Row();summary.style.alignItems=Align.Stretch;live.Add(summary);
            var statusCard=Card(summary,"Server");statusCard.style.flexGrow=1;statusCard.style.flexBasis=0;statusCard.style.marginRight=6;
            statusCard.Add(LabelOf(p.Value<bool>("running")?"Online":p.Value<bool>("desired")?"Recovering":"Offline",16,p.Value<bool>("running")?good:p.Value<bool>("desired")?warn:muted,true));Text(statusCard,"127.0.0.1:"+p.Value<int>("port"),true);
            var toolsCard=Card(summary,"Available tools");toolsCard.style.flexGrow=1;toolsCard.style.flexBasis=0;toolsCard.Add(LabelOf(p.Value<int>("tools").ToString(),16,ink,true));Text(toolsCard,"MCP tool groups",true);
            statusCard.Add(ButtonOf(BridgeServer.DesiredRunning?"Stop server":"Start server",()=>{if(BridgeServer.DesiredRunning){BridgeServer.AutoStart=false;BridgeServer.Stop();}else{BridgeServer.AutoStart=true;BridgeServer.Start();}Tick();}));
            toolsCard.Add(ButtonOf("Browse tools",()=>ShowPage("Tools")));
            var c=Card(live,"Editor status");Text(c,EditorApplication.isCompiling?"Compiling scripts":EditorApplication.isUpdating?"Importing assets":EditorApplication.isPlaying?"Play Mode":"Ready in Edit Mode");Text(c,"Project: "+BridgeServer.ProjectFolder);Text(c,"Unity "+Application.unityVersion+"   •   Last compilation: "+p.Value<string>("compilation"),true);
            var details=Details(c,"Project environment");Text(details,p.Value<string>("status"),true);
            foreach(var sdk in (JArray)p["sdk_packages"])Text(details,sdk.Value<string>("name")+"  "+sdk.Value<string>("version")); if(!((JArray)p["sdk_packages"]).Any())Text(details,"No VRChat SDK packages detected.",true);
            details.Add(ButtonOf("View integrations",()=>ShowPage("Integrations")));details.Add(ButtonOf("View activity and diagnostics",()=>ShowPage("Activity")));
        }
        private void Connections()
        {
            Text(body,"Configure your assistant, then reconnect it to Unity. Server status does not indicate an active client session.",true);
            JsonClientCard("Claude Desktop","Local stdio adapter included for Windows. No Node, npm, external bridge server or Claude Code required.");
            var c=Card(body,"Codex");Text(c,"Configure directly with a backup. No CLI installation required.");
            Text(c,"This project: "+BridgeServer.ProjectFolder+" • Port "+BridgeServer.Port);
            var advanced=Details(c,"Configuration details");Text(advanced,ClientConfig.PathName,true);Text(advanced,"One default project-bridge entry is replaced on configuration. For simultaneous projects use distinct ports and unique client entries manually.",true);
            var t=new Toggle("Automatically approve TP-MCP tools"); StyleToggle(t); t.SetValueWithoutNotify(approve);advanced.Add(t);
            Text(advanced,"Only enable for a trusted client. Unity permissions still apply; this removes a client-side approval opportunity.",true);
            var configure=ButtonOf(approve?"Configure Codex (auto-approve ON)":"Configure Codex",()=>{if(EditorUtility.DisplayDialog("Configure Codex?","Update only the legacy project-bridge MCP entry? Close Codex first if possible."+(approve?" Automatic approval will be enabled.":""),"Configure","Cancel"))Notify(ClientConfig.Apply(BridgeServer.Endpoint,approve));},true);
            t.RegisterValueChangedCallback(evt=>{approve=evt.newValue;configure.text=approve?"Configure Codex (auto-approve ON)":"Configure Codex";});c.Add(configure);
            advanced.Add(ButtonOf("Copy TOML configuration",()=>Copy(ClientConfig.Entry(BridgeServer.Endpoint,approve))));advanced.Add(ButtonOf("Copy Codex CLI command",()=>Copy("codex mcp add project-bridge --url "+BridgeServer.Endpoint)));
            JsonClientCard("Claude Code","User-scope HTTP configuration. Use the file chooser for a custom config location.");
            JsonClientCard("Cursor","Global HTTP configuration for local Cursor sessions.");
            JsonClientCard("VS Code","HTTP configuration for the default local VS Code profile; choose the actual mcp.json for another profile.");
            JsonClientCard("Copilot","Local Copilot user configuration for clients using the portable MCP configuration.");
            c=Card(body,"Private local endpoint");Text(c,"The access token is intentionally hidden. Configuration is not proof of an active client connection.",true);c.Add(ButtonOf("Copy MCP endpoint",()=>Copy(BridgeServer.Endpoint)));c.Add(ButtonOf("Rotate token",()=>{if(EditorUtility.DisplayDialog("Rotate access token?","All existing clients must be configured again.","Rotate","Cancel")){BridgeServer.RotateToken();Notify("Token rotated. Reconfigure your clients.");}}));
        }

        private static string ClientPath(string client)
        {
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string roaming=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if(Application.platform==RuntimePlatform.OSXEditor)roaming=Path.Combine(home,"Library","Application Support");
            if(client=="Claude Desktop" && Application.platform==RuntimePlatform.WindowsEditor)
                return JsonClientConfig.ClaudeDesktopWindowsPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),roaming);
            if(client=="Claude Code"&&!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")))
                return Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),".claude.json");
            if(client=="Copilot"&&!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPILOT_HOME")))
                return Path.Combine(Environment.GetEnvironmentVariable("COPILOT_HOME"),"mcp-config.json");
            return JsonClientConfig.DefaultPath(client,home,roaming);
        }
        private static JObject ClientEntry(string client)
        {
            if(client!="Claude Desktop")return JsonClientConfig.Server(client,BridgeServer.Endpoint);
            if(Application.platform!=RuntimePlatform.WindowsEditor)throw new InvalidOperationException("Bundled Claude Desktop stdio adapter currently supports Windows only");
            string powershell=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
            var package=UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BridgeDashboard).Assembly);
            if(package==null)throw new InvalidOperationException("Cannot locate TP-MCP package. Install through Unity Package Manager or VCC.");
            string adapter=Path.Combine(package.resolvedPath,"Editor","TPMCP-Stdio.ps1");
            if(!File.Exists(powershell)||!File.Exists(adapter))throw new InvalidOperationException("Windows PowerShell or bundled adapter missing");
            return JsonClientConfig.Server(client,BridgeServer.Endpoint,powershell,adapter);
        }
        private void ConfigureJsonClient(string client,bool choose)
        {
            try
            {
                var entry=ClientEntry(client);
                string path=ClientPath(client);
                if(choose)
                {
                    path=EditorUtility.OpenFilePanel("Choose "+client+" configuration",Path.GetDirectoryName(path),"json");
                    if(string.IsNullOrEmpty(path))return;
                }
                if(!EditorUtility.DisplayDialog("Configure "+client+"?","Fully close the client first. Update only project-bridge in:\n"+path+
                    "\nExisting configuration will be backed up. Keep the private URL and backups secret."+ (client=="Claude Desktop"?"\nClaude Desktop will start the bundled local PowerShell adapter with a process-only execution policy; no downloads, admin rights or global policy changes.":""),
                    "Configure","Cancel"))return;
                Notify(JsonClientConfig.Apply(path,client,entry));
            }
            catch(Exception ex){Notify(ex.GetBaseException().Message,true);}
        }
        private void JsonClientCard(string client,string description)
        {
            var c=Card(body,client);Text(c,description,true);
            bool available=client!="Claude Desktop"||Application.platform==RuntimePlatform.WindowsEditor;
            if(!available){Text(c,"Bundled local adapter currently supports Windows. Use a compatible local stdio adapter manually on other platforms.",true);return;}
            c.Add(ButtonOf("Configure "+client,()=>ConfigureJsonClient(client,false),true));
            var details=Details(c,"Configuration details");
            Text(details,ClientPath(client),true);
            details.Add(ButtonOf("Choose existing configuration file",()=>ConfigureJsonClient(client,true)));
            details.Add(ButtonOf("Copy JSON",()=>{try{Copy(JsonClientConfig.Entry(client,ClientEntry(client)));}catch(Exception ex){Notify(ex.GetBaseException().Message,true);}}));
            if(client=="Claude Code")details.Add(ButtonOf("Copy CLI command",()=>Copy("claude mcp add --scope user --transport http project-bridge "+BridgeServer.Endpoint)));
        }

        private static string Category(string name)
        {
            if(new[]{"project","scene","gameobject","component","console","diagnostics","batch","editor_code"}.Contains(name))return "Editor";
            if(new[]{"vrchat_world","vrchat_component","udonsharp","udon_behaviour","world_network","world_ui","lighting","audio","environment","vrchat_preflight"}.Contains(name))return "Worlds";
            if(new[]{"vrchat_avatar","expressions","animation"}.Contains(name))return "Avatars";
            if(new[]{"assets","material","prefab","asset_importer","polyhaven","sketchfab","model_materials"}.Contains(name))return "Assets";
            if(new[]{"probuilder","mesh","terrain"}.Contains(name))return "Geometry";
            if(new[]{"runtime_test","performance","capture"}.Contains(name))return "Runtime";if(name=="integrations")return "Integrations";return "Extensions";
        }
        private void Tools()
        {
            Text(body,"Search the actual MCP schema, including actions and argument descriptions. Read-only documentation.",true);
            var query=new TextField("Search tools");query.SetValueWithoutNotify(toolQuery);AddField(body,query);
            var filter=new PopupField<string>("Category",Categories.ToList(),Math.Max(0,Array.IndexOf(Categories,toolCategory)));AddField(body,filter);
            var results=new VisualElement();body.Add(results);var detail=new VisualElement();body.Add(detail);
            Action render=()=>{
                results.Clear();detail.Clear();var tools=ToolCatalog.Describe().OfType<JObject>().ToArray();var shown=tools.Where(t=>(toolCategory=="All"||Category(t.Value<string>("name"))==toolCategory)&&(string.IsNullOrWhiteSpace(toolQuery)||t.ToString().IndexOf(toolQuery,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
                Text(results,shown.Length+" of "+tools.Length+" tools",true);if(shown.Length==0){Text(results,"No matching tools.");return;}
                if(!shown.Any(t=>t.Value<string>("name")==selectedTool))selectedTool=shown[0].Value<string>("name");
                Action details=()=>{detail.Clear();var t=shown.FirstOrDefault(x=>x.Value<string>("name")==selectedTool);if(t==null)return;var card=Card(detail,selectedTool);Text(card,t.Value<string>("description"));var props=t["inputSchema"]?["properties"] as JObject;var actions=props?["action"]?["enum"] as JArray;if(actions!=null)Text(card,"Actions: "+string.Join(" · ",actions.Values<string>()));var required=t["inputSchema"]?["required"] as JArray;foreach(var prop in props?.Properties()??Enumerable.Empty<JProperty>())Text(card,prop.Name+"  /  "+(prop.Value.Value<string>("type")??"any")+(required!=null&&required.Values<string>().Contains(prop.Name)?"  • required":"")+"\n"+(prop.Value.Value<string>("description")??""),true);card.Add(ButtonOf("Copy full JSON schema",()=>Copy(t.ToString())));};
                var choices=shown.Select(t=>t.Value<string>("name")).ToList();var pick=new PopupField<string>("Tool",choices,choices.IndexOf(selectedTool));pick.RegisterValueChangedCallback(evt=>{selectedTool=evt.newValue;Run(details);});AddField(results,pick);details();};
            query.RegisterValueChangedCallback(evt=>{toolQuery=evt.newValue;Run(render);});filter.RegisterValueChangedCallback(evt=>{toolCategory=evt.newValue;Run(render);});body.Add(ButtonOf("Refresh live catalog",render));render();
        }
        private void OpenAssetProvider(string provider){assetProvider=provider;ShowPage("Asset library");}
        private void Assets()
        {
            Text(body,"Find assets from optional online providers. Downloads and imports require review.",true);
            var providers=new List<string>{"Poly Haven","Sketchfab"};
            var provider=new PopupField<string>("Provider",providers,providers.IndexOf(assetProvider));
            provider.RegisterValueChangedCallback(evt=>{assetProvider=evt.newValue;scroll.scrollOffset=Vector2.zero;RefreshPage();});AddField(body,provider);
            if(assetProvider=="Sketchfab"){Sketchfab();return;}
            var c=Card(body,"Powered by Poly Haven");Text(c,"CC0 textures, HDRIs and FBX models. Review plans before downloading. Network jobs are shared with MCP clients.");
            ToggleOf(c,"Enable Poly Haven network access",PolyHavenOps.Enabled,v=>PolyHavenOps.Enabled=v);
            var types=new List<string>{"textures","hdris","models"};if(!types.Contains(assetType))assetType=types[0];
            var type=new PopupField<string>("Asset type",types,types.IndexOf(assetType));type.RegisterValueChangedCallback(evt=>{assetType=evt.newValue;});AddField(c,type);
            var res=new PopupField<string>("Resolution",new List<string>{"1k","2k"},resolution=="2k"?1:0);res.RegisterValueChangedCallback(evt=>resolution=evt.newValue);AddField(c,res);
            var q=new TextField("Keywords");q.SetValueWithoutNotify(assetQuery);q.RegisterValueChangedCallback(evt=>{assetQuery=evt.newValue;});AddField(c,q);
            var search=ButtonOf("Search assets",()=>Search(0),true);search.SetEnabled(PolyHavenOps.Enabled);c.Add(search);
            Text(c,"96 MiB maximum per plan. Model material mapping may require manual work. No automatic scene placement.",true);
            c.Add(ButtonOf("Open Poly Haven website",()=>Application.OpenURL("https://polyhaven.com/")));
            
            live=new VisualElement();body.Add(live);
        }
        private static bool CanImportAssets() => PolyHavenOps.Enabled && BridgeServer.AllowWrites && !EditorApplication.isUpdating && !EditorApplication.isCompiling && !EditorApplication.isPlayingOrWillChangePlaymode;
        private void Search(int start) => SearchPage(assetType,assetQuery,start,12);
        private void SearchPage(string type,string query,int start,int limit)
        {
            var job=PolyHavenOps.Run("search",new JObject{["asset_type"]=type,["query"]=query,["offset"]=start,["limit"]=limit});
            selectedJob=job.Value<string>("job_id");fingerprint=null;Tick();
        }
        private void StartPlan(string slug,string type)
        {
            var job=PolyHavenOps.Run("plan",new JObject{["asset_type"]=type,["asset_id"]=slug,["resolution"]=resolution});selectedJob=job.Value<string>("job_id");fingerprint=null;Tick();
        }
        private void RenderJobs(JArray jobs)
        {
            live.Clear();var c=Card(live,"Asset jobs");
            if(jobs.Count==0){Text(c,"No jobs in this Unity domain. Start a search above.",true);return;}
            var list=jobs.OfType<JObject>().Reverse().ToArray();var chosen=list.FirstOrDefault(x=>x.Value<string>("job_id")==selectedJob)??list[0];selectedJob=chosen.Value<string>("job_id");
            var ids=list.Select(item=>item.Value<string>("job_id")).ToList();
            Func<string,string> labelFor=id=>{var item=list.First(x=>x.Value<string>("job_id")==id);return item.Value<string>("kind")+" / "+item.Value<string>("state")+" / "+id.Substring(0,Math.Min(id.Length,8));};
            var pick=new PopupField<string>("Job",ids,ids.IndexOf(selectedJob),labelFor,labelFor);
            pick.RegisterValueChangedCallback(evt=>{selectedJob=evt.newValue;fingerprint=null;Tick();});AddField(c,pick);
            var data=chosen["result"] as JObject;string state=chosen.Value<string>("state"), kind=chosen.Value<string>("kind"), jobId=selectedJob;
            c=Card(live,kind+"  /  "+state);if(!string.IsNullOrEmpty(chosen.Value<string>("error")))Text(c,chosen.Value<string>("error"));
            if(kind=="search"&&state=="ready"&&data!=null)
            {
                // Use the actual originating search criteria, including searches submitted via MCP.
                string resultType=data.Value<string>("asset_type"), resultQuery=data.Value<string>("query")??"";
                int pageSize=data.Value<int?>("limit")??12;
                Text(c,"Results: "+data.Value<int>("total")+"  •  offset "+data.Value<int>("offset"),true);
                Text(c,"Search: "+resultType+" / "+resultQuery+". Plans use the selected resolution above.",true);
                foreach(var item in data["results"] as JArray??new JArray())
                {
                    string slug=item.Value<string>("asset_id");var entry=Card(c,item.Value<string>("name")??slug);Text(entry,slug+"  /  CC0",true);
                    var plan=ButtonOf("Plan import",()=>StartPlan(slug,resultType));plan.SetEnabled(PolyHavenOps.Enabled);entry.Add(plan);
                    if(item["authors"]!=null)Text(entry,"Creator: "+item["authors"].ToString(Newtonsoft.Json.Formatting.None),true);
                    if(System.Text.RegularExpressions.Regex.IsMatch(slug??"",@"\A[a-z0-9][a-z0-9_-]{0,99}\z"))entry.Add(ButtonOf("View source page",()=>Application.OpenURL("https://polyhaven.com/a/"+slug)));
                }
                int start=data.Value<int>("offset"),total=data.Value<int>("total");
                if(total==0)Text(c,"No matching assets. Try different keywords.",true);
                if(start>0){var previous=ButtonOf("Previous results",()=>SearchPage(resultType,resultQuery,Math.Max(0,start-pageSize),pageSize));previous.SetEnabled(PolyHavenOps.Enabled);c.Add(previous);}
                if(start+pageSize<total){var next=ButtonOf("Next results",()=>SearchPage(resultType,resultQuery,start+pageSize,pageSize));next.SetEnabled(PolyHavenOps.Enabled);c.Add(next);}
            }
            if(data!=null&&kind!="search")
            {
                Text(c,(data.Value<string>("asset_id")??"")+"  "+(data.Value<string>("resolution")??""));Text(c,data.Value<string>("destination"),true);Text(c,data.Value<string>("note"),true);
                var files=data["files"] as JArray;if(files!=null){Text(c,"Total: "+(data.Value<long?>("total_bytes")??0).ToString("N0")+" bytes");foreach(var f in files)Text(c,f.Value<string>("role")+"  /  "+f.Value<string>("path")+"  /  "+(f.Value<long?>("bytes")??0).ToString("N0")+" bytes",true);}
                foreach(var warning in data["warnings"] as JArray??new JArray())Text(c,"Warning: "+warning.ToString());
                c.Add(ButtonOf("Copy job details",()=>Copy(chosen.ToString())));
            }
            if((kind=="plan"||kind=="download")&&state=="ready"&&!CanImportAssets())Text(c,"Enable network and scene/asset permissions, and return to idle Edit Mode to continue.",true);
            if(kind=="plan"&&state=="ready"){var download=ButtonOf("Confirm download",()=>{if(EditorUtility.DisplayDialog("Download Poly Haven asset?","Download the reviewed files ("+(data?.Value<long?>("total_bytes")??0).ToString("N0")+" bytes) into temporary memory?","Download","Cancel")){var job=PolyHavenOps.Run("download",new JObject{["job_id"]=jobId,["confirm"]=true});selectedJob=job.Value<string>("job_id");fingerprint=null;Tick();}},true);download.SetEnabled(CanImportAssets());c.Add(download);}
            if(kind=="download"&&state=="ready"){var import=ButtonOf("Confirm Unity import",()=>{if(EditorUtility.DisplayDialog("Import reviewed asset?","Create new Unity assets at "+data?.Value<string>("destination")+"? This is not Undoable.","Import","Cancel")){PolyHavenOps.Run("import",new JObject{["job_id"]=jobId,["confirm"]=true});fingerprint=null;Tick();}},true);import.SetEnabled(CanImportAssets());c.Add(import);}
            if((state=="imported"||state=="imported_with_warnings")&&data!=null)c.Add(ButtonOf("Show imported folder",()=>{var asset=AssetDatabase.LoadMainAssetAtPath(data.Value<string>("destination"));if(asset==null)throw new InvalidOperationException("Imported folder not found");Selection.activeObject=asset;EditorGUIUtility.PingObject(asset);}));
            if(state!="running"&&state!="import_queued"&&state!="importing")c.Add(ButtonOf("Discard job record / staged bytes",()=>{if(EditorUtility.DisplayDialog("Discard job?","Remove this job and any staged bytes? Imported assets are not deleted.","Discard","Cancel")){PolyHavenOps.Run("discard",new JObject{["job_id"]=jobId});selectedJob=null;fingerprint=null;Tick();}}));
            Text(c,"Jobs are domain-local and may disappear after a script reload. Check the destination before retrying an interrupted import.",true);
        }
        private void Integrations()
        {
            var p=ToolCatalog.Project("status");var c=Card(body,"VRChat SDK");
            Text(c,"Worlds SDK: "+(p.Value<bool>("world_sdk")?"Detected":"Not installed"));Text(c,"Avatar SDK: "+(p.Value<bool>("avatar_sdk")?"Detected":"Not installed"));Text(c,"UdonSharp: "+(p.Value<bool>("udonsharp")?"Detected":"Not installed"));
            Text(c,"ClientSim API: "+(VrchatTools.FindType("VRC.SDK3.ClientSim.ClientSimMain","VRC.SDK3.ClientSim.ClientSimMainBehaviour")!=null?"Detected":"Not detected"));
            foreach(var sdk in (JArray)p["sdk_packages"])Text(c,sdk.Value<string>("name")+"  "+sdk.Value<string>("version"),true);
            c=Card(body,"ProBuilder");var pb=p["probuilder"];Text(c,pb.Value<bool>("available")?"Available — "+(pb.Value<string>("version")??"version unknown"):"Optional package not detected. Install through Unity Package Manager if needed.");
            c.Add(ButtonOf("Open Package Manager",()=>EditorApplication.ExecuteMenuItem("Window/Package Manager")));
            c=Card(body,"Online asset providers");
            Text(c,"Poly Haven: "+(PolyHavenOps.Enabled?"Enabled":"Disabled"));c.Add(ButtonOf("Open Poly Haven",()=>OpenAssetProvider("Poly Haven")));
            Text(c,"Sketchfab: "+(SketchfabOps.Enabled?"Enabled":"Disabled"));c.Add(ButtonOf("Open Sketchfab",()=>OpenAssetProvider("Sketchfab")));
            c=Card(body,"Installed tool extensions");Text(c,"Available extension tools: "+BridgeExtensions.Count);foreach(string name in BridgeExtensions.Names)Text(c,name);foreach(string issue in BridgeExtensions.Issues)Text(c,issue);c.Add(ButtonOf("Manage permissions",()=>ShowPage("Permissions")));
            c=Card(body,"Optional VRChat packages");foreach(var entry in IntegrationOps.Status())Text(c,entry.Value<string>("integration")+": "+(entry.Value<bool>("installed")?entry.Value<string>("version"):"Not installed"));Text(c,"Use integrations MCP actions for package components, prefabs and Modular Avatar merge animator authoring.",true);
            c=Card(body,"Lighting");Text(c,"Bakery, VRC Light Volumes and AudioLink readiness and job status.");
            c.Add(ButtonOf("Open lighting",()=>ShowPage("Lighting")));
            body.Add(ButtonOf("Refresh integrations",RefreshPage));
        }
        private void Lighting()
        {
            Text(body,"Inspect the active scene and optional lighting packages. Status is a snapshot; refresh after changes.",true);
            body.Add(ButtonOf("Refresh lighting status",RefreshPage,true));
            var c=Card(body,"Available lighting systems");var lighting=(JObject)OptionalLightingOps.Run("lighting_status",new JObject());
            Text(c,"Unity Progressive: built in");Text(c,"Bakery: "+(lighting.Value<bool>("bakery_detected")?"Detected":"Not detected"));
            Text(c,"VRC Light Volumes: "+(lighting.Value<string>("light_volumes_version")??"Not installed"));
            Text(c,"AudioLink: "+(lighting.Value<string>("audiolink_version")??"Not installed"));
            c=Card(body,"Scene readiness");var readiness=lighting["scene_readiness"];
            Text(c,"Loaded scenes: "+readiness.Value<int>("normal_loaded_scene_count")+" | Active scene dirty: "+readiness.Value<bool>("dirty"));
            Text(c,"Managers: "+readiness.Value<int>("manager_count")+" | Volumes: "+readiness.Value<int>("volume_count")
                +" | Invalid manager references: "+readiness.Value<int>("invalid_manager_references")
                +" | Bake-enabled volumes missing textures: "+readiness.Value<int>("bake_enabled_volumes_missing_textures"));
            c=Card(body,"Bakery bake tracking");var bakery=(JObject)OptionalLightingOps.Run("bakery_status",new JObject());
            Text(c,"Tracked Bakery job: "+(bakery["job"]?.Value<string>("state")??"None"));
            Text(c,"Use integrations lighting_status and lighting_components to inspect supported APIs; Bakery bake dispatch is experimental. Progressive bakes can generate volumes and an atlas. Direct atlas and shadow actions automatically observe outputs. Unknown receipts can be acknowledged by the MCP client; local buttons are optional.",true);
            if(OptionalLightingOps.NeedsReview){Text(c,"Bakery outcome uncertain; inspect the vendor UI before acknowledging.",true);c.Add(ButtonOf("Review unknown Bakery outcome",()=>{OptionalLightingOps.ReviewUnknownLocally();RefreshPage();}));}
            c=Card(body,"Light Volumes output tracking");Text(c,"Tracked job: "+(lighting["volume_output_job"]?.Value<string>("state")??"None"));Text(c,"Atlas API: "+lighting.Value<bool>("direct_atlas_enabled")+" | Shadow API: "+lighting.Value<bool>("direct_shadow_enabled"));
            if(OptionalLightingOps.VolumeNeedsReview)c.Add(ButtonOf("Review Light Volumes output",()=>{OptionalLightingOps.ReviewVolumeLocally();RefreshPage();}));
            c=Card(body,"Documentation");c.Add(ButtonOf("Bakery manual",()=>Application.OpenURL("https://geom.io/bakery/wiki/index.php?title=Manual")));
            c.Add(ButtonOf("VRC Light Volumes documentation",()=>Application.OpenURL("https://github.com/REDSIM/VRCLightVolumes")));
        }
        private void Sketchfab()
        {
            var c=Card(body,"Models provided by Sketchfab");ToggleOf(c,"Enable Sketchfab discovery",SketchfabOps.Enabled,v=>SketchfabOps.Enabled=v);Text(c,"Search public or authenticated metadata. Save your existing personal API token for reviewed GLB downloads. Unity import requires an installed compatible glTF importer.",true);
            var auth=Details(c,"Personal API token and connection test");Text(auth,SketchfabCredential.Get()==null?"No personal API token configured":"Personal API token configured (hidden)",true);
            Text(auth,SketchfabCredential.PersistentAvailable?"Stored in Windows Credential Manager, outside your Unity project.":"Session only: token must be reentered after domain reload.",true);
            var tokenInput=new TextField("Personal API token"){isPasswordField=true};AddField(auth,tokenInput);
            auth.Add(ButtonOf("Save API token",()=>{SketchfabCredential.Store(tokenInput.value);tokenInput.SetValueWithoutNotify("");Notify("Token saved locally. Test the connection next.");RefreshPage();},true));
            auth.Add(ButtonOf("Forget API token",()=>{SketchfabCredential.Forget();tokenInput.SetValueWithoutNotify("");Notify("Token removed.");RefreshPage();}));
            var test=ButtonOf("Test API connection",()=>{var job=SketchfabOps.Run("auth_test",new JObject());sketchJob=job.Value<string>("job_id");fingerprint=null;Tick();});test.SetEnabled(SketchfabOps.Enabled&&!string.IsNullOrEmpty(SketchfabCredential.Get()));auth.Add(test);
            auth.Add(ButtonOf("Get API token",()=>Application.OpenURL("https://sketchfab.com/settings/password")));
            var dl=Details(c,"Advanced: optional OAuth credential");Text(dl,SketchfabOps.DownloadTokenConfigured?"OAuth access token configured (session only)":"No Download API OAuth token configured",true);
            Text(dl,"Normally only your personal API token is needed. An authorized OAuth access token is optional; explicitly select auth_mode=oauth when both are configured. No browser login flow is bundled.",true);
            var oauthInput=new TextField("OAuth access token"){isPasswordField=true};AddField(dl,oauthInput);
            dl.Add(ButtonOf("Use token for this editor session",()=>{SketchfabOps.SetDownloadToken(oauthInput.value);oauthInput.SetValueWithoutNotify("");RefreshPage();},true));
            var downloadTest=ButtonOf("Test OAuth access token",()=>{var job=SketchfabOps.Run("download_auth_test",new JObject{["auth_mode"]="oauth"});sketchJob=job.Value<string>("job_id");fingerprint=null;Tick();});
            downloadTest.SetEnabled(SketchfabOps.Enabled&&SketchfabOps.DownloadTokenConfigured);dl.Add(downloadTest);
            dl.Add(ButtonOf("Forget Download API token",()=>{SketchfabOps.ClearDownloadToken();oauthInput.SetValueWithoutNotify("");RefreshPage();}));
            dl.Add(ButtonOf("Download API documentation",()=>Application.OpenURL("https://sketchfab.com/developers/download-api")));
            var query=new TextField("Search models"){value=sketchQuery};query.RegisterValueChangedCallback(evt=>sketchQuery=evt.newValue);AddField(c,query);
            var search=ButtonOf("Search Sketchfab",()=>StartSketchSearch(sketchQuery,null),true);search.SetEnabled(SketchfabOps.Enabled);c.Add(search);
            live=new VisualElement();body.Add(live);
        }
        private void StartSketchSearch(string query,string cursor,int limit=20,bool downloadable=true)
        {
            var job=SketchfabOps.Run("search",new JObject{["query"]=query,["cursor"]=cursor,["limit"]=limit,["downloadable"]=downloadable});sketchJob=job.Value<string>("job_id");fingerprint=null;Tick();
        }
        private void RenderSketchfab(JArray jobs)
        {
            live.Clear();var records=jobs.OfType<JObject>().Reverse().ToArray();
            var job=records.FirstOrDefault(x=>x.Value<string>("job_id")==sketchJob)??records.FirstOrDefault();if(job==null){Text(live,"No discovery requests in this editor domain.",true);return;}
            sketchJob=job.Value<string>("job_id");
            var ids=records.Select(x=>x.Value<string>("job_id")).ToList();
            Func<string,string> labelFor=id=>{var item=records.First(x=>x.Value<string>("job_id")==id);return item.Value<string>("kind")+" / "+item.Value<string>("state")+" / "+id.Substring(0,Math.Min(id.Length,8));};
            var history=Card(live,"Discovery jobs");var pick=new PopupField<string>("Job",ids,ids.IndexOf(sketchJob),labelFor,labelFor);
            pick.RegisterValueChangedCallback(evt=>{sketchJob=evt.newValue;fingerprint=null;Tick();});AddField(history,pick);
            Text(live,"Latest discovery: "+job.Value<string>("kind")+" / "+job.Value<string>("state"),true);if(job.Value<string>("state")=="failed"||job.Value<string>("state")=="import_failed"){Text(live,job.Value<string>("error"));return;}
            var result=job["result"] as JObject;if(result==null)return;if(job.Value<string>("kind")=="auth_test"||job.Value<string>("kind")=="download_auth_test"){Text(live,result.Value<bool>("authenticated")?"Credential accepted — account metadata access verified.":"Authentication not verified.");Text(live,result.Value<string>("note"),true);return;}var items=result["items"] as JArray??new JArray(result.DeepClone());if(items.Count==0)Text(live,"No matching models. Try different keywords.",true);
            foreach(var model in items.OfType<JObject>()){
                var item=Card(live,model.Value<string>("name")??"Model");Text(item,"Creator: "+(model.Value<string>("creator")??"Unknown"));Text(item,"License: "+(model["license"]?.Value<string>("label")??"Unknown — check source page"),true);
                Text(item,"Faces: "+(model.Value<long?>("face_count")?.ToString()??"Unknown"),true);string uid=model.Value<string>("uid");
                if(System.Text.RegularExpressions.Regex.IsMatch(uid??"",@"\A[0-9a-fA-F]{32}\z")){
                    item.Add(ButtonOf("Open model page",()=>Application.OpenURL("https://sketchfab.com/3d-models/"+uid)));
                    var info=ButtonOf("Inspect model metadata",()=>{var next=SketchfabOps.Run("info",new JObject{["uid"]=uid});sketchJob=next.Value<string>("job_id");fingerprint=null;Tick();});info.SetEnabled(SketchfabOps.Enabled);item.Add(info);
                }
            }
            string kind=job.Value<string>("kind"),state=job.Value<string>("state"),jobId=job.Value<string>("job_id");
            if(kind=="info"&&state=="ready"&&result.Value<bool?>("downloadable")==true&&SketchfabOps.SupportedLicense(result["license"]?.Value<string>("url")))
            {
                string license=result["license"].Value<string>("url");
                var download=ButtonOf("Download reviewed GLB",()=>{
                    if(!EditorUtility.DisplayDialog("Download Sketchfab model","Review the model page and license first. Download "+result.Value<string>("name")+" by "+result.Value<string>("creator")+" under "+license+"?","Download","Cancel"))return;
                    var next=SketchfabOps.Run("download",new JObject{["job_id"]=jobId,["expected_license_url"]=license,["confirm"]=true});sketchJob=next.Value<string>("job_id");fingerprint=null;Tick();
                },true);
                download.SetEnabled(SketchfabOps.Enabled&&SketchfabOps.DownloadCredentialConfigured);live.Add(download);
            }
            if(kind=="download"&&state=="ready")
            {
                Text(live,SketchfabOps.ImporterInstalled()?"GLB ready. Review attribution before import.":"Install a compatible glTFast or UnityGLTF editor importer to import the staged GLB.",true);
                var import=ButtonOf("Import reviewed GLB",()=>{
                    if(!EditorUtility.DisplayDialog("Import Sketchfab model","Import into a new Assets folder with creator attribution? No existing asset is overwritten.","Import","Cancel"))return;
                    SketchfabOps.Run("import",new JObject{["job_id"]=jobId,["confirm"]=true});fingerprint=null;Tick();
                },true);
                import.SetEnabled(SketchfabOps.Enabled&&SketchfabOps.ImporterInstalled());live.Add(import);
                live.Add(ButtonOf("Discard staged GLB",()=>{SketchfabOps.Run("discard",new JObject{["job_id"]=jobId});sketchJob=null;fingerprint=null;Tick();}));
            }
            if(kind=="download"&&state=="imported")Text(live,"Imported: "+result.Value<string>("asset_path")+" | Credits: "+result.Value<string>("attribution_path"),true);
            string cursor=result.Value<string>("next_cursor"),query=result.Value<string>("query");if(cursor!=null&&query!=null){int limit=result.Value<int?>("limit")??20;bool downloadable=result.Value<bool?>("downloadable_only")??true;var next=ButtonOf("Next results",()=>StartSketchSearch(query,cursor,limit,downloadable));next.SetEnabled(SketchfabOps.Enabled);live.Add(next);}
        }
        private void Permissions()
        {
            var c=Card(body,"Editor access");Text(c,"These settings apply to every MCP client independently of client approvals.");
            ToggleOf(c,"Allow scene and asset operations",BridgeServer.AllowWrites,v=>BridgeServer.AllowWrites=v);
            ToggleOf(c,"Allow C# source edits",BridgeServer.AllowSourceWrites,v=>BridgeServer.AllowSourceWrites=v,BridgeServer.AllowWrites);
            ToggleOf(c,"Allow writes across Assets",BridgeServer.AllowExistingProjectScripts,v=>BridgeServer.AllowExistingProjectScripts=v,BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites);
            Text(c,"Source edits are scoped to Assets/ProjectBridge unless wider writes are enabled. Use trusted clients and backups.",true);
            c=Card(body,"Online assets");ToggleOf(c,"Enable Poly Haven network access",PolyHavenOps.Enabled,v=>PolyHavenOps.Enabled=v);Text(c,"Powered by Poly Haven. Download and import require explicit confirmation.",true);ToggleOf(c,"Enable Sketchfab discovery",SketchfabOps.Enabled,v=>SketchfabOps.Enabled=v);Text(c,"Public or authenticated search; configure your personal API token in Asset library → Sketchfab for reviewed GLB download. OAuth is optional.",true);
            c=Card(body,"Package management");ToggleOf(c,"Allow reviewed Unity package changes",BridgeServer.AllowPackageChanges,v=>{if(!v)BridgeServer.AllowPackageChanges=false;else if(EditorUtility.DisplayDialog("Enable package changes?","Packages can execute editor code. Review exact versions and sources; make backups. VPM changes remain manual.","Enable","Cancel"))BridgeServer.AllowPackageChanges=true;});Text(c,"Package operations use a separate persistent opt-in and exact reviewed plans.",true);
            c=Card(body,"Advanced editor access");Text(c,"Full editor privileges; not sandboxed. Opt-ins persist for this project until manually disabled. Disabling parent write permissions suspends access.");
            bool enabled=BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites;
            ToggleOf(c,"Trusted C# execution (persistent)",AdvancedCode.Enabled,v=>{if(!v)AdvancedCode.Enabled=false;else if(EditorUtility.DisplayDialog("Enable unrestricted editor code?","Snippets run with your privileges, can modify files or freeze Unity, and cannot be safely stopped. Use backups and trusted clients.","Enable until disabled","Cancel"))AdvancedCode.Enabled=true;},true);
            ToggleOf(c,"Expose installed extensions (persistent)",BridgeExtensions.Enabled,v=>{if(!v)BridgeExtensions.Enabled=false;else if(EditorUtility.DisplayDialog("Expose installed MCP extensions?","Installed editor code runs with full privileges. Reconnect clients after the tool catalog changes.","Enable","Cancel"))BridgeExtensions.Enabled=true;},true);
            Text(c,"After enabling extensions, reconnect or re-add your MCP connection, then open a new client session. Verify project.schema and fresh tools/list; a stale catalog cannot enable a disabled extension.",true);
        }
        private void Activity()
        {
            Text(body,"Recent MCP calls and reload history. No tool arguments or endpoint tokens are recorded.",true);body.Add(ButtonOf("Clear activity",()=>{BridgeActivity.Clear();Tick();}));body.Add(ButtonOf("Copy reload diagnostics",()=>Copy(BridgeServer.Recovery().ToString())));live=new VisualElement();body.Add(live);
        }
        private void RenderActivity(JObject data)
        {
            live.Clear();var c=Card(live,"Script import queue");
            var records=(JArray)data["imports"];Text(c,records.Count+" tracked records. Canceling never deletes source or program assets.",true);
            foreach(var record in records.Reverse().Take(24))
            {
                string path=record.Value<string>("path");var job=record["job"];string id=job.Value<string>("job_id"),state=job.Value<string>("state");
                Text(c,path+" / "+state,true);
                if(state=="queued")c.Add(ButtonOf("Cancel queued import",()=>{if(EditorUtility.DisplayDialog("Cancel queued import?",path,"Cancel job","Keep")){ScriptImports.CancelLocally(path,id);Notify("Queued import canceled.");Tick();}}));
                else if(new[]{"upgrade_retired","upgrade_interrupted","queue_expired","import_interrupted","canceled","failed"}.Contains(state))c.Add(ButtonOf("Reimport current source",()=>{if(EditorUtility.DisplayDialog("Reimport source?",path+"\nThis can cause compilation. No source will be overwritten.","Reimport","Cancel")){ScriptImports.RetryLocally(path,id);Notify("Reimport requested.");Tick();}}));
            }
            c=Card(live,"Recent calls");var calls=(JArray)data["calls"];if(calls.Count==0)Text(c,"No calls recorded yet.",true);
            foreach(var item in calls){var row=Row();var mark=LabelOf(item.Value<bool>("ok")?"OK":"ERROR",10,item.Value<bool>("ok")?good:bad,true);mark.style.minWidth=44;row.Add(mark);var l=LabelOf(item.Value<string>("tool")+" / "+item.Value<string>("action"),12,ink);l.style.flexGrow=1;row.Add(l);row.Add(LabelOf(item.Value<long>("ms")+" ms",10,muted));c.Add(row);Text(c,item.Value<string>("utc"),true);}
            c=Card(live,"Operation receipts");Text(c,"A returned error or missing receipt is not proof that no changes occurred. Inspect state before retrying.",true);
            foreach(var receipt in (data["receipts"] as JArray??new JArray()).Take(16)){string id=receipt.Value<string>("operation_id");Text(c,receipt.Value<string>("state")+" / "+id,true);if(OperationJournal.ValidId(id))c.Add(ButtonOf("Copy operation ID",()=>Copy(id)));}
            c=Card(live,"Server lifecycle");foreach(var item in (data["recovery"]?["events"] as JArray??new JArray()).Reverse().Take(16))Text(c,item.Value<string>("state")+"  "+item.Value<string>("utc")+"\n"+item.Value<string>("detail"));
            c=Card(live,"Compilation");var compile=data["compile"];Text(c,compile.Value<string>("state")??"Unknown");foreach(var d in (compile["diagnostics"] as JArray??new JArray()).Take(20))Text(c,d.Value<string>("type")+": "+d.Value<string>("message"));
            c=Card(live,"Editor code jobs");foreach(var job in (data["code"] as JArray??new JArray()).Take(12))Text(c,job.Value<string>("job_id")+" / "+job.Value<string>("state"));
        }
        private void Updates()
        {
            var c=Card(body,"Installed version");Text(c,"TP-MCP "+BridgeServer.Version);
            Text(c,"Checks public GitHub release metadata only. No automatic download or installation. A 0.x release is treated as preview even if GitHub marks it stable.",true);
            ToggleOf(c,"Check automatically while dashboard is open",ReleaseUpdates.Auto,v=>ReleaseUpdates.Auto=v);
            ToggleOf(c,"Include preview releases",ReleaseUpdates.Preview,v=>ReleaseUpdates.Preview=v);
            c.Add(ButtonOf("Check for updates",()=>{ReleaseUpdates.Check(true);Tick();},true));
            c.Add(ButtonOf("Open GitHub releases",()=>Application.OpenURL(ReleaseUpdates.Repository+"/releases")));
            c=Card(body,"Creator Companion / package management");
            Text(c,"Stable Creator Companion packages are available from the public stable feed. Unpublished test candidates use the verified CI package ZIP; they do not appear in VCC.");
            var links=Details(c,"VCC repository URLs");
            Text(links,"Preview: "+ReleaseUpdates.PreviewListing,true);
            Text(links,"Stable (available after stable listing publication): "+ReleaseUpdates.Listing,true);
            Text(c,"Add only the appropriate channel once hosted. Do not add both feeds before migration is qualified. Stop MCP work, save your project, close Unity, and select a version in Creator Companion. Never install a second copy.");
            links.Add(ButtonOf("Copy preview VCC URL",()=>Copy(ReleaseUpdates.PreviewListing)));
            links.Add(ButtonOf("Copy VCC repository URL (stable)",()=>Copy(ReleaseUpdates.Listing)));
            c.Add(ButtonOf("Open VCC setup instructions",()=>Application.OpenURL("https://vcc.docs.vrchat.com/guides/community-repositories/")));
            c.Add(ButtonOf("Open Package Manager",()=>EditorApplication.ExecuteMenuItem("Window/Package Manager")));
            live=new VisualElement();body.Insert(body.IndexOf(c),live);
        }
        private void RenderUpdates(JObject data)
        {
            live.Clear();var c=Card(live,"Release status");string status=data.Value<string>("state");
            Text(c,status=="not_checked"?"Not checked. Enable preview releases to see pre-1.0 builds.":status=="checking"?"Checking GitHub…":status=="unavailable"?"Release check unavailable: "+data.Value<string>("error"):"Checked public releases (latest 100).",status!="unavailable");
            Text(c,data.Value<string>("last_attempt"),true);if(status!="checked")return;
            var rows=(JArray)data["releases"];if(rows.Count==0){Text(c,"No compatible published releases on the selected channel. This does not mean the repository is configured.");return;}
            var latest=(JObject)rows[0];Text(c,ReleaseUpdates.Compare(latest.Value<string>("version"),BridgeServer.Version)>0?"Update available: "+latest.Value<string>("version"):"No newer package in this release list.");
            foreach(var token in rows.Take(20)){
                var release=(JObject)token;string version=release.Value<string>("version"),digest=release.Value<string>("digest"),url=release.Value<string>("page"),asset=release.Value<string>("asset");
                var entry=Card(live,version+(release.Value<bool>("preview")?" • Preview":" • Stable"));
                Text(entry,ReleaseUpdates.Compare(version,BridgeServer.Version)==0?"Installed":ReleaseUpdates.Compare(version,BridgeServer.Version)<0?"Older version":"Newer version",true);
                var fold=new Foldout{text="Changelog",value=false};Text(fold,release.Value<string>("notes"));entry.Add(fold);
                entry.Add(ButtonOf("View release / download",()=>Application.OpenURL(url)));entry.Add(ButtonOf("Copy package ZIP URL",()=>Copy(asset)));
                if(!string.IsNullOrEmpty(digest)){entry.Add(ButtonOf("Copy published SHA-256",()=>Copy(digest)));entry.Add(ButtonOf("Verify downloaded ZIP",()=>{string path=EditorUtility.OpenFilePanel("Select downloaded TP-MCP ZIP","","zip");if(!string.IsNullOrEmpty(path)){bool ok=ReleaseUpdates.Verify(path,digest);Notify(ok?"SHA-256 matches the published release asset.":"SHA-256 mismatch. Do not install this file.",!ok);}}));}else Text(entry,"No SHA-256 supplied by GitHub. Verify against release checksums before installing.",true);
            }
        }
        private void Settings()
        {
            var c=Card(body,"Server settings");var port=new IntegerField("Local port");port.SetValueWithoutNotify(BridgeServer.Port);bool stopped=!BridgeServer.DesiredRunning&&!BridgeServer.Running;port.SetEnabled(stopped);AddField(c,port);
            var apply=ButtonOf("Apply port",()=>{if(BridgeServer.DesiredRunning||BridgeServer.Running||port.value<1024||port.value>65535){Notify("Stop server and select a port between 1024 and 65535.",true);return;}BridgeServer.Port=port.value;Notify("Port changed. Reconfigure clients before connecting.");RefreshPage();},true);apply.SetEnabled(stopped);c.Add(apply);
            ToggleOf(c,"Restart after Unity reload",BridgeServer.AutoStart,v=>BridgeServer.AutoStart=v);Text(c,"Stop the server before changing its port. Existing client settings are not changed automatically.",true);
            c=Card(body,"Installation");var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="com.timingplanet.projectbridge");var project=ToolCatalog.Project("status");
            Text(c,"Package source: "+(package==null?"Unknown":package.source.ToString()));Text(c,"VPM manifest: "+(File.Exists(Path.Combine(Application.dataPath,"../Packages/vpm-manifest.json"))?"Present":"Not found"));
            c.Add(ButtonOf("Copy setup diagnostics",()=>Copy(new JObject{["bridge_version"]=BridgeServer.Version,["unity"]=Application.unityVersion,["package_source"]=package==null?"unknown":package.source.ToString(),["server_running"]=BridgeServer.Running,["port"]=BridgeServer.Port,["sdk_packages"]=project["sdk_packages"].DeepClone(),["extension_tools"]=BridgeExtensions.Count}.ToString())));
            c.Add(ButtonOf("Refresh settings",RefreshPage));
        }
    }
}
