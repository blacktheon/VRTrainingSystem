// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Linq;
using System.Text;
using DSTA.VRNet.Recording;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Tablet sample UI. All exercise-specific presentation remains outside the package runtime.</summary>
public sealed partial class DemoInstructorDashboard : MonoBehaviour
{
    public DemoTrainingSession Training;
    Canvas _canvas;
    RectTransform _sidebar, _modal, _replayBar, _operationPanel;
    Text _connection, _recording, _roster, _recent, _timelineLabel, _replayTitle, _message;
    Button _create, _stop, _records, _dayNight, _play, _bookmark;
    Slider _timeline;
    bool _showOperations;
    int _page, _operationRevision=-1;
    double _next;
    string _status="Ready";
    public bool ModalOpen => _modal!=null;
    void Start()
    {
        _canvas=DemoTrainingUI.Canvas("VRNet instructor dashboard");
        _sidebar=DemoTrainingUI.Rect(_canvas.transform,"Instructor sidebar",0,0,320,0);
        _sidebar.anchorMin=Vector2.zero;_sidebar.anchorMax=Vector2.up;_sidebar.offsetMin=Vector2.zero;_sidebar.offsetMax=new Vector2(320,0);
        DemoTrainingUI.Image(_sidebar,DemoTrainingUI.Background);
        DemoTrainingUI.Text(_sidebar,"VRNET / INSTRUCTOR",20,24,284,40,24);
        DemoTrainingUI.Text(_sidebar,"Observe trainees and shared controls\nDrag to orbit · pinch / scroll to zoom",20,75,284,60,17);
        _connection=DemoTrainingUI.Text(_sidebar,"Ready to create a session",20,143,280,58,17);
        _create=DemoTrainingUI.Button(_sidebar,"Create lobby",20,210,135,46,ShowCreate);
        _stop=DemoTrainingUI.Button(_sidebar,"Stop & save",165,210,135,46,()=>{Training.StopSession();});
        DemoTrainingUI.Button(_sidebar,"Overview",20,270,135,46,()=>{Training.Spectator?.ShowOverview();Training.RecordInstructor("View","Overview");});
        DemoTrainingUI.Button(_sidebar,"Follow next",165,270,135,46,()=>{Training.Spectator?.FollowNextPlayer();Training.RecordInstructor("View","Follow next trainee");});
        _dayNight=DemoTrainingUI.Button(_sidebar,"Day / night",20,330,135,46,Training.ToggleDayNight);
        _bookmark=DemoTrainingUI.Button(_sidebar,"Bookmark",165,330,135,46,AddBookmark);
        _records=DemoTrainingUI.Button(_sidebar,"Replay / Recordings",20,388,280,46,ShowRecords);
        _roster=DemoTrainingUI.Text(_sidebar,"No trainees connected",20,458,280,145,18);
        DemoTrainingUI.Text(_sidebar,"RECENT OPERATIONS",20,616,280,25,16);
        _recent=DemoTrainingUI.Text(_sidebar,"Waiting for an operation",20,650,280,108,16);
        _recording=DemoTrainingUI.Text(_sidebar,"Recording starts with the session",20,768,280,28,14);
        if(Training.Spectator!=null)Training.Spectator.SetInstructorPanel(_sidebar);
        if(Training.Session!=null)Training.Session.OnStatusChanged+=Status;
        BuildReplayBar();
        BuildLobby();
    }
    void Status(string message)=>_status=message;
    void BuildReplayBar()
    {
        _replayBar=DemoTrainingUI.Rect(_canvas.transform,"Replay controls",340,0,920,150);
        _replayBar.anchorMin=_replayBar.anchorMax=_replayBar.pivot=new Vector2(0,0);_replayBar.anchoredPosition=new Vector2(340,16);
        DemoTrainingUI.Image(_replayBar,DemoTrainingUI.PanelColor);
        _replayTitle=DemoTrainingUI.Text(_replayBar,"Replay",16,10,600,28,19);
        DemoTrainingUI.Button(_replayBar,"Exit replay",760,8,144,32,()=>{Training.Replay.Close();_showOperations=false;});
        _timeline=DemoTrainingUI.Slider(_replayBar,16,46,888,30,value=>Training.Replay.Seek(value*Training.Replay.Clock.Duration));
        _play=DemoTrainingUI.Button(_replayBar,"Play / Pause",16,95,130,38,Training.Replay.TogglePlaying);
        double[] speeds={.25,.5,1,2,4};
        for(int i=0;i<speeds.Length;i++){double speed=speeds[i];DemoTrainingUI.Button(_replayBar,speed+"×",158+i*58,95,52,38,()=>Training.Replay.Clock.SetSpeed(speed));}
        _timelineLabel=DemoTrainingUI.Text(_replayBar,"",470,92,252,48,14);
        DemoTrainingUI.Button(_replayBar,"Operations",760,95,144,38,()=>{_showOperations=!_showOperations;RebuildOperations();});
        DemoTrainingUI.Button(_replayBar,"Review",636,8,114,32,ShowReview);
        _replayBar.gameObject.SetActive(false);
    }
    void Update()
    {
        if(_canvas==null||Training==null)return;
        if(Training.Spectator!=null)Training.Spectator.InputBlocked=ModalOpen;
        if(Time.unscaledTimeAsDouble<_next)return;_next=Time.unscaledTimeAsDouble+.1;
        var replay=Training.Replay;bool active=replay.Active;
        _create.interactable=!Training.NetworkBusy&&!active&&!Training.Recorder.Store.IsSaving;
        _stop.interactable=Training.Running;
        _stop.GetComponentInChildren<Text>().text = Training.Waiting ? "Cancel lobby" : "Stop & save";
        _bookmark.interactable=Training.Recorder.IsRecording || active && !replay.Loading && !replay.Closing;
        UpdateLobby();
        _dayNight.interactable=Training.Running&&!Training.Waiting&&Training.Controls!=null;
        _records.interactable=!active;
        _connection.text=active?replay.Status:_status;
        _recording.text=Training.Waiting?"Lobby open · Recording off":Training.Recorder.Error.Length>0?"Recording error: "+Training.Recorder.Error:
            Training.Recorder.IsRecording?"REC · "+DemoReplay.FormatTime(Training.Recorder.Elapsed)+" · 10 Hz":
            Training.Recorder.Store.IsSaving?"Saving recording…":"Recordings saved locally on this device";
        var roster=new StringBuilder();
        if(Training.Session!=null)
            foreach(var p in Training.Session.Registry.AllPlayers)
                if(p.Connected)
                {
                    var label = Training.Lobby != null && Training.Lobby.TryGet(p.ClientId,out var m) && m.Role >= 0
                        ? m.Name+" · "+Training.Lobby.RoleAt(m.Role) : p.PlayerName+" · connected";
                    roster.AppendLine(label);
                }
        _roster.text=active?"Recorded avatars shown in blue\n\n"+replay.Title:roster.Length>0?roster.ToString():"No trainees connected";
        _recent.text=active?"Open Operations to browse recorded actions and jump to their timestamps.":Training.Operations.Count==0?"Waiting for an operation":string.Join("\n\n",Training.Operations.Reverse().Take(2).Select(DemoTrainingSession.FormatOperation));
        _replayBar.gameObject.SetActive(active);
        UpdateReview();
        if(active)
        {
            var clock=replay.Clock;
            _replayTitle.text=replay.Title+" · "+clock.Speed+"×"+(replay.Loading?" · opening…":"");
            _timeline.interactable=!replay.Loading&&!replay.Closing&&clock.Available>0;
            _timeline.SetValueWithoutNotify(clock.Duration>0?(float)(clock.Time/clock.Duration):0);
            _play.interactable=!replay.Loading&&!replay.Closing;
            _timelineLabel.text=DemoReplay.FormatTime(clock.Time)+" / "+DemoReplay.FormatTime(clock.Duration)+
                (!clock.Complete?"\nReady through "+DemoReplay.FormatTime(clock.Available):"");
            if(_showOperations&&_operationRevision!=replay.OperationsRevision)RebuildOperations();
        }
        else
        {
            if(_operationPanel!=null)Destroy(_operationPanel.gameObject);
            _showOperations=false;
            if(!string.IsNullOrEmpty(replay.Error))_connection.text=replay.Error;
            else if(!string.IsNullOrEmpty(Training.Error))_connection.text=Training.Error;
        }
    }
    void CloseModal(){_showingReview=false;if(_modal!=null){Destroy(_modal.gameObject);_modal=null;}}
    RectTransform Window(string title)
    {
        CloseModal();_modal=DemoTrainingUI.Stretch(_canvas.transform,"Modal",new Color(0,0,0,.72f));
        var window=DemoTrainingUI.Rect(_modal,"Window",0,0,820,650);
        window.anchorMin=window.anchorMax=window.pivot=new Vector2(.5f,.5f);window.anchoredPosition=Vector2.zero;
        DemoTrainingUI.Image(window,DemoTrainingUI.PanelColor);DemoTrainingUI.Text(window,title,24,20,640,40,27);
        DemoTrainingUI.Button(window,"Close",690,16,105,38,CloseModal);return window;
    }
    public void ShowCreate()
    {
        var window=Window("Create training lobby");
        DemoTrainingUI.Text(window,"Session name",28,100,720,30,20);
        var title=DemoTrainingUI.Input(window,Training.Title,28,140,764,48);
        DemoTrainingUI.Text(window,"Team ID",28,225,720,30,20);
        var team=DemoTrainingUI.Input(window,Training.Session!=null?Training.Session.Config.teamId:"TEAM-A",28,265,764,48);
        team.characterLimit=32;
        DemoTrainingUI.Text(window,"The session records trainee head and hands, shared controls and instructor operations.\n\nChoose an exercise in the lobby. Recording begins when you press Start training.",28,350,764,130,21);
        _message=DemoTrainingUI.Text(window,"",28,490,764,55,18);
        DemoTrainingUI.Button(window,"Open lobby",28,565,764,52,()=>
        {if(Training.CreateLobby(title.text,team.text))CloseModal();else _message.text=Training.Error;});
    }
    public void ShowRecords()
    {
        var window=Window("Session recordings");
        DemoTrainingUI.Text(window,"Local copies · Stop training before playback",28,70,530,32,18);
        DemoTrainingUI.Button(window,"PC archive",585,62,210,44,ArchiveSettings);
        var content=DemoTrainingUI.Scroll(window,24,115,772,500,out var scroll);
        try
        {
            var records=Training.Recorder.Store.List().OrderByDescending(x=>x.Header?.StartedUtc).ToArray();
            content.sizeDelta=new Vector2(772,Math.Max(500,records.Length*126));
            if(records.Length==0)DemoTrainingUI.Text(content,"No recordings yet. Create a session, then Stop & save.",16,20,730,80,22);
            for(int i=0;i<records.Length;i++)
            {
                var info=records[i];float y=i*126;
                DemoTrainingUI.Text(content,info.Header?.Title??info.Id,12,y+8,490,28,21);
                string date=DateTime.TryParse(info.Header?.StartedUtc,out var dt)?dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"):"Unknown date";
                DemoTrainingUI.Text(content,$"{date} · {DemoReplay.FormatTime(info.Duration)} · {info.Size/(1024f*1024):0.0} MB\n{info.Status}"+(string.IsNullOrEmpty(info.Error)?"":" · "+info.Error),12,y+40,490,55,16);
                DemoTrainingUI.Text(content,Training.Archive.StatusFor(info),12,y+92,740,26,16);
                var play=DemoTrainingUI.Button(content,"Play",520,y+17,105,54,()=>{if(Training.Replay.Open(info))CloseModal();else _status=Training.Replay.Error;});
                play.interactable=!Training.NetworkBusy&&!Training.Recorder.Store.IsSaving&&!info.IsProtected&&info.Status!=RecordingStatus.Invalid;
                var delete=DemoTrainingUI.Button(content,"Delete",638,y+17,114,54,()=>ConfirmDelete(info));delete.interactable=!info.IsProtected&&!Training.Archive.IsBusy(info.Id);
            }
        }
        catch(Exception error){DemoTrainingUI.Text(content,"Could not read recordings: "+error.Message,16,20,730,100,20);}
    }
    void ConfirmDelete(RecordingInfo info)
    {
        var window=Window("Delete local recording?");
        DemoTrainingUI.Text(window,info.Header?.Title??info.Id,28,120,764,70,25);
        DemoTrainingUI.Text(window,"This removes the local replay, notes and feedback. PC copies stay independent.\n\nThis action cannot be undone.",28,225,764,140,22);
        var error=DemoTrainingUI.Text(window,"",28,420,764,70,18);
        DemoTrainingUI.Button(window,"Cancel",28,550,365,56,ShowRecords);
        DemoTrainingUI.Button(window,"Delete recording",410,550,382,56,()=>
        {if(Training.Recorder.Store.Delete(info.Id,out var reason))ShowRecords();else error.text=reason;});
    }
    void RebuildOperations()
    {
        if(_operationPanel!=null)Destroy(_operationPanel.gameObject);
        if(!_showOperations||!Training.Replay.Active)return;
        _operationRevision=Training.Replay.OperationsRevision;
        var ops=Training.Replay.Operations;int pages=Training.Replay.OperationPageCount;_page=Training.Replay.OperationPage;
        _operationPanel=DemoTrainingUI.Rect(_canvas.transform,"Replay operations",0,0,560,580);
        _operationPanel.anchorMin=_operationPanel.anchorMax=_operationPanel.pivot=new Vector2(1,1);_operationPanel.anchoredPosition=new Vector2(-16,-16);
        DemoTrainingUI.Image(_operationPanel,DemoTrainingUI.Background);
        DemoTrainingUI.Button(_operationPanel,Training.Replay.ImportantOnly?"Important":"All events",18,10,164,40,Training.Replay.ToggleImportance);
        DemoTrainingUI.Button(_operationPanel,Training.Replay.ParticipantLabel,192,10,226,40,Training.Replay.NextParticipant);
        DemoTrainingUI.Button(_operationPanel,"Minimize",430,12,112,34,()=>{_showOperations=false;RebuildOperations();});
        if(ops.Length==0)DemoTrainingUI.Text(_operationPanel,"No operations loaded yet.",18,75,520,60,19);
        for(int i=0;i<10;i++)
        {
            int index=i;if(index>=ops.Length)break;
            DemoTrainingUI.Button(_operationPanel,DemoTrainingSession.FormatOperation(ops[index]),18,62+i*44,524,39,()=>Training.Replay.JumpTo(index));
        }
        DemoTrainingUI.Button(_operationPanel,"Previous",18,522,160,40,()=>Training.Replay.RequestOperationPage(_page-1)).interactable=_page>0;
        DemoTrainingUI.Text(_operationPanel,$"{_page+1} / {pages}",210,530,130,30,18);
        DemoTrainingUI.Button(_operationPanel,"Next",382,522,160,40,()=>Training.Replay.RequestOperationPage(_page+1)).interactable=_page<pages-1;
    }
    void OnDestroy()
    {
        if(Training!=null&&Training.Session!=null)Training.Session.OnStatusChanged-=Status;
        if(_canvas!=null)Destroy(_canvas.gameObject);
    }
}
}
