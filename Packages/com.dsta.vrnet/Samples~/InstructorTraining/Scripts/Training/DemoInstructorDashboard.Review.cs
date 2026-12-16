// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DSTA.VRNet.Archive;
using DSTA.VRNet.Recording;
using static DemoTabletUI;

public sealed partial class DemoInstructorDashboard
{
    int _part;
    RectTransform _parts, _marks;
    Text _clock, _range;
    Button _play, _speed;
    Slider _timeline;
    string _marksKey;
    double Total => Replay.Clock.Duration;
    int SectionCount => Math.Clamp((int)Math.Ceiling(Math.Min(Total,240)/60),1,4);
    double From => _part==0?0:Total*(_part-1)/SectionCount;
    double Until => _part==0?Total:Total*_part/SectionCount;
    bool Includes(double time) => !PlayingBack || _part==0 || time>=From && (time<Until || _part==SectionCount);
    bool Matches(string actor) => !PlayingBack || string.IsNullOrEmpty(Replay.FilterActor) || actor==Replay.FilterActor;
    string PersonName(string actor) => Replay.Participants.FirstOrDefault(p=>p.Id==actor)?.Name??"Participant";
    string ReviewLabel() => _report!=null ? _report.ResultLabel()+(string.IsNullOrEmpty(_report.Model)?"":" · "+_report.Model):
        Training.Archive.ReviewStatus(_recordId);
    IEnumerable<ReviewBookmark> VisibleBookmarks() => (_notes?.Bookmarks??Array.Empty<ReviewBookmark>())
        .Where(b=>Includes(b.Time) && Matches(b.ActorId));
    IEnumerable<DebriefFlag> VisibleFlags() => (_report?.Flags??Array.Empty<DebriefFlag>())
        .Where(f=>Includes(f.Time) && Matches(f.ActorId) && _notes?.Dismissed(f.Id)!=true);

    bool Change(Action<RecordingReview> change)
    {
        if(_notes==null) { Notify("Notes unavailable."); return false; }
        try
        {
            change(_notes);
            _sideKey=null; _marksKey=null; _next=0;
            return true;
        }
        catch(Exception e)
        {
            Notify("Could not save. "+e.Message);
            try { _notes=Training.Recorder.Store.Review(_recordId); } catch { _notes=null; }
            return false;
        }
    }

    void AddBookmark()
    {
        if(!Recording && !Ready) return;
        double time=PlayingBack?Replay.Clock.Time:Training.Recorder.Elapsed;
        string actor=PlayingBack?Replay.FilterActor:"";
        if(!Change(n=>n.Bookmark(time,"",actor))) return;
        Notify("Bookmark saved   ·   "+Stamp(time));
        SelectTab(PlayingBack?2:1);
    }
    void Jump(double time)
    {
        if(!Ready || time>Replay.Clock.Available) { Notify("Still loading this part of the replay."); return; }
        Replay.Seek(time);
    }
    void BuildParts()
    {
        _parts=Box("Time sections",_root,14,105,Width-28,53);
    }
    void SelectPart(int index)
    {
        if(!Ready) return;
        double start=index==0?0:Total*(index-1)/SectionCount;
        if(start>Replay.Clock.Available) { Notify("Still loading this section."); return; }
        _part=index;
        Replay.FilterRange(From,index==0||index==SectionCount?double.PositiveInfinity:Until);
        Jump(From);
        _marksKey=null; _sideKey=null; _next=0;
    }

    void RefreshMarks()
    {
        string key=Total+"|"+_part+"|"+Replay.FilterActor+"|"+Ready;
        if(key==_marksKey) return;
        _marksKey=key;
        Clear(_parts); Clear(_marks);
        int n=SectionCount;
        float step=(_parts.rect.width+9)/(n==1?5:n+1);
        for(int i=0;i<=(n==1?0:n);i++)
        {
            int index=i;
            bool selected=_part==i;
            var tile=Box("Section "+i,_parts,i*step,0,step-9,53);
            Paint(tile,selected?Hex(0x21734c):Card,12,true,selected?Hex(0x10452e):Card,true,selected?Accent:Border);
            tile.gameObject.AddComponent<Button>().onClick.AddListener(()=>SelectPart(index));
            double start=i==0?0:Total*(i-1)/n, end=i==0?Total:Total*i/n;
            Line(tile,i==0?"Full session":$"Part {i:00}",12,6,step-54,23,13,selected?White:Dark,true);
            Line(tile,Duration(end-start),12,28,step-41,19,12,selected?White:Secondary);
            if(i!=0) Line(tile,Stamp(start),step-97,28,75,19,11,selected?White:Secondary,false,TextAnchor.MiddleRight);
            if(selected) Place(IconAt(tile,Glyph.CircleCheck,White,16).rectTransform,step-38,10,16,16);
            else if((_report?.Flags??Array.Empty<DebriefFlag>()).Any(f=>Matches(f.ActorId)&&f.Time>=start &&
                (f.Time<end||end==Total) && _notes?.Dismissed(f.Id)!=true))
                Place(IconAt(tile,Glyph.Flag,Hex(0xb36a10),16).rectTransform,step-38,10,16,16);
        }
        if(Until<=From) return;
        // Bucket nearby markers to keep the slider responsive in a long, heavily annotated replay.
        var cells=new HashSet<int>();
        void Mark(double time,Glyph shape,Color color)
        {
            float x=(float)((time-From)/(Until-From))*_marks.rect.width;
            if(!cells.Add(Mathf.RoundToInt(x/12))) return;
            Place(IconAt(_marks,shape,color,14).rectTransform,x-7,0,14,14);
        }
        foreach(var item in VisibleBookmarks()) Mark(item.Time,Glyph.Bookmark,Blue);
        foreach(var item in VisibleFlags()) Mark(item.Time,Glyph.Flag,Gold);
    }

