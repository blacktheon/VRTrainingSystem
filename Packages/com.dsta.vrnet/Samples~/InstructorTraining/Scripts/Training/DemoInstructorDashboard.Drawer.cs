// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DSTA.VRNet.Recording;
using static DemoTabletUI;

public sealed partial class DemoInstructorDashboard
{
    string _sideKey;
    readonly Text[] _values=new Text[3];
    readonly RectTransform[] _meters=new RectTransform[3];

    void BuildControls()
    {
        Paint(_stage,Deep,0,true);
        float w=_stage.rect.width,h=_stage.rect.height,step=(w-32)/3;
        Line(_stage,PlayingBack?"Recorded controls":"Shared controls",20,10,w-40,29,16,White,true);
        for(int i=0;i<3;i++)
        {
            float height=Mathf.Min(159,h-66);
            var tile=Box("Control",_stage,16+i*step,(h-height)/2+10,step-8,height);
            Paint(tile,Hex(0x253c50),12,false,Navy,true,Hex(0x44596b));
            Line(tile,DemoControlBoard.Labels[i],14,10,step-40,25,12,Pale,true);
            _values[i]=Line(tile,"",14,30,step-32,height-65,23,White,true);
            var track=Box("Range",tile,14,height-26,step-36,7); Paint(track,Deep,4);
            _meters[i]=CardRect("Value",track,Mint,4); Fill(_meters[i]);
        }
    }
    void RefreshControls()
    {
        var state=PlayingBack?Replay.Room?.Controls:Training.Controls?.CaptureState();
        for(int i=0;i<3;i++)
        {
            var value=state?.FirstOrDefault(s=>s.Id==DemoControlBoard.Ids[i])??default;
            _values[i].text=string.IsNullOrEmpty(value.Id)?"—":i==0?(value.Held?"Held":"Released"):
                i==1?(value.Value>.5f?"On":"Off"):Mathf.RoundToInt(value.Value*100)+"%";
            _meters[i].anchorMax=new Vector2(Mathf.Clamp01(value.Value),1);
        }
    }

