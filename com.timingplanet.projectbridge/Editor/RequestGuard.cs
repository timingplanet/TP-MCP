using System;
using System.Net;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

        internal static bool IsJsonContentType(string contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType)) return false;
            var parts=contentType.Split(';');
            if (!string.Equals(parts[0].Trim(),"application/json",StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var parameter in parts)
            {
                int equals=parameter.IndexOf('=');
                if(equals>=0&&string.Equals(parameter.Substring(0,equals).Trim(),"charset",StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(parameter.Substring(equals+1).Trim().Trim('"'),"utf-8",StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        // One total body deadline, not a per-chunk timeout. The caller aborts the HTTP context
        // on expiry; observe any late read fault without waiting for a stalled peer.
        internal static async Task<string> ReadBody(Stream stream,int maxBytes,TimeSpan timeout)
        {
            if(stream==null)throw new ArgumentNullException(nameof(stream));
            if(maxBytes<1||timeout<=TimeSpan.Zero)throw new ArgumentOutOfRangeException();
            using(var buffer=new MemoryStream())
            using(var deadlineCancellation=new CancellationTokenSource())
            {
                Task deadline=Task.Delay(timeout,deadlineCancellation.Token);
                try
                {
                    var bytes=new byte[8192];
                    while(true)
                    {
                        if(deadline.IsCompleted)throw new TimeoutException("Request body deadline expired");
                        var read=stream.ReadAsync(bytes,0,bytes.Length);
                        if(await Task.WhenAny(read,deadline).ConfigureAwait(false)!=read||deadline.IsCompleted)
                        {
                            _=read.ContinueWith(t=>{var ignored=t.Exception;},CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                            throw new TimeoutException("Request body deadline expired");
                        }
                        int count=await read.ConfigureAwait(false);
                        if(count==0)break;
                        if(buffer.Length+count>maxBytes)throw new InvalidDataException("Request body exceeds size limit");
                        buffer.Write(bytes,0,count);
                    }
                    return new UTF8Encoding(false,true).GetString(buffer.ToArray());
                }
                finally { deadlineCancellation.Cancel(); }
            }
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
