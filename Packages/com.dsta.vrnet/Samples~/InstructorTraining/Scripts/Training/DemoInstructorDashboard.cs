// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DSTA.VRNet.Recording;
using DSTA.VRNet.Archive;
using static DemoTabletUI;

/// <summary>Optional instructor presentation. No new UI is added by the network runtime.</summary>
public sealed partial class DemoInstructorDashboard : MonoBehaviour
{
    public DemoTrainingSession Training;
    public Texture2D InstructorIcons;
    public string Brand = "VRNet";
    public bool ModalOpen => _modal != null;
    DemoReplay Replay => Training.Replay;
    bool PlayingBack => Replay.Active;
    bool Ready => PlayingBack && !Replay.Loading && !Replay.Closing && Replay.Clock.Available > 0;
    bool Recording => Training.Recorder.IsRecording;
    bool CanCreate => !Training.NetworkBusy && !Training.Recorder.Store.IsSaving && !PlayingBack;

    Canvas _canvas;
    RectTransform _root, _stage, _side, _rail, _modal;
    Button _liveTab, _playbackTab, _feedbackTab, _primary, _bookmark, _saved, _day;
    Text _title, _subtitle, _people, _time, _recordStatus, _left, _right, _focusLabel;
    Vector2 _size;
    bool _expanded=true, _feedback, _played, _controls, _wasRunning, _wasWaiting, _layout=true;
    int _tab, _lastRevision = -1;
    string _status="Ready", _message="", _recordId, _focus;
    double _next, _messageUntil;
    RecordingReview _notes;
    DebriefReport _report;
    float Width => _size.x;
    float Height => _size.y;

    void Start()
    {
        _canvas = DemoTrainingUI.Canvas("VRNet instructor dashboard");
        _canvas.GetComponent<CanvasScaler>().referenceResolution = new Vector2(992,568);
        _root=Rect("Instructor workspace",_canvas.transform);
        Fill(_root);
        if(Training.Session!=null) Training.Session.OnStatusChanged+=Status;
    }
    void Status(string text) => _status=text;
    void Notify(string text) { _message=text; _messageUntil=Time.unscaledTimeAsDouble+3; }
    void Redraw() { _layout=true; _next=0; }
    void SelectTab(int i)
    {
        _tab=i; _sideKey=null; _next=0;
        if(!_expanded) { _expanded=true; Redraw(); }
    }
    void Update()
    {
        if(!_canvas || !Training || !Training.Archive) return;
        bool replay=PlayingBack;
        if(_played!=replay || _wasRunning!=Training.Running || _wasWaiting!=Training.Waiting)
        {
            _messageUntil=0; _played=replay; _wasRunning=Training.Running; _wasWaiting=Training.Waiting;
            _feedback=_controls=false; _expanded=true; _tab=replay?1:0; _focus=null;
            _part=0; _who=null; _drafts.Clear(); CloseModal(); Redraw();
        }
        string id=replay?Replay.OpenedId:Recording?Training.RecordingId:null;
        if(_recordId!=id || _lastRevision!=Training.Archive.ReviewRevision)
        {
            _lastRevision=Training.Archive.ReviewRevision;
            if(_recordId!=id)
            {
                _recordId=id; _notes=null;
                try { if(id!=null) _notes=Training.Recorder.Store.Review(id); }
                catch(Exception e) { Notify("Notes unavailable. "+e.Message); }
            }
            _report=replay && id!=null ? Training.Archive.Report(id):null;
            _sideKey=null; _marksKey=null;
        }
        if(Training.Spectator) Training.Spectator.InputBlocked=ModalOpen || _feedback || _controls;
        var size=_root.rect.size;
        if(size.x<1 || size.y<1) return;
        if(_layout || _size!=size)
        {
            _size=size; _layout=false;
            BuildWorkspace();
            _next=0;
        }
        if(replay && !_feedback) UpdateTransport();
        if(Time.unscaledTimeAsDouble < _next) return;
        _next=Time.unscaledTimeAsDouble+.15;
        Refresh();
    }

