using UnityEngine;
// One renderer, small state textures; no per-cell GameObjects or transforms.
public sealed class GridSurface : System.IDisposable
{
    private GameObject obj;
    private Mesh mesh;
    private Material material;
    private Texture2D current, previous, data,oldData,dirty;
    private Color[] lastData;
    private Color[] oldColours;
    public GridSurface(int width,int height,Transform parent)
    {
        Shader shader=Shader.Find("EntropyIncluded/GameplayGrid");
        if(shader==null) throw new System.InvalidOperationException("GameplayGrid shader missing");
        obj=new GameObject("Grid surface",typeof(MeshFilter),typeof(MeshRenderer));// Grid coordinates are world coordinates; GridManager may be offset in old scenes.
        obj.transform.SetParent(null,false);
        mesh=new Mesh();mesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(width-.5f,-.5f,0),new Vector3(width-.5f,height-.5f,0),new Vector3(-.5f,height-.5f,0)};
        mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateBounds();
        obj.GetComponent<MeshFilter>().sharedMesh=mesh;
        material=new Material(shader);obj.GetComponent<MeshRenderer>().sharedMaterial=material;
        current=Texture(width,height,TextureFormat.RGBA32);previous=Texture(width,height,TextureFormat.RGBA32);data=Texture(width,height,TextureFormat.RGBAFloat);
        oldData=Texture(width,height,TextureFormat.RGBAFloat);dirty=Texture(width,height,TextureFormat.RGBAFloat);material.SetTexture("_DirtTex",dirty);
        material.SetTexture("_OldDataTex",oldData);
        material.SetTexture("_MainTex",current);material.SetTexture("_OldTex",previous);material.SetTexture("_DataTex",data);
        material.SetFloat("_Width",width);material.SetFloat("_Height",height);
    }
    private static Texture2D Texture(int w,int h,TextureFormat format)
    {var t=new Texture2D(w,h,format,false,true);t.filterMode=FilterMode.Point;t.wrapMode=TextureWrapMode.Clamp;return t;}
    public void Upload(Color[] colours,Color[] metadata,Color[] dirt,float existingBlend,bool flow,bool materials,bool liquidOverlay)
    {
        if(oldColours==null){oldColours=new Color[colours.Length];System.Array.Copy(colours,oldColours,colours.Length);}
        else for(int i=0;i<colours.Length;i++)oldColours[i]=Color.Lerp(oldColours[i],lastColours[i],existingBlend);
        if(lastData==null){lastData=new Color[metadata.Length];System.Array.Copy(metadata,lastData,metadata.Length);}
        else for(int i=0;i<metadata.Length;i++)lastData[i]=Color.Lerp(lastData[i],previousData[i],existingBlend);
        dirty.SetPixels(dirt);dirty.Apply(false,false);
        oldData.SetPixels(lastData);oldData.Apply(false,false);
        if(previousData==null)previousData=new Color[metadata.Length];System.Array.Copy(metadata,previousData,metadata.Length);
        previous.SetPixels(oldColours);previous.Apply(false,false);current.SetPixels(colours);current.Apply(false,false);data.SetPixels(metadata);data.Apply(false,false);
        if(lastColours==null)lastColours=new Color[colours.Length];System.Array.Copy(colours,lastColours,colours.Length);
        material.SetFloat("_Flow",flow?1:0);material.SetFloat("_Materials",materials?1:0);material.SetFloat("_LiquidOverlay",liquidOverlay?1:0);
    }
    private Color[] lastColours,previousData;
    public void Blend(float value){material.SetFloat("_Blend",value);}
    public void Dispose(){Object.Destroy(obj);Object.Destroy(mesh);Object.Destroy(material);Object.Destroy(current);Object.Destroy(previous);Object.Destroy(data);Object.Destroy(oldData);Object.Destroy(dirty);}
}
