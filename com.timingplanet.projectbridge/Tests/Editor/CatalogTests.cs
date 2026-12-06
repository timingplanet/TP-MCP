using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Needs the full Unity-backed catalog. Each Call case fails validation before dispatch.
    public class CatalogTests
    {
        [TestCase("UnityEngine.dll", true)]
        [TestCase("UnityEngine.CoreModule.dll", false)]
        [TestCase("UnityEditor.dll", false)]
        public void TrustedCodeExcludesOnlyLegacyEngineAggregate(string path, bool legacy)
        {
            Assert.AreEqual(legacy, AdvancedCode.IsLegacyEngineReference(path));
        }

        [Test]
        public void OptionalLightingEnumUsesInstalledOptionIndices()
        {
            Assert.AreEqual(1, OptionalLightingOps.EnumIndex(new JValue(1), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue(-1), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue(2), 2));
            Assert.Throws<ArgumentException>(() => OptionalLightingOps.EnumIndex(new JValue("1"), 2));
        }

        [Test]
        public void CallRejectsBadArgumentsBeforeDispatch()
        {
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("console", new JObject { ["limit"] = "5" }));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("console", new JObject { ["not_a_field"] = 1 }));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("batch", new JObject()));
            Assert.Throws<ArgumentException>(() => ToolCatalog.Call("gameobject", new JObject { ["action"] = "explode" }));
        }

        [Test]
        public void BuiltInCatalogHas35StrictObjectSchemas()
        {
            var builtIns = ToolCatalog.Describe().OfType<JObject>().Where(t => ToolCatalog.IsBuiltIn(t.Value<string>("name"))).ToArray();
            Assert.AreEqual(35, builtIns.Length);
            Assert.AreEqual(35, builtIns.Select(t => t.Value<string>("name")).Distinct().Count());
            foreach (var tool in builtIns)
            {
                var schema = (JObject)tool["inputSchema"];
                Assert.AreEqual("object", schema.Value<string>("type"), tool.Value<string>("name"));
                Assert.AreEqual(false, schema.Value<bool>("additionalProperties"), tool.Value<string>("name"));
                Assert.IsInstanceOf<JObject>(schema["properties"], tool.Value<string>("name"));
                Assert.IsFalse(string.IsNullOrWhiteSpace(tool.Value<string>("description")), tool.Value<string>("name"));
            }
        }

        [TestCase("queued", false, false, false, 1000, "canceled_before_dispatch")]
        [TestCase("dispatching", false, false, false, 1000, "dispatching")]
        [TestCase("awaiting_activity", false, false, false, 119, "awaiting_activity")]
        [TestCase("awaiting_activity", false, false, false, 121, "no_activity_observed")]
        [TestCase("awaiting_activity", true, false, false, 121, "running")]
        [TestCase("running", false, true, false, 1, "idle_without_completion_event")]
        [TestCase("running", false, true, true, 1, "completion_event_observed")]
        [TestCase("running", true, true, true, 1, "running")]
        [TestCase("running", null, true, true, 121, "busy_state_unknown")]
        [TestCase("reviewed_unknown", false, false, false, 1000, "reviewed_unknown")]
        [TestCase("queued", false, false, false, 29, "queued")]
        [TestCase("queued", false, false, false, 30, "canceled_before_dispatch")]
        public void BakeryObservationNeverInventsCompletion(string state,bool? busy,bool sawRunning,bool completion,int elapsed,string expected)
        {
            Assert.AreEqual(expected,OptionalLightingOps.ObserveBakery(state,busy,sawRunning,completion,elapsed));
        }

        [Test]
        public void AstralCompatibilityOptionsAreAdvertised()
        {
            var tools=ToolCatalog.Describe().OfType<JObject>().ToDictionary(t=>t.Value<string>("name"));
            Assert.IsTrue(tools["component"]["inputSchema"]["properties"]["response_detail"]["enum"].Values<string>().Contains("full"));
            Assert.IsTrue(tools["material"]["inputSchema"]["properties"]["response_detail"]["enum"].Values<string>().Contains("compact"));
            Assert.IsTrue(tools["probuilder"]["inputSchema"]["properties"]["pivot_mode"]["enum"].Values<string>().Contains("arc_center"));
            Assert.IsTrue(tools["vrchat_world"]["inputSchema"]["properties"]["action"]["enum"].Values<string>().Contains("set_spawns"));
        }

        [Test]
        public void ScriptExpiryIsBoundedAndNeverRequiresSourceChanges()
        {
            var now=new DateTime(2026,12,6,0,0,0,DateTimeKind.Utc);
            Assert.IsFalse(ScriptImports.Expired(now.AddSeconds(-29).ToString("o"),now,30));
            Assert.IsTrue(ScriptImports.Expired(now.AddSeconds(-30).ToString("o"),now,30));
            Assert.IsTrue(ScriptImports.Expired("invalid",now,30));
            Assert.IsFalse(ScriptImports.Expired(now.AddSeconds(-59).ToString("o"),now,60));
            Assert.IsTrue(ScriptImports.Expired(now.AddSeconds(-60).ToString("o"),now,60));
        }

        [Test]
        public void LightingDescriptionPointsToEnvironmentBake()
        {
            var lighting = ToolCatalog.Describe().OfType<JObject>().Single(t => t.Value<string>("name") == "lighting");
            StringAssert.Contains("environment.start_bake", lighting.Value<string>("description"));
        }
    }
}
