using UnityEngine;
using TMPro;

/// <summary>Small, collider-free visual primitives shared by the diegetic presenters.</summary>
public static class PhaseVisuals
{
    public static readonly Color Cyan=new Color(.3f,.78f,.86f);
    public static readonly Color Green=new Color(.27f,.82f,.53f);
    public static readonly Color Orange=new Color(.95f,.31f,.09f);
    public static GameObject Child(string name,Transform parent)
    { var g=new GameObject(name);g.transform.SetParent(parent,false);return g; }
    public static LineRenderer Line(string name,Transform parent,Material material,float width,params Vector3[] points)
    {
        var r=Child(name,parent).AddComponent<LineRenderer>();r.sharedMaterial=material;r.useWorldSpace=false;
        r.widthMultiplier=width;r.positionCount=points.Length;r.SetPositions(points);r.numCapVertices=3;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;return r;
    }
    public static void Arc(LineRenderer line,float radius,float fraction,int segments=48)
    {
        fraction=Mathf.Clamp01(fraction);line.enabled=fraction>.001f;
        int count=Mathf.Max(2,Mathf.CeilToInt(segments*fraction)+1);line.positionCount=count;
        for(int i=0;i<count;i++){float a=i/(float)(count-1)*fraction*Mathf.PI*2;line.SetPosition(i,new Vector3(Mathf.Sin(a)*radius,Mathf.Cos(a)*radius,0));}
    }
    public static void Tint(Renderer r,MaterialPropertyBlock block,Color color,float opacity=1,float dissolve=0)
    {block.Clear();block.SetColor("_BaseColor",color);block.SetFloat("_Opacity",opacity);block.SetFloat("_Dissolve",dissolve);r.SetPropertyBlock(block);}
    public static TextMeshPro Text(string name,Transform parent,TMP_FontAsset font,string text,float size,Vector2 bounds)
    {
        var t=Child(name,parent).AddComponent<TextMeshPro>();t.font=font;t.text=text;t.fontSize=size;
        t.color=new Color(.78f,.94f,.95f);t.alignment=TextAlignmentOptions.Center;t.rectTransform.sizeDelta=bounds;
        t.textWrappingMode=TextWrappingModes.Normal;return t;
    }
    public static MeshRenderer Plate(string name,Transform parent,Material material,float width,float height,float bevel=.012f)
    {
        var g=Child(name,parent);var mf=g.AddComponent<MeshFilter>();var r=g.AddComponent<MeshRenderer>();
        float x=width*.5f,y=height*.5f;
        var v=new[]{new Vector3(-x+bevel,y),new Vector3(x-bevel,y),new Vector3(x,y-bevel),new Vector3(x,-y+bevel),new Vector3(x-bevel,-y),new Vector3(-x+bevel,-y),new Vector3(-x,-y+bevel),new Vector3(-x,y-bevel)};
        var mesh=new Mesh{name=name};var uv=new Vector2[8];for(int i=0;i<8;i++)uv[i]=new Vector2(v[i].x/width+.5f,v[i].y/height+.5f);
        var tris=new int[18];for(int i=0;i<6;i++){tris[i*3]=0;tris[i*3+1]=i+1;tris[i*3+2]=i+2;}
        mesh.vertices=v;mesh.uv=uv;mesh.triangles=tris;mesh.colors=System.Array.ConvertAll(v,_=>Color.white);mesh.RecalculateNormals();mesh.RecalculateBounds();
        mf.sharedMesh=mesh;r.sharedMaterial=material;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;return r;
    }
    public static ParticleSystem Particles(Transform parent,Material material,int maximum=32)
    {
        var p=Child("Limited phase particles",parent).AddComponent<ParticleSystem>();p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var m=p.main;m.loop=false;m.playOnAwake=false;m.maxParticles=maximum;m.simulationSpace=ParticleSystemSimulationSpace.World;
        var e=p.emission;e.enabled=false;var s=p.shape;s.enabled=false;
        p.GetComponent<ParticleSystemRenderer>().sharedMaterial=material;
        var size=p.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));return p;
    }
    public static void Burst(ParticleSystem p,Vector3 at,Color c,int count)
    {
        for(int i=0;i<count;i++)p.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*.035f,velocity=Random.insideUnitSphere*.045f,startColor=c,startSize=.003f,startLifetime=.55f},1);
    }
}
