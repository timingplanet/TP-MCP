using System;
using System.Net;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    // Pure transport admission checks. No Unity API: safe on HTTP worker threads and in EditMode tests.
    internal static class RequestGuard
    {
        internal const string NonLoopback = "non_loopback_client";
        internal const string BrowserOrigin = "browser_origin";
        internal const string HostMismatch = "host_mismatch";

        // Returns null when admitted, otherwise a stable reason code.
        // The listener itself binds only 127.0.0.1. Accepting "localhost" here does not widen
        // reachability or weaken DNS-rebinding protection: a rebinding page sends its own
        // attacker-controlled host name, never "localhost" or "127.0.0.1".
        internal static string Reject(IPAddress remote, string host, string origin, int port)
        {
            if (remote == null || !IPAddress.IsLoopback(remote)) return NonLoopback;
            if (!string.IsNullOrEmpty(origin)) return BrowserOrigin;
            if (!AllowedHost(host, port)) return HostMismatch;
            return null;
        }

        internal static bool AllowedHost(string host, int port)
        {
            if (string.IsNullOrEmpty(host) || port < 1 || port > 65535) return false;
            string suffix = ":" + port;
            return string.Equals(host, "127.0.0.1" + suffix, StringComparison.Ordinal)
                || string.Equals(host, "localhost" + suffix, StringComparison.OrdinalIgnoreCase);
        }

        // Diagnostic body for 403 responses. Never echoes request headers, paths or tokens.
        internal static JObject Body(string reason, int port)
        {
            string hint;
            switch (reason)
            {
                case NonLoopback: hint = "TP-MCP accepts connections from this computer only."; break;
                case BrowserOrigin: hint = "Browser-originated requests are rejected to protect the local editor. Use an MCP client, not a web page."; break;
                case HostMismatch: hint = "Use the endpoint exactly as copied from TP-MCP Control Center > Connections: http://127.0.0.1:" + port + "/mcp/<token>/ . Check the port, and do not route the request through a proxy."; break;
                default: hint = "Request rejected."; break;
            }
            return new JObject { ["error"] = "forbidden", ["reason"] = reason ?? "unknown", ["hint"] = hint };
        }
    }
}