    void RefreshDrawer()
    {
        string key=_tab+"|"+_focus+"|"+_part+"|"+Ready;
        var lobby=Training.Lobby;
        if(PlayingBack)
            key+="|"+Replay.FilterActor+"|"+Replay.ImportantOnly+"|"+Replay.OperationsRevision+"|"+Replay.ParticipantLabel;
        else if(lobby && (Training.Waiting || _tab==0))
        {
            key+="|"+lobby.Scenario+"|"+lobby.CanStart;
            for(int i=0;i<lobby.MemberCount;i++)
            {
                var member=lobby.MemberAt(i);
                key+="|"+member.ClientId+":"+member.Role+":"+member.Name+":"+member.Ready;
            }
        }
        else if(_tab==2) key+="|"+Training.OperationRevision;
        if(key==_sideKey) return;
        _sideKey=key;
        Clear(_side);
        float w=_side.rect.width,h=_side.rect.height;
        if(Training.Waiting) { BuildLobby(w,h); return; }
        var strip=Box("Tabs",_side,11,10,w-22,43);
        Paint(strip,Soft,11,false,null,false,Border);
        var tabs=PlayingBack?new[]{"Flags","Events","Saved"}:new[]{"Crew","Saved","Activity"};
        float step=(w-28)/3;
        for(int i=0;i<3;i++)
        {
            int index=i;
            int count=PlayingBack && i==0?VisibleFlags().Count():tabs[i]=="Saved"?VisibleBookmarks().Count():-1;
            string caption=tabs[i]+(count>=0?"  "+count:"");
            ActionAt(strip,tabs[i],caption,()=>SelectTab(index),3+step*i,4,step-1,35,
                _tab==i?Tone.DarkTab:Tone.Row,null,12);
        }
        float top=61,bottom=10;
        if(PlayingBack)
        {
            ActionAt(_side,"Participant filter",Clip(Replay.ParticipantLabel,20),Replay.NextParticipant,
                12,62,w-143,36,Tone.Light,Glyph.Users,12);
            if(_tab==1)
            {
                ActionAt(_side,"Importance",Replay.ImportantOnly?"Important":"All events",Replay.ToggleImportance,
                    w-124,62,112,36,Tone.Light,Glyph.Filter,12);
                if(Replay.OperationPageCount>1)
                {
                    bottom=50;
                    int page=Replay.OperationPage;
                    ActionAt(_side,"Previous","",()=>Replay.RequestOperationPage(page-1),12,h-44,54,34,
                        Tone.Light,Glyph.ChevronLeft).interactable=page>0;
                    Line(_side,$"{page+1} / {Replay.OperationPageCount}",69,h-44,w-138,34,12,Secondary,false,TextAnchor.MiddleCenter);
                    ActionAt(_side,"Next","",()=>Replay.RequestOperationPage(page+1),w-66,h-44,54,34,
                        Tone.Light,Glyph.ChevronRight).interactable=page+1<Replay.OperationPageCount;
                }
            }
            else Line(_side,_tab==0?"PC review":"Bookmarks",w-121,62,106,36,12,Secondary,false,TextAnchor.MiddleRight);
            top=107;
        }
        var rows=Scroll(_side,out var viewport);
        Stretch(viewport,13,bottom,13,top);
        float y=0;
        w-=26;
        if(PlayingBack && !Ready) Empty(rows,ref y,w,Glyph.Clock,Replay.Status,"Return to Live to cancel loading.");
        else if(!PlayingBack && _tab==0) Crew(rows,ref y,w);
        else if(PlayingBack && _tab==0)
        {
            foreach(var flag in VisibleFlags())
            {
                string detail=flag.Fact+(string.IsNullOrEmpty(flag.Question)?"":"\n"+flag.Question);
                float rh=52+Mathf.Max(2,Mathf.CeilToInt(detail.Length/26f))*17;
                var row=Box("Flag",rows,0,y,w,rh);
                Paint(row,Soft,9);
                ActionAt(row,"Flag time",Stamp(flag.Time),()=>Jump(flag.Time),6,6,68,33,Tone.Light,null,12);
                Line(row,Clip(PersonName(flag.ActorId),19),83,6,w-136,33,12,Dark,true);
                ActionAt(row,"Dismiss","",()=>Change(n=>n.Dismiss(flag.Id)),w-40,5,34,34,Tone.Row,Glyph.X);
                Line(row,detail,10,43,w-20,rh-47,13,Dark,false,TextAnchor.UpperLeft);
                y+=rh+7;
            }
            if(y==0) Empty(rows,ref y,w,Glyph.Flag,"No review flags",ReviewLabel());
        }
        else if((PlayingBack && _tab==2)||(!PlayingBack && _tab==1))
        {
            foreach(var mark in VisibleBookmarks())
            {
                Action go=PlayingBack?()=>Jump(mark.Time):()=>EditBookmark(mark);
                Row(rows,ref y,w-42,mark.Time,string.IsNullOrEmpty(mark.Note)?"Saved moment":mark.Note,
                    string.IsNullOrEmpty(mark.ActorId)?"Session":PersonName(mark.ActorId),go,"Saved moment");
                ActionAt(rows,"Edit bookmark","",()=>EditBookmark(mark),w-39,y-60,38,42,Tone.Light,Glyph.Pencil);
            }
            if(y==0) Empty(rows,ref y,w,Glyph.Bookmark,"No saved moments","Tap Bookmark to save a moment for review.");
        }
        else
        {
            var operations=PlayingBack?Replay.Operations.AsEnumerable():Training.Running?
                Training.Operations.Reverse():Enumerable.Empty<RecordedOperation>();
            foreach(var op in operations)
                Row(rows,ref y,w,op.Time,op.Label+" · "+op.Phase,op.ActorName,
                    PlayingBack?()=>Jump(op.Time):null,"Operation");
            if(y==0) Empty(rows,ref y,w,Glyph.List,"No events here",PlayingBack?"Try another filter.":"Actions will appear when training begins.");
        }
        rows.sizeDelta=new Vector2(0,y);
    }

