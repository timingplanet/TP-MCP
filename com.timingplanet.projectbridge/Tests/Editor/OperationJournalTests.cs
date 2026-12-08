using NUnit.Framework;

namespace TimingPlanet.ProjectBridge
{
    public sealed class OperationJournalTests
    {
        const string Id="0123456789abcdef0123456789abcdef";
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
