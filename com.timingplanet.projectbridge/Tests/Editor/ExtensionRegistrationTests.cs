using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Fixture methods deliberately carry NO [BridgeTool] attribute, so TypeCache discovery never exposes them
    // as live tools. Attribute instances are constructed directly and passed to the pure registration code.
    public static class ExtensionFixtures
    {
        public static string Good(string json) => "{}";
        public static string Good2(string json) => "{}";
        public static int WrongReturn(string json) => 0;
        public static string TwoArgs(string a, string b) => "{}";
        internal static string Hidden(string json) => "{}";
    }
    public class ExtensionInstanceFixture { public string Instance(string json) => "{}"; }

    public class ExtensionRegistrationTests
    {
        const string Schema = "{\"type\":\"object\",\"properties\":{\"count\":{\"type\":\"integer\"},\"mode\":{\"enum\":[\"a\",\"b\"]}},\"required\":[\"count\"],\"additionalProperties\":false}";
        static MethodInfo M(string name) => typeof(ExtensionFixtures).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        static BridgeToolAttribute A(string name, string schema = Schema, string description = "Test tool") => new BridgeToolAttribute(name, description, schema);

        [Test]
        public void ValidDeclarationProducesMarkedDefinition()
        {
            var def = BridgeExtensions.Definition(M("Good"), A("ext_ok_1"));
            Assert.AreEqual("ext_ok_1", def.Value<string>("name"));
            StringAssert.Contains("not sandboxed", def.Value<string>("description"));
            Assert.AreEqual("object", def["inputSchema"].Value<string>("type"));
        }

        [TestCase("ok")]
        [TestCase("ext_")]
        [TestCase("ext_Upper")]
        [TestCase("ext-dash")]
        [TestCase("scene")]
        public void RejectsInvalidNames(string name)
        {
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("Good"), A(name)));
        }

        [Test]
        public void RejectsWrongSignatures()
        {
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("WrongReturn"), A("ext_x")));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("TwoArgs"), A("ext_x")));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("Hidden"), A("ext_x")));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(typeof(ExtensionInstanceFixture).GetMethod("Instance"), A("ext_x")));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("Good"), null));
        }

        [TestCase("{\"type\":\"object\",\"properties\":{}}")]
        [TestCase("{\"type\":\"object\",\"properties\":{},\"additionalProperties\":true}")]
        [TestCase("{\"type\":\"array\",\"properties\":{},\"additionalProperties\":false}")]
        [TestCase("{\"type\":\"object\",\"additionalProperties\":false}")]
        [TestCase("{\"type\":\"object\",\"properties\":{\"a\":{}},\"required\":[\"b\"],\"additionalProperties\":false}")]
        [TestCase("{\"type\":\"object\",\"properties\":{\"a\":{}},\"required\":\"a\",\"additionalProperties\":false}")]
        [TestCase("{\"type\":\"object\",\"properties\":{\"a\":1},\"additionalProperties\":false}")]
        [TestCase("{\"type\":\"object\",\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}")]
        [TestCase("not json")]
        [TestCase("")]
        public void RejectsInvalidSchemas(string schema)
        {
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("Good"), A("ext_x", schema)));
        }

        [Test]
        public void RejectsMissingDescription()
        {
            Assert.Throws<ArgumentException>(() => BridgeExtensions.Definition(M("Good"), A("ext_x", Schema, " ")));
        }

        [Test]
        public void DuplicatesAreExcludedAndAllDeclarationsReported()
        {
            var entries = new Dictionary<string, BridgeExtensions.Entry>(StringComparer.Ordinal);
            var problems = new List<string>();
            var candidates = new[]
            {
                new KeyValuePair<MethodInfo, BridgeToolAttribute>(M("Good"), A("ext_dup")),
                new KeyValuePair<MethodInfo, BridgeToolAttribute>(M("Good2"), A("ext_dup")),
                new KeyValuePair<MethodInfo, BridgeToolAttribute>(M("Good"), A("ext_solo")),
                new KeyValuePair<MethodInfo, BridgeToolAttribute>(M("WrongReturn"), A("ext_bad")),
            };
            BridgeExtensions.Register(candidates, entries, problems);
            CollectionAssert.AreEquivalent(new[] { "ext_solo" }, entries.Keys.ToArray());
            Assert.AreEqual(2, problems.Count);
            var duplicate = problems.Single(p => p.Contains("Duplicate"));
            StringAssert.Contains("ext_dup", duplicate);
            StringAssert.Contains("ExtensionFixtures.Good", duplicate);
            StringAssert.Contains("ExtensionFixtures.Good2", duplicate);
            var bad = problems.Single(p => p.Contains("WrongReturn"));
            StringAssert.Contains("[ext_bad]", bad);
        }

        [Test]
        public void ArgumentValidationMatchesDeclaredSchema()
        {
            var schema = JObject.Parse(Schema);
            Assert.DoesNotThrow(() => BridgeExtensions.ValidateArguments(schema, new JObject { ["count"] = 1, ["mode"] = "a" }));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.ValidateArguments(schema, new JObject()));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.ValidateArguments(schema, new JObject { ["count"] = JValue.CreateNull() }));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.ValidateArguments(schema, new JObject { ["count"] = "1" }));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.ValidateArguments(schema, new JObject { ["count"] = 1, ["extra"] = true }));
            Assert.Throws<ArgumentException>(() => BridgeExtensions.ValidateArguments(schema, new JObject { ["count"] = 1, ["mode"] = "c" }));
        }
    }
}
