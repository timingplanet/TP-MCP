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
        private static readonly string[] Pages = { "Overview", "Connections", "Tools", "Asset library", "Integrations", "Permissions", "Activity", "Updates", "Settings" };
        private static readonly string[] Categories = { "All", "Editor", "Worlds", "Avatars", "Assets", "Geometry", "Runtime", "Extensions" };
        [SerializeField] private string page = "Overview";
        [SerializeField] private string toolQuery = "", toolCategory = "All", selectedTool = "project";
        [SerializeField] private string assetQuery = "", assetType = "textures", resolution = "1k";
        [SerializeField] private string sketchQuery = "";
        private string sketchJob;
        private bool approve;
        private string selectedJob, notice, fingerprint;
        private bool noticeError, dark;
        private VisualElement nav, body, live;
        private ScrollView scroll;
        private Label headerState, noticeLabel;
        private IVisualElementScheduledItem ticker;
        private Color bg, panel, border, ink, muted, accent, good, warn, bad;

        internal static void Open()
        {
            var w = GetWindow<BridgeDashboard>("TP-MCP"); w.minSize = new Vector2(410, 360);
        }
        private void OnDisable() { ticker?.Pause(); ticker = null; }
        public void CreateGUI()
        {
            ticker?.Pause();
            dark = EditorGUIUtility.isProSkin;
            bg = dark ? Hex(0x20242A) : Hex(0xE8EDF1); panel = dark ? Hex(0x2B3139) : Color.white;
            border = dark ? Hex(0x424B55) : Hex(0xCAD3DB); ink = dark ? Hex(0xE6EDF3) : Hex(0x25313C);
            muted = dark ? Hex(0xA6B3C0) : Hex(0x536677); accent = dark ? Hex(0x79D6C9) : Hex(0x176D66);
            good = dark ? Hex(0x91D6A9) : Hex(0x207442); warn = dark ? Hex(0xEDC282) : Hex(0x875413); bad = dark ? Hex(0xFFAAAA) : Hex(0xA52222);
            var root = rootVisualElement; root.Clear(); root.style.flexGrow = 1; root.style.backgroundColor = bg; root.style.color = ink;
            var head = Row(); Pad(head, 14); head.style.backgroundColor = panel; head.style.flexShrink = 0;
            var brand = new VisualElement(); brand.style.flexGrow = 1;
            brand.Add(LabelOf("TP-MCP", 23, accent, true)); brand.Add(LabelOf("UNITY / VRCHAT   •   " + BridgeServer.Version, 10, muted)); head.Add(brand);
            headerState = LabelOf("", 12, good, true); headerState.style.alignSelf = Align.Center; head.Add(headerState); root.Add(head);
            var workspace = Row(); workspace.style.alignItems=Align.Stretch; workspace.style.flexGrow = 1; workspace.style.minHeight = 0; root.Add(workspace);
            var navScroll = new ScrollView(ScrollViewMode.Vertical); navScroll.style.flexShrink=0; navScroll.style.width=144; navScroll.style.backgroundColor=panel; workspace.Add(navScroll);
            nav = new VisualElement(); nav.style.justifyContent=Justify.FlexStart; nav.style.flexGrow=1; Pad(nav, 8); navScroll.Add(nav);
            scroll = new ScrollView(ScrollViewMode.Vertical); scroll.style.flexGrow = 1; scroll.style.minWidth = 0; workspace.Add(scroll);
            body = new VisualElement(); Pad(body, 14); scroll.Add(body);
            var footer = Row(); Pad(footer, 7); footer.style.backgroundColor = panel; footer.style.flexShrink = 0;
            var byline = LabelOf("TIMINGPLANET  /  MIT", 10, muted); byline.style.flexGrow = 1; footer.Add(byline);
            footer.Add(ButtonOf("Classic view", () => EditorApplication.ExecuteMenuItem("Tools/TP-MCP/Classic Control Center"))); root.Add(footer);
            workspace.RegisterCallback<GeometryChangedEvent>(evt => navScroll.style.width = evt.newRect.width < 560 ? 105 : 144);
            if (!Pages.Contains(page)) page = Pages[0];
            ShowPage(page); ticker = root.schedule.Execute(Tick).Every(1000); Tick();
        }
        private static Color Hex(int value) => new Color(((value >> 16) & 255) / 255f, ((value >> 8) & 255) / 255f, (value & 255) / 255f);
        private static void Pad(VisualElement v, int n) { v.style.paddingLeft=n; v.style.paddingRight=n; v.style.paddingTop=n; v.style.paddingBottom=n; }
        private static VisualElement Row() { var v=new VisualElement(); v.style.flexDirection=FlexDirection.Row; v.style.alignItems=Align.Center; return v; }
        private Label LabelOf(string text, int size, Color color, bool bold=false)
        {
            var l=new Label(text ?? "") { enableRichText=false }; l.style.fontSize=size; l.style.color=color; l.style.whiteSpace=WhiteSpace.Normal; l.style.flexShrink=1;
            if(bold)l.style.unityFontStyleAndWeight=FontStyle.Bold; return l;
        }
        private void Text(VisualElement parent, string text, bool subtle=false) { var l=LabelOf(text,12,subtle?muted:ink); l.style.marginBottom=5; parent.Add(l); }
        private VisualElement Card(VisualElement parent, string title)
        {
            var v=new VisualElement(); v.style.backgroundColor=panel; Pad(v,12); v.style.marginBottom=10;
            v.style.borderTopLeftRadius=6; v.style.borderTopRightRadius=6; v.style.borderBottomLeftRadius=6; v.style.borderBottomRightRadius=6;
            v.style.borderLeftWidth=2; v.style.borderLeftColor=border; parent.Add(v);
            var label=LabelOf(title,14,accent,true);label.style.marginBottom=8;v.Add(label);return v;
        }
        private Button ButtonOf(string name, Action action, bool primary=false)
        {
            var b=new Button(()=>Run(action)) { text=name }; b.style.minHeight=30; b.style.marginTop=3; b.style.marginBottom=3; b.style.marginLeft=0; b.style.marginRight=0; b.style.whiteSpace=WhiteSpace.Normal;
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
        private void UpdateNotice() { if(noticeLabel==null)return; noticeLabel.text=notice??"";noticeLabel.style.color=noticeError?bad:good;noticeLabel.style.display=string.IsNullOrEmpty(notice)?DisplayStyle.None:DisplayStyle.Flex; }
        private void Copy(string value) { EditorGUIUtility.systemCopyBuffer=value; Notify("Copied to clipboard."); }
        private void ToggleOf(VisualElement parent,string text,bool value,Action<bool> setter,bool enabled=true)
        { var t=new Toggle(text);t.SetValueWithoutNotify(value);t.SetEnabled(enabled); t.RegisterValueChangedCallback(evt=>{Run(()=>setter(evt.newValue));RefreshPage();});parent.Add(t); }
        private void ShowPage(string value)
        {
            page=value;notice=null;nav.Clear();var section=LabelOf("WORKSPACE",10,muted,true);section.style.marginTop=8;section.style.marginBottom=8;nav.Add(section);
            foreach(string name in Pages){string target=name;bool active=target==page;var b=ButtonOf(name,()=>ShowPage(target),active);b.style.unityTextAlign=TextAnchor.MiddleLeft;b.style.paddingLeft=10;b.style.minHeight=34;b.style.borderLeftWidth=active?3:1;b.style.borderLeftColor=active?accent:border;
                if(!active){b.style.backgroundColor=Color.clear;b.RegisterCallback<MouseLeaveEvent>(_=>b.style.backgroundColor=Color.clear);}
                nav.Add(b);}
            scroll.scrollOffset=Vector2.zero; RefreshPage();
        }
        private void RefreshPage()
        {
            if(body==null)return;body.Clear();fingerprint=null;live=null;
            body.Add(LabelOf(page,21,ink,true));noticeLabel=LabelOf("",12,good);noticeLabel.style.marginBottom=8;body.Add(noticeLabel);UpdateNotice();
            try { switch(page) {case "Overview": Overview();break;case "Connections": Connections();break;case "Tools": Tools();break;case "Asset library": Assets();break;case "Integrations": Integrations();break;case "Permissions": Permissions();break;case "Activity": Activity();break;case "Updates": Updates();break;case "Settings": Settings();break;} }
            catch(Exception ex){Notify(ex.GetBaseException().Message,true);} Tick();
        }
        private void Tick()
        {
            if(headerState==null)return;headerState.text=BridgeServer.Running?"● ONLINE":BridgeServer.DesiredRunning?"● RECOVERING":"○ OFFLINE";headerState.style.color=BridgeServer.Running?good:BridgeServer.DesiredRunning?warn:muted;
            if(ReleaseUpdates.Auto) ReleaseUpdates.Check(false);
            if(live==null)return;
            try {
                if(page=="Overview") { var p=ToolCatalog.Project("status"); var snap=new JObject{["status"]=BridgeServer.Status,["running"]=BridgeServer.Running,["desired"]=BridgeServer.DesiredRunning,["port"]=BridgeServer.Port,["auto"]=BridgeServer.AutoStart,["compiling"]=p["compiling"].DeepClone(),["updating"]=EditorApplication.isUpdating,["playing"]=p["playing"].DeepClone(),["compilation"]=p["compilation"]["state"]?.DeepClone(),["tools"]=ToolCatalog.Describe().Count,["sdk_packages"]=p["sdk_packages"].DeepClone()}; if(Changed(snap)) RenderOverview(snap); }
                else if(page=="Activity") { var data=new JObject{["calls"]=BridgeActivity.Read(),["recovery"]=BridgeServer.Recovery(),["compile"]=BridgeLogs.Compilation(),["code"]=AdvancedCode.Run("list",new JObject())["jobs"]?.DeepClone()}; if(Changed(data))RenderActivity(data); }
                else if(page=="Asset library") { var data=PolyHavenOps.Run("jobs",new JObject()); if(Changed(data)) RenderJobs((JArray)data["jobs"]); }
                else if(page=="Integrations") { var data=SketchfabOps.Run("jobs",new JObject()); if(Changed(data))RenderSketchfab((JArray)data["jobs"]); }
                else if(page=="Updates") { var data=ReleaseUpdates.Snapshot(); if(Changed(data)) RenderUpdates(data); }
            } catch(Exception ex){ Notify(ex.GetBaseException().Message,true); }
        }
        private bool Changed(JToken data) { string next=data.ToString(Newtonsoft.Json.Formatting.None);if(next==fingerprint)return false;fingerprint=next;return true; }
        private void Overview(){Text(body,"Your local editor companion. No external bridge process required.",true);live=new VisualElement();body.Add(live);}
        private void RenderOverview(JObject p)
        {
            live.Clear();var summary=Row();summary.style.alignItems=Align.Stretch;live.Add(summary);
            var statusCard=Card(summary,"SERVER");statusCard.style.flexGrow=1;statusCard.style.flexBasis=0;statusCard.style.marginRight=6;
            statusCard.Add(LabelOf(p.Value<bool>("running")?"Online":p.Value<bool>("desired")?"Recovering":"Offline",20,p.Value<bool>("running")?good:muted,true));Text(statusCard,"127.0.0.1:"+p.Value<int>("port"),true);
            var toolsCard=Card(summary,"TOOLS");toolsCard.style.flexGrow=1;toolsCard.style.flexBasis=0;toolsCard.Add(LabelOf(p.Value<int>("tools").ToString(),20,ink,true));Text(toolsCard,"Advertised groups",true);
            var c=Card(live,"Local MCP server");Text(c,p.Value<string>("status"));
            c.Add(ButtonOf(BridgeServer.DesiredRunning?"Stop server":"Start server",()=>{if(BridgeServer.DesiredRunning){BridgeServer.AutoStart=false;BridgeServer.Stop();}else{BridgeServer.AutoStart=true;BridgeServer.Start();}Tick();},true));
            c.Add(ButtonOf("Copy reload diagnostics",()=>Copy(BridgeServer.Recovery().ToString())));
            c=Card(live,"Editor status");Text(c,EditorApplication.isCompiling?"Compiling scripts":EditorApplication.isUpdating?"Importing assets":EditorApplication.isPlaying?"Play Mode":"Ready in Edit Mode");Text(c,"Project: "+BridgeServer.ProjectFolder);Text(c,"Unity "+Application.unityVersion+"   •   Last compilation: "+p.Value<string>("compilation"),true);
            c=Card(live,"VRChat environment");foreach(var sdk in (JArray)p["sdk_packages"])Text(c,sdk.Value<string>("name")+"  "+sdk.Value<string>("version")); if(!((JArray)p["sdk_packages"]).Any())Text(c,"No VRChat SDK packages detected.",true);c.Add(ButtonOf("View integrations",()=>ShowPage("Integrations")));
        }
        private void Connections()
        {
            var c=Card(body,"Codex desktop / CLI");Text(c,"This project: "+BridgeServer.ProjectFolder+" • Port "+BridgeServer.Port);Text(c,"One default project-bridge entry is replaced on configuration. For simultaneous projects use distinct ports and unique client entries manually.",true);Text(c,"Configure directly with a backup. No CLI installation required.");Text(c,ClientConfig.PathName,true);
            var t=new Toggle("Automatically approve TP-MCP tools"); t.SetValueWithoutNotify(approve);t.RegisterValueChangedCallback(evt=>approve=evt.newValue);c.Add(t);
            Text(c,"Automatic approval applies to trusted TP-MCP clients only; Unity permissions still apply.",true);
            c.Add(ButtonOf("Configure Codex",()=>{if(EditorUtility.DisplayDialog("Configure Codex?","Update only the legacy project-bridge MCP entry? Close Codex first if possible."+(approve?" Automatic approval will be enabled.":""),"Configure","Cancel"))Notify(ClientConfig.Apply(BridgeServer.Endpoint,approve));},true));
            c.Add(ButtonOf("Copy TOML configuration",()=>Copy(ClientConfig.Entry(BridgeServer.Endpoint,approve))));c.Add(ButtonOf("Copy Codex CLI command",()=>Copy("codex mcp add project-bridge --url "+BridgeServer.Endpoint)));
            c=Card(body,"Other clients");c.Add(ButtonOf("Claude Code — copy command",()=>Copy("claude mcp add --transport http project-bridge "+BridgeServer.Endpoint)));
            c.Add(ButtonOf("Cursor — copy JSON",()=>Copy(new JObject{["mcpServers"]=new JObject{["project-bridge"]=new JObject{["url"]=BridgeServer.Endpoint}}}.ToString())));
            c.Add(ButtonOf("VS Code — copy JSON",()=>Copy(new JObject{["servers"]=new JObject{["project-bridge"]=new JObject{["type"]="http",["url"]=BridgeServer.Endpoint}}}.ToString())));
            c=Card(body,"Private local endpoint");Text(c,"The access token is intentionally hidden. Configuration is not proof of an active client connection.",true);c.Add(ButtonOf("Copy MCP endpoint",()=>Copy(BridgeServer.Endpoint)));c.Add(ButtonOf("Rotate token",()=>{if(EditorUtility.DisplayDialog("Rotate access token?","All existing clients must be configured again.","Rotate","Cancel")){BridgeServer.RotateToken();Notify("Token rotated. Reconfigure your clients.");}}));
        }
        private static string Category(string name)
        {
            if(new[]{"project","scene","gameobject","component","console","diagnostics","batch","editor_code"}.Contains(name))return "Editor";
            if(new[]{"vrchat_world","vrchat_component","udonsharp","udon_behaviour","world_network","world_ui","lighting","audio","environment","vrchat_preflight"}.Contains(name))return "Worlds";
            if(new[]{"vrchat_avatar","expressions","animation"}.Contains(name))return "Avatars";
            if(new[]{"assets","material","prefab","asset_importer","polyhaven","sketchfab","model_materials"}.Contains(name))return "Assets";
            if(new[]{"probuilder","mesh","terrain"}.Contains(name))return "Geometry";
            if(new[]{"runtime_test","performance","capture"}.Contains(name))return "Runtime";return "Extensions";
        }
        private void Tools()
        {
            Text(body,"Search the actual MCP schema, including actions and argument descriptions. Read-only documentation.",true);
            var query=new TextField("Search tools");query.SetValueWithoutNotify(toolQuery);body.Add(query);
            var filter=new PopupField<string>("Category",Categories.ToList(),Math.Max(0,Array.IndexOf(Categories,toolCategory)));body.Add(filter);
            var results=new VisualElement();body.Add(results);var detail=new VisualElement();body.Add(detail);
            Action render=()=>{
                results.Clear();detail.Clear();var tools=ToolCatalog.Describe().OfType<JObject>().ToArray();var shown=tools.Where(t=>(toolCategory=="All"||Category(t.Value<string>("name"))==toolCategory)&&(string.IsNullOrWhiteSpace(toolQuery)||t.ToString().IndexOf(toolQuery,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
                Text(results,shown.Length+" of "+tools.Length+" tools",true);if(shown.Length==0){Text(results,"No matching tools.");return;}
                if(!shown.Any(t=>t.Value<string>("name")==selectedTool))selectedTool=shown[0].Value<string>("name");
                Action details=()=>{detail.Clear();var t=shown.FirstOrDefault(x=>x.Value<string>("name")==selectedTool);if(t==null)return;var card=Card(detail,selectedTool);Text(card,t.Value<string>("description"));var props=t["inputSchema"]?["properties"] as JObject;var actions=props?["action"]?["enum"] as JArray;if(actions!=null)Text(card,"Actions: "+string.Join(" · ",actions.Values<string>()));var required=t["inputSchema"]?["required"] as JArray;foreach(var prop in props?.Properties()??Enumerable.Empty<JProperty>())Text(card,prop.Name+"  /  "+(prop.Value.Value<string>("type")??"any")+(required!=null&&required.Values<string>().Contains(prop.Name)?"  • required":"")+"\n"+(prop.Value.Value<string>("description")??""),true);card.Add(ButtonOf("Copy full JSON schema",()=>Copy(t.ToString())));};
                var choices=shown.Select(t=>t.Value<string>("name")).ToList();var pick=new PopupField<string>("Tool",choices,choices.IndexOf(selectedTool));pick.RegisterValueChangedCallback(evt=>{selectedTool=evt.newValue;Run(details);});results.Add(pick);details();};
            query.RegisterValueChangedCallback(evt=>{toolQuery=evt.newValue;Run(render);});filter.RegisterValueChangedCallback(evt=>{toolCategory=evt.newValue;Run(render);});body.Add(ButtonOf("Refresh live catalog",render));render();
        }
        private void Assets()
        {
            var c=Card(body,"Powered by Poly Haven");Text(c,"CC0 textures, HDRIs and FBX models. Review plans before downloading. Network jobs are shared with MCP clients.");
            c.Add(ButtonOf("Open Poly Haven website",()=>Application.OpenURL("https://polyhaven.com/")));
            ToggleOf(c,"Enable Poly Haven network access",PolyHavenOps.Enabled,v=>PolyHavenOps.Enabled=v);
            var types=new List<string>{"textures","hdris","models"};if(!types.Contains(assetType))assetType=types[0];
            var type=new PopupField<string>("Asset type",types,types.IndexOf(assetType));type.RegisterValueChangedCallback(evt=>{assetType=evt.newValue;});c.Add(type);
            var res=new PopupField<string>("Resolution",new List<string>{"1k","2k"},resolution=="2k"?1:0);res.RegisterValueChangedCallback(evt=>resolution=evt.newValue);c.Add(res);
            var q=new TextField("Keywords");q.SetValueWithoutNotify(assetQuery);q.RegisterValueChangedCallback(evt=>{assetQuery=evt.newValue;});c.Add(q);
            var search=ButtonOf("Search assets",()=>Search(0),true);search.SetEnabled(PolyHavenOps.Enabled);c.Add(search);
            Text(c,"96 MiB maximum per plan. Model material mapping may require manual work. No automatic scene placement.",true);
            c.Add(ButtonOf("Refresh library controls",RefreshPage));
            live=new VisualElement();body.Add(live);
        }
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
            foreach(var item in list){string id=item.Value<string>("job_id");var label=item.Value<string>("kind")+" / "+item.Value<string>("state")+" / "+id.Substring(0,Math.Min(id.Length,8));c.Add(ButtonOf(label,()=>{selectedJob=id;fingerprint=null;Tick();},id==selectedJob));}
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
                    entry.Add(ButtonOf("Plan import",()=>StartPlan(slug,resultType)));
                    if(item["authors"]!=null)Text(entry,"Creator: "+item["authors"].ToString(Newtonsoft.Json.Formatting.None),true);
                    if(System.Text.RegularExpressions.Regex.IsMatch(slug??"",@"\A[a-z0-9][a-z0-9_-]{0,99}\z"))entry.Add(ButtonOf("View source page",()=>Application.OpenURL("https://polyhaven.com/a/"+slug)));
                }
                int start=data.Value<int>("offset"),total=data.Value<int>("total");if(start>0)c.Add(ButtonOf("Previous results",()=>SearchPage(resultType,resultQuery,Math.Max(0,start-pageSize),pageSize)));if(start+pageSize<total)c.Add(ButtonOf("Next results",()=>SearchPage(resultType,resultQuery,start+pageSize,pageSize)));
            }
            if(data!=null&&kind!="search")
            {
                Text(c,(data.Value<string>("asset_id")??"")+"  "+(data.Value<string>("resolution")??""));Text(c,data.Value<string>("destination"),true);Text(c,data.Value<string>("note"),true);
                var files=data["files"] as JArray;if(files!=null){Text(c,"Total: "+(data.Value<long?>("total_bytes")??0).ToString("N0")+" bytes");foreach(var f in files)Text(c,f.Value<string>("role")+"  /  "+f.Value<string>("path")+"  /  "+(f.Value<long?>("bytes")??0).ToString("N0")+" bytes",true);}
                foreach(var warning in data["warnings"] as JArray??new JArray())Text(c,"Warning: "+warning.ToString());
                c.Add(ButtonOf("Copy job details",()=>Copy(chosen.ToString())));
            }
            if(kind=="plan"&&state=="ready")c.Add(ButtonOf("Confirm download",()=>{if(EditorUtility.DisplayDialog("Download Poly Haven asset?","Download the reviewed files ("+(data?.Value<long?>("total_bytes")??0).ToString("N0")+" bytes) into temporary memory?","Download","Cancel")){var job=PolyHavenOps.Run("download",new JObject{["job_id"]=jobId,["confirm"]=true});selectedJob=job.Value<string>("job_id");fingerprint=null;Tick();}},true));
            if(kind=="download"&&state=="ready")c.Add(ButtonOf("Confirm Unity import",()=>{if(EditorUtility.DisplayDialog("Import reviewed asset?","Create new Unity assets at "+data?.Value<string>("destination")+"? This is not Undoable.","Import","Cancel")){PolyHavenOps.Run("import",new JObject{["job_id"]=jobId,["confirm"]=true});fingerprint=null;Tick();}},true));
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
            c=Card(body,"Powered by Poly Haven");Text(c,PolyHavenOps.Enabled?"Network access enabled":"Network access disabled");c.Add(ButtonOf("Open asset library",()=>ShowPage("Asset library"),true));
            c=Card(body,"Installed tool extensions");Text(c,"Available extension tools: "+BridgeExtensions.Count);foreach(string name in BridgeExtensions.Names)Text(c,name);foreach(string issue in BridgeExtensions.Issues)Text(c,issue);c.Add(ButtonOf("Manage permissions",()=>ShowPage("Permissions")));
            c=Card(body,"Optional VRChat packages");foreach(var entry in IntegrationOps.Status())Text(c,entry.Value<string>("integration")+": "+(entry.Value<bool>("installed")?entry.Value<string>("version"):"Not installed"));Text(c,"Use integrations MCP actions for package components, prefabs and Modular Avatar merge animator authoring.",true);
            c=Card(body,"Lighting integrations (experimental)");var lighting=(JObject)OptionalLightingOps.Run("lighting_status",new JObject());
            Text(c,"Unity Progressive: built in");Text(c,"Bakery: "+(lighting.Value<bool>("bakery_detected")?"Detected":"Not detected"));
            Text(c,"VRC Light Volumes: "+(lighting.Value<string>("light_volumes_version")??"Not installed"));
            Text(c,"AudioLink: "+(lighting.Value<string>("audiolink_version")??"Not installed"));
            var readiness=lighting["scene_readiness"];
            Text(c,"Loaded scenes: "+readiness.Value<int>("normal_loaded_scene_count")+" | Active scene dirty: "+readiness.Value<bool>("dirty"));
            Text(c,"Managers: "+readiness.Value<int>("manager_count")+" | Volumes: "+readiness.Value<int>("volume_count")
                +" | Invalid manager references: "+readiness.Value<int>("invalid_manager_references")
                +" | Bake-enabled volumes missing textures: "+readiness.Value<int>("bake_enabled_volumes_missing_textures"));
            var bakery=(JObject)OptionalLightingOps.Run("bakery_status",new JObject());
            Text(c,"Tracked Bakery job: "+(bakery["job"]?.Value<string>("state")??"None"));
            Text(c,"Use integrations lighting_status and lighting_components to inspect supported APIs; Bakery bake dispatch is experimental. Progressive bakes can generate volumes and an atlas. Direct atlas and shadow actions are disabled pending safe lifecycle qualification.",true);
            if(OptionalLightingOps.NeedsReview){Text(c,"Bakery outcome uncertain; inspect the vendor UI before acknowledging.",true);c.Add(ButtonOf("Review unknown Bakery outcome",()=>{OptionalLightingOps.ReviewUnknownLocally();RefreshPage();}));}
            c.Add(ButtonOf("Bakery manual",()=>Application.OpenURL("https://geom.io/bakery/wiki/index.php?title=Manual")));
            c.Add(ButtonOf("VRC Light Volumes documentation",()=>Application.OpenURL("https://github.com/REDSIM/VRCLightVolumes")));
            c=Card(body,"Models provided by Sketchfab");ToggleOf(c,"Enable Sketchfab discovery",SketchfabOps.Enabled,v=>SketchfabOps.Enabled=v);Text(c,"Search public or authenticated model metadata. Downloads/imports are not implemented.",true);
            Text(c,SketchfabCredential.Get()==null?"No personal API token configured":"Personal API token configured (hidden)",true);
            Text(c,SketchfabCredential.PersistentAvailable?"Stored in Windows Credential Manager, outside your Unity project.":"Session only: token must be reentered after domain reload.",true);
            var tokenInput=new TextField("Personal API token"){isPasswordField=true};c.Add(tokenInput);
            c.Add(ButtonOf("Save API token",()=>{SketchfabCredential.Store(tokenInput.value);tokenInput.SetValueWithoutNotify("");Notify("Token saved locally. Test the connection next.");RefreshPage();},true));
            c.Add(ButtonOf("Forget API token",()=>{SketchfabCredential.Forget();tokenInput.SetValueWithoutNotify("");Notify("Token removed.");RefreshPage();}));
            c.Add(ButtonOf("Test API connection",()=>{var job=SketchfabOps.Run("auth_test",new JObject());sketchJob=job.Value<string>("job_id");fingerprint=null;Tick();}));
            c.Add(ButtonOf("Get API token",()=>Application.OpenURL("https://sketchfab.com/settings/password")));
            var query=new TextField("Search models"){value=sketchQuery};query.RegisterValueChangedCallback(evt=>sketchQuery=evt.newValue);c.Add(query);
            var search=ButtonOf("Search Sketchfab",()=>StartSketchSearch(sketchQuery,null),true);search.SetEnabled(SketchfabOps.Enabled);c.Add(search);
            live=new VisualElement();c.Add(live);body.Add(ButtonOf("Refresh integrations",RefreshPage));
        }
        private void StartSketchSearch(string query,string cursor)
        {
            var job=SketchfabOps.Run("search",new JObject{["query"]=query,["cursor"]=cursor,["limit"]=20});sketchJob=job.Value<string>("job_id");fingerprint=null;Tick();
        }
        private void RenderSketchfab(JArray jobs)
        {
            live.Clear();var job=jobs.OfType<JObject>().FirstOrDefault(x=>x.Value<string>("job_id")==sketchJob)??jobs.OfType<JObject>().LastOrDefault();if(job==null){Text(live,"No discovery requests in this editor domain.",true);return;}
            Text(live,"Latest discovery: "+job.Value<string>("kind")+" / "+job.Value<string>("state"),true);if(job.Value<string>("state")=="failed"){Text(live,job.Value<string>("error"));return;}
            var result=job["result"] as JObject;if(result==null)return;if(job.Value<string>("kind")=="auth_test"){Text(live,result.Value<bool>("authenticated")?"API token accepted — Data API access verified.":"Authentication not verified.");Text(live,result.Value<string>("note"),true);return;}var items=result["items"] as JArray??new JArray(result.DeepClone());
            foreach(var model in items.OfType<JObject>()){
                var item=Card(live,model.Value<string>("name")??"Model");Text(item,"Creator: "+(model.Value<string>("creator")??"Unknown"));Text(item,"License: "+(model["license"]?.Value<string>("label")??"Unknown — check source page"),true);
                Text(item,"Faces: "+(model.Value<long?>("face_count")?.ToString()??"Unknown"),true);string uid=model.Value<string>("uid");
                if(System.Text.RegularExpressions.Regex.IsMatch(uid??"",@"\A[0-9a-fA-F]{32}\z")){
                    item.Add(ButtonOf("Open model page",()=>Application.OpenURL("https://sketchfab.com/3d-models/"+uid)));
                    var info=ButtonOf("Inspect model metadata",()=>{var next=SketchfabOps.Run("info",new JObject{["uid"]=uid});sketchJob=next.Value<string>("job_id");fingerprint=null;Tick();});info.SetEnabled(SketchfabOps.Enabled);item.Add(info);
                }
            }
            string cursor=result.Value<string>("next_cursor"),query=result.Value<string>("query");if(cursor!=null&&query!=null){var next=ButtonOf("Next results",()=>StartSketchSearch(query,cursor));next.SetEnabled(SketchfabOps.Enabled);live.Add(next);}
        }
        private void Permissions()
        {
            var c=Card(body,"Editor access");Text(c,"These settings apply to every MCP client independently of client approvals.");
            ToggleOf(c,"Allow scene and asset operations",BridgeServer.AllowWrites,v=>BridgeServer.AllowWrites=v);
            ToggleOf(c,"Allow C# source edits",BridgeServer.AllowSourceWrites,v=>BridgeServer.AllowSourceWrites=v,BridgeServer.AllowWrites);
            ToggleOf(c,"Allow writes across Assets",BridgeServer.AllowExistingProjectScripts,v=>BridgeServer.AllowExistingProjectScripts=v,BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites);
            Text(c,"Source edits are scoped to Assets/ProjectBridge unless wider writes are enabled. Use trusted clients and backups.",true);
            c=Card(body,"Online assets");ToggleOf(c,"Enable Poly Haven network access",PolyHavenOps.Enabled,v=>PolyHavenOps.Enabled=v);Text(c,"Powered by Poly Haven. Download and import require explicit confirmation.",true);ToggleOf(c,"Enable Sketchfab discovery",SketchfabOps.Enabled,v=>SketchfabOps.Enabled=v);Text(c,"Public or authenticated search; configure personal token in Integrations. No downloads yet.",true);
            c=Card(body,"Advanced editor access");Text(c,"Full editor privileges; not sandboxed. Both opt-ins reset after domain reload.");
            bool enabled=BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites;
            ToggleOf(c,"Trusted C# execution (this domain)",AdvancedCode.Enabled,v=>{if(!v)AdvancedCode.Enabled=false;else if(EditorUtility.DisplayDialog("Enable unrestricted editor code?","Snippets run with your privileges, can modify files or freeze Unity, and cannot be safely stopped. Use backups and trusted clients.","Enable for this domain","Cancel"))AdvancedCode.Enabled=true;},enabled);
            ToggleOf(c,"Expose installed extensions (this domain)",BridgeExtensions.Enabled,v=>{if(!v)BridgeExtensions.Enabled=false;else if(EditorUtility.DisplayDialog("Expose installed MCP extensions?","Installed editor code runs with full privileges. Reconnect clients after the tool catalog changes.","Enable","Cancel"))BridgeExtensions.Enabled=true;},enabled);
            Text(c,"After enabling extensions, reconnect or re-add your MCP connection, then open a new client session. Verify project.schema and fresh tools/list; a stale catalog cannot enable a disabled extension.",true);
        }
        private void Activity()
        {
            Text(body,"Recent MCP calls and reload history. No tool arguments or endpoint tokens are recorded.",true);body.Add(ButtonOf("Clear activity",()=>{BridgeActivity.Clear();Tick();}));body.Add(ButtonOf("Copy reload diagnostics",()=>Copy(BridgeServer.Recovery().ToString())));live=new VisualElement();body.Add(live);
        }
        private void RenderActivity(JObject data)
        {
            live.Clear();var c=Card(live,"Recent calls");var calls=(JArray)data["calls"];if(calls.Count==0)Text(c,"No calls recorded yet.",true);
            foreach(var item in calls){var row=Row();var mark=LabelOf(item.Value<bool>("ok")?"OK":"ERROR",10,item.Value<bool>("ok")?good:bad,true);mark.style.minWidth=44;row.Add(mark);var l=LabelOf(item.Value<string>("tool")+" / "+item.Value<string>("action"),12,ink);l.style.flexGrow=1;row.Add(l);row.Add(LabelOf(item.Value<long>("ms")+" ms",10,muted));c.Add(row);Text(c,item.Value<string>("utc"),true);}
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
            Text(c,"Preview VCC repository (planned): "+ReleaseUpdates.PreviewListing,true);
            Text(c,"Stable VCC repository (planned): "+ReleaseUpdates.Listing,true);
            Text(c,"Add only the appropriate channel once hosted. Do not add both feeds before migration is qualified. Stop MCP work, save your project, close Unity, and select a version in Creator Companion. Never install a second copy.");
            c.Add(ButtonOf("Copy preview VCC URL",()=>Copy(ReleaseUpdates.PreviewListing)));
            c.Add(ButtonOf("Copy VCC repository URL (stable)",()=>Copy(ReleaseUpdates.Listing)));
            c.Add(ButtonOf("Open VCC setup instructions",()=>Application.OpenURL("https://vcc.docs.vrchat.com/guides/community-repositories/")));
            c.Add(ButtonOf("Open Package Manager",()=>EditorApplication.ExecuteMenuItem("Window/Package Manager")));
            live=new VisualElement();body.Add(live);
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
            var c=Card(body,"Server settings");var port=new IntegerField("Local port");port.SetValueWithoutNotify(BridgeServer.Port);port.SetEnabled(!BridgeServer.DesiredRunning&&!BridgeServer.Running);port.RegisterValueChangedCallback(evt=>{if(BridgeServer.DesiredRunning||BridgeServer.Running||evt.newValue<1024||evt.newValue>65535){port.SetValueWithoutNotify(BridgeServer.Port);Notify("Stop server and select a port between 1024 and 65535.",true);return;}BridgeServer.Port=evt.newValue;Notify("Port changed. Reconfigure clients before connecting.");});c.Add(port);
            ToggleOf(c,"Restart after Unity reload",BridgeServer.AutoStart,v=>BridgeServer.AutoStart=v);Text(c,"Stop the server before changing its port. Existing client settings are not changed automatically.",true);
            c=Card(body,"Installation");var package=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="com.timingplanet.projectbridge");var project=ToolCatalog.Project("status");
            Text(c,"Package source: "+(package==null?"Unknown":package.source.ToString()));Text(c,"VPM manifest: "+(File.Exists(Path.Combine(Application.dataPath,"../Packages/vpm-manifest.json"))?"Present":"Not found"));
            c.Add(ButtonOf("Copy setup diagnostics",()=>Copy(new JObject{["bridge_version"]=BridgeServer.Version,["unity"]=Application.unityVersion,["package_source"]=package==null?"unknown":package.source.ToString(),["server_running"]=BridgeServer.Running,["port"]=BridgeServer.Port,["sdk_packages"]=project["sdk_packages"].DeepClone(),["extension_tools"]=BridgeExtensions.Count}.ToString())));
            c.Add(ButtonOf("Refresh settings",RefreshPage));
        }
    }
}
