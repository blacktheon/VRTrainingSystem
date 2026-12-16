// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DSTA.VRNet.Recording;
using DSTA.VRNet.Training;
using UnityEngine;

/// <summary>Sample presentation for the generic reader. No network writes occur during replay.</summary>
public sealed class DemoReplay : MonoBehaviour
{
    public DemoTrainingSession Training;
    public TrainingPlaybackClock Clock { get; private set; } = new();
    public bool Active => _opening != null || _reader != null || _closing;
    public bool Loading => _opening != null;
    public bool Closing => _closing;
    public string Error { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string SessionTitle { get; private set; } = "";
    public string Scenario { get; private set; } = "";
    public string OpenedId { get; private set; }
    public float Progress => _progress;
    public DemoTrainingSession.RoomState Room { get; private set; }
    public RecordedOperation[] Operations { get; private set; } = Array.Empty<RecordedOperation>();
    RecordingEventFilter _events;
    string _actor = "";
    public bool ImportantOnly { get; private set; } = true;
    public RecordedActor[] Participants => _sample?.Before?.Actors ?? Array.Empty<RecordedActor>();
    public string ParticipantLabel => string.IsNullOrEmpty(_actor) ? "All participants" :
        Participants.FirstOrDefault(a=>a.Id == _actor)?.Name ?? "Selected participant";

    public string FilterActor => _actor;
    double _from, _until = double.PositiveInfinity;
    public void FilterRange(double from, double until)
    {
        _from = from;
        _until = until;
        RequestOperationPage(0);
    }

    static int FirstAt(RecordingEventFilter events, double time)
    {
        int lo = 0, hi = events.Count;
        while (lo < hi)
        {
            int m = lo + (hi - lo) / 2;
            if (events[m].Time < time) lo = m + 1;
            else hi = m;
        }
        return lo;
    }

    public void NextParticipant()
    {
        var list = Participants;
        int index = Array.FindIndex(list, p=>p.Id == _actor);
        _actor = index + 1 < list.Length ? list[index + 1].Id : "";
        RequestOperationPage(0);
    }

    public void ToggleImportance() { ImportantOnly = !ImportantOnly; RequestOperationPage(0); }

    public int OperationCount { get; private set; }
    public int OperationPage { get; private set; }
    public int OperationPageCount => Math.Max(1, (OperationCount + 9) / 10);
    public int OperationsRevision { get; private set; }
    public int SelectedOperation { get; private set; } = -1;
    public string Status => Loading ? "Opening recording…" : Closing ? "Closing replay…" :
        !Active ? Error : Clock.Waiting ? "Waiting for background loading…" : !Clock.Complete ? "Background loading · ready through " + FormatTime(Clock.Available) : "Replay ready";
    RecordingReader _reader;
    Task<RecordingReader> _opening;
    Task<ReadResult> _reading;
    CancellationTokenSource _cancel;
    DemoReplayAvatars _avatars;
    RecordingSample _sample;
    bool _closing;
    int _seekVersion, _appliedSeek = -1;
    double _nextRead, _nextIndex;
    volatile float _progress;
    int _pageVersion, _appliedPage = -1;
    DemoLightingController[] _lights;

    sealed class ReadResult
    {
        public int Version;
        public RecordingSample Sample;
        public RecordedOperation[] Operations;
        public double Duration, Available;
        public bool Complete;
        public int OperationCount, PageVersion;
    }

    public bool Open(RecordingInfo info)
    {
        Error = "";
        if (Training == null || !Training.Instructor || Active || Training.NetworkBusy || Training.Recorder.IsRecording || Training.Recorder.Store.IsSaving)
        { Error = "Stop training and wait for saving before opening a replay."; return false; }
        if (info == null || info.IsProtected || info.Status == RecordingStatus.Invalid)
        { Error = "This recording is unavailable or still saving."; return false; }
        string path;
        try { path = Training.Recorder.Store.PathFor(info.Id); }
        catch (Exception error) { Error = error.Message; return false; }
        OpenedId = info.Id; Title = SessionTitle = info.Header?.Title ?? info.Id;
        Scenario = info.Header?.Scenario ?? "";
        if (!string.IsNullOrWhiteSpace(info.Header?.Scenario)) Title += " · " + info.Header.Scenario;
        Training.Archive?.ReviewOnOpen(info.Id);
        _from = 0; _until = double.PositiveInfinity;
        _events = new RecordingEventFilter(); _actor = ""; ImportantOnly = true;
        _progress = 0; _cancel = new CancellationTokenSource(); var token = _cancel.Token;
        Clock = new TrainingPlaybackClock(); _sample = null; Room = null;
        SelectedOperation = -1; OperationCount = OperationPage = 0; _pageVersion = 0; _appliedPage = -1;
        Operations = Array.Empty<RecordedOperation>(); OperationsRevision++;
        _opening = Task.Run(() => RecordingReader.OpenProgressive(path, 10, token, p => _progress = (float)p), token);
        return true;
    }
    public void Close()
    {
        if (!Active && _cancel == null && OpenedId == null) return;
        Clock.SetPlaying(false);
        _closing = true;
        _cancel?.Cancel();
        FinishCloseIfReady();
    }
    public void Seek(double time)
    {
        if (_reader == null || Closing) return;
        Clock.Seek(time); _seekVersion++; _nextRead = 0;
    }
    public void JumpTo(int index)
    {
        if (index < 0 || index >= Operations.Length) return;
        SelectedOperation = index; Seek(Operations[index].Time);
    }
    public void RequestOperationPage(int page)
    {
        OperationPage = Math.Clamp(page, 0, OperationPageCount - 1);
        _pageVersion++; _nextRead = 0;
    }
    public void TogglePlaying()
    {
        if (_reader == null || Closing) return;
        if (Clock.Complete && Clock.Time >= Clock.Duration) Seek(0);
        Clock.SetPlaying(!Clock.Playing);
    }
    void Update()
    {
        if (Closing) { FinishCloseIfReady(); return; }
        if (Active && Training != null && Training.NetworkBusy) { Close(); return; }
        if (_opening != null && _opening.IsCompleted)
        {
            try
            {
                _reader = _opening.GetAwaiter().GetResult(); _opening = null;
                if (_reader.Header.ProjectId != DemoTrainingSession.ProjectId || _reader.Header.ContentVersion != DemoTrainingSession.ContentVersion)
                    throw new InvalidOperationException("This recording needs its original project's replay presenter.");
                Clock.SetAvailable(_reader.Duration, _reader.AvailableDuration, _reader.Complete);
                _seekVersion++; _appliedSeek = -1; _nextRead = _nextIndex = 0;
                if (_avatars == null) _avatars = gameObject.AddComponent<DemoReplayAvatars>();
                _lights = FindObjectsByType<DemoLightingController>(FindObjectsSortMode.None);
                Training.Spectator?.ShowOverview();
                Clock.SetPlaying(true);
            }
            catch (Exception error) { _opening = null; Error = "Could not open replay: " + error.GetBaseException().Message; Close(); return; }
        }
        if (_reader == null) return;
        if (_reading != null && _reading.IsCompleted)
        {
            try
            {
                var result = _reading.GetAwaiter().GetResult(); _reading = null;
                Clock.SetAvailable(result.Duration, result.Available, result.Complete);
                if (result.Version == _seekVersion) { _sample = result.Sample; _appliedSeek = result.Version; }
                if (result.PageVersion == _pageVersion) OperationCount = result.OperationCount;
                if (result.Operations != null && result.PageVersion == _pageVersion)
                { Operations = result.Operations; _appliedPage = result.PageVersion; OperationsRevision++; }
            }
            catch (Exception error) { _reading = null; Error = "Could not read replay: " + error.GetBaseException().Message; Close(); return; }
        }
        if (_appliedSeek == _seekVersion) Clock.Advance(Time.unscaledDeltaTime);
        if (_sample != null && _appliedSeek == _seekVersion)
        {
            try
            {
                _avatars.Present(_sample, Clock.Time);
                Training.Spectator?.SetPresentationTargets(_avatars.Targets);
                var state = _sample.Before?.States?.FirstOrDefault(x => x != null && x.Id == "demo.room");
                if (state == null || _lastState != state.Json)
                {
                    Room = DecodeRoom(state?.Json); _lastState = state?.Json;
                    if (_lights != null) foreach (var light in _lights) if (light != null) light.SetReplayNight(Room?.Night);
                }
            }
            catch (Exception error) { Error = "Could not present replay: " + error.GetBaseException().Message; Close(); return; }
        }
        if (_reading == null && (Time.unscaledTimeAsDouble >= _nextRead || _appliedSeek != _seekVersion))
        {
            double requested = Clock.Time; int version = _seekVersion;
            bool index = !Clock.Complete && Time.unscaledTimeAsDouble >= _nextIndex;
            _nextRead = Time.unscaledTimeAsDouble + .04;
            if (index) _nextIndex = Time.unscaledTimeAsDouble + .08;
            var reader = _reader; var token = _cancel.Token;
            int page = OperationPage, pageVersion = _pageVersion, appliedPage = _appliedPage, oldCount = OperationCount;
            var events = _events;
            string actor = _actor;
            bool important = ImportantOnly;
            double from = _from, until = _until;
            _reading = Task.Run(() =>
            {
                if (index) reader.IndexMore(.008, token);
                token.ThrowIfCancellationRequested();
                events.Update(reader.Operations, actor, important);
                int first = FirstAt(events, from);
                int count = FirstAt(events, until) - first;
                RecordedOperation[] operations = null;
                if (pageVersion != appliedPage || count != oldCount)
                {
                    var rows = new List<RecordedOperation>();
                    for (int i = page * 10; i < count && i < page * 10 + 10; i++) rows.Add(events[first + i]);
                    operations = rows.ToArray();
                }
                return new ReadResult { Version = version, Sample = reader.Read(requested), Duration = reader.Duration,
                    Available = reader.AvailableDuration, Complete = reader.Complete,
                    Operations = operations, OperationCount = count, PageVersion = pageVersion };
            }, token);
        }
    }
    string _lastState;
    void FinishCloseIfReady()
    {
        if (_opening != null && !_opening.IsCompleted || _reading != null && !_reading.IsCompleted) return;
        if (_opening != null)
        {
            try { _opening.GetAwaiter().GetResult()?.Dispose(); } catch (Exception) { }
            _opening = null;
        }
        if (_reading != null) { try { _reading.GetAwaiter().GetResult(); } catch (Exception) { } _reading = null; }
        _reader?.Dispose(); _reader = null; _cancel?.Dispose(); _cancel = null;
        _avatars?.Clear(); _events = null; _sample = null; Room = null; _lastState = null; OpenedId = null;
        if (_lights != null) foreach (var light in _lights) if (light != null) light.SetReplayNight(null);
        _lights = null;
        Training?.Spectator?.SetPresentationTargets(null); Training?.Spectator?.ShowOverview();
        _closing = false;
    }
    void OnDestroy()
    {
        _cancel?.Cancel();
        var opening = _opening; var reading = _reading; var reader = _reader; var cancel = _cancel;
        // Workers only hold immutable data/managed IO. Dispose after they leave the reader.
        _ = Task.Run(async () =>
        {
            try { if (opening != null) (await opening)?.Dispose(); } catch (Exception) { }
            try { if (reading != null) await reading; } catch (Exception) { }
            reader?.Dispose(); cancel?.Dispose();
        });
    }
    static DemoTrainingSession.RoomState DecodeRoom(string json)
    {
        if (json == null) return null;
        var room = JsonUtility.FromJson<DemoTrainingSession.RoomState>(json);
        if (room == null || room.Controls == null || room.Controls.Length > 256)
            throw new InvalidOperationException("The recorded control state is invalid.");
        var ids = new HashSet<string>();
        foreach (var control in room.Controls)
            if (string.IsNullOrEmpty(control.Id) || !ids.Add(control.Id) || !float.IsFinite(control.Value) || control.Value < 0 || control.Value > 1)
                throw new InvalidOperationException("The recorded control value is invalid.");
        return room;
    }
    public static string FormatTime(double value)
    {
        if (!double.IsFinite(value) || value >= TimeSpan.MaxValue.TotalSeconds - 1) return "Invalid time";
        var time = TimeSpan.FromSeconds(Math.Max(0, value));
        return $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }
}
}
