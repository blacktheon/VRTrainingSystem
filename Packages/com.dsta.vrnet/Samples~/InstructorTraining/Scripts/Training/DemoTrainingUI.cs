// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Small sample UI factory. Projects can supply their own UI without changing VRNet.</summary>
public static class DemoTrainingUI
{
    public static readonly Color Background = new(.035f,.065f,.105f,.98f), PanelColor = new(.065f,.11f,.17f,.98f), ButtonColor = new(.12f,.25f,.37f,1);
    static Font _font;
    internal static Font TabletFont => Font;
    static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    public static Canvas Canvas(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 25;
        var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 800); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        return canvas;
    }
    public static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1); rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(width,height);
        return rect;
    }
    public static RectTransform Stretch(Transform parent, string name, Color color)
    {
        var rect = Rect(parent, name, 0,0,0,0); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero; Image(rect, color); return rect;
    }
    public static Image Image(RectTransform rect, Color color)
    { var image = rect.gameObject.AddComponent<Image>(); image.color = color; return image; }
    public static Text Text(Transform parent, string value, float x, float y, float width, float height, int size = 20)
    {
        var rect = Rect(parent, "Text", x,y,width,height); var text = rect.gameObject.AddComponent<Text>(); text.font = Font;
        text.text = value; text.fontSize = size; text.color = new Color(.88f,.94f,1); text.raycastTarget = false; text.supportRichText = false;
        text.alignment = TextAnchor.UpperLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }
    public static Button Button(Transform parent, string label, float x, float y, float width, float height, Action action)
    {
        var rect = Rect(parent, label, x,y,width,height); var image = Image(rect, ButtonColor); var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var colors = button.colors; colors.highlightedColor = new Color(.8f,.95f,1); colors.pressedColor = new Color(.45f,.7f,1); button.colors = colors;
        var text = Text(rect, label, 6,3,width-12,height-6,18); text.alignment = TextAnchor.MiddleCenter;
        if (action != null) button.onClick.AddListener(() => action()); return button;
    }
    public static InputField Input(Transform parent, string value, float x, float y, float width, float height)
    {
        var rect = Rect(parent, "Input", x,y,width,height); Image(rect, new Color(.02f,.04f,.07f,1));
        var input = rect.gameObject.AddComponent<InputField>(); var text = Text(rect, "", 10,7,width-20,height-14,20);
        input.textComponent = text; input.characterLimit = 80; input.text = value; return input;
    }
    public static Slider Slider(Transform parent, float x, float y, float width, float height, Action<float> changed)
    {
        var rect = Rect(parent, "Slider", x,y,width,height);
        var background = Rect(rect,"Track",0,height*.35f,width,height*.3f); Image(background, new Color(.18f,.25f,.32f));
        var fillArea = Rect(rect,"Fill area",8,0,width-16,height); var fill = Stretch(fillArea,"Fill",new Color(.1f,.65f,.85f));
        fill.anchorMin = new Vector2(0,.35f); fill.anchorMax = new Vector2(1,.65f); fill.offsetMin = fill.offsetMax = Vector2.zero;
        var handleArea = Rect(rect,"Handle area",8,0,width-16,height); var handle = Rect(handleArea,"Handle",0,0,18,height);
        var handleImage = Image(handle,Color.white);
        var slider = rect.gameObject.AddComponent<Slider>(); slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImage;
        slider.minValue=0; slider.maxValue=1; slider.wholeNumbers=false; if(changed!=null) slider.onValueChanged.AddListener(v=>changed(v)); return slider;
    }
    public static RectTransform Scroll(Transform parent, float x,float y,float width,float height, out ScrollRect scroll)
    {
        var rect = Rect(parent,"Scroll",x,y,width,height); Image(rect,new Color(.025f,.05f,.08f));
        scroll = rect.gameObject.AddComponent<ScrollRect>(); scroll.horizontal=false; scroll.scrollSensitivity=30; scroll.movementType=ScrollRect.MovementType.Clamped;
        var viewport = Stretch(rect,"Viewport",Color.clear); viewport.gameObject.AddComponent<RectMask2D>();
        var content = Rect(viewport,"Content",0,0,width,0); scroll.viewport=viewport; scroll.content=content; return content;
    }
}
}
