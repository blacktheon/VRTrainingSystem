using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DSTA.VRNet.Recording;
using NUnit.Framework;
using UnityEngine;

namespace DSTA.VRNet.Tests
{
    public class RecordingStorageTests
    {
        string _directory;

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), "vrnet-recording-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void FinalizedRecordingIsValidJsonAndRoundTripsPosesStatesAndOperations()
        {
            using var store = new RecordingStore(_directory);
            var header = Header();
            Assert.That(store.Begin(header), Is.True);
            Assert.That(store.AppendFrame(0, Frame(1, "closed")), Is.True);
            Assert.That(store.AppendOperation(.25, new RecordedOperation { Label = "Open", ActorName = "Ada", TargetId = "door" }), Is.True);
            Assert.That(store.AppendFrame(1, Frame(5, "open")), Is.True);
            Assert.That(store.Finish(2, "Completed"), Is.True);
            Assert.That(store.WaitForIdle(5000), Is.True);
            Assert.That(store.Error, Is.Empty);

            var document = JsonUtility.FromJson<Document>(File.ReadAllText(store.PathFor(header.SessionId)));
            Assert.That(document.Header.Title, Is.EqualTo("Practice"));
            Assert.That(document.Records.Length, Is.EqualTo(3));
            Assert.That(document.Summary.Duration, Is.EqualTo(2));
            using var reader = RecordingReader.OpenProgressive(store.PathFor(header.SessionId));
            var sample = reader.Read(.5);
            Assert.That(sample.BeforeTime, Is.EqualTo(0));
            Assert.That(sample.AfterTime, Is.EqualTo(1));
            Assert.That(sample.Before.Actors[0].Head.Position.x, Is.EqualTo(1));
            Assert.That(sample.After.States[0].Json, Is.EqualTo("open"));
            Assert.That(reader.Operations.Single().Time, Is.EqualTo(.25));
            Assert.That(reader.Operations[0].ActorName, Is.EqualTo("Ada"));
            Assert.That(reader.Duration, Is.EqualTo(2));
            Assert.That(reader.Complete, Is.True);
        }

        [Test]
        public void AppendedFrameIsAnImmutableSnapshotOfTheSource()
        {
            using var store = new RecordingStore(_directory);
            var header = Header();
            Assert.That(store.Begin(header), Is.True);
            var frame = Frame(2, "before");
            Assert.That(store.AppendFrame(0, frame), Is.True);
            frame.Actors[0].Head.Position = Vector3.one * 99;
            frame.States[0].Json = "after";
            store.Finish(1, "Test");
            Assert.That(store.WaitForIdle(5000), Is.True);
            using var reader = RecordingReader.OpenProgressive(store.PathFor(header.SessionId));
            Assert.That(reader.Read(0).Before.Actors[0].Head.Position.x, Is.EqualTo(2));
            Assert.That(reader.Read(0).Before.States[0].Json, Is.EqualTo("before"));
        }

        [Test]
        public void ActiveRecordingsAndOpenReadersPreventDeletionAcrossStoreInstances()
        {
            using var owner = new RecordingStore(_directory);
            using var other = new RecordingStore(_directory);
            var header = Header();
            Assert.That(owner.Begin(header), Is.True);
            Assert.That(other.Delete(header.SessionId, out var activeError), Is.False);
            Assert.That(activeError, Is.Not.Empty);
            owner.AppendFrame(0, Frame(1));
            owner.Finish(1, "Test");
            Assert.That(owner.WaitForIdle(5000), Is.True);
            using (var reader = RecordingReader.OpenProgressive(owner.PathFor(header.SessionId)))
            {
                Assert.That(other.List().Single().IsProtected, Is.True);
                Assert.That(other.Delete(header.SessionId, out _), Is.False);
            }
            Assert.That(other.Delete(header.SessionId, out var error), Is.True, error);
            Assert.That(File.Exists(owner.PathFor(header.SessionId)), Is.False);
        }

        [Test]
        public void UnsafeIdsCannotEscapeTheRecordingDirectory()
        {
            using var store = new RecordingStore(_directory);
            Assert.That(store.Delete("../outside", out var error), Is.False);
            Assert.That(error, Is.Not.Empty);
            Assert.Throws<ArgumentException>(() => store.PathFor("../outside"));
            Assert.That(store.Begin(new RecordingHeader { SessionId = "../outside" }), Is.False);
        }

        [Test]
        public void NonFiniteOrDecreasingTimestampsAreRejected()
        {
            using var store = new RecordingStore(_directory);
            Assert.That(store.Begin(Header()), Is.True);
            Assert.That(store.AppendFrame(1, Frame(1)), Is.True);
            Assert.That(store.AppendFrame(.5, Frame(2)), Is.False);
            Assert.That(store.AppendFrame(double.NaN, Frame(2)), Is.False);
            Assert.That(store.AppendOperation(double.PositiveInfinity, new RecordedOperation()), Is.False);
            Assert.That(store.Finish(.5, "Invalid"), Is.False);
            Assert.That(store.Finish(2, "Test"), Is.True);
        }

