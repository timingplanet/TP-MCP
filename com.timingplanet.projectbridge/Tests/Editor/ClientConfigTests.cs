using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Exercises only the in-memory TOML patcher. ClientConfig.Apply (which touches the user's real
    // Codex configuration) is intentionally never called from tests.
    public class ClientConfigTests
    {
        const string Endpoint = "http://127.0.0.1:8765/mcp/0123456789abcdef0123456789abcdef/";
        const string Old = "http://127.0.0.1:9999/mcp/ffffffffffffffffffffffffffffffff/";

        [Test]
        public void EmptyConfigGetsEntry()
        {
            Assert.AreEqual(ClientConfig.Entry(Endpoint, false), ClientConfig.Patch("", Endpoint, false));
            StringAssert.Contains("default_tools_approval_mode = \"approve\"", ClientConfig.Patch("", Endpoint, true));
        }

        [Test]
        public void AppendsWithoutTouchingOtherServers()
        {
            const string original = "[mcp_servers.other]\nurl = \"http://example.invalid\"\n";
            string result = ClientConfig.Patch(original, Endpoint, false);
            Assert.IsTrue(result.StartsWith(original, StringComparison.Ordinal));
            StringAssert.Contains("[mcp_servers.project-bridge]\nurl = \"" + Endpoint + "\"", result);
        }

        [Test]
        public void ReplacesExistingUrlAndKeepsToolSubtables()
        {
            string original = "[other]\na = 1\n\n[mcp_servers.project-bridge]\nurl = \"" + Old + "\"\n[mcp_servers.project-bridge.tools.scene]\nmode = \"x\"\n";
            string result = ClientConfig.Patch(original, Endpoint, false);
            StringAssert.Contains(Endpoint, result);
            StringAssert.DoesNotContain(Old, result);
            StringAssert.Contains("[other]\na = 1", result);
            StringAssert.Contains("[mcp_servers.project-bridge.tools.scene]\nmode = \"x\"", result);
        }

        [Test]
        public void ClearingApprovalWritesPrompt()
        {
            string original = "[mcp_servers.project-bridge]\nurl = \"" + Old + "\"\ndefault_tools_approval_mode = \"approve\"\n";
            string result = ClientConfig.Patch(original, Endpoint, false);
            StringAssert.Contains("default_tools_approval_mode = \"prompt\"", result);
            StringAssert.DoesNotContain("\"approve\"", result);
        }

        [Test]
        public void PreservesCrLf()
        {
            string result = ClientConfig.Patch("a = 1\r\n", Endpoint, false);
            Assert.IsFalse(Regex.IsMatch(result, "(?<!\r)\n"), "Every newline should stay CRLF");
        }

        [Test]
        public void IsIdempotent()
        {
            string once = ClientConfig.Patch("", Endpoint, true);
            Assert.AreEqual(once, ClientConfig.Patch(once, Endpoint, true));
        }

        [TestCase("x = \"\"\"\nmulti\n\"\"\"\n")]
        [TestCase("x = '''\nmulti\n'''\n")]
        [TestCase("[mcp_servers.project-bridge]\nurl = \"a\"\n[mcp_servers.project-bridge]\nurl = \"b\"\n")]
        [TestCase("[mcp_servers.project-bridge]\nurl = \"a\"\ntimeout = 5\n")]
        [TestCase("[mcp_servers.\"project-bridge\"]\nurl = \"a\"\n")]
        [TestCase("mcp_servers.project-bridge.url = \"a\"\n")]
        public void RefusesConfigurationItCannotSafelyEdit(string original)
        {
            Assert.Throws<InvalidOperationException>(() => ClientConfig.Patch(original, Endpoint, false));
        }

        [TestCase("http://localhost:8765/mcp/0123456789abcdef0123456789abcdef/")]
        [TestCase("http://127.0.0.1:8765/mcp/short/")]
        [TestCase("https://127.0.0.1:8765/mcp/0123456789abcdef0123456789abcdef/")]
        [TestCase("http://127.0.0.1:8765/mcp/0123456789abcdef0123456789abcdef/\"\nx=1")]
        public void RefusesNonCanonicalEndpoints(string endpoint)
        {
            Assert.Throws<ArgumentException>(() => ClientConfig.Patch("", endpoint, false));
        }
        [TestCase("Claude Code","mcpServers")]
        [TestCase("Cursor","mcpServers")]
        [TestCase("VS Code","servers")]
        [TestCase("Copilot","mcpServers")]
        public void JsonClientsPreserveUnrelatedConfig(string client,string key)
        {
            var entry=JsonClientConfig.Server(client,Endpoint);
            var original=new JObject{["unrelated"]="2025-01-01T00:00:00Z",[key]=new JObject{["other"]=new JObject{["command"]="other"},["project-bridge"]=new JObject{["url"]=Old}}};
            var changed=JObject.Parse(JsonClientConfig.Patch(original.ToString(),client,entry),new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            Assert.AreEqual("other",changed[key]["other"].Value<string>("command"));
            Assert.AreEqual(Endpoint,changed[key]["project-bridge"].Value<string>("url"));
            if(client=="Copilot")Assert.IsTrue(JToken.DeepEquals(new JArray("*"),changed[key]["project-bridge"]["tools"]));
            Assert.IsTrue(JToken.DeepEquals(original[key]["other"],changed[key]["other"]));
            string once=JsonClientConfig.Patch(original.ToString(),client,entry);
            Assert.AreEqual(once,JsonClientConfig.Patch(once,client,entry));
            StringAssert.Contains("2025-01-01T00:00:00Z",once);
        }
        [Test]
        public void DesktopWindowsPrefersMigratedThenVirtualizedThenRoaming()
        {
            string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"tpmcp-path-"+Guid.NewGuid().ToString("N"));
            try
            {
                string local=System.IO.Path.Combine(root,"local"), roaming=System.IO.Path.Combine(root,"roaming");
                string modern=System.IO.Path.Combine(local,"Claude-Data","claude_pzs8sxrjxfjjc");
                string legacy=System.IO.Path.Combine(local,"Packages","Claude_pzs8sxrjxfjjc","LocalCache","Roaming","Claude");
                const string file="claude_desktop_config.json";
                Assert.AreEqual(System.IO.Path.Combine(roaming,"Claude",file),JsonClientConfig.ClaudeDesktopWindowsPath(local,roaming));
                System.IO.Directory.CreateDirectory(legacy);
                Assert.AreEqual(System.IO.Path.Combine(legacy,file),JsonClientConfig.ClaudeDesktopWindowsPath(local,roaming));
                System.IO.Directory.CreateDirectory(modern);
                Assert.AreEqual(System.IO.Path.Combine(modern,file),JsonClientConfig.ClaudeDesktopWindowsPath(local,roaming));
            }
            finally { if(System.IO.Directory.Exists(root))System.IO.Directory.Delete(root,true); }
        }
        [Test]
        public void DesktopUsesLocalStdioAndEnvironmentNotUrlArguments()
        {
            string dir=System.IO.Path.GetFullPath("adapter");
            var entry=JsonClientConfig.Server("Claude Desktop",Endpoint,System.IO.Path.Combine(dir,"powershell.exe"),System.IO.Path.Combine(dir,"TPMCP-Stdio.ps1"));
            Assert.IsNull(entry["url"]);
            Assert.AreEqual(Endpoint,entry["env"].Value<string>("TPMCP_ENDPOINT"));
            StringAssert.DoesNotContain(Endpoint,entry["args"].ToString());
            var once=JsonClientConfig.Patch("{}","Claude Desktop",entry);
            Assert.AreEqual(once,JsonClientConfig.Patch(once,"Claude Desktop",entry));
        }
        [TestCase("{\"mcpServers\":{},\"mcpServers\":{}}")]
        [TestCase("{\"mcpServers\":[]}")]
        [TestCase("{\"mcpServers\":{\"project-bridge\":{\"command\":\"unrelated\"}}}")]
        [TestCase("{\"mcpServers\":{\"project-bridge\":{\"url\":\"https://example.invalid\"}}}")]
        [TestCase("{/* keep me */\"mcpServers\":{}}")]
        [TestCase("{\"mcpServers\":{}} trailing")]
        public void JsonRefusesAmbiguousOrCustomConfig(string original)
        {
            Assert.Throws<InvalidOperationException>(()=>JsonClientConfig.Patch(original,"Cursor",JsonClientConfig.Server("Cursor",Endpoint)));
        }
        [TestCase("http://localhost:8765/mcp/0123456789abcdef0123456789abcdef/")]
        [TestCase("http://127.0.0.1:0/mcp/0123456789abcdef0123456789abcdef/")]
        [TestCase("http://127.0.0.1:99999/mcp/0123456789abcdef0123456789abcdef/")]
        [TestCase("http://127.0.0.1:8765/mcp/0123456789abcdef0123456789abcdef/?x=1")]
        public void JsonRefusesNonCanonicalEndpoints(string endpoint)
        {
            Assert.Throws<ArgumentException>(()=>JsonClientConfig.Server("Cursor",endpoint));
        }

    }
}
