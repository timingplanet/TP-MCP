using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Pure metadata parsing; no network access.
    public class ReleaseVersionTests
    {
        [TestCase("1.0.0", "0.20.1", 1)]
        [TestCase("0.20.1", "0.20.0", 1)]
        [TestCase("0.20.0", "0.20.0", 0)]
        [TestCase("v1.2.3", "1.2.3", 0)]
        [TestCase("0.10.0", "0.9.9", 1)]
        [TestCase("1.0.0-rc.1", "1.0.0", -1)]
        [TestCase("1.0.0-rc.2", "1.0.0-rc.1", 1)]
        [TestCase("1.0.0-rc.10", "1.0.0-rc.9", 1)]
        [TestCase("1.0.0-1", "1.0.0-alpha", -1)]
        [TestCase("1.0.0-alpha", "1.0.0-alpha.1", -1)]
        public void ComparesSemanticVersions(string a, string b, int expected)
        {
            Assert.AreEqual(expected, Math.Sign(ReleaseUpdates.Compare(a, b)));
            Assert.AreEqual(-expected, Math.Sign(ReleaseUpdates.Compare(b, a)));
        }

        [TestCase("1.0")]
        [TestCase("01.0.0")]
        [TestCase("1.0.0-01")]
        [TestCase("1.0.0+build")]
        [TestCase("")]
        [TestCase(null)]
        public void RejectsInvalidVersions(string bad)
        {
            Assert.Throws<ArgumentException>(() => ReleaseUpdates.Compare(bad, "1.0.0"));
        }

        static JObject Release(string tag, bool draft = false, bool prerelease = false, string url = null, string digest = null)
        {
            string version = tag.TrimStart('v');
            string name = "com.timingplanet.projectbridge-" + version + ".zip";
            return new JObject
            {
                ["tag_name"] = tag, ["draft"] = draft, ["prerelease"] = prerelease, ["body"] = "notes",
                ["assets"] = new JArray(new JObject
                {
                    ["name"] = name, ["state"] = "uploaded", ["size"] = 1234,
                    ["browser_download_url"] = url ?? ReleaseUpdates.Repository + "/releases/download/" + tag + "/" + name,
                    ["digest"] = digest ?? "sha256:" + new string('a', 64)
                })
            };
        }

        [TestCase("0.21.0", true)]
        [TestCase("v0.20.1", true)]
        [TestCase("1.0.0-rc.1", true)]
        [TestCase("1.0.0", false)]
        [TestCase("2.0.0", false)]
        [TestCase("bad", false)]
        public void PreviewDefaultMatchesInstalledVersion(string version, bool expected)
        {
            Assert.AreEqual(expected, ReleaseUpdates.IsPreviewVersion(version));
        }

        [Test]
        public void ParsesOnlyPublishedExactAssetsNewestFirst()
        {
            var raw = new JArray(
                Release("v0.20.0"),
                Release("v1.0.0"),
                Release("v1.1.0", draft: true),
                Release("v0.30.0", url: "https://example.invalid/evil.zip"),
                Release("v1.0.0"),
                Release("not-a-version"),
                Release("v0.21.0", digest: "md5:abc"));
            var parsed = ReleaseUpdates.ParseReleases(raw).OfType<JObject>().ToArray();
            CollectionAssert.AreEqual(new[] { "1.0.0", "0.21.0", "0.20.0" }, parsed.Select(x => x.Value<string>("version")).ToArray());
            Assert.AreEqual("", parsed[1].Value<string>("digest"), "Malformed digests are dropped, not trusted");
            Assert.IsFalse(parsed[0].Value<bool>("preview"));
            Assert.IsTrue(parsed[2].Value<bool>("preview"), "0.x releases are previews");
        }
    }
}
