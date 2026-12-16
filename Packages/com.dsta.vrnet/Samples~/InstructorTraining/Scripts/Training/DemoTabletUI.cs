// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using UnityEngine;
using UnityEngine.UI;

// Native uGUI chrome for the tablet only. Coordinates use the approved 992-wide tablet layout.
internal static class DemoTabletUI
{
    public static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.gameObject.layer = parent != null ? parent.gameObject.layer : 5;
        return rect;
    }

    public static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top); }

    public static void Place(RectTransform rect, float x, float top, float width, float height)
    { rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up; rect.anchoredPosition = new Vector2(x, -top); rect.sizeDelta = new Vector2(width, height); }

    internal static readonly Color White=Color.white;
    internal enum Glyph { Layers3, Radio, RotateCcw, LockKeyhole, FolderOpen, Box, Truck, Monitor, Map, PanelRightClose, PanelRightOpen, BookmarkPlus, Bookmark, Check, CircleCheck, Plus, Minus, Users, ChevronRight, ChevronDown, Play, Pause, RotateCw, X, Trash2, Wifi, Focus, Scan, Maximize2, Minimize2, Gauge, Clock, Pencil, Undo2, EyeOff, Eye, MonitorCheck, Square, ArrowLeft, CheckCheck, Info, List, Filter, HardDrive, Flag, ArrowRight, ChevronLeft, Move, Navigation, MapPin, CircleAlert, Settings2, Loader, RefreshCw, CheckCircle2, PanelTop, User, UserCheck, Timer, Dot, ArrowUpRight, CircleDot, Save, LogOut }
    internal static Texture2D Atlas;
    internal static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    internal static readonly Color
        PaperBg = Hex(0xedeee7), Card = Hex(0xfffefa), Dark = Hex(0x132629), Secondary = Hex(0x51616a),
        Pale = Hex(0xc5d5e1), Navy = Hex(0x10212e), Deep = Hex(0x081521), Border = Hex(0xd3dbd5),
        Accent = Hex(0x165c3b), Mint = Hex(0x7ce5b3), Blue = Hex(0x90d2ff), Gold = Hex(0xffba57),
        Soft = Hex(0xeef3ef), Tinted = Hex(0xe1f1e8), Notice = Hex(0x146295);
    internal static readonly Color[] PeopleColors = { Hex(0x83d8ff), Hex(0xffc171), Hex(0x8aebad), Hex(0xc2afff) };
    internal enum Tone { Plain, Light, Primary, Glass, Danger, Ivory, DarkTab, LightTab, MintPlay, Row, On, Off }
    internal static RectTransform R(Component t) => (RectTransform)t.transform;
    internal static RectTransform Box(string name,Transform parent,float x,float y,float w,float h)
    {
        var r=Rect(name,parent); Place(r,x,y,w,h); return r;
    }
    internal static void Fill(RectTransform r, float inset=0) => Stretch(r,inset,inset,inset,inset);
    internal static void Right(RectTransform r,float right,float top,float w,float h)
    {
        r.anchorMin=r.anchorMax=r.pivot=Vector2.one;
        r.anchoredPosition=new Vector2(-right,-top); r.sizeDelta=new Vector2(w,h);
    }
    internal static void Top(RectTransform r,float l,float y,float right,float h)
    {
        r.anchorMin=Vector2.up;r.anchorMax=Vector2.one;r.pivot=Vector2.up;
        r.offsetMin=new Vector2(l,-y-h);r.offsetMax=new Vector2(-right,-y);
    }
    internal static void Bottom(RectTransform r,float l,float bottom,float right,float h)
    {
        r.anchorMin=Vector2.zero;r.anchorMax=Vector2.right;r.pivot=Vector2.zero;
        r.offsetMin=new Vector2(l,bottom);r.offsetMax=new Vector2(-right,bottom+h);
    }
    internal static Image Paint(RectTransform r,Color color,float radius=0,bool hit=false,Color? end=null,bool raised=false,Color? edge=null)
    {
        var image=r.GetComponent<Image>()??r.gameObject.AddComponent<Image>();
        image.raycastTarget=hit; image.sprite=null;image.type=Image.Type.Simple;image.color=color;
        var shape=r.GetComponent<DemoTabletSurface>();
        if(shape!=null||radius>0||end.HasValue||raised)
        {
            if(shape==null)shape=r.gameObject.AddComponent<DemoTabletSurface>();
            shape.Set(radius,end??color,raised,edge??Color.clear);
        }
        return image;
    }
    internal static RectTransform CardRect(string name, Transform parent,Color color,float radius=0,bool hit=false)
    {
        var r=Rect(name,parent); Paint(r,color,radius,hit);return r;
    }
    internal static Text TextAt(string name,Transform parent,string text,float size,Color color,bool bold=false,TextAnchor alignment=TextAnchor.MiddleLeft)
    {
        var t=Rect(name,parent).gameObject.AddComponent<Text>();
        t.font=DemoTrainingUI.TabletFont;
        t.fontSize=Mathf.RoundToInt(size);
        t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        t.horizontalOverflow=HorizontalWrapMode.Wrap;
        t.verticalOverflow=VerticalWrapMode.Truncate;
        t.color=color;
        t.text=text;
        t.alignByGeometry=false;
        t.alignment=alignment;t.supportRichText=false;t.raycastTarget=false;
        Fill(t.rectTransform);return t;
    }
    internal static Text Caption(Transform parent,string text,float size,Color color,bool bold=false) =>
        TextAt("Caption",parent,text,size,color,bold);
    internal static RawImage IconAt(Transform parent,Glyph glyph,Color color,float size=16)
    {
        var icon=Rect("Glyph",parent).gameObject.AddComponent<RawImage>();
        icon.enabled=Atlas!=null;icon.texture=Atlas;icon.raycastTarget=false;icon.color=color;
        icon.rectTransform.sizeDelta=Vector2.one*size;
        SetGlyph(icon,glyph);return icon;
    }
    internal static void SetGlyph(RawImage icon,Glyph glyph)
    {
        if(icon.texture!=Atlas)icon.texture=Atlas;
        int n=(int)glyph;
        icon.uvRect=new Rect((n%8+0.11f)/8,(7-n/8+0.11f)/8,.78f/8,.78f/8);
    }
    internal static Button Btn(Transform parent,string name,string text,Action action,Tone tone=Tone.Plain,Glyph? glyph=null,float size=13)
    {
        var r=Rect(name,parent);
        var image=r.gameObject.AddComponent<Image>();
        var b=r.gameObject.AddComponent<Button>(); b.targetGraphic=image;
        b.navigation=new Navigation {mode=Navigation.Mode.None};
        var colors=ColorBlock.defaultColorBlock;colors.pressedColor=new Color(.78f,.9f,.86f);colors.fadeDuration=.06f;
        colors.disabledColor=new Color(1,1,1,.5f);b.colors=colors;
        if(action!=null) b.onClick.AddListener(()=>action());
        LabelButton(b,text,glyph,size); Skin(b,tone);return b;
    }
    internal static Button ActionAt(Transform parent, string name, string title, Action action,
        float x, float y, float w, float h, Tone tone=Tone.Light, Glyph? glyph=null, float size=13)
    {
        var b=Btn(parent,name,title,action,tone,glyph,size);
        Place(R(b),x,y,w,h);
        return b;
    }
    internal static Text Line(Transform parent,string title,float x,float y,float w,float h,float size,Color color,
        bool bold=false,TextAnchor align=TextAnchor.MiddleLeft)
    {
        var text=TextAt("Caption",parent,title,size,color,bold,align);
        Place(text.rectTransform,x,y,w,h);
        return text;
    }
    internal static void LabelButton(Button b,string text,Glyph? glyph,float size=13)
    {
        var t=TextAt("Label",b.transform,text,size,Dark,false,TextAnchor.MiddleCenter);
        float g=size>=15?20:16;
        Stretch(t.rectTransform,6+(glyph.HasValue?g+6:0),0,6,0);
        if(!glyph.HasValue)return;
        var icon=IconAt(b.transform,glyph.Value,Dark,g);
        icon.rectTransform.anchorMin=icon.rectTransform.anchorMax=icon.rectTransform.pivot=Vector2.one*.5f;
        icon.rectTransform.anchoredPosition=Vector2.left*(text.Length==0?0:(t.preferredWidth+6)*.5f);
    }
    internal static Text Label(Button b) => b.transform.Find("Label").GetComponent<Text>();
    internal static void SetCaption(Button button,string text)
    {
        var label=Label(button);
        if(label.text==text) return;
        label.text=text;
        var icon=button.transform.Find("Glyph");
        if(icon) R(icon).anchoredPosition=Vector2.left*(label.preferredWidth+7)*.5f;
    }
    internal static void Skin(Button b,Tone tone)
    {
        var r=R(b); var fg=Dark; bool bold=false;
        switch(tone)
        {
            case Tone.Light: Paint(r,Card,9,true,null,false,Border);break;
            case Tone.Primary: Paint(r,Hex(0x21734c),11,true,Hex(0x10452e),true); fg=White;bold=true;break;
            case Tone.Glass: Paint(r,Hex(0x2d4459),10,true,Hex(0x192d40),true,Hex(0x43586a));fg=White;break;
            case Tone.Danger: Paint(r,Hex(0x963a40),10,true,Hex(0x79262e),true);fg=White;break;
            case Tone.Ivory: Paint(r,White,10,true,Hex(0xe2ebe6),true);break;
            case Tone.DarkTab: Paint(r,Hex(0x2b4156),8,true,Hex(0x132535),true);fg=White;bold=true;break;
            case Tone.LightTab: Paint(r,Hex(0x3d556c),9,true,Hex(0x293f53),true);fg=White;bold=true;break;
            case Tone.MintPlay: Paint(r,Hex(0xa1f2c6),25,true,Hex(0x60d99b),true);break;
            case Tone.On: Paint(r,Tinted,8,true);break;
            case Tone.Off: Paint(r,Soft,8,true);break;
            case Tone.Plain: fg=Pale;Paint(r,Color.clear,0,true);break;
            default: Paint(r,Color.clear,0,true);break;
        }
        var label=Label(b); label.color=fg; label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        var icon=r.Find("Glyph");if(icon!=null)icon.GetComponent<RawImage>().color=fg;
    }
    internal static RectTransform Scroll(Transform parent,out RectTransform viewport)
    {
        viewport=CardRect("Viewport",parent,Color.clear,0,true);
        viewport.gameObject.AddComponent<RectMask2D>();
        var content=Rect("Rows",viewport);Top(content,0,0,0,0);
        var scroll=viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content=content;scroll.viewport=viewport;scroll.horizontal=false;
        scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=32;
        return content;
    }
    internal static void Clear(Transform parent)
    {
        if(parent==null)return;
        for(int i=parent.childCount-1;i>=0;--i)
        {
            var child=parent.GetChild(i).gameObject;child.SetActive(false);
            if(Application.isPlaying){child.name="Retired";UnityEngine.Object.Destroy(child);}
            else UnityEngine.Object.DestroyImmediate(child);
        }
    }
    internal static string Duration(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds >= TimeSpan.MaxValue.TotalSeconds-1) return "—";
        var span=TimeSpan.FromSeconds(Math.Max(0,seconds));
        return $"{(int)span.TotalMinutes}m {span.Seconds:00}s";
    }
    internal static string Stamp(double t)
    {
        if (!double.IsFinite(t) || t >= TimeSpan.MaxValue.TotalSeconds-1) return "—";
        var span=TimeSpan.FromSeconds(Math.Max(0,t));
        return ((int)span.TotalMinutes).ToString("00")+":"+span.Seconds.ToString("00");
    }
}
}
