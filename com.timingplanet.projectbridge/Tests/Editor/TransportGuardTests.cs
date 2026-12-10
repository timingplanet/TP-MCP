using System;
using System.Net;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    public class TransportGuardTests
    {
        const int Port = 8765;

        [TestCase("127.0.0.1:8765")]
        [TestCase("localhost:8765")]
        [TestCase("LocalHost:8765")]
        public void AdmitsLoopbackHostNames(string host)
        {
            Assert.IsNull(RequestGuard.Reject(IPAddress.Loopback, host, null, Port));
            Assert.IsNull(RequestGuard.Reject(IPAddress.IPv6Loopback, host, "", Port));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("127.0.0.1")]
        [TestCase("localhost")]
        [TestCase("127.0.0.1:8766")]
        [TestCase("127.0.0.1:08765")]
        [TestCase("attacker.example:8765")]
        [TestCase("localhost.attacker.example:8765")]
        [TestCase("127.0.0.1.nip.io:8765")]
        [TestCase("[::1]:8765")]
        [TestCase("0.0.0.0:8765")]
        public void RejectsOtherHostsIncludingRebindingNames(string host)
        {
            Assert.AreEqual(RequestGuard.HostMismatch, RequestGuard.Reject(IPAddress.Loopback, host, null, Port));
        }

        [Test]
        public void RejectsBrowserOriginsEvenWithValidHost()
        {
            Assert.AreEqual(RequestGuard.BrowserOrigin, RequestGuard.Reject(IPAddress.Loopback, "127.0.0.1:8765", "http://127.0.0.1:8765", Port));
            Assert.AreEqual(RequestGuard.BrowserOrigin, RequestGuard.Reject(IPAddress.Loopback, "localhost:8765", "null", Port));
        }

        [Test]
        public void RejectsNonLoopbackFirst()
        {
            Assert.AreEqual(RequestGuard.NonLoopback, RequestGuard.Reject(IPAddress.Parse("192.168.1.20"), "127.0.0.1:8765", null, Port));
            Assert.AreEqual(RequestGuard.NonLoopback, RequestGuard.Reject(null, "127.0.0.1:8765", null, Port));
        }

        [Test]
        public void DiagnosticBodyNeverEchoesRequestData()
        {
            var body = RequestGuard.Body(RequestGuard.HostMismatch, Port);
            Assert.AreEqual("host_mismatch", body.Value<string>("reason"));
            StringAssert.Contains("http://127.0.0.1:8765/mcp/<token>/", body.Value<string>("hint"));
            StringAssert.DoesNotContain("attacker", body.ToString());
        }

        [TestCase("application/json",true)]
        [TestCase("Application/JSON; charset=UTF-8",true)]
        [TestCase("application/json; charset=\"utf-8\"",true)]
        [TestCase("application/json; charset=iso-8859-1",false)]
        [TestCase("application/jsonx",false)]
        [TestCase("text/plain",false)]
        [TestCase(null,false)]
        public void AcceptsOnlyJsonMediaType(string value,bool expected)
        {
            Assert.AreEqual(expected,RequestGuard.IsJsonContentType(value));
        }

        // Unity's bundled NUnit lacks asynchronous exception assertions. The production
        // reader uses ConfigureAwait(false), so bounded synchronous waits do not
        // depend on pumping the editor synchronization context.
        [Test]
        public void ReadsBoundedUtf8Body()
        {
            using(var stream=new MemoryStream(Encoding.UTF8.GetBytes("test")))
                Assert.AreEqual("test",RequestGuard.ReadBody(stream,4,TimeSpan.FromSeconds(2)).GetAwaiter().GetResult());
        }

        [Test]
        public void RejectsOversizedAndMalformedUtf8()
        {
            using(var stream=new MemoryStream(new byte[]{1,2,3}))
                Assert.Throws<InvalidDataException>(()=>RequestGuard.ReadBody(stream,2,TimeSpan.FromSeconds(2)).GetAwaiter().GetResult());
            using(var stream=new MemoryStream(new byte[]{0xc3,0x28}))
                Assert.Throws<DecoderFallbackException>(()=>RequestGuard.ReadBody(stream,4,TimeSpan.FromSeconds(2)).GetAwaiter().GetResult());
        }

        private sealed class StalledStream : MemoryStream
        {
            internal readonly TaskCompletionSource<int> PendingRead=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken cancellationToken)=>PendingRead.Task;
        }
        [Test]
        public void StalledBodyTimesOutWithoutAwaitingRead()
        {
            using(var stream=new StalledStream())
            {
                try
                {
                    Assert.Throws<TimeoutException>(()=>RequestGuard.ReadBody(stream,1024,TimeSpan.FromMilliseconds(50)).GetAwaiter().GetResult());
                    Assert.IsFalse(stream.PendingRead.Task.IsCompleted);
                }
                finally { stream.PendingRead.TrySetResult(0); }
            }
        }

        [Test]
        public void LatencyWindowSummarizesBoundedSamples()
        {
            var window = new LatencyWindow(4);
            Assert.AreEqual(0, window.ToJson().Value<int>("samples"));
            window.Add(10, "update"); window.Add(30, "wake"); window.Add(20, "wake");
            window.Add(5000, "update"); window.Add(double.NaN, "wake"); // evicts the first sample
            var json = window.ToJson();
            Assert.AreEqual(4, json.Value<int>("samples"));
            Assert.AreEqual(5, json.Value<long>("total_observed"));
            Assert.AreEqual(0.0, json.Value<double>("last_ms"));
            Assert.AreEqual("wake", json.Value<string>("last_source"));
            Assert.AreEqual(5000.0, json.Value<double>("max_ms"));
            Assert.AreEqual(1, json.Value<int>("over_1000_ms"));
            Assert.AreEqual(20.0, json.Value<double>("median_ms"));
            Assert.AreEqual(5000.0,json.Value<double>("p95_ms"));
            Assert.AreEqual(1262.5,json.Value<double>("mean_ms"));
            Assert.AreEqual(30.0,json["by_source"]["wake"].Value<double>("p95_ms"));
            Assert.AreEqual(3, json["by_source"]["wake"].Value<int>("count"));
            Assert.AreEqual(1, json["by_source"]["update"].Value<int>("count"));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LatencyWindow(0));
        }
    }
}
