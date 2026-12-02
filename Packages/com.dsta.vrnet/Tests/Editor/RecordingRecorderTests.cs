using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DSTA.VRNet.Recording;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DSTA.VRNet.Tests
{
    public class RecordingRecorderTests
    {
        string _directory;
        GameObject _object;
        RecordingStore _store;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "vrnet-recorder-tests-" + Guid.NewGuid().ToString("N"));
            _store = new RecordingStore(_directory);
            _object = new GameObject("Recording test");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_object);
            _store.Dispose();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void OperationsCaptureShortStateTransitionsBetweenScheduledFrames()
        {
            var recorder = _object.AddComponent<VRNetRecorder>();
            recorder.Store = _store;
            var source = new Source();
            var header = RecordingStorageTests.Header();
            Assert.That(recorder.Begin(header, source), Is.True);
            source.State = "pressed";
            Assert.That(recorder.RecordOperation(new RecordedOperation { Label = "Press", Phase = "Begin" }), Is.True);
            source.State = "released";
            Assert.That(recorder.RecordOperation(new RecordedOperation { Label = "Release", Phase = "End" }), Is.True);
            Assert.That(recorder.Finish(), Is.True);
            Assert.That(_store.WaitForIdle(5000), Is.True);
            var file = JsonUtility.FromJson<RecordingStorageTests.Document>(File.ReadAllText(_store.PathFor(header.SessionId)));
            var states = file.Records.Where(row => row.Kind == "frame").Select(row => row.Frame.States[0].Json).ToArray();
            Assert.That(states, Does.Contain("pressed"));
            Assert.That(states, Does.Contain("released"));
            Assert.That(file.Records.Count(row => row.Kind == "operation"), Is.EqualTo(2));
        }

        [Test]
        public void RenderGapCapturesOneCurrentPoseWithoutInventingHistoricalSamples()
        {
            var recorder = _object.AddComponent<VRNetRecorder>();
            recorder.Store = _store;
            var header = RecordingStorageTests.Header();
            Assert.That(recorder.Begin(header, new Source()), Is.True);
            typeof(VRNetRecorder).GetField("_startedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(recorder, Time.realtimeSinceStartupAsDouble - 5);
            Invoke(recorder, "Update");
            recorder.Finish();
            Assert.That(_store.WaitForIdle(5000), Is.True);
            var file = JsonUtility.FromJson<RecordingStorageTests.Document>(File.ReadAllText(_store.PathFor(header.SessionId)));
            var frames = file.Records.Where(row => row.Kind == "frame").ToArray();
            Assert.That(frames.Length, Is.InRange(2, 3));
            Assert.That(frames[1].Time, Is.GreaterThanOrEqualTo(5));
        }

        [Test]
        public void DisablingRecorderFinalizesTheSession()
        {
            var recorder = _object.AddComponent<VRNetRecorder>();
            recorder.Store = _store;
            var header = RecordingStorageTests.Header();
            Assert.That(recorder.Begin(header, new Source()), Is.True);
            Invoke(recorder, "OnDisable");
            Assert.That(recorder.IsRecording, Is.False);
            Assert.That(_store.WaitForIdle(5000), Is.True);
            Assert.That(_store.List().Single().Status, Is.EqualTo(RecordingStatus.Complete));
        }

        [Test]
        public void OperationsOnTheSameClockTickHaveDistinctSeekableTransitionSnapshots()
        {
            var recorder = _object.AddComponent<VRNetRecorder>();
            recorder.Store = _store;
            var source = new Source();
            var header = RecordingStorageTests.Header();
            Assert.That(recorder.Begin(header, source), Is.True);
            typeof(VRNetRecorder).GetField("_startedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(recorder, Time.realtimeSinceStartupAsDouble + 60);
            source.State = "pressed";
            Assert.That(recorder.RecordOperation(new RecordedOperation { Label = "Press", Phase = "Begin" }), Is.True);
            source.State = "released";
            Assert.That(recorder.RecordOperation(new RecordedOperation { Label = "Release", Phase = "End" }), Is.True);
            source.State = "finished";
            Assert.That(recorder.Finish(), Is.True);
            Assert.That(_store.WaitForIdle(5000), Is.True);

            using var reader = RecordingReader.OpenProgressive(_store.PathFor(header.SessionId));
            var press = reader.Operations[0]; var release = reader.Operations[1];
            Assert.That(press.Time, Is.GreaterThan(0));
            Assert.That(release.Time, Is.GreaterThan(press.Time));
            Assert.That(reader.Read(press.Time).Before.States[0].Json, Is.EqualTo("pressed"));
            Assert.That(reader.Read(release.Time).Before.States[0].Json, Is.EqualTo("released"));
            Assert.That(reader.Read(reader.Duration).Before.States[0].Json, Is.EqualTo("finished"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedSnapshotPreservesAnInterruptedReadablePrefixWithoutRecapturing(bool duringFinish)
        {
            var recorder = _object.AddComponent<VRNetRecorder>();
            recorder.Store = _store;
            var source = new Source();
            var header = RecordingStorageTests.Header();
            Assert.That(recorder.Begin(header, source), Is.True);
            source.ThrowOnCapture = true;
            typeof(VRNetRecorder).GetField("_startedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(recorder, Time.realtimeSinceStartupAsDouble - .2);
            if (duringFinish) recorder.Finish(); else Invoke(recorder, "Update");
            Assert.That(_store.WaitForIdle(5000), Is.True);
            Assert.That(recorder.IsRecording, Is.False);
            Assert.That(recorder.Error, Does.Contain("Source unavailable"));
            Assert.That(source.CaptureCount, Is.EqualTo(2), "A failing source is called once, then the accepted prefix is finalized.");
            Assert.That(_store.List().Single().Status, Is.EqualTo(RecordingStatus.Interrupted));
            using var reader = RecordingReader.OpenProgressive(_store.PathFor(header.SessionId));
            Assert.That(reader.Read(reader.Duration).Before.States[0].Json, Is.EqualTo("initial"));
        }

        sealed class Source : IRecordingSource
        {
            public string State = "initial";
            public bool ThrowOnCapture;
            public int CaptureCount;
            public RecordingFrame CaptureFrame()
            {
                CaptureCount++;
                if (ThrowOnCapture) throw new InvalidOperationException("Source unavailable");
                return RecordingStorageTests.Frame(1, State);
            }
        }

        static void Invoke(VRNetRecorder recorder, string method) => typeof(VRNetRecorder)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(recorder, null);
    }
}