    void BuildLobby(float w,float h)
    {
        var room=Training.Lobby;
        Line(_side,"Exercise",15,9,w-30,24,13,Secondary,true);
        ActionAt(_side,"Exercise",Clip(room.Scenario,30),()=>room.SelectScenario((room.SelectedIndex+1)%room.ScenarioCount),
            14,39,w-28,42,Tone.Light,Glyph.ChevronRight);
        var rows=Scroll(_side,out var viewport); Stretch(viewport,14,69,14,121);
        float y=0;
        int ready=0;
        for(int i=0;i<room.MemberCount;i++)
        {
            var m=room.MemberAt(i);
            if(m.Ready) ready++;
            PersonRow(rows,ref y,w-28,i,string.IsNullOrEmpty(m.Name)?"Joining…":m.Name,room.RoleAt(m.Role),m.Ready?"Ready":"Choosing",m.Ready,null);
        }
        if(y==0) Empty(rows,ref y,w-28,Glyph.Wifi,"Waiting for participants","Connect to this team, choose a name and select a role.");
        rows.sizeDelta=new Vector2(0,y);
        Line(_side,$"{ready} of {room.MemberCount} ready   ·   Minimum {Training.MinimumReady}",15,87,w-30,27,13,Secondary);
        ActionAt(_side,"Start training","Start training",()=>room.StartTraining(),14,h-57,w-28,44,Tone.Primary,Glyph.Play,15)
            .interactable=room.CanStart && !Training.Recorder.Store.IsSaving;
    }

    void Crew(Transform rows,ref float y,float w)
    {
        var room=Training.Lobby;
        if(room && Training.Running)
        {
            Line(rows,"Tap a participant to follow",4,2,w-8,26,13,Secondary); y=34;
            for(int i=0;i<room.MemberCount;i++)
            {
                var m=room.MemberAt(i);
                var player=Training.Session.Registry.ConnectedPlayers.FirstOrDefault(p=>p.ClientId==m.ClientId);
                string id=player?.PlayerGuid;
                bool active=id!=null && id==_focus;
                PersonRow(rows,ref y,w,i,m.Ready?m.Name:"Joining…",room.RoleAt(m.Role),active?"Following":"",active,player==null?null:()=>
                {
                    if(active) Overview();
                    else
                    {
                        _focus=id; Training.Spectator?.FollowPlayer(id);
                        Training.RecordInstructor("Follow",m.Name);
                        if(_controls) { _controls=false; Redraw(); }
                    }
                });
            }
            if(room.MemberCount==0) Empty(rows,ref y,w,Glyph.Users,"No participants connected","The session is still running.");
        }
        else Empty(rows,ref y,w,Glyph.Users,"Ready for training","Create a lobby to invite participants, or open Replay to review a saved session.");
    }
    static void Empty(Transform rows,ref float y,float w,Glyph glyph,string title,string detail)
    {
        Place(IconAt(rows,glyph,Accent,28).rectTransform,w/2-14,y+18,28,28);
        Line(rows,title,4,y+51,w-8,30,15,Dark,true,TextAnchor.MiddleCenter);
        Line(rows,detail,13,y+84,w-26,63,13,Secondary,false,TextAnchor.UpperCenter);
        y+=149;
    }
    static void PersonRow(Transform rows,ref float y,float w,int index,string name,string role,string status,bool selected,Action tap)
    {
        var row=Box("Participant",rows,1,y+1,w-2,56);
        var face=Box("Person",row,9,10,36,36);
        Paint(face,PeopleColors[index%PeopleColors.Length],18);
        IconAt(face,Glyph.User,Dark,19);
        Paint(row,selected?Tinted:Soft,10,tap!=null,null,false,selected?Accent:Border);
        if(tap!=null) row.gameObject.AddComponent<Button>().onClick.AddListener(()=>tap());
        Line(row,Clip(name,20),55,5,w-147,24,14,Dark,true);
        Line(row,Clip(role,29),55,28,w-121,20,12,Secondary);
        Line(row,status,w-102,8,88,39,12,selected?Accent:Secondary,false,TextAnchor.MiddleRight);
        if(tap!=null && !selected) Place(IconAt(row,Glyph.ChevronRight,Secondary).rectTransform,w-35,19,18,18);
        y+=63;
    }
    static void Row(Transform rows,ref float y,float w,double time,string title,string detail,Action tap,string action)
    {
        var row=Box(action,rows,0,y,w,64);
        Paint(row,Card,7,tap!=null);
        if(tap!=null) row.gameObject.AddComponent<Button>().onClick.AddListener(()=>tap());
        var tag=Box("Timestamp",row,3,11,59,26); Paint(tag,Hex(0xe5f1fa),7);
        TextAt("Time",tag,Stamp(time),12,Notice,true,TextAnchor.MiddleCenter);
        Line(row,Clip(title,43),72,5,w-80,35,13,Dark);
        Line(row,Clip(detail,32),72,39,w-79,20,12,Secondary);
        Paint(Box("Separator",row,0,63,w,1),Border);
        y+=65;
    }
}
}
