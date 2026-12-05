using System;
using System.Net;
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
            Assert.AreEqual(3, json["by_source"]["wake"].Value<int>("count"));
            Assert.AreEqual(1, json["by_source"]["update"].Value<int>("count"));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LatencyWindow(0));
        }
    }
}
