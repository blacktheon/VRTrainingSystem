using System;
using System.Collections;
using System.IO;
using System.Linq;
using DSTA.VRNet.Archive;
using DSTA.VRNet.Recording;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DSTA.VRNet.Tests
{
    public class ArchiveRoundTripTests
    {
        [Test]
        public void WrongReportAndOutOfRangeScoresAreRejected()
        {
            string id = Guid.NewGuid().ToString("N"), sha = new string('a',64);
            var report = new DebriefReport { RecordingId = id, OriginalSha256 = sha, Revision = 1, Status = "ready",
                TotalFlags = 1, Flags = new[]{new DebriefFlag { Id = "one", Fact = "Activity" }} };
            Assert.IsTrue(report.Matches(id, sha));
            Assert.IsFalse(report.Matches(id, new string('b',64)));
            Assert.IsFalse(report.Matches(Guid.NewGuid().ToString("N"), sha));
            report.Flags[0].SuggestedScore = 4;
            Assert.IsFalse(report.Matches(id, sha));
        }

        [UnityTest]
        public IEnumerator VerifiedUploadReturnsLocalReviewWithoutChangingRecording()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VRNET_TEST_SETUP")))
                Assert.Ignore("Set VRNET_TEST_SETUP to a disposable loopback backend's pairing file.");
            yield return new EnterPlayMode();
            yield return RoundTrip();
            yield return new ExitPlayMode();
        }

        static IEnumerator RoundTrip()
        {
            var setup = File.ReadAllText(Environment.GetEnvironmentVariable("VRNET_TEST_SETUP"));
            Assert.IsTrue(setup.Contains("https://127.0.0.1:"), "Use only a local test backend.");
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var root = new GameObject("Temporary archive test");
            using var store = new RecordingStore(directory);
            try
            {
                var recorder = root.AddComponent<VRNetRecorder>();
                recorder.Store = store;
                var uploader = root.AddComponent<VRNetArchive>();
                Assert.IsFalse(uploader.UploadEnabled);
                Assert.IsFalse(uploader.LocalReviewEnabled);
                Assert.IsTrue(uploader.Configure(setup, null, true, true, out var error), error);
                var id = Guid.NewGuid().ToString("N");
                Assert.IsTrue(store.Begin(new RecordingHeader { SessionId = id, ProjectId = "lab", Title = "Exercise", Scenario = "Practice" }));
                store.AppendFrame(0, new RecordingFrame());
                store.AppendOperation(1, new RecordedOperation { ActorId = "A", TargetId = "switch", Phase = "Changed" });
                store.AppendOperation(2, new RecordedOperation { ActorId = "B", TargetId = "switch", Phase = "Changed" });
                store.AppendOperation(3, new RecordedOperation { ActorId = "A", TargetId = "roster", Phase = "Disconnected" });
                store.AppendOperation(7, new RecordedOperation { ActorId = "A", TargetId = "roster", Phase = "Joined" });
                store.AppendFrame(8, new RecordingFrame());
                Assert.IsFalse(uploader.IsBusy(id));
                Assert.IsTrue(store.Finish(8, "End"));
                Assert.IsTrue(store.WaitForIdle(5000));
                byte[] original = File.ReadAllBytes(store.PathFor(id));
                store.Review(id).Bookmark(2, "Private tablet note");
                var end = Time.realtimeSinceStartupAsDouble + 120;
                while (uploader.Report(id)?.Status != "ready" && Time.realtimeSinceStartupAsDouble < end)
                    yield return new WaitForSecondsRealtime(.25f);
                var report = uploader.Report(id);
                Assert.IsNotNull(report, uploader.Status + " " + uploader.StatusFor(store.List().Single()));
                Assert.That(report.Status, Is.EqualTo("ready"), uploader.ReviewStatus(id));
                Assert.That(report.Flags.Select(f=>f.Time), Is.EqualTo(new[]{2d,3d}));
                Assert.That(report.Flags[0].ActorId, Is.EqualTo("B"));
                Assert.IsNotEmpty(report.Model);
                Assert.IsTrue(report.Flags.All(f=>!string.IsNullOrWhiteSpace(f.Question)));
                Assert.IsTrue(uploader.Configure(null,null,false,false,out error),error);
                uploader.enabled = false;
                Assert.That(uploader.Report(id).Flags[0].Question, Is.EqualTo(report.Flags[0].Question));
                Assert.That(store.Review(id).Bookmarks.Single().Note, Is.EqualTo("Private tablet note"));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(store.PathFor(id)));
                Assert.IsTrue(store.Delete(id, out error),error);
                Assert.IsNull(uploader.Report(id));
                Debug.Log("Verified upload, analysis and offline review with " + report.Model);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                store.Dispose();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