    void BuildWorkspace()
    {
        Clear(_root); Atlas=InstructorIcons;
        _sideKey=null; _marksKey=null;
        bool replay=PlayingBack;
        float w=Width,h=Height;
        float top=replay?168:109, bottom=replay?145:109;
        float sideW=_expanded?Mathf.Clamp((w-38)*.367f,330,415):0;
        float stageW=w-28-(_expanded?sideW+10:0), stageH=h-top-bottom;
        void Paper(float x,float y,float width,float height) =>
            Paint(Box("Paper",_root,x,y,width,height),PaperBg);
        // Leave the room camera unobstructed. There is no duplicate camera or render texture.
        Paper(0,0,w,top+51); Paper(0,h-bottom,w,bottom);
        Paper(0,top+51,14,stageH-51); Paper(14+stageW,top+51,w-14-stageW,stageH-51);
        var head=Box("Masthead",_root,0,0,w,61);
        Paint(head,Hex(0x1a2b3d),0,true,Hex(0x0d1c2a));
        var logo=Box("Mark",head,16,11,39,39);
        Paint(logo,Hex(0x315c4a),12,false,Hex(0x193e35));
        IconAt(logo,Glyph.Layers3,Hex(0xa9f5c8),22);
        Line(head,Brand,64,8,203,23,17,White,true);
        _subtitle=Line(head,"",64,30,Mathf.Min(268,w*.5f-236),19,12,Pale);
        var modes=Box("Modes",head,(w-316)/2,7.5f,316,46); Paint(modes,Deep,13);
        _liveTab=ActionAt(modes,"Live","Live",GoLive,4,4,84,38,!replay?Tone.Ivory:Tone.Plain,Glyph.Radio);
        _playbackTab=ActionAt(modes,"Replay","Replay",OpenReplay,91,4,96,38,replay&&!_feedback?Tone.Ivory:Tone.Plain,Glyph.RotateCcw);
        _feedbackTab=ActionAt(modes,"Feedback","Feedback",ToggleFeedback,190,4,122,38,_feedback?Tone.Ivory:Tone.Plain,Glyph.LockKeyhole);
        string action=_feedback?"Hide feedback":replay?"Recordings":Training.Waiting?"Cancel lobby":Training.Running?"Stop session":"Create lobby";
        _primary=ActionAt(head,action,action,PrimaryAction,w-169,11,154,39,replay?Tone.Glass:Training.Running?Tone.Danger:Tone.Primary,
            _feedback?Glyph.EyeOff:replay?Glyph.FolderOpen:Training.Running?Glyph.Square:Glyph.Plus);
        _title=Line(_root,"",15,69,267,31,20,Dark,true);
        _people=Line(_root,"",w-104,70,88,27,12,Secondary);
        var peopleIcon=IconAt(_root,Glyph.Users,Secondary,16); Place(peopleIcon.rectTransform,w-125,76,16,16);
        Paint(Box("Divider",_root,w-141,76,1,15),Border);
        _recordStatus=Line(_root,"",285,70,w-441,27,12,Secondary,false,TextAnchor.MiddleRight);
        if(!replay)
        {
            _badge=Line(_root,"Recording",190,72,100,25,12,Hex(0x99363a),true);
            _badge.gameObject.SetActive(Recording);
        }
        if(replay)
        {
            BuildParts();
            Place(_people.rectTransform,w-175,70,82,27);
            Place(peopleIcon.rectTransform,w-196,76,16,16);
            Place(R(_root.Find("Divider")),w-212,76,1,15);
            Place(_recordStatus.rectTransform,285,70,w-510,27);
            Paint(Box("Duration divider",_root,w-89,76,1,15),Border);
            _duration=Line(_root,"",w-85,70,70,27,12,Secondary,false,TextAnchor.MiddleRight);
        }
        var toolbar=Box("View switcher",_root,14,top,stageW,51);
        Paint(toolbar,Hex(0x132536),12,true,Navy);
        Paint(Box("Camera edge",toolbar,0,46,stageW,5),Navy);
        var nav=Box("Views",toolbar,9,6,188,40); Paint(nav,Deep,11);
        ActionAt(nav,"Room","Room",()=>{_controls=false;Redraw();},3,3,80,34,_controls?Tone.Plain:Tone.LightTab,Glyph.Box,12);
        ActionAt(nav,"Controls","Controls",()=>{_controls=true; Redraw();},85,3,100,34,_controls?Tone.LightTab:Tone.Plain,Glyph.Gauge,12);
        if(!replay)
            _day=ActionAt(toolbar,"Day or night","Day / night",Training.ToggleDayNight,208,8,116,35,Tone.Glass,Glyph.Eye,12);
        else
            _focusLabel=Line(toolbar,"",210,8,stageW-373,35,12,Pale);
        ActionAt(toolbar,"Side panel",_expanded?"Hide panel":"Show panel",()=>{_expanded=!_expanded;Redraw();},
            stageW-142,8,132,35,Tone.Glass,_expanded?Glyph.PanelRightClose:Glyph.PanelRightOpen,12);
        _stage=Box("Camera viewport",_root,14,top+51,stageW,stageH-51);
        if(Training.Spectator) Training.Spectator.SetInstructorViewport(_stage);
        if(_controls) BuildControls();
        else
        {
            ActionAt(_stage,"Overview","Overview",Overview,10,stageH-98,108,37,Tone.Glass,Glyph.Scan,12);
            var zoom=Box("Zoom",_stage,stageW-92,stageH-99,82,38); Paint(zoom,Deep,10,true);
            ActionAt(zoom,"Zoom out","",()=>Training.Spectator?.ZoomStep(false),0,0,41,38,Tone.Plain,Glyph.Minus);
            ActionAt(zoom,"Zoom in","",()=>Training.Spectator?.ZoomStep(true),41,0,41,38,Tone.Plain,Glyph.Plus);
        }
        _side=Box("Side panel card",_root,w-14-sideW,top,sideW,stageH);
        _side.gameObject.SetActive(_expanded);
        if(_expanded) Paint(_side,Card,14,true,null,true,Border);
        _rail=Box("Transport",_root,14,h-bottom+9,w-28,bottom-43);
        Paint(_rail,Hex(0x203446),14,true,Hex(0x142536),true);
        _bookmark=ActionAt(_rail,"Bookmark","Bookmark",AddBookmark,w-225,replay?40:6,181,54,Tone.Ivory,Glyph.BookmarkPlus,16);
        Label(_bookmark).fontStyle=FontStyle.Bold;
        if(replay) BuildTransport();
        else
        {
            _time=Line(_rail,"",18,8,325,29,21,White,true);
            _liveInfo=Line(_rail,"",18,36,355,22,12,Pale);
            _saved=ActionAt(_rail,"Saved moments","Saved moments",()=>SelectTab(1),w*.5f-117,13,206,40,Tone.Glass,Glyph.Bookmark);
        }
        _left=Line(_root,"",17,h-28,w*.53f,21,12,Secondary);
        _right=Line(_root,"",w*.56f,h-28,w*.44f-17,21,12,Secondary,false,TextAnchor.MiddleRight);
        if(_feedback) BuildFeedback();
    }

