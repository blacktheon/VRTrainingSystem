// Generated from the playground sample by InstructorSampleExport.
namespace DSTA.VRNet.Samples
{
using UnityEngine;

/// <summary>Meter grid for the portable instructor's empty stage. No dependency on a specific render pipeline.</summary>
[RequireComponent(typeof(Renderer))]
public sealed class DemoPracticeFloor : MonoBehaviour
{
    Texture2D _grid;
    Material _floor;
    void Start()
    {
        var renderer=GetComponent<Renderer>();
        _floor=renderer.material;
        const int size=128;
        _grid=new Texture2D(size,size,TextureFormat.RGBA32,true)
        {
            name="Meter grid", wrapMode=TextureWrapMode.Repeat, filterMode=FilterMode.Trilinear, anisoLevel=4
        };
        var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
                pixels[x+y*size] = x==0 || y==0 ? new Color32(85,126,148,255) : new Color32(28,48,65,255);
        _grid.SetPixels32(pixels);
        _grid.Apply(true,true);
        _floor.mainTexture=_grid;
        _floor.mainTextureScale=new Vector2(renderer.bounds.size.x,renderer.bounds.size.z);
        if(_floor.HasProperty("_Smoothness")) _floor.SetFloat("_Smoothness",0);
    }
    void OnDestroy()
    {
        if(_grid) Destroy(_grid);
        if(_floor) Destroy(_floor);
    }
}
}
