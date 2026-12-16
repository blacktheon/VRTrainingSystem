// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using UnityEngine;
using UnityEngine.UI;

/// <summary>One uGUI mesh for a rounded surface, subtle rim, shadow and vertical gradient.</summary>
[RequireComponent(typeof(Image))]
public sealed class DemoTabletSurface : BaseMeshEffect
{
    float _radius;
    Color _bottom, _edge;
    bool _raised;
    internal void Set(float radius,Color bottom,bool raised,Color edge)
    {
        if(_radius==radius && _bottom==bottom && _raised==raised && _edge==edge)return;
        _radius=radius;_bottom=bottom;_raised=raised;_edge=edge;
        graphic.SetVerticesDirty();
    }
    public override void ModifyMesh(VertexHelper mesh)
    {
        if(!IsActive())return;
        mesh.Clear();
        var rect=graphic.rectTransform.rect;
        if(rect.width<=0||rect.height<=0||graphic.color.a==0)return;
        if(_raised)
        {
            for(int i=3;i>=1;i--)
            {
                var shadow=rect;shadow.y-=i;shadow.xMin-=.35f*i;shadow.xMax+=.35f*i;
                var c=new Color(.02f,.08f,.11f,.065f);
                Draw(mesh,shadow,c,c,_radius+i*.35f);
            }
        }
        if(_edge.a>0)
        {
            Draw(mesh,rect,_edge,_edge,_radius);
            rect.min+=Vector2.one*.85f;rect.max-=Vector2.one*.85f;
        }
        Draw(mesh,rect,graphic.color,_bottom,_radius);
    }
    static void Draw(VertexHelper mesh,Rect rect, Color top,Color bottom,float radius)
    {
        int start=mesh.currentVertCount;
        float r=Mathf.Min(radius,rect.width*.5f,rect.height*.5f);
        mesh.AddVert(rect.center,Color.Lerp(top,bottom,.5f),Vector2.zero);
        const int steps=7;
        for(int corner=0;corner<4;corner++)
        {
            var center=new Vector2(corner==0||corner==3?rect.xMax-r:rect.xMin+r,corner<2?rect.yMax-r:rect.yMin+r);
            for(int j=0;j<=steps;j++)
            {
                float a=(corner+j/(float)steps)*Mathf.PI*.5f;
                Vector2 p=center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;
                mesh.AddVert(p,Color.Lerp(bottom,top,Mathf.InverseLerp(rect.yMin,rect.yMax,p.y)),Vector2.zero);
                int k=mesh.currentVertCount-1;
                if(k>start+1)mesh.AddTriangle(start,k,k-1);
            }
        }
        mesh.AddTriangle(start,start+1,mesh.currentVertCount-1);
    }
}
}