    Text _liveInfo, _duration, _badge;
    void Refresh()
    {
        bool replay=PlayingBack, ready=Ready;
        _subtitle.text=replay?Clip(Replay.SessionTitle,33):Training.Running?Clip(Training.Title,33):"Instructor console";
        _feedbackTab.interactable=ready;
        _primary.interactable=replay?ready:Training.Running||CanCreate;
        _title.text=replay?"Session review":Training.Waiting?"Session lobby":Training.Running?"Live session":"Training session";
        _bookmark.interactable=_notes!=null && (replay?ready:Recording);
        int n=replay?Replay.Participants.Length:Training.Lobby?Training.Lobby.MemberCount:0;
        _people.text=n==1?"1 person":n+" people";
        if(replay)
        {
            _recordStatus.text=Clip(Replay.Scenario,60);
            _duration.text=Duration(Replay.Clock.Duration);
            _focusLabel.text=Replay.Loading||Replay.Closing?Replay.Status:Replay.Clock.Playing?"Playing":"Paused";
            _left.text=Replay.Clock.Complete?"Review flags and bookmarks   ·   Select a time to jump":Replay.Status;
            _right.text=ReviewLabel();
            RefreshMarks();
        }
        else
        {
            _badge.gameObject.SetActive(Recording);
            _recordStatus.text=Training.Lobby?Training.Lobby.Scenario:"";
            _time.text=Recording?Stamp(Training.Recorder.Elapsed)+(Training.MaximumSessionSeconds>0?"  /  "+Stamp(Training.MaximumSessionSeconds):""):
                Training.Waiting?"Lobby open":Training.Recorder.Store.IsSaving?"Saving recording…":Training.Running?"Training active":"Ready to record";
            _liveInfo.text=Recording?"Recording on tablet   ·   10 Hz":Training.Waiting?"Recording begins when training starts.":"Local session recording";
            _saved.interactable=Recording;
            SetCaption(_saved,"Saved moments   ·   "+(_notes?.Bookmarks.Count??0));
            _day.interactable=Training.Running && !Training.Waiting && Training.Controls;
            _left.text=Clip(Training.Recorder.Error.Length>0?Training.Recorder.Error:!string.IsNullOrEmpty(Replay.Error)?Replay.Error:
                !string.IsNullOrEmpty(Training.Error)?Training.Error:_status,74);
            _right.text=Training.Archive.Configured?Clip(Training.Archive.Status,60):"Local storage   ·   PC archive off";
        }
        if(_messageUntil>Time.unscaledTimeAsDouble) _left.text=_message;
        if(_controls) RefreshControls();
        if(_expanded&&!_feedback) RefreshDrawer();
    }

    static string Clip(string value,int max) => string.IsNullOrEmpty(value)?"":value.Length<=max?value:value.Substring(0,max-1)+"…";
    void Overview() { _focus=null; Training.Spectator?.ShowOverview(); Training.RecordInstructor("View","Overview"); }
    void GoLive() { if(PlayingBack) { Replay.Close(); Redraw(); } else { Overview(); SelectTab(0); } }
    void OpenReplay()
    {
        if(_feedback) ToggleFeedback();
        else if(!PlayingBack) ShowRecords();
        else if(!_expanded) { _expanded=true; Redraw(); }
    }
    void PrimaryAction()
    {
        if(_feedback) ToggleFeedback();
        else if(PlayingBack) ShowRecords();
        else if(Training.Running) ConfirmStop();
        else ShowCreate();
    }
    void OnDestroy()
    {
        if(Training!=null && Training.Session!=null) Training.Session.OnStatusChanged-=Status;
        if(Training!=null && Training.Spectator) { Training.Spectator.InputBlocked=false; Training.Spectator.SetInstructorViewport(null); }
        if(_canvas!=null) Destroy(_canvas.gameObject);
    }
}
}
