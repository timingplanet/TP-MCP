using NUnit.Framework;
using Newtonsoft.Json.Linq;

namespace TimingPlanet.ProjectBridge
{
    public sealed class OperationJournalTests
    {
        const string Id="0123456789abcdef0123456789abcdef";
        [Test] public void ExplicitOperationIdSurvivesNormalizationAndDuplicateDispatch()
        {
            var p=new Newtonsoft.Json.Linq.JObject{["name"]="gameobject",["arguments"]=new Newtonsoft.Json.Linq.JObject{["action"]="delete",["request_id"]=Id}};
            Assert.AreEqual(Id,OperationJournal.PrepareCall(p,new string('a',32)));
            Assert.IsNull(p["arguments"]["request_id"]);
            Assert.AreEqual(Id,p["_meta"]["timingplanet/operation_id"].Value<string>());
            Assert.AreEqual(Id,OperationJournal.PrepareCall(p,new string('b',32)));
            var journal=new OperationJournal(null);Assert.IsTrue(journal.Begin(Id,"one"));Assert.IsFalse(journal.Begin(Id,"one"));
        }
        [Test] public void RecoveryQueriesDoNotAllocateReceiptsAndExtensionsKeepTheirArguments()
        {
            var p=Newtonsoft.Json.Linq.JObject.Parse("{\"name\":\"project\",\"arguments\":{\"action\":\"operation_status\"}}");
            Assert.IsNull(OperationJournal.PrepareCall(p,Id));Assert.IsNull(p["_meta"]);
            p=Newtonsoft.Json.Linq.JObject.Parse("{\"name\":\"ext_example\",\"arguments\":{\"request_id\":\"extension data\"}}");
            Assert.AreEqual(Id,OperationJournal.PrepareCall(p,Id));Assert.AreEqual("extension data",p["arguments"]["request_id"].Value<string>());
        }
        [TestCase("status")]
        [TestCase("health")]
        [TestCase("schema")]
        [TestCase("context")]
        [TestCase("operation_status")]
        public void StatusQueriesCannotConsumeReceiptSlots(string action)
        {
            var p=new JObject{["name"]="project",["arguments"]=new JObject{["action"]=action}};
            Assert.IsNull(OperationJournal.PrepareCall(p,Id));
            p["arguments"]["request_id"]=Id;
            Assert.Throws<System.ArgumentException>(()=>OperationJournal.PrepareCall(p,new string('a',32)));
        }
        [Test] public void ReceiptSnapshotsRemainIndependentOfLiveJournal()
        {
            var live=new OperationJournal(null);live.Begin(Id,"old");
            var snapshot=live.Serialize();live.Finish(Id,false);
            Assert.AreEqual("started",new OperationJournal(snapshot).Status(Id,"old").Value<string>("state"));
            Assert.AreEqual("returned_success",live.Status(Id,"old").Value<string>("state"));
            Assert.AreEqual("interrupted_unknown",new OperationJournal(snapshot).Status(Id,"new").Value<string>("state"));
        }
        [Test] public void InvalidOrConflictingOperationIdsFailBeforeDispatch()
        {
            var p=Newtonsoft.Json.Linq.JObject.Parse("{\"name\":\"gameobject\",\"arguments\":{\"request_id\":123}}");
            Assert.Throws<System.ArgumentException>(()=>OperationJournal.PrepareCall(p,Id));
            p["arguments"]["request_id"]=Id;p["_meta"]=new Newtonsoft.Json.Linq.JObject{["timingplanet/operation_id"]=new string('a',32)};
            Assert.Throws<System.ArgumentException>(()=>OperationJournal.PrepareCall(p,Id));
        }
        [Test] public void ReloadDoesNotReplayStartedOrFinishedRequests()
        {
            var journal=new OperationJournal(null);
            Assert.IsTrue(journal.Begin(Id,"old"));
            Assert.IsFalse(journal.Begin(Id,"old"));
            var recovered=new OperationJournal(journal.Serialize());
            Assert.AreEqual("interrupted_unknown",recovered.Status(Id,"new").Value<string>("state"));
            Assert.AreEqual("interrupted_unknown",recovered.Recent("new")[0].Value<string>("state"));
            Assert.IsFalse(recovered.Begin(Id,"new"));
            journal.Finish(Id,false);
            recovered=new OperationJournal(journal.Serialize());
            Assert.AreEqual("returned_success",recovered.Status(Id,"new").Value<string>("state"));
            Assert.IsFalse(recovered.Begin(Id,"new"));
        }
        [Test] public void ErrorsAndEvictionAreNotProofOfNoMutation()
        {
            var journal=new OperationJournal("invalid");
            Assert.IsTrue(journal.Begin(Id,"old"));
            journal.Finish(Id,true);
            Assert.AreEqual("returned_error",journal.Status(Id,"new").Value<string>("state"));
            for(int i=0;i<64;i++)Assert.IsTrue(journal.Begin(i.ToString("x32"),"new"));
            Assert.AreEqual("unknown",journal.Status(Id,"new").Value<string>("state"));
            Assert.IsFalse(OperationJournal.ValidId("arbitrary user data"));
        }
    }
}