        [Test]
        public void InterruptedFileRecoversOnlyItsCompleteOrderedPrefix()
        {
            Directory.CreateDirectory(_directory);
            var header = Header();
            string partial = Path.Combine(_directory, header.SessionId + ".partial.json");
            File.WriteAllText(partial, Prefix(header) + Row(1, 0, "initial") + "\n," + Row(2, 1, "saved") + "\n,{\"Kind\":\"frame\",\"Sequence\":3", new UTF8Encoding(false));
            using var store = new RecordingStore(_directory);
            Assert.That(store.WaitForIdle(5000), Is.True);
            var info = store.List().Single();
            Assert.That(info.Status, Is.EqualTo(RecordingStatus.Interrupted));
            Assert.That(info.Duration, Is.EqualTo(1));
            Assert.That(File.Exists(partial), Is.False);
            using var reader = RecordingReader.OpenProgressive(store.PathFor(header.SessionId));
            Assert.That(reader.Read(1).Before.States[0].Json, Is.EqualTo("saved"));
        }

        [Test]
        public void ZeroBudgetMakesBoundedProgressAndCancellationReleasesProtection()
        {
            string path = WriteFixture(100);
            using (var reader = RecordingReader.OpenProgressive(path, 0))
            {
                Assert.That(reader.Complete, Is.False);
                Assert.That(reader.AvailableDuration, Is.LessThan(99));
                var cancelled = new CancellationToken(true);
                Assert.Throws<OperationCanceledException>(() => reader.IndexMore(1, cancelled));
                reader.IndexMore(10);
                Assert.That(reader.Complete, Is.True);
                Assert.That(reader.Read(97.5).BeforeTime, Is.EqualTo(97));
            }
            Assert.Throws<OperationCanceledException>(() => RecordingReader.OpenProgressive(path, 10, new CancellationToken(true)));
            using var store = new RecordingStore(_directory);
            Assert.That(store.Delete(Path.GetFileNameWithoutExtension(path), out var error), Is.True, error);
        }

        [Test]
        public void LongRecordingSeeksBackwardAndUsesItsPersistedIndex()
        {
            string path = WriteFixture(12000);
            using (var reader = RecordingReader.OpenProgressive(path))
            {
                while (!reader.Complete) reader.IndexMore(10);
                Assert.That(reader.Read(11998.4).Before.States[0].Json, Is.EqualTo("state-11998"));
                Assert.That(reader.Read(17.4).Before.States[0].Json, Is.EqualTo("state-17"));
            }
            Assert.That(Directory.GetFiles(_directory, "*.index").Length, Is.EqualTo(1));
            using var cached = RecordingReader.OpenProgressive(path, 0);
            Assert.That(cached.Complete, Is.True);
            Assert.That(cached.Read(801.5).After.States[0].Json, Is.EqualTo("state-802"));
        }

        [Test]
        public void IndexCacheIsInvalidatedWhenSameSizeSourceIsReplacedWithPreservedTimestamp()
        {
            string path = WriteFixture(3);
            using (var reader = RecordingReader.OpenProgressive(path)) Assert.That(reader.Complete, Is.True);
            var modified = File.GetLastWriteTimeUtc(path);
            string original = File.ReadAllText(path);
            Assert.That(original, Does.Contain("\"Time\":1.0"));
            File.WriteAllText(path, original.Replace("\"Time\":1.0", "\"Time\":1.5"), new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(path, modified);
            using var changed = RecordingReader.OpenProgressive(path);
            Assert.That(changed.Read(1.4).BeforeTime, Is.EqualTo(0));
            Assert.That(changed.Read(1.4).AfterTime, Is.EqualTo(1.5));
        }

        [Test]
        public void CorruptCacheFallsBackToSourceAndCorruptRecordsFailSafely()
        {
            string path = WriteFixture(3);
            using (var reader = RecordingReader.OpenProgressive(path)) Assert.That(reader.Complete, Is.True);
            File.WriteAllBytes(Directory.GetFiles(_directory, "*.index").Single(), new byte[] { 1, 2, 3 });
            using (var reader = RecordingReader.OpenProgressive(path)) Assert.That(reader.Read(1).BeforeTime, Is.EqualTo(1));
            File.WriteAllText(path, File.ReadAllText(path).Replace("\"Sequence\":2", "\"Sequence\":0"));
            Assert.Throws<InvalidDataException>(() => RecordingReader.OpenProgressive(path));
        }

        [Test]
        public void OversizedOrUnsupportedInputIsRejectedBeforeIndexing()
        {
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, new string('x', 3 * 1024 * 1024));
            Assert.Throws<InvalidDataException>(() => RecordingReader.OpenProgressive(path));
            var header = Header();
            header.SchemaVersion = 999;
            File.WriteAllText(path, Prefix(header) + Row(1, 0, "initial") + "\n" + Footer(0, 1));
            Assert.Throws<InvalidDataException>(() => RecordingReader.OpenProgressive(path));
        }

