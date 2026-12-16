using System;
using System.IO;
using System.Linq;
using DSTA.VRNet.Recording;
using NUnit.Framework;

namespace DSTA.VRNet.Tests
{
    public class SessionReviewTests
    {
        [Test]
        public void ParticipantFilterIncludesNewlyIndexedOperationsAndResetsBetweenPeople()
        {
            var events = new System.Collections.Generic.List<RecordedOperation> {
                new RecordedOperation { ActorId = "A", Time = 1, Important = false },
                new RecordedOperation { ActorId = "B", Time = 2 }
            };
            var filter = new RecordingEventFilter();
            filter.Update(events,"A",true);
            Assert.AreEqual(0,filter.Count);
            events.Add(new RecordedOperation { ActorId = "A", Time = 3 });
            filter.Update(events,"A",true);
            Assert.AreEqual(1,filter.Count);
            Assert.AreEqual(3,filter[0].Time);
            filter.Update(events,"B",false);
            Assert.AreEqual(1,filter.Count);
            Assert.AreEqual(2,filter[0].Time);
            filter.Update(events,"",false,1);
            Assert.AreEqual(1,filter.Count);
            filter.Update(events,"",false);
            Assert.AreEqual(3,filter.Count);
        }

        [Test]
        public void ExplicitStorageBudgetProtectsReplaysAndPendingTransfers()
        {
            string dir = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                using var store = new RecordingStore(dir);
                string Write(int day)
                {
                    string id = Guid.NewGuid().ToString("N");
                    Assert.IsTrue(store.Begin(new RecordingHeader { SessionId=id, StartedUtc=$"2026-01-0{day}T00:00:00Z" }));
                    store.AppendFrame(0,new RecordingFrame());
                    store.Finish(5,"End");
                    Assert.That(store.WaitForIdle(5000),Is.True);
                    return id;
                }
                var oldest = Write(1); var pending = Write(2); var newest = Write(3);
                long limit = store.List().Sum(r=>r.Size)-1;
                int Trim() => store.TrimToBudget(limit, r => r.Id != pending);
                using (var reader = RecordingReader.OpenProgressive(store.PathFor(oldest)))
                    Assert.AreEqual(0,Trim(),"Always retain the latest recording and anything open or pending");
                Assert.AreEqual(1,Trim());
                Assert.AreEqual(0,Trim());
                CollectionAssert.AreEquivalent(new[]{pending,newest},store.List().Select(r=>r.Id));
            }
            finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
        }

        [Test]
        public void OfflineBookmarksSurviveReopeningWithoutModifyingTheOriginal()
        {
            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                using var store = new RecordingStore(dir);
                var id = Guid.NewGuid().ToString("N");
                Assert.That(store.Begin(new RecordingHeader { SessionId = id }), Is.True);
                store.AppendFrame(0, new RecordingFrame());
                store.Finish(3, "Done");
                Assert.That(store.WaitForIdle(5000), Is.True);
                var original = File.ReadAllBytes(store.PathFor(id));
                var review = store.Review(id);
                review.Bookmark(1.5, "Discuss the handover", "alex");
                review.EditBookmark(review.Bookmarks.Single().Id,"Discuss");
                review.Assess("alex",1,"Follow up");
                review.Assess("alex",2,"Reviewed");
                review.Dismiss("gap-1");
                var loaded = store.Review(id);
                Assert.AreEqual("Discuss",loaded.Bookmarks.Single().Note);
                Assert.AreEqual(2,loaded.Assessments.Single().Rating);
                Assert.IsTrue(loaded.Dismissed("gap-1"));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(store.PathFor(id)));
                Assert.IsTrue(store.Delete(id, out _));
                Assert.IsFalse(Directory.EnumerateFiles(dir).Any(p=>p.Contains(id)));
            }
            finally { if(Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
