using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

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
}