        [Test]
        public void FinalizedFileWithoutSnapshotsIsNotAdvertisedAsReplayable()
        {
            using var store = new RecordingStore(_directory);
            Assert.That(store.Begin(Header()), Is.True);
            Assert.That(store.Finish(0, "Cancelled before capture"), Is.True);
            Assert.That(store.WaitForIdle(5000), Is.True);
            var info = store.List().Single();
            Assert.That(info.Status, Is.EqualTo(RecordingStatus.Invalid));
            Assert.That(info.Error, Is.Not.Empty);
        }

        [Test]
        public void UnrecoverablePartialIsReportedAsInvalidAndRemainsAvailableForInspection()
        {
            Directory.CreateDirectory(_directory);
            var header = Header();
            string path = Path.Combine(_directory, header.SessionId + ".partial.json");
            File.WriteAllText(path, Prefix(header), new UTF8Encoding(false));
            using var store = new RecordingStore(_directory);
            Assert.That(store.WaitForIdle(5000), Is.True);
            var info = store.List().Single();
            Assert.That(info.Status, Is.EqualTo(RecordingStatus.Invalid));
            Assert.That(info.Error, Is.Not.Empty);
            Assert.That(File.Exists(path), Is.True);
        }

        [Test]
        public void LibraryDoesNotAdvertiseDuplicateFilenameAliasesThatCannotBeAddressedById()
        {
            string canonical = WriteFixture(3);
            string id = Path.GetFileNameWithoutExtension(canonical);
            string alias = Path.Combine(_directory, Guid.Parse(id).ToString("D") + ".json");
            File.Copy(canonical, alias);
            using var store = new RecordingStore(_directory);
            Assert.That(store.WaitForIdle(5000), Is.True);
            Assert.That(store.List().Count, Is.EqualTo(1));
            Assert.That(store.Delete(store.List()[0].Id, out var error), Is.True, error);
            Assert.That(File.Exists(alias), Is.True, "Unowned filename aliases must not be deleted as a different library entry.");
        }

        internal static RecordingHeader Header() => new RecordingHeader
        {
            SessionId = Guid.NewGuid().ToString("N"), Title = "Practice", StartedUtc = "2026-12-02T00:00:00Z", ProjectId = "generic-test"
        };

        internal static RecordingFrame Frame(float x, string state = "") => new RecordingFrame
        {
            Actors = new[] { new RecordedActor { Id = "actor-1", Name = "Ada", Connected = true,
                Head = new RecordedPose { Available = true, Position = new Vector3(x, 2, 3), Rotation = Quaternion.identity } } },
            States = new[] { new RecordedState { Id = "door", Json = state } }
        };

        string WriteFixture(int frames)
        {
            Directory.CreateDirectory(_directory);
            var header = Header();
            string path = Path.Combine(_directory, header.SessionId + ".json");
            using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
            writer.Write(Prefix(header));
            for (int i = 0; i < frames; i++) writer.WriteLine((i == 0 ? "" : ",") + Row(i + 1, i, "state-" + i));
            writer.WriteLine(Footer(frames - 1, frames));
            return path;
        }

        static string Prefix(RecordingHeader header) => "{\"Header\":" + JsonUtility.ToJson(header) + ",\"Records\":[\n";
        static string Row(int sequence, int time, string state) => "{\"Kind\":\"frame\",\"Sequence\":" + sequence +
            ",\"Time\":" + time + ".0,\"Frame\":{\"Actors\":[],\"States\":[{\"Id\":\"door\",\"Json\":\"" + state + "\"}]}}";
        static string Footer(int duration, int count) => "],\"Summary\":{\"Duration\":" + duration +
            ",\"RecordCount\":" + count + ",\"FrameCount\":" + count + ",\"OperationCount\":0,\"Reason\":\"Test\",\"Interrupted\":false}}";

        [Serializable] internal sealed class Document { public RecordingHeader Header; public RowDocument[] Records; public SummaryDocument Summary; }
        [Serializable] internal sealed class RowDocument { public string Kind; public double Time; public RecordingFrame Frame; public RecordedOperation Operation; }
        [Serializable] internal sealed class SummaryDocument { public double Duration; }
    }
}
