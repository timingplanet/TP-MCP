using NUnit.Framework;
using TimingPlanet.ProjectBridge;

namespace TimingPlanet.ProjectBridge.Tests
{
    public class DeveloperWorkflowTests
    {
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
