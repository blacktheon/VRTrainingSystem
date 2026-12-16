// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DSTA.VRNet.Recording;
using static DemoTabletUI;

public sealed partial class DemoInstructorDashboard
{
    void CloseModal()
    {
        if(!_modal) return;
        _modal.gameObject.SetActive(false);
        Destroy(_modal.gameObject);
        _modal=null;
    }
    RectTransform Window(string title,float width,float height)
    {
        CloseModal();
        _modal=CardRect("Dialog shade",_canvas.transform,new Color(.01f,.05f,.09f,.65f),0,true);
        Fill(_modal);
        var window=Rect("Dialog",_modal);
        window.anchorMin=window.anchorMax=window.pivot=Vector2.one*.5f;
        window.sizeDelta=new Vector2(width,height);
        Paint(window,Card,17,true,null,true,Border);
        Line(window,title,23,14,width-103,37,21,Dark,true);
        ActionAt(window,"Close","",CloseModal,width-62,13,42,39,Tone.Light,Glyph.X);
        Paint(Box("Divider",window,22,63,width-44,1),Border);
        return window;
    }
    static InputField Field(Transform parent,string value,float x,float y,float width,float height,int max,bool multiline=false)
    {
        var rect=Box("Input",parent,x,y,width,height);
        var image=Paint(rect,Soft,9,true,null,false,Border);
        var input=rect.gameObject.AddComponent<InputField>(); input.targetGraphic=image;
        var text=TextAt("Value",rect,"",15,Dark,false,multiline?TextAnchor.UpperLeft:TextAnchor.MiddleLeft);
        Stretch(text.rectTransform,12,8,12,8);
        input.textComponent=text; input.characterLimit=max;
        input.lineType=multiline?InputField.LineType.MultiLineNewline:InputField.LineType.SingleLine;
        input.text=value??"";
        return input;
    }
    public void ShowCreate()
    {
        var window=Window("Create training lobby",551,394);
        Line(window,"Session name",23,79,490,25,14,Dark,true);
        var name=Field(window,Training.Title,23,109,505,46,80);
        Line(window,"Team ID",23,167,490,25,14,Dark,true);
        var team=Field(window,Training.Session?.Config?.teamId??"TEAM-A",23,198,505,46,32);
        var help=Line(window,"Choose the exercise in the lobby. Recording begins when you start training.",
            23,253,505,56,14,Secondary);
        ActionAt(window,"Open lobby","Open lobby",()=>
        {
            if(Training.CreateLobby(name.text,team.text)) CloseModal();
            else help.text=Training.Error;
        },23,323,505,48,Tone.Primary,Glyph.ArrowRight,15);
    }
    void ConfirmStop()
    {
        bool waiting=Training.Waiting;
        var window=Window(waiting?"Cancel this lobby?":"Stop this session?",482,226);
        Line(window,waiting?"Disconnect the waiting participants and return to Live.":"End training and save the recording on this tablet.",
            23,76,436,58,15,Dark);
        ActionAt(window,"Cancel","Go back",CloseModal,23,157,210,46);
        string title=waiting?"Cancel room":"Stop and save";
        ActionAt(window,title,title,()=>{CloseModal(); Training.StopSession();},246,157,213,46,Tone.Danger,Glyph.Square);
    }
    void EditBookmark(ReviewBookmark b)
    {
        var panel=Window("Bookmark   ·   "+Stamp(b.Time),555,316);
        Line(panel,"Instructor note",24,75,495,28,14,Dark,true);
        var note=Field(panel,b.Note,24,107,507,112,1024,true);
        ActionAt(panel,"Delete bookmark","Delete",()=>{if(Change(n=>n.RemoveBookmark(b.Id))) CloseModal();},
            24,244,117,46,Tone.Light,Glyph.Trash2);
        ActionAt(panel,"Save note","Save note",()=>{if(Change(n=>n.EditBookmark(b.Id,note.text))) CloseModal();},
            366,244,165,46,Tone.Primary,Glyph.Save);
    }

