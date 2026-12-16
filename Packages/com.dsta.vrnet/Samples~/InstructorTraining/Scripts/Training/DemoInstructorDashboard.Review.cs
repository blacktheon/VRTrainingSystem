// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.IO;
using System.Linq;
using System.Text;
using DSTA.VRNet.Archive;
using DSTA.VRNet.Recording;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class DemoInstructorDashboard
{
    RectTransform _room;
    Button _scenario, _start;
    Text _members, _waitStatus, _reviewStatus;
    string _cachedLabel;
    string _person = "";
    string _opened;
    int _lastReview;
    bool _showingReview;
    static readonly Color Mint = new(.46f, .93f, .78f);
    static readonly Color Green = new(.06f, .41f, .31f);

    void BuildLobby()
    {
        _room = DemoTrainingUI.Rect(_canvas.transform, "Lobby", 0, 0, 576, 588);
        _room.anchorMin = _room.anchorMax = _room.pivot = new Vector2(.5f,.5f);
        _room.anchoredPosition = new Vector2(160,0);
        DemoTrainingUI.Image(_room,DemoTrainingUI.Background);
        DemoTrainingUI.Text(_room,"TRAINING LOBBY",26,24,524,38,25).color = Mint;
        DemoTrainingUI.Text(_room,"Exercise   /   Tap to change",26,78,524,32,18);
        _scenario = DemoTrainingUI.Button(_room,"Exercise",26,114,524,52,() =>
        {
            var lobby = Training.Lobby;
            if (lobby && lobby.ScenarioCount > 0) lobby.SelectScenario((lobby.SelectedIndex+1)%lobby.ScenarioCount);
        });
        _waitStatus = DemoTrainingUI.Text(_room,"",26,190,524,40,20);
        var list = DemoTrainingUI.Scroll(_room,26,236,524,216,out _);
        _members = DemoTrainingUI.Text(list,"",12,12,496,200,19);
        _start = DemoTrainingUI.Button(_room,"Start training",26,478,524,58,() =>
        {
            if (Training.Waiting && Training.Lobby.StartTraining()) _room.gameObject.SetActive(false);
        });
        _start.image.color = Green;
        DemoTrainingUI.Text(_room,"Recording starts when training begins.",28,548,518,30,16);
        _room.gameObject.SetActive(false);
    }

    void UpdateLobby()
    {
        var room = Training.Lobby;
        _room.gameObject.SetActive(Training.Waiting);
        if (!Training.Waiting) return;
        _scenario.GetComponentInChildren<Text>().text = room.Scenario + "   ›";
        var rows = new StringBuilder();
        int ready = 0;
        for (int i = 0; i < room.MemberCount; i++)
        {
            var person = room.MemberAt(i);
            if (person.Ready) ready++;
            string label = string.IsNullOrEmpty(person.Name) ? "Joining…" : person.Name;
            rows.AppendLine($"{label}    ·    {room.RoleAt(person.Role)}    ·    {(person.Ready ? "Ready" : "Choosing")}");
        }
        _members.text = rows.Length == 0 ? "Waiting for trainees to join" : rows.ToString();
        float height = Mathf.Max(216,_members.preferredHeight+24);
        _members.rectTransform.sizeDelta = new Vector2(496,height-12);
        ((RectTransform)_members.transform.parent).sizeDelta = new Vector2(524,height);
        _waitStatus.text = $"{ready} of {room.MemberCount} ready    ·    Minimum {Training.MinimumReady}";
        _start.interactable = room.CanStart && !Training.Recorder.Store.IsSaving;
    }

    void ArchiveSettings()
    {
        var panel = Window("PC archive");
        var archive = Training.Archive;
        bool enabled = archive.UploadEnabled, review = archive.LocalReviewEnabled;
        string file = Path.Combine(Application.persistentDataPath,"vrnet-tablet.json");
        DemoTrainingUI.Text(panel,"For first pairing, copy the PC setup file here. Keep the file private.\n"+file,26,78,765,98,17);
        DemoTrainingUI.Text(panel,"HTTPS address   /   Leave blank to use the setup file",26,188,765,30,18);
        var address = DemoTrainingUI.Input(panel,archive.Address,26,223,765,46);
        address.characterLimit = 256;
        var upload = DemoTrainingUI.Button(panel,"",26,289,375,52,null);
        var ai = DemoTrainingUI.Button(panel,"",415,289,376,52,null);
        void Refresh()
        {
            upload.GetComponentInChildren<Text>().text = "Upload recordings   ·   " + (enabled?"On":"Off");
            ai.GetComponentInChildren<Text>().text = "Local AI review   ·   " + (review?"On":"Off");
            ai.interactable = enabled;
        }
        upload.onClick.AddListener(()=>{ enabled = !enabled; Refresh(); });
        ai.onClick.AddListener(()=>{ review = !review; Refresh(); });
        Refresh();
        DemoTrainingUI.Text(panel,"Uploads include all completed, unarchived sessions and participant poses. Instructor notes stay on this device. AI review is optional.",26,366,760,71,18);
        var message = DemoTrainingUI.Text(panel,archive.Status,26,448,765,80,17);
        message.color = Mint;
        DemoTrainingUI.Button(panel,"Retry",26,553,174,54,()=>{archive.Retry();message.text="Retry requested.";});
        void Save(bool import)
        {
            try
            {
                if (import && !File.Exists(file)) { message.text = "Copy the setup file to the location above first."; return; }
                string setup = import ? File.ReadAllText(file) : null;
                string target = import && address.text == archive.Address ? "" : address.text;
                if (archive.Configure(setup,target,enabled,review,out var error)) ShowRecords();
                else message.text = error;
            }
            catch (Exception) { message.text = "Could not read the private setup file."; }
        }
        DemoTrainingUI.Button(panel,"Import and save",212,553,282,54,()=>Save(true));
        DemoTrainingUI.Button(panel,"Save",506,553,285,54,()=>Save(false)).interactable=archive.Configured;
    }

    void AddBookmark()
    {
        bool playback = Training.Replay.Active;
        string id = playback ? Training.Replay.OpenedId : Training.RecordingId;
        if (string.IsNullOrEmpty(id)) return;
        double time = playback ? Training.Replay.Clock.Time : Training.Recorder.Elapsed;
        string person = playback ? _person : "";
        try
        {
            Training.Recorder.Store.Review(id).Bookmark(time,"",person);
            _recent.text = "Saved at " + DemoReplay.FormatTime(time);
            if (playback) ShowReview();
            else { _savedAt = time; _confirmUntil = Time.unscaledTimeAsDouble + 2; }
        }
        catch (Exception e) { _status = "Could not save bookmark. " + e.Message; }
    }

    double _savedAt, _confirmUntil;
    void UpdateReview()
    {
        if (_confirmUntil > Time.unscaledTimeAsDouble) _recent.text = "Bookmark saved   ·   " + DemoReplay.FormatTime(_savedAt);
        if (_opened != Training.Replay.OpenedId)
        {
            _opened = Training.Replay.OpenedId;
            _person = "";
            if (_showingReview) CloseModal();
        }
        if (!_showingReview || _modal == null) return;
        if (_lastReview != Training.Archive.ReviewRevision) { ShowReview(); return; }
        if (_reviewStatus) _reviewStatus.text = _cachedLabel ?? Training.Archive.ReviewStatus(_opened);
    }

    void Jump(double time)
    {
        if (time > Training.Replay.Clock.Available)
        { if (_reviewStatus) _reviewStatus.text = "Still indexing this part of the session."; return; }
        Training.Replay.Seek(time); CloseModal();
    }

    void ShowReview()
    {
        if (!Training.Replay.Active || Training.Replay.Closing || Training.Replay.Loading) return;
        Training.Replay.Clock.SetPlaying(false);
        var panel = Window("Session review");
        _opened = Training.Replay.OpenedId;
        _showingReview = true;
        _lastReview = Training.Archive.ReviewRevision;
        var people = Training.Replay.Participants;
        var person = people.FirstOrDefault(p => p.Id == _person);
        string Label(string id) => string.IsNullOrEmpty(id) ? "Session" : people.FirstOrDefault(x=>x.Id==id)?.Name ?? "Participant";
        DemoTrainingUI.Button(panel,person == null ? "All participants   ›" : person.Name + "   ›",24,75,278,48,()=>
        {
            int index = Array.FindIndex(people, p=>p.Id == _person);
            _person = index+1 < people.Length ? people[index+1].Id : "";
            ShowReview();
        });
        DemoTrainingUI.Button(panel,"Feedback",315,75,213,48,()=>Feedback(person)).interactable = person != null;
        DemoTrainingUI.Button(panel,"Bookmark now",541,75,255,48,AddBookmark);
        _reviewStatus = DemoTrainingUI.Text(panel,"",26,140,735,35,17);
        _reviewStatus.color = Mint;
        _cachedLabel = null;
        var list = DemoTrainingUI.Scroll(panel,24,180,772,438,out _);
        float y = 12;
        try
        {
            var notes = Training.Recorder.Store.Review(_opened);
            var report = Training.Archive.Report(_opened);
            if (report != null)
                _cachedLabel = report.ResultLabel() + (string.IsNullOrEmpty(report.Model) ? "" : " · " + report.Model);
            bool Show(string id) => string.IsNullOrEmpty(_person) || _person == id;
            void Heading(string title)
            {
                DemoTrainingUI.Text(list,title,14,y,736,30,18).color = Mint;
                y += 36;
            }
            Heading("BOOKMARKS");
            var bookmarks = notes.Bookmarks.Where(b=>Show(b.ActorId)).ToArray();
            if (bookmarks.Length == 0) { DemoTrainingUI.Text(list,"No bookmarks yet.",14,y,736,32,17); y += 42; }
            foreach (var mark in bookmarks)
            {
                string label = string.IsNullOrWhiteSpace(mark.Note) ? Label(mark.ActorId) : mark.Note;
                DemoTrainingUI.Button(list,DemoReplay.FormatTime(mark.Time)+"    "+label,14,y,590,52,()=>Jump(mark.Time));
                DemoTrainingUI.Button(list,"Edit",618,y,132,52,()=>EditBookmark(mark));
                y += 64;
            }
            Heading("REVIEW FLAGS");
            var flags = (report?.Flags ?? Array.Empty<DebriefFlag>()).Where(f=>Show(f.ActorId)&&!notes.Dismissed(f.Id)).ToArray();
            if (flags.Length == 0) { DemoTrainingUI.Text(list,"No flags to show.",14,y,732,35,17); y += 42; }
            foreach (var flag in flags)
            {
                DemoTrainingUI.Button(list,DemoReplay.FormatTime(flag.Time),14,y,131,48,()=>Jump(flag.Time));
                DemoTrainingUI.Button(list,"Dismiss",618,y,132,48,()=>SaveNotes(n=>n.Dismiss(flag.Id)));
                var item = DemoTrainingUI.Text(list,Label(flag.ActorId)+"   ·   "+flag.Fact+"\n"+flag.Question,161,y,444,120,17);
                float height = Mathf.Max(68,item.preferredHeight+8);
                item.rectTransform.sizeDelta = new Vector2(444,height);
                y += height + 16;
            }
        }
        catch (Exception) { DemoTrainingUI.Text(list,"Notes unavailable. The original replay is unchanged.",14,y,720,48,17); }
        list.sizeDelta = new Vector2(772, Mathf.Max(y+32,438));
    }

    void SaveNotes(Action<RecordingReview> change)
    {
        try { change(Training.Recorder.Store.Review(_opened)); ShowReview(); }
        catch (Exception e) { var panel = Window("Could not save notes"); DemoTrainingUI.Text(panel,e.Message,24,90,758,220,19); }
    }

    void EditBookmark(ReviewBookmark mark)
    {
        var panel = Window("Bookmark   /   "+DemoReplay.FormatTime(mark.Time));
        DemoTrainingUI.Text(panel,"Private note on this device",24,126,740,34,21);
        var note = DemoTrainingUI.Input(panel,mark.Note,24,178,762,62);
        DemoTrainingUI.Button(panel,"Delete",24,525,214,52,()=>SaveNotes(n=>n.RemoveBookmark(mark.Id)));
        DemoTrainingUI.Button(panel,"Save note",500,525,286,52,()=>SaveNotes(n=>n.EditBookmark(mark.Id,note.text)));
    }

    void Feedback(RecordedActor person)
    {
        if (person == null) return;
        var panel = Window("Instructor feedback");
        var note = Training.Recorder.Store.Review(_opened).Assessments.FirstOrDefault(a=>a.ActorId==person.Id);
        var suggestion = Training.Archive.Report(_opened)?.Flags.FirstOrDefault(f=>f.ActorId==person.Id && f.SuggestedScore>=0);
        int rating = note?.Rating ?? -1;
        DemoTrainingUI.Text(panel,person.Name+"   ·   "+person.Role,26,84,755,44,24).color = Mint;
        DemoTrainingUI.Text(panel,suggestion == null ? "No automatic rating. Enter your own assessment." :
            "AI suggestion   ·   Review together (1)\n"+suggestion.Fact,26,148,744,82,19);
        var options = new[] { "Unrated", "Try again", "Review together", "Achieved" };
        var buttons = new Button[options.Length];
        void Refresh() { for (int i=0; i<buttons.Length; i++) buttons[i].image.color = rating==i-1 ? Green : DemoTrainingUI.ButtonColor; }
        for (int i=0;i<options.Length;i++)
        {
            int score = i-1;
            buttons[i]=DemoTrainingUI.Button(panel,options[i],26+i*192,245,182,56,()=>{rating=score;Refresh();});
        }
        Refresh();
        DemoTrainingUI.Text(panel,"Private instructor note",26,343,735,38,18);
        var input=DemoTrainingUI.Input(panel,note?.Note??"",26,390,758,64);
        DemoTrainingUI.Button(panel,"Save feedback",26,528,758,56,()=>SaveNotes(n=>n.Assess(person.Id,rating,input.text)));
    }
}
}
