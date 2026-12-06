using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    // Intentionally conservative TOML patcher: never rewrite a configuration we cannot safely recognize.
    internal static class ClientConfig
    {
        private const string Header = "[mcp_servers.project-bridge]";
        internal static string PathName => Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") is string home && !string.IsNullOrWhiteSpace(home) ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "config.toml");
        internal static string Entry(string endpoint, bool approve) => Header + "\nurl = \"" + endpoint + "\"\n" + (approve ? "default_tools_approval_mode = \"approve\"\n" : "");
        internal static string Patch(string original, string endpoint, bool approve)
        {
            if (!Regex.IsMatch(endpoint, @"^http://127\.0\.0\.1:[0-9]+/mcp/[a-f0-9]{32}/$")) throw new ArgumentException("Invalid local endpoint");
            // Multiline strings can contain apparent headers; refuse instead of guessing.
            if (original.Contains("\"\"\"") || original.Contains("'''")) throw new InvalidOperationException("Multiline TOML detected. Use Copy TOML and edit the configuration manually.");
            string nl = original.Contains("\r\n") ? "\r\n" : "\n";
            var lines = original.Replace("\r\n", "\n").Split('\n').ToList();
            var headers = lines.Select((line,i)=>new { line, i }).Where(x=>x.line.TrimStart().StartsWith("[")).ToArray();
            var matching = headers.Where(x=>Regex.IsMatch(x.line.Trim(), @"^\[mcp_servers\.project-bridge\]\s*(#.*)?$")).ToArray();
            // Quoted names, dotted assignments, inline tables, and per-tool policies require manual review.
            if (matching.Length > 1 || lines.Where((l,i)=>!matching.Any(h=>h.i==i) && !Regex.IsMatch(l.Trim(), @"^\[mcp_servers\.project-bridge\.tools\.[A-Za-z0-9_-]+\]\s*(#.*)?$")).Any(l=>!l.TrimStart().StartsWith("#") && l.Contains("project-bridge"))) throw new InvalidOperationException("Existing complex Project Bridge configuration. Use Copy TOML or edit manually; no changes made.");
            if(matching.Length==0 && headers.Any(h=>h.line.Contains("project-bridge")))throw new InvalidOperationException("Project Bridge has nested or quoted configuration. Edit manually.");
            if (matching.Length == 0) return original + (original.Length == 0 ? "" : original.EndsWith("\n") ? nl : nl+nl) + Entry(endpoint,approve).Replace("\n",nl);
            int start=matching[0].i, end=headers.Where(h=>h.i>start).Select(h=>h.i).DefaultIfEmpty(lines.Count).First();
            // Only simple existing URL and policy assignments are automatically editable.
            var url = new Regex(@"^\s*url\s*=\s*""[^""\\]*""\s*(#.*)?$");
            var policy = new Regex(@"^\s*default_tools_approval_mode\s*=\s*""(approve|prompt|writes|auto)""\s*(#.*)?$");
            var section=lines.Skip(start+1).Take(end-start-1).ToArray();
            if(section.Any(l=>!string.IsNullOrWhiteSpace(l)&&!l.TrimStart().StartsWith("#")&&!url.IsMatch(l)&&!policy.IsMatch(l)) || section.Count(l=>url.IsMatch(l))>1 || section.Count(l=>policy.IsMatch(l))>1) throw new InvalidOperationException("Existing Project Bridge section contains custom options. Edit manually; no changes made.");
            var replacement=section.Where(l=>!url.IsMatch(l)&&!policy.IsMatch(l)).ToList();
            replacement.Insert(0,"url = \""+endpoint+"\"");
            if(approve) replacement.Insert(1,"default_tools_approval_mode = \"approve\"");
            else if(section.Any(l=>policy.IsMatch(l))) replacement.Insert(1,"default_tools_approval_mode = \"prompt\"");
            lines.RemoveRange(start+1,end-start-1); lines.InsertRange(start+1,replacement);
            return string.Join(nl,lines);
        }
        internal static string Apply(string endpoint,bool approve)
        {
            string path=PathName; bool exists=File.Exists(path); string before=exists?File.ReadAllText(path):""; string after=Patch(before,endpoint,approve);
            if(before==after)return "Configuration already matches. Restart Codex if necessary.";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temp,after,new UTF8Encoding(false));
                if(exists){if(File.ReadAllText(path)!=before)throw new IOException("Configuration changed concurrently; retry after closing Codex.");File.Replace(temp,path,path+"."+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"."+Guid.NewGuid().ToString("N")+".bak");}
                else File.Move(temp,path);
            } finally {if(File.Exists(temp))File.Delete(temp);}
            return "Configured TP-MCP (project-bridge). Fully close and reopen Codex. Existing config backed up if present. Per-tool or project-level approval overrides may still take precedence.";
        }
    }
    // Local-only JSON client configuration. No client process launch, network access or downloads.
    internal static class JsonClientConfig
    {
        internal const string ServerName = "project-bridge";
        internal static string RootKey(string client)
        {
            switch(client) {
                case "Claude Desktop": case "Claude Code": case "Cursor": case "Copilot": return "mcpServers";
                case "VS Code": return "servers";
                default: throw new ArgumentException("Unknown client");
            }
        }
        internal static string DefaultPath(string client, string home, string roaming)
        {
            switch(client) {
                case "Claude Desktop": return Path.Combine(roaming,"Claude","claude_desktop_config.json");
                case "Claude Code": return Path.Combine(home,".claude.json");
                case "Cursor": return Path.Combine(home,".cursor","mcp.json");
                case "VS Code": return Path.Combine(roaming,"Code","User","mcp.json");
                case "Copilot": return Path.Combine(home,".copilot","mcp-config.json");
                default: throw new ArgumentException("Unknown client");
            }
        }
        // Prefer the migrated MSIX location, then the virtualized legacy location, then roaming.
        // Only select a known existing directory; never write multiple copies of a config.
        internal static string ClaudeDesktopWindowsPath(string local, string roaming)
        {
            const string family="claude_pzs8sxrjxfjjc";
            if(!string.IsNullOrWhiteSpace(local))
            {
                string migrated=Path.Combine(local,"Claude-Data",family);
                string virtualized=Path.Combine(local,"Packages","Claude_pzs8sxrjxfjjc","LocalCache","Roaming","Claude");
                if(Directory.Exists(migrated))return Path.Combine(migrated,"claude_desktop_config.json");
                if(Directory.Exists(virtualized))return Path.Combine(virtualized,"claude_desktop_config.json");
            }
            return DefaultPath("Claude Desktop","",roaming);
        }
        internal static bool CanonicalEndpoint(string endpoint) =>
            endpoint!=null && Regex.IsMatch(endpoint,@"\Ahttp://127\.0\.0\.1:[0-9]{1,5}/mcp/[a-f0-9]{32}/\z") &&
            Uri.TryCreate(endpoint,UriKind.Absolute,out var uri) && uri.Port>0 && uri.Port<=65535;

        internal static JObject Server(string client,string endpoint,string powershell=null,string adapter=null)
        {
            RootKey(client);
            if(!CanonicalEndpoint(endpoint))throw new ArgumentException("Invalid private local endpoint");
            if(client=="Claude Desktop")
            {
                if(string.IsNullOrEmpty(powershell)||string.IsNullOrEmpty(adapter)||!Path.IsPathRooted(powershell)||!Path.IsPathRooted(adapter))
                    throw new InvalidOperationException("Claude Desktop needs the bundled Windows stdio adapter and Windows PowerShell");
                return new JObject{
                    ["command"]=powershell,
                    ["args"]=new JArray("-NoLogo","-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-File",adapter),
                    ["env"]=new JObject{["TPMCP_ENDPOINT"]=endpoint}
                };
            }
            var result=new JObject{["url"]=endpoint};
            if(client!="Cursor")result["type"]="http";
            if(client=="Copilot")result["tools"]=new JArray("*");
            return result;
        }
        internal static string Entry(string client,JObject server) =>
            new JObject{[RootKey(client)]=new JObject{[ServerName]=server.DeepClone()}}.ToString(Formatting.Indented)+"\n";

        internal static string Patch(string original,string client,JObject server)
        {
            var key=RootKey(client);
            if(original==null||original.Length>4*1024*1024)throw new InvalidOperationException("Configuration is too large or unavailable");
            JObject root;
            if(string.IsNullOrWhiteSpace(original))root=new JObject();
            else
            {
                try
                {
                    // Never strip comments silently, collapse duplicate properties, or coerce dates.
                    using(var scan=new JsonTextReader(new StringReader(original)){DateParseHandling=DateParseHandling.None,MaxDepth=64})
                        while(scan.Read())if(scan.TokenType==JsonToken.Comment)throw new InvalidOperationException("Configuration contains comments; use Copy JSON and merge manually");
                    using(var reader=new JsonTextReader(new StringReader(original)){DateParseHandling=DateParseHandling.None,MaxDepth=64})
                    {
                        root=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                        if(reader.Read())throw new InvalidOperationException("Unexpected trailing configuration content");
                    }
                }
                catch(JsonException){throw new InvalidOperationException("Configuration is not unambiguous JSON; no changes made. Use Copy JSON and merge manually.");}
            }
            if(root[key]==null)root[key]=new JObject();
            if(!(root[key] is JObject servers))throw new InvalidOperationException("Existing server configuration is not an object; no changes made");
            if(servers[ServerName]!=null && !(servers[ServerName] is JObject))
                throw new InvalidOperationException("Existing project-bridge entry is not an object; no changes made");
            if(servers[ServerName] is JObject prior)
            {
                // Preserve per-client customization: refuse to replace any unknown or unrelated entry.
                bool http=CanonicalEndpoint(prior.Value<string>("url"))&&prior.Properties().All(p=>p.Name=="url"||p.Name=="type"||(client=="Copilot"&&p.Name=="tools"&&JToken.DeepEquals(p.Value,new JArray("*"))))&&
                    (prior["type"]==null||prior.Value<string>("type")=="http");
                bool stdio=client=="Claude Desktop"&&prior["env"] is JObject env&&env.Count==1&&CanonicalEndpoint(env.Value<string>("TPMCP_ENDPOINT"))&&
                    prior["args"] is JArray args&&args.Count==7&&args[0]?.ToString()=="-NoLogo"&&args[1]?.ToString()=="-NoProfile"&&
                    args[2]?.ToString()=="-NonInteractive"&&args[3]?.ToString()=="-ExecutionPolicy"&&args[4]?.ToString()=="Bypass"&&
                    args[5]?.ToString()=="-File"&&args[6]?.ToString().EndsWith("TPMCP-Stdio.ps1",StringComparison.OrdinalIgnoreCase)==true&&
                    prior.Properties().All(p=>p.Name=="command"||p.Name=="args"||p.Name=="env");
                if(!http&&!stdio)throw new InvalidOperationException("Existing project-bridge entry has custom settings. Back up and merge the copied configuration manually.");
                if(JToken.DeepEquals(prior,server))return original;
            }
            servers[ServerName]=server.DeepClone();
            return root.ToString(Formatting.Indented)+"\n";
        }
        internal static string Apply(string path,string client,JObject server)
        {
            if(!Path.IsPathRooted(path))throw new ArgumentException("Choose an absolute client configuration path");
            bool exists=File.Exists(path);
            if(exists && new FileInfo(path).Length>4*1024*1024)throw new InvalidOperationException("Client configuration is too large");
            string before=exists?File.ReadAllText(path):"";
            string after=Patch(before,client,server);
            if(before==after)return client+" configuration already matches. Reopen the client if needed.";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,after,new UTF8Encoding(false));
                if(exists)
                {
                    if(File.ReadAllText(path)!=before)throw new IOException("Client configuration changed; close the client and retry");
                    File.Replace(temp,path,path+"."+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"."+Guid.NewGuid().ToString("N")+".bak");
                }
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
            return client+" configured. Reopen the client, enable TP-MCP if prompted and test project.status. Existing configuration backed up if present.";
        }
    }

}