    public void ShowRecords()
    {
        if(PlayingBack) Replay.Clock.SetPlaying(false);
        var panel=Window("Session recordings",840,514);
        var message=Line(panel,Training.NetworkBusy?"Stop training before opening a replay.":PlayingBack?"Return to Live to close the current replay.":"Saved on this tablet",
            24,74,500,40,14,Secondary);
        ActionAt(panel,"Refresh","",ShowRecords,599,73,45,39,Tone.Light,Glyph.RefreshCw);
        ActionAt(panel,"PC archive","PC archive",ArchiveSettings,655,73,160,39,Tone.Glass,Glyph.HardDrive);
        var rows=Scroll(panel,out var viewport); Stretch(viewport,22,20,22,125);
        float y=1;
        try
        {
            var records=Training.Recorder.Store.List();
            if(records.Count==0) Empty(rows,ref y,796,Glyph.FolderOpen,"No recordings yet","Stop a training session to save it here.");
            foreach(var info in records)
            {
                var row=Box("Recording",rows,1,y,794,90);
                Paint(row,Soft,10,false,null,false,Border);
                string date=DateTime.TryParse(info.Header?.StartedUtc,out var dt)?dt.ToLocalTime().ToString("yyyy-MM-dd   HH:mm"):"Unknown date";
                Line(row,Clip(info.Header?.Title??info.Id,49),15,7,500,24,16,Dark,true);
                Line(row,$"{date}    ·    {Duration(info.Duration)}    ·    {info.Size/1048576f:0.0} MB    ·    {info.Status}",15,32,500,21,13,Secondary);
                Line(row,Clip(string.IsNullOrEmpty(info.Error)?Training.Archive.StatusFor(info):info.Error,69),15,55,530,26,12,Accent);
                ActionAt(row,"Play recording","Play",()=>
                {
                    if(Replay.Open(info)) CloseModal();
                    else message.text=Replay.Error;
                },556,22,107,45,Tone.Primary,Glyph.Play).interactable=CanCreate&&!info.IsProtected&&info.Status!=RecordingStatus.Invalid;
                ActionAt(row,"Delete recording","Delete",()=>ConfirmDelete(info),673,22,108,45,Tone.Light,Glyph.Trash2)
                    .interactable=!info.IsProtected && !Training.Archive.IsBusy(info.Id) && Replay.OpenedId!=info.Id;
                y+=100;
            }
        }
        catch(Exception e) { message.text="Could not read recordings. "+e.Message; }
        rows.sizeDelta=new Vector2(0,y);
    }
    void ConfirmDelete(RecordingInfo info)
    {
        var panel=Window("Delete local recording?",516,274);
        Line(panel,Clip(info.Header?.Title??info.Id,46),24,74,465,33,16,Dark,true);
        var message=Line(panel,"This deletes the local replay, notes and feedback. PC copies stay independent. This cannot be undone.",24,112,465,69,14,Secondary);
        ActionAt(panel,"Cancel","Cancel",ShowRecords,24,203,220,46);
        ActionAt(panel,"Confirm delete","Delete recording",()=>
        {
            if(Training.Recorder.Store.Delete(info.Id,out var error)) ShowRecords();
            else message.text=error;
        },255,203,236,46,Tone.Danger,Glyph.Trash2);
    }
    void ArchiveSettings()
    {
        var panel=Window("PC archive",728,492);
        var archive=Training.Archive;
        bool upload=archive.UploadEnabled,ai=archive.LocalReviewEnabled;
        var file=Path.Combine(Application.persistentDataPath,"vrnet-tablet.json");
        Line(panel,"Copy the private pairing file to this location",24,75,678,24,14,Dark,true);
        Line(panel,file,24,101,678,45,13,Secondary);
        Line(panel,"HTTPS address   ·   Leave blank to use the pairing file",24,150,678,26,14,Dark,true);
        var address=Field(panel,archive.Address,24,181,680,44,256);
        var send=ActionAt(panel,"Upload","",null,24,244,333,44);
        var model=ActionAt(panel,"Review","",null,371,244,333,44);
        void Refresh()
        {
            Label(send).text="Upload recordings   ·   "+(upload?"On":"Off");
            Label(model).text="Local AI review   ·   "+(ai?"On":"Off");
            Skin(send,upload?Tone.Primary:Tone.Light); Skin(model,ai&&upload?Tone.Primary:Tone.Light);
            model.interactable=upload;
        }
        send.onClick.AddListener(()=>{upload=!upload;Refresh();});
        model.onClick.AddListener(()=>{ai=!ai;Refresh();});
        Refresh();
        Line(panel,"Upload includes all completed, unarchived sessions and participant poses. Instructor notes remain on this device.",24,301,680,51,14,Secondary);
        var message=Line(panel,archive.Status,24,353,680,52,14,Accent);
        void Save(bool import)
        {
            try
            {
                if(import&&!File.Exists(file)) { message.text="Copy the private pairing file to the path above."; return; }
                string setup=import?File.ReadAllText(file):null;
                string target=import && address.text==archive.Address?"":address.text;
                if(archive.Configure(setup,target,upload,ai,out string error)) ShowRecords();
                else message.text=error;
            }
            catch(Exception) { message.text="Could not read the pairing file."; }
        }
        ActionAt(panel,"Retry","Retry",()=>{archive.Retry();message.text="Retry requested.";},24,421,144,46,Tone.Light,Glyph.RefreshCw);
        ActionAt(panel,"Import and save","Import and save",()=>Save(true),326,421,216,46,Tone.Primary,Glyph.HardDrive);
        ActionAt(panel,"Save","Save",()=>Save(false),555,421,149,46,Tone.Light,Glyph.Save).interactable=archive.Configured;
    }
}
}
