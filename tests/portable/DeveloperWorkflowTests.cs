using NUnit.Framework;
using TimingPlanet.ProjectBridge;

namespace TimingPlanet.ProjectBridge.Tests
{
    public class DeveloperWorkflowTests
    {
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
