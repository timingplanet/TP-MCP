using System;
using System.Text.RegularExpressions;
using NUnit.Framework;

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
    }
}
