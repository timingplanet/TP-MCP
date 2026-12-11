using NUnit.Framework;
using Newtonsoft.Json.Linq;
using TimingPlanet.ProjectBridge;

namespace TimingPlanet.ProjectBridge.Tests
{
    public class DeveloperWorkflowTests
    {
        [TestCase(false,false,false,0,false,"observing_outputs")]
        [TestCase(false,false,false,0,true,"output_unverified")]
        [TestCase(true,true,false,0,true,"observing_outputs")]
        [TestCase(true,true,false,2.99,true,"observing_outputs")]
        [TestCase(true,true,false,3,true,"outputs_observed")]
        [TestCase(true,false,false,0,true,"observing_outputs")]
        [TestCase(true,false,false,14.99,true,"observing_outputs")]
        [TestCase(true,false,false,15,false,"outputs_observed_unchanged")]
        [TestCase(true,false,true,3,false,"outputs_observed_unchanged")]
        [TestCase(true,true,true,3,false,"outputs_observed")]
        public void VolumeObservationSettlesBeforeTimeout(bool ready,bool changed,bool shadows,double stable,bool expired,string expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.VolumeObservationDecision(ready,changed,shadows,stable,expired));
        }
        [TestCase(true,true,false,0,true,true,"output_unverified")]
        [TestCase(true,false,false,14.99,true,true,"output_unverified")]
        [TestCase(true,true,false,3,true,true,"outputs_observed")]
        [TestCase(true,false,false,15,true,true,"outputs_observed_unchanged")]
        [TestCase(true,true,false,0,true,false,"observing_outputs")]
        public void VolumeObservationCeilingBoundsUnstableEvidence(bool ready,bool changed,bool shadows,double stable,bool expired,bool ceilingExpired,string expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.VolumeObservationDecision(ready,changed,shadows,stable,expired,ceilingExpired));
        }
        [TestCase("th-TH")]
        [TestCase("ar-SA")]
        [TestCase("en-US")]
        public void ReceiptTimestampUsesInvariantCalendar(string culture)
        {
            var prior=System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture=new System.Globalization.CultureInfo(culture);
                Assert.IsTrue(DeveloperWorkflowPolicy.TryUtcTimestamp("2026-12-11T19:21:30.0000000Z",out var parsed));
                Assert.AreEqual(new System.DateTime(2026,12,11,19,21,30,System.DateTimeKind.Utc),parsed);
                Assert.AreEqual(System.DateTimeKind.Utc,parsed.Kind);
                Assert.IsFalse(DeveloperWorkflowPolicy.TryUtcTimestamp("invalid",out _));
            }
            finally{System.Threading.Thread.CurrentThread.CurrentCulture=prior;}
        }
        sealed class OverloadedGetter
        {
            public object GetProgramVariable(string name)=>42;
            public T GetProgramVariable<T>(string name)=>default(T);
            public object GetProgramVariable(int index)=>null;
        }
        [Test]
        public void UdonGetterSelectsExactNonGenericObjectOverload()
        {
            var method=DeveloperWorkflowPolicy.UdonVariableGetter(typeof(OverloadedGetter));
            Assert.IsNotNull(method);Assert.IsFalse(method.IsGenericMethod);Assert.AreEqual(42,method.Invoke(new OverloadedGetter(),new object[]{"counter"}));
            Assert.IsNull(DeveloperWorkflowPolicy.UdonVariableGetter(typeof(string)));
        }
        [TestCase("compile_requested",true,true,false,true,true,true)]
        [TestCase("compile_requested",false,true,false,true,true,false)]
        [TestCase("compile_requested",true,false,false,true,true,false)]
        [TestCase("compile_requested",true,true,true,true,true,false)]
        [TestCase("compile_requested",true,true,false,false,true,false)]
        [TestCase("compile_requested",true,true,false,true,false,false)]
        [TestCase("queued",true,true,false,true,true,false)]
        public void FailedImportOnlyReleasesMatchingFinishedReceipt(string state,bool hash,bool domain,bool busy,bool finished,bool errors,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.CompletedFailedImport(state,hash,domain,busy,finished,errors));
        [TestCase("queued",true,false,null)]
        [TestCase("queued",true,true,"queue_expired")]
        [TestCase("queued",false,false,"interrupted_before_dispatch")]
        [TestCase("dispatching",false,false,"interrupted_unknown")]
        [TestCase("dispatching",true,true,null)]
        [TestCase("dispatch_returned",false,true,null)]
        public void UdonCompileNeverReplaysAcrossDomain(string state,bool sameDomain,bool expired,string expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.RetireUdonCompile(state,sameDomain,expired));
        [TestCase(false,"Button","Button",2f,null,2f)]
        [TestCase(false,"Toggle","Button",0f,null,1f)]
        [TestCase(true,"Button","Button",2f,null,1f)]
        [TestCase(false,"Button","Button",2f,0f,0f)]
        public void ControlValueDefaultsOnlyForNewOrChangedKind(bool fresh,string oldKind,string kind,float current,float? supplied,float expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.ControlValue(fresh,oldKind,kind,current,supplied));
        [TestCase("Bool",0f,true)]
        [TestCase("Bool",1f,true)]
        [TestCase("Bool",0.5f,false)]
        [TestCase("Int",2f,true)]
        [TestCase("Int",255f,true)]
        [TestCase("Int",256f,false)]
        [TestCase("Int",1.5f,false)]
        [TestCase("Float",-1f,true)]
        [TestCase("Float",0.5f,true)]
        [TestCase("Float",1.1f,false)]
        [TestCase("Unknown",0f,false)]
        public void ExpressionDefaultRangeRemainsConservative(string kind,float value,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.ValidLegacyExpressionDefault(kind,value));
        [Test]
        public void StockExpressionRepresentationRejectsCustomizedAndUninspectedFields()
        {
            var stock=JObject.Parse("{\"bits\":8,\"lerp\":false,\"flip\":false}");
            Assert.IsTrue(DeveloperWorkflowPolicy.StockExpressionSettings((JObject)stock.DeepClone(),stock));
            var customized=(JObject)stock.DeepClone();customized["bits"]=4;
            Assert.IsFalse(DeveloperWorkflowPolicy.StockExpressionSettings(customized,stock));
            customized=(JObject)stock.DeepClone();customized["future"]="uninspected:Generic";
            Assert.IsFalse(DeveloperWorkflowPolicy.StockExpressionSettings(customized,customized));
        }
        [TestCase(6574527156622024783L,"6574527156622024783")]
        [TestCase(long.MinValue,"-9223372036854775808")]
        [TestCase(long.MaxValue,"9223372036854775807")]
        [TestCase(0L,"0")]
        public void FileIdentityUsesLosslessDecimalString(long id,string expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.ExactFileId(id));
        [TestCase("Bool","If",null,true)]
        [TestCase("Bool","Greater",1d,false)]
        [TestCase("Float","Greater",0.5d,true)]
        [TestCase("Float","Equals",0.5d,false)]
        [TestCase("Int","Equals",3d,true)]
        [TestCase("Int","Equals",3.5d,false)]
        [TestCase("Int","Less",16777217d,false)]
        [TestCase("Trigger","If",null,true)]
        [TestCase("Trigger","IfNot",null,false)]
        public void TransitionConditionsAreTyped(string type,string mode,double? threshold,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.ValidTransitionCondition(type,mode,threshold));
        [Test]
        public void ExpressionComparisonPreservesOrderAndAdvancedSettings()
        {
            var a=JArray.Parse("[{\"name\":\"A\",\"kind\":\"Int\",\"synced\":true,\"advanced_settings\":{\"bits\":8}},{\"name\":\"B\",\"kind\":\"Bool\"}]");
            var b=new JArray(a[1].DeepClone(),a[0].DeepClone());
            Assert.AreEqual(2,DeveloperWorkflowPolicy.CompareExpressionRows(a,b).Count);
            Assert.AreEqual(0,DeveloperWorkflowPolicy.CompareExpressionRows(a,(JArray)a.DeepClone()).Count);
            b=(JArray)a.DeepClone();b[0]["advanced_settings"]["bits"]=4;
            Assert.AreEqual("advanced_settings",DeveloperWorkflowPolicy.CompareExpressionRows(a,b)[0]["differences"][0].Value<string>());
            b.RemoveAt(1);Assert.AreEqual(2,DeveloperWorkflowPolicy.CompareExpressionRows(a,b).Count);
        }
        [Test]
        public void MenuGraphDistinguishesSharedChildrenFromCycles()
        {
            var g=new System.Collections.Generic.Dictionary<string,string[]>{{"A",new[]{"B","C"}},{"B",new[]{"D"}},{"C",new[]{"D"}},{"D",new string[0]}};
            Assert.IsEmpty(DeveloperWorkflowPolicy.CycleNodes(g));
            Assert.IsTrue(DeveloperWorkflowPolicy.Reaches("A","D",g));Assert.IsFalse(DeveloperWorkflowPolicy.Reaches("D","A",g));
            g["D"]=new[]{"B"};CollectionAssert.AreEqual(new[]{"B","D"},DeveloperWorkflowPolicy.CycleNodes(g));
        }
        [TestCase("gameobject","delete","{}",2)]
        [TestCase("gameobject","delete","{\"id\":1,\"confirm\":true}",0)]
        [TestCase("gameobject","delete","{\"target_path\":\"Root/Child\",\"confirm\":true}",0)]
        [TestCase("gameobject","delete","{\"id\":null,\"confirm\":true}",1)]
        [TestCase("component","set","{\"id\":1,\"property\":\"m_Material\",\"value\":null}",0)]
        [TestCase("component","set","{\"id\":1,\"property\":\"m_Material\"}",1)]
        [TestCase("udonsharp","cleanup","{\"path\":\"Assets/ProjectBridge/Test.cs\",\"confirm\":true}",2)]
        [TestCase("runtime_test","logs_since","{\"generation\":\"g\",\"sequence\":2147483648}",0)]
        [TestCase("assets","find","{}",0)]
        public void ActionContractsDistinguishMissingFromExplicitNull(string tool,string action,string json,int missing)
            =>Assert.AreEqual(missing,DeveloperWorkflowPolicy.MissingActionArguments(tool,action,JObject.Parse(json)).Length);
        [Test]
        public void ActionRequirementsAreScopedAndDiscoverable()
        {
            var all=DeveloperWorkflowPolicy.ActionRequirements();
            Assert.GreaterOrEqual(all.Count,96);
            var udon=DeveloperWorkflowPolicy.ActionRequirements("udonsharp");
            Assert.IsNotNull(udon["udonsharp.cleanup"]);
            Assert.IsNull(udon["gameobject.delete"]);
        }
        [TestCase("queued",true,false,true)]
        [TestCase("importing",false,false,true)]
        [TestCase("awaiting_asset",true,true,true)]
        [TestCase("compile_requested",true,false,true)]
        [TestCase("compile_requested",true,true,false)]
        [TestCase("compile_requested",false,false,false)]
        [TestCase("failed",true,false,false)]
        public void ActiveImportReceiptsAreNotReplacedOrPruned(string state,bool sameDomain,bool expired,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.ActiveImportReceipt(state,sameDomain,expired));
        [TestCase("Normal.mat",true)]
        [TestCase("My Asset",true)]
        [TestCase("CON.cs",false)]
        [TestCase("LPT1.asset",false)]
        [TestCase("COM¹.cs",false)]
        [TestCase("AUX .txt",false)]
        [TestCase("a.",false)]
        [TestCase("a ",false)]
        [TestCase("..",false)]
        [TestCase("a/b",false)]
        [TestCase("a:b",false)]
        [TestCase("a*?",false)]
        public void AssetSegmentsRejectCrossPlatformAliases(string segment,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.SafeAssetSegment(segment));
        [TestCase("source", "program",false)]
        [TestCase("program","generated",false)]
        [TestCase("scene","source",true)]
        [TestCase("prefab","generated",true)]
        [TestCase("other","unrelated",false)]
        public void CleanupRejectsExternalReferencesButPermitsReviewedInternalLinks(string candidate,string dependency,bool expected)
        {
            var reviewed=new System.Collections.Generic.HashSet<string>{"source","program","generated"};
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.IsExternalCleanupReference(candidate,new[]{dependency},reviewed));
        }
        [TestCase("dirty_target",true)]
        [TestCase("live_dependency",true)]
        [TestCase("saved_dependency",true)]
        [TestCase("unverified",true)]
        [TestCase("no_observed_dependency",false)]
        public void CleanupDirtyEvidenceFailsClosed(string relation,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.IsBlockingCleanupRelation(relation));
        [TestCase("all_eligible",2,0)]
        [TestCase("all_skipped",0,2)]
        [TestCase("mixed",1,1)]
        [TestCase("duplicate",0,2)]
        public void ColliderAuditNormalizesNullReasonsAndNeverGroupsNullPropertyNames(string mode,int candidates,int skipped)
        {
            JObject Row(string path,string reason)=>new JObject{["object_path"]=path,["skip_reason"]=new JValue(reason)};
            var rows=new[]{Row("A",mode=="all_skipped"?"existing_collision":null),Row(mode=="duplicate"?"A":"B",mode=="all_skipped"||mode=="mixed"?"missing_shared_mesh":null)};
            var counts=DeveloperWorkflowPolicy.ColliderAuditCounts(rows);
            Assert.AreEqual(candidates,System.Linq.Enumerable.Count(rows,r=>r["skip_reason"].Type==JTokenType.Null));
            Assert.AreEqual(skipped,System.Linq.Enumerable.Sum(counts.Properties(),p=>p.Value.Value<int>()));
            if(mode=="duplicate")Assert.AreEqual(2,counts.Value<int>("ambiguous_path"));
        }
        [TestCase(0,false,false,0,0)]
        [TestCase(90,false,false,3,0)]
        [TestCase(180,false,false,3,3)]
        [TestCase(270,false,false,0,3)]
        [TestCase(0,true,false,3,0)]
        [TestCase(0,false,true,0,3)]
        [TestCase(90,true,false,3,3)]
        public void CubemapFaceTransformsUseClockwiseThenOutputFlips(int rotation,bool flipX,bool flipY,int x,int y)
        {
            Assert.AreEqual((x,y),DeveloperWorkflowPolicy.FaceSourceCoordinate(0,0,4,rotation,flipX,flipY));
            var coords=new System.Collections.Generic.HashSet<(int,int)>();for(int v=0;v<4;v++)for(int u=0;u<4;u++)coords.Add(DeveloperWorkflowPolicy.FaceSourceCoordinate(u,v,4,rotation,flipX,flipY));Assert.AreEqual(16,coords.Count);
        }
        [TestCase("queued",0,false,false,"2026-12-08T01:00:00Z",null,"upgrade_retired")]
        [TestCase("queued",0,true,false,"2026-12-08T01:00:00Z",null,"upgrade_interrupted")]
        [TestCase("awaiting_asset",0,true,false,"2026-12-08T01:00:00Z","2026-12-08T01:00:30Z","upgrade_interrupted")]
        [TestCase("importing",0,true,true,"2026-12-08T01:00:00Z",null,"upgrade_interrupted")]
        [TestCase("queued",2,false,false,"2026-12-08T01:02:01Z",null,null)]
        [TestCase("queued",2,false,true,"2026-12-08T01:01:00Z",null,"queue_expired")]
        [TestCase("queued",2,false,true,null,null,"queue_expired")]
        [TestCase("awaiting_asset",2,true,true,"2026-12-08T01:00:00Z","2026-12-08T01:02:30Z","import_interrupted")]
        [TestCase("awaiting_asset",2,true,true,"2026-12-08T01:00:00Z","2026-12-08T01:02:59Z",null)]
        [TestCase("importing",2,true,false,"2026-12-08T01:00:00Z",null,"import_interrupted")]
        [TestCase("importing",2,true,true,"2026-12-08T01:00:00Z",null,null)]
        [TestCase("compiled_reconciled",0,true,false,"2026-12-08T01:00:00Z",null,null)]
        public void LegacyJobsRetireAndCurrentJobsExpireWithoutDispatcher(string state,int schema,bool dispatched,bool sameDomain,string requested,string waiting,string expected)
        {
            var now=new System.DateTime(2026,12,8,1,3,0,System.DateTimeKind.Utc);
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.RetireImportState(state,schema,dispatched,sameDomain,requested,waiting,now));
        }
        [TestCase("project",false)]
        [TestCase("batch",false)]
        [TestCase("editor_code",false)]
        [TestCase("udonsharp",true)]
        [TestCase("physics",true)]
        [TestCase("test_runner",true)]
        [TestCase("scenario",true)]
        [TestCase(null,false)]
        public void FallbackCannotNestOrExecuteEditorCode(string tool,bool expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.FallbackAllowed(tool));
        }

        [Test]
        public void ReviewedTokenChangesWithOperationDestinationAndRevision()
        {
            string Token(string action,string destination,string revision)=>DeveloperWorkflowPolicy.ReviewToken("asset-workflow-v1",action,"Assets/A.mat",destination,"guid",revision);
            string expected=Token("move","Assets/B.mat","rev");
            Assert.AreEqual(64,expected.Length);
            Assert.AreEqual(expected,Token("move","Assets/B.mat","rev"));
            Assert.AreNotEqual(expected,Token("duplicate","Assets/B.mat","rev"));
            Assert.AreNotEqual(expected,Token("move","Assets/C.mat","rev"));
            Assert.AreNotEqual(expected,Token("move","Assets/B.mat","new"));
        }
        [Test]
        public void ReviewTokenDoesNotConflateBoundariesOrNullValues()
        {
            Assert.AreNotEqual(DeveloperWorkflowPolicy.ReviewToken("a:b","c"),DeveloperWorkflowPolicy.ReviewToken("a","b:c"));
            Assert.AreNotEqual(DeveloperWorkflowPolicy.ReviewToken("x",null),DeveloperWorkflowPolicy.ReviewToken("x",""));
            Assert.AreNotEqual(DeveloperWorkflowPolicy.ReviewToken("x"),DeveloperWorkflowPolicy.ReviewToken("x",""));
        }
        [Test]
        public void IdentityCheckRejectsMissingOrReassignedExistingFileIds()
        {
            var before=new System.Collections.Generic.Dictionary<string,string>{{"Root","g:1"},{"Child","g:2"}};
            var after=new System.Collections.Generic.Dictionary<string,string>(before){{"NewCollider","g:3"}};
            Assert.IsTrue(DeveloperWorkflowPolicy.PreservesIdentities(before,after));
            after["Child"]="g:4";Assert.IsFalse(DeveloperWorkflowPolicy.PreservesIdentities(before,after));
            after.Remove("Child");Assert.IsFalse(DeveloperWorkflowPolicy.PreservesIdentities(before,after));
            Assert.IsFalse(DeveloperWorkflowPolicy.PreservesIdentities(new System.Collections.Generic.Dictionary<string,string>(),after));
        }
        [TestCase(1f,1.00001f,0f,true)]
        [TestCase(.5f,1f,1f,true)]
        [TestCase(0f,.1f,0f,true)]
        [TestCase(.5f,.5f,0f,false)]
        [TestCase(.6f,.5f,0f,false)]
        [TestCase(-.1f,1f,0f,false)]
        [TestCase(1.1f,2f,0f,false)]
        [TestCase(.5f,1f,-.01f,false)]
        [TestCase(.5f,1f,1.01f,false)]
        [TestCase(float.NaN,1f,0f,false)]
        [TestCase(.5f,1f,float.PositiveInfinity,false)]
        public void LodPolicyValidatesStrictOrderAndFiniteRanges(float height,float previous,float width,bool expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.ValidLodLevel(height,previous,width));
        }
        [TestCase("m_LocalPosition",true)]
        [TestCase("m_Enabled",true)]
        [TestCase("intensity",true)]
        [TestCase("m_Name",false)]
        [TestCase("m_Script",false)]
        [TestCase("m_Father",false)]
        [TestCase("m_PrefabInstance",false)]
        [TestCase("m_CorrespondingSourceObject",false)]
        [TestCase("m_Children.Array.data[0]",false)]
        [TestCase("items.Array.data[1].value",false)]
        [TestCase("items.Array",false)]
        [TestCase(null,false)]
        public void OverridePathRejectsStructuralOrArrayProperties(string path,bool expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.AllowedOverridePath(path));
        }

        [TestCase(true,false,false,true)]
        [TestCase(false,true,false,true)]
        [TestCase(false,false,false,false)]
        [TestCase(true,false,true,false)]
        [TestCase(false,true,true,false)]
        public void ImporterOutputsOnlyExcludeGeneratedObjects(bool shader,bool font,bool settings,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.IsImporterGeneratedDirty(shader,font,settings));
        [TestCase(true,true,true,true)]
        [TestCase(true,false,false,true)]
        [TestCase(false,true,false,true)]
        [TestCase(false,true,true,false)]
        [TestCase(false,false,false,false)]
        [TestCase(false,false,true,false)]
        public void ScopedDirtyGateBlocksOnlyTargetAndRelevantAuthoredDependencies(bool target,bool dependency,bool generated,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.RelevantDirtyBlocks(target,dependency,generated));
        [Test]
        public void FrameSamplesRejectNonFiniteAndNegativeValues()
        {
            var result=DeveloperWorkflowPolicy.SortedFiniteSamples(new[]{3.0,double.NaN,-1.0,0.0,double.PositiveInfinity,1.0});
            CollectionAssert.AreEqual(new[]{0.0,1.0,3.0},result);
        }
        [TestCase(0.0,1.0)]
        [TestCase(.5,2.0)]
        [TestCase(.95,4.0)]
        [TestCase(.99,4.0)]
        [TestCase(1.0,4.0)]
        public void FramePercentilesUseNearestRank(double q,double expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.NearestRank(new[]{1.0,2.0,3.0,4.0},q));
        [Test]
        public void EmptyTimingSamplesDoNotInventPercentiles()
            =>Assert.Throws<System.ArgumentException>(()=>DeveloperWorkflowPolicy.NearestRank(new double[0],.95));

        [TestCase(90,89.9,true)]
        [TestCase(90,89.0,true)]
        [TestCase(90,80.0,false)]
        [TestCase(90,120.0,false)]
        [TestCase(-1,90.0,false)]
        [TestCase(0,0.0,false)]
        [TestCase(90,double.NaN,false)]
        [TestCase(90,double.PositiveInfinity,false)]
        public void FrameCapEvidenceDoesNotClaimUncappedHeadroom(int cap,double fps,bool expected)
            =>Assert.AreEqual(expected,DeveloperWorkflowPolicy.NearConfiguredFrameCap(cap,fps));

        [TestCase(true,"https://packages.unity.com",true)]
        [TestCase(false,"https://packages.unity.com",false)]
        [TestCase(true,"http://packages.unity.com",false)]
        [TestCase(true,"https://packages.unity.com.evil.example",false)]
        [TestCase(true,"https://packages.unity.com:8443",false)]
        [TestCase(true,"https://user@packages.unity.com",false)]
        [TestCase(true,"https://packages.unity.com/scope",false)]
        [TestCase(true,null,false)]
        public void RegistryMustBeOfficial(bool isDefault,string url,bool expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.IsOfficialRegistry(isDefault,url));
        }

        [TestCase("queued",true,true,"old","new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",true)]
        [TestCase("queued",false,true,"old","new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,false,"old","new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","old",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",true,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",false,false,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",false,true,false,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",false,true,true,true,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",false,true,true,false,"compiling","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("queued",true,true,"old","new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T00:59:00Z",false)]
        [TestCase("queued",true,true,null,"new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        [TestCase("canceled",true,true,"old","new",false,true,true,false,"finished","2026-12-08T01:00:00Z","2026-12-08T01:01:00Z",false)]
        public void NewSourceRecoveryRequiresAllEvidence(string state,bool hash,bool fresh,string oldDomain,string domain,bool busy,
            bool concrete,bool imported,bool errors,string compiler,string requested,string observed,bool expected)
        {
            Assert.AreEqual(expected,DeveloperWorkflowPolicy.CanReconcileNewSource(state,hash,fresh,oldDomain,domain,busy,concrete,imported,errors,compiler,requested,observed));
        }
    }
}