    void BuildTransport()
    {
        float w=_rail.rect.width;
        _clock=Line(_rail,"",18,3,307,23,14,White,true);
        _range=Line(_rail,"",w-322,3,303,23,12,Pale,false,TextAnchor.MiddleRight);
        var track=Box("Timeline",_rail,16,19,w-32,33);
        Paint(track,Color.clear,0,true);
        var bar=Box("Bar",track,9,14,w-50,5); Paint(bar,Hex(0x4b6173),3);
        var fill=CardRect("Progress",bar,Mint,3); Fill(fill);
        var thumb=Box("Scrubber",bar,0,0,19,19);
        thumb.anchorMin=thumb.anchorMax=thumb.pivot=Vector2.one*.5f;
        thumb.sizeDelta=new Vector2(19,14); thumb.anchoredPosition=Vector2.zero; Paint(thumb,White,10,true,null,false,Accent);
        _timeline=track.gameObject.AddComponent<Slider>();
        _timeline.fillRect=fill; _timeline.handleRect=thumb; _timeline.targetGraphic=thumb.GetComponent<Image>();
        _timeline.onValueChanged.AddListener(v=>Replay.Seek(From+v*(Until-From)));
        _marks=Box("Markers",_rail,25,21,w-50,14);
        ActionAt(_rail,"Back ten seconds","10",()=>Replay.Seek(Math.Max(From,Replay.Clock.Time-10)),17,52,61,40,Tone.Glass,Glyph.RotateCcw);
        _play=ActionAt(_rail,"Play pause","",()=>
        {
            if(Replay.Clock.Time>=Until && Ready) Replay.Seek(From);
            Replay.TogglePlaying();
        },88,49,46,46,Tone.MintPlay,Glyph.Play);
        ActionAt(_rail,"Forward ten seconds","10",()=>Replay.Seek(Math.Min(Until,Replay.Clock.Time+10)),144,52,61,40,Tone.Glass,Glyph.RotateCw);
        _speed=ActionAt(_rail,"Speed","1×",ShowSpeed,219,52,86,40,Tone.Glass,Glyph.ChevronDown);
        Line(_rail,"Review flag",350,53,92,38,12,Pale);
        Place(IconAt(_rail,Glyph.Flag,Gold,16).rectTransform,328,64,16,16);
        Line(_rail,"Bookmark",464,53,90,38,12,Pale);
        Place(IconAt(_rail,Glyph.Bookmark,Blue,16).rectTransform,443,64,16,16);
    }
    void UpdateTransport()
    {
        var clock=Replay.Clock;
        if(_part>0 && clock.Playing && clock.Time>=Until) Replay.Seek(Until);
        _timeline.interactable=_play.interactable=_speed.interactable=Ready;
        _timeline.SetValueWithoutNotify(Until>From?(float)((clock.Time-From)/(Until-From)):0);
        _clock.text=Stamp(clock.Time)+"   /   "+Stamp(Total);
        _range.text=_part==0?"Full session":$"Part {_part:00}    {Stamp(From)} – {Stamp(Until)}";
        SetGlyph(_play.GetComponentInChildren<RawImage>(),clock.Playing?Glyph.Pause:Glyph.Play);
        SetCaption(_speed,clock.Speed+"×");
    }
    void ShowSpeed()
    {
        var panel=Window("Playback speed",532,162);
        int index=0;
        foreach(double value in new[]{.25,.5,1,2,4})
        {
            string title=value+"×";
            ActionAt(panel,title,title,()=>{Replay.Clock.SetSpeed(value);CloseModal();},22+index++*99,84,92,47,
                value==Replay.Clock.Speed?Tone.Primary:Tone.Light);
        }
    }
}
}
