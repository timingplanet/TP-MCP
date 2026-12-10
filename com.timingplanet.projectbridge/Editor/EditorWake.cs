using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace TimingPlanet.ProjectBridge
{
    // Event-driven wake-up for queued MCP requests while Unity is unfocused or throttled.
    // Request() may be called from HTTP worker threads and makes no Unity API calls.
    // No idle polling, repainting or preference changes: each request posts at most
    // one coalesced main-thread callback plus one Windows thread message.
    internal static class EditorWake
    {
        private static SynchronizationContext context;
        private static Action drain;
        private static bool native;
        private static uint threadId;
        private static int posted;
        private static int deferredArmed,stopped;
        private static readonly Timer DeferredTimer = new Timer(_ => { Interlocked.Exchange(ref deferredArmed, 0); Request(); }, null, Timeout.Infinite, Timeout.Infinite);

        // Main-thread callers arm a single wake while deferred work exists. No idle polling.
        internal static void RequestDeferred()
        {
            if(Volatile.Read(ref stopped)!=0)return;
            if (Interlocked.Exchange(ref deferredArmed, 1) == 0)try{DeferredTimer.Change(250, Timeout.Infinite);}catch(ObjectDisposedException){Interlocked.Exchange(ref deferredArmed,0);}
        }
        internal static void StopDeferred(){if(Interlocked.Exchange(ref stopped,1)==0)DeferredTimer.Dispose();}
        private static int callbacks, nativePosts, nativeFailures;
        private static readonly SendOrPostCallback Callback = OnCallback;

        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);

        // Main thread only (InitializeOnLoad). The captured context is Unity's main-thread context.
        internal static void Initialize(Action drainOnMainThread)
        {
            drain = drainOnMainThread;
            context = SynchronizationContext.Current;
            native = false;
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                try { threadId = GetCurrentThreadId(); native = threadId != 0; } catch { native = false; }
            }
        }

        // Any thread. No Unity API.
        internal static void Request()
        {
            if(Volatile.Read(ref stopped)!=0)return;
            var ctx = Volatile.Read(ref context);
            bool wakeNative=ctx==null;
            if (ctx != null && Interlocked.Exchange(ref posted, 1) == 0)
            {
                wakeNative=true;
                try { ctx.Post(Callback, null); } catch { Volatile.Write(ref posted, 0); }
            }
            if (native && wakeNative)
            {
                // WM_NULL (0) carries no meaning; it only ends an idle message wait on the editor thread.
                try { if (PostThreadMessage(threadId, 0, IntPtr.Zero, IntPtr.Zero)) Interlocked.Increment(ref nativePosts); else Interlocked.Increment(ref nativeFailures); }
                catch { Interlocked.Increment(ref nativeFailures); native = false; }
            }
        }

        private static void OnCallback(object _)
        {
            Volatile.Write(ref posted, 0);
            if(Volatile.Read(ref stopped)!=0)return;
            Interlocked.Increment(ref callbacks);
            try { drain?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
        }

        internal static JObject Describe() => new JObject
        {
            ["main_thread_callback"] = Volatile.Read(ref context) != null,
            ["windows_thread_message"] = native,
            ["callbacks_run"] = Volatile.Read(ref callbacks),
            ["thread_messages_posted"] = Volatile.Read(ref nativePosts),
            ["thread_message_failures"] = Volatile.Read(ref nativeFailures),
            ["note"] = "Event-driven HTTP wake and pending-job-only timer; no idle polling or preference changes. Compare queue_wait_ms by source to judge effectiveness."
        };
    }

    // Bounded queue-wait evidence: time from HTTP enqueue to main-thread execution start.
    // Not thread-safe by design; touch only on the Unity main thread.
    internal sealed class LatencyWindow
    {
        private readonly double[] values;
        private readonly string[] sources;
        private int next, count;
        private long total;
        internal LatencyWindow(int capacity) { if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity)); values = new double[capacity]; sources = new string[capacity]; }
        internal int Count => count;
        internal void Add(double milliseconds, string source)
        {
            if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds < 0) milliseconds = 0;
            values[next] = milliseconds; sources[next] = source ?? "unknown";
            next = (next + 1) % values.Length; if (count < values.Length) count++; total++;
        }
        private int Index(int age) => ((next - 1 - age) % values.Length + values.Length) % values.Length;
        internal JObject ToJson()
        {
            var result = new JObject { ["samples"] = count, ["total_observed"] = total, ["window"] = values.Length };
            if (count == 0) { result["last_ms"] = JValue.CreateNull(); return result; }
            var recent = Enumerable.Range(0, count).Select(Index).ToArray();
            var sorted = recent.Select(i => values[i]).OrderBy(x => x).ToArray();
            result["last_ms"] = Math.Round(values[recent[0]], 1);
            result["last_source"] = sources[recent[0]];
            result["median_ms"] = Math.Round(sorted[(sorted.Length - 1) / 2], 1);
            result["max_ms"] = Math.Round(sorted[sorted.Length - 1], 1);
            result["p95_ms"]=Math.Round(sorted[(int)Math.Ceiling(sorted.Length*.95)-1],1);
            result["mean_ms"]=Math.Round(sorted.Average(),1);
            result["over_1000_ms"] = sorted.Count(x => x > 1000);
            var by = new JObject();
            foreach (var group in recent.GroupBy(i => sources[i]).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var g = group.Select(i => values[i]).OrderBy(x => x).ToArray();
                by[group.Key] = new JObject { ["count"] = g.Length, ["median_ms"] = Math.Round(g[(g.Length - 1) / 2], 1), ["p95_ms"]=Math.Round(g[(int)Math.Ceiling(g.Length*.95)-1],1), ["max_ms"] = Math.Round(g[g.Length - 1], 1) };
            }
            result["by_source"] = by;
            return result;
        }
    }
}
