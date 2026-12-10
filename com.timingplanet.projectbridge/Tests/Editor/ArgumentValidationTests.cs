using System;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace TimingPlanet.ProjectBridge.Tests
{
    // Every ToolCatalog.Call case below fails validation before dispatch, so nothing in the project is touched.
    public class ArgumentValidationTests
    {
        static JObject Spec(string json) => JObject.Parse(json);

        [Test]
        public void OperationStatusMayListRecentButNestedRequestIdsAreRejected()
        {
            Assert.DoesNotThrow(()=>ToolCatalog.ValidateBuiltInCall("project",new JObject{["action"]="operation_status"}));
            Assert.DoesNotThrow(()=>ToolCatalog.ValidateBuiltInCall("project",new JObject{["action"]="context"}));
            Assert.DoesNotThrow(()=>ToolCatalog.ValidateBuiltInCall("project",new JObject{["action"]="schema",["index_only"]=true}));
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateBuiltInCall("gameobject",new JObject{["action"]="inspect",["id"]=1,["request_id"]=new string('a',32)}));
        }
        [Test]
        public void AvatarActionRequirementsRejectMissingInputs()
        {
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateBuiltInCall("expressions",new JObject{["action"]="compare_parameters",["path"]="Assets/A.asset"}));
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateBuiltInCall("animation",new JObject{["action"]="binding_audit",["path"]="Assets/A.anim"}));
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateBuiltInCall("expressions",new JObject{["action"]="remove",["path"]="Assets/A.asset",["name"]="A"}));
        }
        [Test]
        public void ActionContractsOnlyReferenceDeclaredToolArguments()
        {
            foreach(var rule in DeveloperWorkflowPolicy.ActionRequirements().Properties())
            {
                string tool=rule.Name.Split('.')[0];
                foreach(string group in ((JArray)rule.Value).Values<string>())
                    foreach(string key in group.Split('|'))
                        Assert.IsTrue(ToolCatalog.HasToolArgument(tool,key.TrimEnd('?')),rule.Name+": "+key);
            }
        }
        [Test]
        public void AcceptsMatchingScalarTypes()
        {
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue("x"), Spec("{\"type\":\"string\"}"), "s"));
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue(3), Spec("{\"type\":\"integer\"}"), "i"));
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue(3), Spec("{\"type\":\"number\"}"), "n"));
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue(2.5), Spec("{\"type\":\"number\"}"), "n"));
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue(true), Spec("{\"type\":\"boolean\"}"), "b"));
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JObject(), Spec("{\"type\":\"object\"}"), "o"));
        }

        [Test]
        public void RejectsStringCoercionAndNulls()
        {
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JValue("5"), Spec("{\"type\":\"integer\"}"), "i"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JValue("true"), Spec("{\"type\":\"boolean\"}"), "b"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JValue(2.5), Spec("{\"type\":\"integer\"}"), "i"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(JValue.CreateNull(), Spec("{\"type\":\"string\"}"), "s"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JArray(), Spec("{\"type\":\"object\"}"), "o"));
        }

        [Test]
        public void RejectsOutOfRangeIntegerBeforeDispatch()
        {
            var spec=Spec("{\"type\":\"integer\",\"minimum\":-2147483648,\"maximum\":2147483647}");
            Assert.DoesNotThrow(()=>ToolCatalog.ValidateArgument(new JValue((long)int.MaxValue+1),Spec("{\"type\":\"integer\"}"),"long_value"));
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateArgument(new JValue((long)int.MaxValue+1),spec,"id"));
            Assert.Throws<ArgumentException>(()=>ToolCatalog.ValidateArgument(new JValue((long)int.MinValue-1),spec,"id"));
        }
        [Test]
        public void BatchPreflightRejectsMalformedLaterItemWithoutExecuting()
        {
            var calls=new JArray(
                new JObject{["tool"]="gameobject",["arguments"]=new JObject{["action"]="create",["name"]="MustNotBeCreated"}},
                new JObject{["tool"]="gameobject",["arguments"]=new JObject{["action"]="inspect",["id"]="not_an_integer"}});
            var result=WorkflowOps.Batch(new JObject{["calls"]=calls});
            Assert.AreEqual(0,result.Value<int>("completed"));
            Assert.AreEqual(1,result["errors"][0].Value<int>("index"));
        }
        [Test]
        public void EnforcesEnumsAndArrayBounds()
        {
            var choice = Spec("{\"type\":\"string\",\"enum\":[\"a\",\"b\"]}");
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JValue("a"), choice, "c"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JValue("c"), choice, "c"));
            var vec = Spec("{\"type\":\"array\",\"items\":{\"type\":\"number\"},\"minItems\":3,\"maxItems\":3}");
            Assert.DoesNotThrow(() => ToolCatalog.ValidateArgument(new JArray(1, 2.5, 3), vec, "v"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JArray(1, 2), vec, "v"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JArray(1, 2, 3, 4), vec, "v"));
            Assert.Throws<ArgumentException>(() => ToolCatalog.ValidateArgument(new JArray(1, "2", 3), vec, "v"));
        }
    }
}
