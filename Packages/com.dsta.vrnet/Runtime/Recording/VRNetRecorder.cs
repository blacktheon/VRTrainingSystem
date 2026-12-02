using System;
using System.IO;
using UnityEngine;

namespace DSTA.VRNet.Recording
{
    /// <summary>Optional main-thread snapshot sampler. Disk work belongs to RecordingStore.</summary>
    public sealed class VRNetRecorder : MonoBehaviour
    {
        RecordingStore _store;
        IRecordingSource _source;
        double _startedAt, _nextSample, _interval, _elapsed;
        bool _ownsStore;
        string _error = "";

        public RecordingStore Store
        {
            get
            {
                if (_store == null)
                {
                    _store = new RecordingStore(Path.Combine(Application.persistentDataPath, "VRNetRecordings"));
                    _ownsStore = true;
                }
                return _store;
            }
            set
            {
                if (ReferenceEquals(_store, value)) return;
                if (_store != null && (_store.IsRecording || _store.IsSaving)) throw new InvalidOperationException("Finish saving before replacing the recording store.");
                if (_ownsStore) _store?.Dispose();
                _store = value; _ownsStore = false;
            }
        }
        public double Elapsed => IsRecording ? Math.Max(_elapsed, Time.realtimeSinceStartupAsDouble - _startedAt) : _elapsed;
        public bool IsRecording => _source != null && _store != null && _store.IsRecording;
        public string Error => string.IsNullOrEmpty(_error) ? _store?.Error ?? "" : _error;

        public bool Begin(RecordingHeader header, IRecordingSource source)
        {
            if (source == null) { _error = "A recording source is required."; return false; }
            if (IsRecording) return false;
            _error = "";
            if (!Store.Begin(header)) return false;
            _source = source; _startedAt = Time.realtimeSinceStartupAsDouble; _elapsed = 0;
            _interval = 1.0 / header.SampleRate; _nextSample = _interval;
            if (Capture(0)) return true;
            FinishFailure("Initial snapshot failed");
            return false;
        }

        void Update()
        {
            if (!IsRecording) return;
            double time = Elapsed;
            if (time < _nextSample) return;
            // Stay on the elapsed-time grid without inventing poses for missed render frames.
            _nextSample += (Math.Floor((time - _nextSample) / _interval) + 1) * _interval;
            if (!Capture(NextTimestamp())) FinishFailure("Snapshot capture failed");
        }

        double NextTimestamp()
        {
            // Coarse device clocks can report the same time for several transitions.
            // Give each snapshot its own seek position, including the final snapshot.
            double step = Math.Max(.000001, Math.Abs(_elapsed) * .000000000001);
            return Math.Max(Elapsed, _elapsed + step);
        }

        bool Capture(double time)
        {
            try
            {
                var frame = _source.CaptureFrame();
                if (!_store.AppendFrame(time, frame)) return false;
                _elapsed = time;
                return true;
            }
            catch (Exception e) { _error = "Could not capture a recording snapshot: " + e.Message; return false; }
        }

        public bool RecordOperation(RecordedOperation operation)
        {
            if (!IsRecording) return false;
            double time = NextTimestamp();
            if (!_store.AppendOperation(time, operation)) { FinishFailure("Operation recording failed"); return false; }
            _elapsed = time;
            // Called after an accepted live transition: preserve its absolute state even between sample ticks.
            if (Capture(time)) return true;
            FinishFailure("Operation snapshot failed");
            return false;
        }

        public bool Finish(string reason = "Stopped")
        {
            if (_source == null) return false;
            double time = NextTimestamp();
            if (_store.IsRecording && !Capture(time))
            {
                FinishFailure("Final snapshot failed");
                return false;
            }
            bool finished = _store.IsRecording && _store.Finish(time, reason);
            _elapsed = time; _source = null;
            return finished;
        }

        void FinishFailure(string reason)
        {
            double time = Elapsed;
            if (string.IsNullOrEmpty(_error)) _error = string.IsNullOrEmpty(_store?.Error) ? reason : _store.Error;
            if (_store != null && _store.IsRecording) _store.FinishInterrupted(time, _error);
            _elapsed = time; _source = null;
        }

        void OnDisable() => Finish("Recorder disabled");
        void OnApplicationQuit() { Finish("Application quit"); _store?.WaitForIdle(2000); }
        void OnDestroy()
        {
            Finish("Recorder destroyed");
            if (_ownsStore) { _store?.Dispose(); _store = null; }
        }
    }
}
