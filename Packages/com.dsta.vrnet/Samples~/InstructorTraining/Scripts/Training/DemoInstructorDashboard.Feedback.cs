// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DSTA.VRNet.Recording;
using DSTA.VRNet.Archive;
using static DemoTabletUI;

public sealed partial class DemoInstructorDashboard
{
    string _who;
    readonly Dictionary<string,InstructorAssessment> _drafts=new();

    void ToggleFeedback()
    {
        if(!Ready) return;
        Replay.Clock.SetPlaying(false);
        _feedback=!_feedback;
        if(_feedback && _who==null) _who=Replay.FilterActor;
        Redraw();
    }

    void BuildFeedback()
    {
        // Hide the workspace below this page, including keyboard/controller navigation targets.
        for(int i=1;i<_root.childCount;i++)
        {
            var child=_root.GetChild(i);
            if(child.name!="Masthead") child.gameObject.SetActive(false);
        }
        var page=Box("Instructor feedback",_root,0,61,Width,Height-61);
        Paint(page,PaperBg,0,true);
        float w=Width,h=Height-61;
        Line(page,"Instructor feedback",16,10,248,34,21,Dark,true);
        Line(page,"Full session    /    "+Clip(Replay.Title,42),261,13,w-444,29,13,Secondary);
        Place(IconAt(page,Glyph.LockKeyhole,Secondary,16).rectTransform,w-155,19,16,16);
        Line(page,"Instructor only",w-140,10,121,34,13,Secondary,false,TextAnchor.MiddleRight);
        float leftW=Mathf.Min(380,(w-42)*.36f),rightW=w-leftW-42;
        var people=Box("Participants",page,15,57,leftW,h-73);
        var detail=Box("Individual assessment",page,leftW+27,57,rightW,h-73);
        Paint(people,Card,14,true,null,true,Border); Paint(detail,Card,14,true,null,true,Border);
        var list=Scroll(people,out var viewport); Fill(viewport,14);
        var actors=Replay.Participants;
        var person=actors.FirstOrDefault(p=>p.Id==_who)??actors.FirstOrDefault();
        if(person==null||_notes==null)
        {
            Line(detail,_notes==null?"Local notes unavailable.":"No participants at the current time. Try moving the replay forward.",
                21,22,rightW-42,67,15,Dark);
            return;
        }
        _who=person.Id;
        Line(list,"Participants",0,0,leftW-28,26,15,Dark,true);
        float y=34;
        for(int i=0;i<actors.Length;i++)
        {
            var a=actors[i];
            PersonRow(list,ref y,leftW-28,i,a.Name,a.Role,"",a.Id==_who,()=>{ _who=a.Id; Redraw(); });
        }
        var flags=(_report?.Flags??Array.Empty<DebriefFlag>()).Where(f=>f.ActorId==_who&&!_notes.Dismissed(f.Id)).ToArray();
        Line(list,"Review evidence",1,y+6,leftW-32,26,14,Dark,true); y+=40;
        if(flags.Length==0)
        {
            Line(list,"No flags for this participant. You can add your own feedback.",2,y,leftW-35,55,13,Secondary,false,TextAnchor.UpperLeft);
            y+=60;
        }
        foreach(var f in flags)
            Row(list,ref y,leftW-28,f.Time,f.Fact,"Watch in replay",()=>
            {
                if(f.Time>Replay.Clock.Available) { Notify("Still loading this part of the replay."); return; }
                ToggleFeedback(); SelectPart(0); Jump(f.Time); SelectTab(0);
            },"Watch evidence");
        list.sizeDelta=new Vector2(0,y+6);
        if(!_drafts.TryGetValue(_who,out var draft))
        {
            var original=_notes.Assessments.FirstOrDefault(a=>a.ActorId==_who);
            draft=new InstructorAssessment{ActorId=_who,Rating=original?.Rating??-1,Note=original?.Note??""};
            _drafts.Add(_who,draft);
        }
        float inner=rightW-44;
        Line(detail,Clip(person.Name,30),22,15,inner*.64f,34,21,Dark,true);
        Line(detail,Clip(person.Role,22),22+inner*.65f,15,inner*.35f,34,14,Secondary,false,TextAnchor.MiddleRight);
        var suggested=flags.FirstOrDefault(f=>f.SuggestedScore>=0);
        var hint=Box("Review guidance",detail,22,57,inner,76);
        Paint(hint,Tinted,11);
        Line(hint,suggested!=null?"AI suggestion   ·   Review together":"Instructor assessment",14,6,inner-28,23,14,Accent,true);
        Line(hint,suggested?.Fact??"Review the recording, then select a rating and add a note.",14,29,inner-28,40,13,Dark);
        Line(detail,"Rating",22,142,inner,27,14,Dark,true);
        string[] options={"Unrated","Try again","Review together","Achieved"};
        var ratings=new Button[4];
        void SelectRating(int value)
        {
            draft.Rating=value;
            for(int i=0;i<ratings.Length;i++) Skin(ratings[i],i-1==value?Tone.Primary:Tone.Light);
        }
        for(int i=0;i<4;i++)
        {
            int value=i-1;
            ratings[i]=ActionAt(detail,options[i],options[i],()=>SelectRating(value),22+i*(inner+6)/4,174,(inner-18)/4,44,Tone.Light,null,12);
        }
        SelectRating(draft.Rating);
        Line(detail,"Private instructor note",22,230,inner,25,14,Dark,true);
        var note=Field(detail,draft.Note,22,260,inner,Mathf.Min(h-414,180),1024,true);
        note.onValueChanged.AddListener(value=>draft.Note=value);
        var state=Line(detail,"",22,h-141,inner-176,43,13,Accent,true);
        ActionAt(detail,"Save feedback","Save feedback",()=>
        {
            state.text=Change(n=>n.Assess(person.Id,draft.Rating,note.text))?"Saved on this tablet":"Could not save feedback";
        },rightW-190,h-141,168,45,Tone.Primary,Glyph.Save);
    }
}
}
