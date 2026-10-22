using System.Collections.Generic;
using TMPro;
using UnityEngine;

public sealed partial class CapsuleMonitor
{
    // Construction atlas shared by noninteractive states. It observes the game; it never grants progress.
    Transform damageRoot;
    TextMeshPro damageTitle, damageBody, damageAction, damageHint, atlasCategory, atlasKey, atlasFigureLabel;
    TextMeshPro[] damageValues;
    Material atlasSurface;
    Transform atlasFigure, atlasShell, atlasCore, atlasGhost, atlasScan;
    readonly Transform[] atlasBolts=new Transform[3];
    MeshRenderer[] atlasAnchors, atlasSteps;
    TextMeshPro[] atlasStepLabels;
    MeshRenderer atlasAccent, atlasRailAccent;
    bool UsesAtlas => Current != Screen.Stabilize && Current != Screen.Off;

    void BuildDamageAtlas()
    {
        damageRoot = RedShapes.Node("Repair atlas · art review", uiRoot, Vector3.zero);
        Panel("Atlas substrate", damageRoot, Vector2.zero, new Vector2(.74f,.42f), Ink,.009f);
        Panel("Drawing field", damageRoot, new Vector2(-.177f,.013f),new Vector2(.338f,.294f),new Color(.027f,.039f,.049f),.005f);
        Label("Atlas identity",damageRoot,"SPATIAL RIFT",.146f,new Vector2(.2f,.025f),new Vector2(-.240f,.184f),White);
        Label("Atlas division",damageRoot,"СИСТЕМЫ УДЕРЖАНИЯ",.111f,new Vector2(.24f,.023f),new Vector2(-.005f,.184f),Muted);
        Label("Atlas sector",damageRoot,"КОНТЕЙНЕР 03",.137f,new Vector2(.20f,.024f),new Vector2(.244f,.184f),White,TextAlignmentOptions.Right);
        Panel("Atlas header rule",damageRoot,new Vector2(0,.165f),new Vector2(.684f,.0008f),Edge);
        atlasFigureLabel=Label("Figure type",damageRoot,"01 / СХЕМА КОНСТРУКЦИИ",.105f,new Vector2(.30f,.020f),new Vector2(-.18f,.146f),Muted);

        // Quiet drafting marks support a single engineered object; they are not animated fake data.
        var grid = new Color(.064f,.087f,.10f);
        for(int i=0;i<13;i++)
        {
            float y=-.110f+i*.019f;
            Stroke("Drawing register",damageRoot,grid,.0004f,new Vector2(-.328f,y),new Vector2(-.320f,y));
        }
        Stroke("Drawing datum",damageRoot,grid,.0005f,new Vector2(-.174f,-.117f),new Vector2(-.174f,.129f));
        for(int i=0;i<12;i++)
            Stroke("Datum dash",damageRoot,Edge,.00045f,new Vector2(-.174f,-.110f+i*.020f),new Vector2(-.174f,-.104f+i*.020f));
        BuildAtlasCapsule();

        atlasAccent=Panel("Alert hairline",damageRoot,new Vector2(.031f,.130f),new Vector2(.003f,.014f),Accent);
        atlasCategory=Label("Atlas fault category",damageRoot,"ФАЗОВОЕ СМЕЩЕНИЕ",.132f,new Vector2(.30f,.023f),new Vector2(.195f,.130f),RedLight);
        damageTitle=Label("Title",damageRoot,"Контейнер\nповреждён",.30f,new Vector2(.310f,.105f),new Vector2(.189f,.076f),White);
        damageTitle.lineSpacing=0;
        damageBody=Label("Atlas displacement",damageRoot,"Компоненты в другом слое",.137f,new Vector2(.312f,.024f),new Vector2(.19f,.001f),Muted);
        Panel("System table top",damageRoot,new Vector2(.19f,-.020f),new Vector2(.310f,.0008f),Edge);
        damageValues=new TextMeshPro[3];
        for(int i=0;i<3;i++)
        {
            float y=-.039f-i*.029f;
            Label("Atlas circuit index "+i,damageRoot,(i+1).ToString("00"),.118f,new Vector2(.025f,.025f),new Vector2(.045f,y),Muted);
            Label("Atlas circuit name "+i,damageRoot,SystemNames[i],.163f,new Vector2(.151f,.026f),new Vector2(.145f,y),White);
            damageValues[i]=Label("Atlas circuit status "+i,damageRoot,"Недоступно",.143f,new Vector2(.122f,.025f),new Vector2(.283f,y),RedLight,TextAlignmentOptions.Right);
            Panel("System table separator "+i,damageRoot,new Vector2(.19f,y-.016f),new Vector2(.310f,.00045f),Edge);
        }

        // Full-width action is grounded in the actual input contract. No visual element is a new button/collider.
        Panel("Repair rail",damageRoot,new Vector2(0,-.149f),new Vector2(.684f,.055f),Raised,.002f);
        atlasRailAccent=Panel("Repair accent",damageRoot,new Vector2(-.341f,-.149f),new Vector2(.002f,.055f),Accent);
        Panel("Hardware key outline",damageRoot,new Vector2(-.307f,-.149f),new Vector2(.035f,.035f),Muted,-.001f);
        Panel("Hardware key inset",damageRoot,new Vector2(-.307f,-.149f),new Vector2(.032f,.032f),Ink,-.002f);
        atlasKey=Label("Atlas action key",damageRoot,"X",.22f,new Vector2(.03f,.031f),new Vector2(-.307f,-.149f),White,TextAlignmentOptions.Center);
        damageAction=Label("Main task",damageRoot,"Восстановите контейнер",.213f,new Vector2(.51f,.03f),new Vector2(-.017f,-.140f),White);
        damageHint=Label("Atlas real input",damageRoot,"Удерживайте X для входа в Reality Mode",.129f,new Vector2(.58f,.024f),new Vector2(.02f,-.160f),Muted);
        // Small diagonal notch lends the command rail a physical industrial finish.
        Stroke("Command chevron",damageRoot,RedLight,.0012f,new Vector2(.315f,-.143f),new Vector2(.322f,-.150f),new Vector2(.315f,-.157f));

        string[] steps={"01  Проверка","02  Ремонт","03  Настройка","04  Выпуск"};
        atlasSteps=new MeshRenderer[4];atlasStepLabels=new TextMeshPro[4];
        for(int i=0;i<4;i++)
        {
            float x=-.258f+i*.172f;
            atlasSteps[i]=Panel("Atlas step rule "+i,damageRoot,new Vector2(x,-.184f),new Vector2(.153f,.0011f),i==1?RedLight:i==0?Green:Edge);
            atlasStepLabels[i]=Label("Atlas step "+i,damageRoot,steps[i],.121f,new Vector2(.16f,.019f),new Vector2(x,-.195f),i==1?White:Muted,TextAlignmentOptions.Center);
        }
    }

    // Orthographic solid illustration, with physically coherent depth and per-face lighting baked into the mesh.
    // Separate rigid pieces let actual mechanism travel drive the illustration without rebuilding its mesh.
    sealed class AtlasSolid
    {
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Color> colors=new List<Color>();
        readonly List<int> triangles=new List<int>();
        readonly List<int> parts=new List<int>();
        public int Part;
        readonly Vector2 center;
        readonly float scale;
        public AtlasSolid(Vector2 center,float scale)
        {this.center=center;this.scale=scale;}
        public Vector3 Project(Vector3 p)
        {return new Vector3(center.x+scale*(.91f*p.x+.414f*p.z),center.y+scale*(p.y*.959f+.259f*p.z-.118f*p.x),-.0035f+.00045f*(p.z*.874f-p.x*.397f-p.y*.285f));}
        public void Face(bool red,params Vector3[] face)
        {
            var normal=Vector3.Cross(face[1]-face[0],face[2]-face[0]).normalized;
            SmoothFace(red,face,new[]{normal,normal,normal,normal});
        }
        static Color Shade(bool red,Vector3 normal)
        {
            float lit=Mathf.Clamp01(.40f+.50f*Vector3.Dot(normal,new Vector3(-.4f,.75f,-.52f).normalized));
            return red?Color.Lerp(new Color(.16f,.008f,.022f),new Color(1f,.25f,.30f),lit)
                :Color.Lerp(new Color(.045f,.070f,.085f),new Color(.78f,.87f,.90f),lit);
        }
        void SmoothFace(bool red,Vector3[] face,Vector3[] normals)
        {
            int n=vertices.Count;
            for(int i=0;i<face.Length;i++){vertices.Add(Project(face[i]));colors.Add(Shade(red,normals[i]));parts.Add(Part);}
            for(int i=1;i<face.Length-1;i++)triangles.AddRange(new[]{n,n+i,n+i+1});
        }
        public void Box(Vector3 c,Vector3 half,bool red=false)
        {
            var p=new Vector3[8];
            for(int i=0;i<8;i++)p[i]=c+new Vector3((i&1)==0?-half.x:half.x,(i&2)==0?-half.y:half.y,(i&4)==0?-half.z:half.z);
            Face(red,p[0],p[4],p[6],p[2]);Face(red,p[1],p[3],p[7],p[5]);
            Face(red,p[0],p[1],p[5],p[4]);Face(red,p[2],p[6],p[7],p[3]);
            Face(red,p[0],p[2],p[3],p[1]);Face(red,p[4],p[5],p[7],p[6]);
        }
        public void Ring(Vector3 c,float outer,float inner,float height,int segments=56)
        {
            for(int i=0;i<segments;i++)
            {
                float a=i*Mathf.PI*2/segments,b=(i+1)*Mathf.PI*2/segments;
                Vector3 P(float r,float y,float angle)=>c+new Vector3(Mathf.Cos(angle)*r,y,Mathf.Sin(angle)*r);
                var oa=P(outer,0,a);var ob=P(outer,0,b);var ta=P(outer,height,a);var tb=P(outer,height,b);
                Vector3 na=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),nb=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
                SmoothFace(false,new[]{oa,ta,tb,ob},new[]{na,na,nb,nb});Face(false,ta,P(inner,height,a),P(inner,height,b),tb);
                Face(false,P(inner,0,a),P(inner,0,b),P(inner,height,b),P(inner,height,a));
            }
        }
        public void Dome(Vector3 c,float r,float h,bool bottom)
        {
            for(int j=0;j<9;j++)for(int i=0;i<48;i++)
            {
                Vector3 P(int u,int v){float a=u*Mathf.PI*2/48,b=v*Mathf.PI*.5f/9;return c+new Vector3(Mathf.Cos(a)*r*Mathf.Cos(b),(bottom?-1:1)*h*Mathf.Sin(b),Mathf.Sin(a)*r*Mathf.Cos(b));}
                var pts=new[]{P(i,j),P(i+1,j),P(i+1,j+1),P(i,j+1)};
                var normals=new Vector3[4];for(int k=0;k<4;k++){var d=pts[k]-c;normals[k]=new Vector3(d.x/(r*r),d.y/(h*h),d.z/(r*r)).normalized;}
                SmoothFace(false,pts,normals);
            }
        }
        public void SectionShell(float r,float low,float high)
        {
            for(int i=0;i<40;i++)
            {
                float a=i*Mathf.PI/40,b=(i+1)*Mathf.PI/40;
                Vector3 P(float y,float angle)=>new Vector3(Mathf.Cos(angle)*r,y,Mathf.Sin(angle)*r);
                int n=vertices.Count;
                foreach(var p in new[]{P(low,a),P(high,a),P(high,b),P(low,b)})
                {
                    vertices.Add(Project(p));
                    parts.Add(Part);
                    float t=Mathf.Pow(Mathf.Abs(p.x/r),3);
                    colors.Add(Color.Lerp(new Color(.046f,.073f,.092f),new Color(.15f,.24f,.28f),t));
                }
                triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            }
        }
        public Mesh Build(int part)
        {
            var v=new List<Vector3>();var c=new List<Color>();var t=new List<int>();var map=new Dictionary<int,int>();
            for(int i=0;i<triangles.Count;i++)
            {
                int original=triangles[i];if(parts[original]!=part)continue;
                if(!map.TryGetValue(original,out int n)){n=v.Count;map.Add(original,n);v.Add(vertices[original]);c.Add(colors[original]);}
                t.Add(n);
            }
            var mesh=new Mesh{name="Capsule cutaway · part "+part};mesh.SetVertices(v);mesh.SetColors(c);
            mesh.SetTriangles(t,0);mesh.RecalculateBounds();mesh.RecalculateNormals();return mesh;
        }
    }

    void BuildAtlasCapsule()
    {
        atlasFigure=RedShapes.Node("Atlas mechanism",damageRoot,Vector3.zero);
        atlasShell=RedShapes.Node("Atlas shell motion",atlasFigure,Vector3.zero);
        atlasGhost=RedShapes.Node("Displaced envelope",atlasFigure,Vector3.zero);
        atlasCore=RedShapes.Node("Atlas core",atlasFigure,Vector3.zero);
        for(int i=0;i<3;i++)atlasBolts[i]=RedShapes.Node("Atlas bolt "+i,atlasFigure,Vector3.zero);
        var solid=new AtlasSolid(new Vector2(-.185f,.010f),.086f);
        // Rail assembly, annular supports and retention locks share the silhouette of the actual installation.
        solid.Box(new Vector3(0,-1.26f,.12f),new Vector3(.77f,.095f,.44f));
        solid.Box(new Vector3(0,1.25f,.18f),new Vector3(.75f,.045f,.35f));
        foreach(float x in new[]{-.70f,.70f})
        {
            solid.Box(new Vector3(x,0,.35f),new Vector3(.032f,1.25f,.033f));
            solid.Box(new Vector3(x,-1.14f,.25f),new Vector3(.090f,.020f,.12f));
        }
        solid.Part=1;
        solid.Dome(new Vector3(0,.87f,0),.54f,.33f,false);
        solid.Ring(new Vector3(0,.81f,0),.585f,.47f,.060f);
        solid.Ring(new Vector3(0,.78f,0),.53f,.485f,.025f);
        solid.SectionShell(.52f,-.74f,.78f);
        solid.Part=0;
        solid.Dome(new Vector3(0,-.84f,0),.54f,.30f,true);
        solid.Ring(new Vector3(0,-.85f,0),.585f,.45f,.065f);
        solid.Ring(new Vector3(0,-.745f,0),.49f,.33f,.032f);
        solid.Ring(new Vector3(0,-.685f,0),.29f,.025f,.038f);
        solid.Box(new Vector3(0,-.49f,0),new Vector3(.036f,.175f,.036f));
        solid.Ring(new Vector3(0,-.30f,0),.12f,.045f,.03f,32);
        // The shard has facets, rather than a flat red oval. It is a schematic, not a claim about its current material.
        solid.Part=5;
        for(int i=0;i<6;i++)
        {
            float a=i*Mathf.PI/3,b=(i+1)*Mathf.PI/3;
            var p=new Vector3(Mathf.Cos(a)*.105f,-.04f,Mathf.Sin(a)*.105f);
            var q=new Vector3(Mathf.Cos(b)*.105f,-.04f,Mathf.Sin(b)*.105f);
            solid.Face(true,new Vector3(0,.22f,0),q,p);solid.Face(true,new Vector3(0,-.26f,0),p,q);
        }
        for(int i=0;i<3;i++)
        {
            float y=.58f-i*.57f;
            solid.Part=0;
            solid.Box(new Vector3(.63f,y,-.015f),new Vector3(.070f,.091f,.085f));
            solid.Part=2+i;
            solid.Box(new Vector3(.52f,y,-.10f),new Vector3(.115f,.025f,.032f),true);
            solid.Part=0;
            solid.Box(new Vector3(.688f,y,-.112f),new Vector3(.027f,.041f,.014f));
        }
        for(int i=0;i<10;i++)
        {
            float a=i*Mathf.PI/5;
            foreach(float y in new[]{-.77f,.88f})
            {
                solid.Part=y>0?1:0;
                solid.Ring(new Vector3(Mathf.Cos(a)*.52f,y,Mathf.Sin(a)*.52f),.021f,.009f,.011f,8);
            }
        }
        var atlasShader=Resources.Load<Shader>("Cycle3/MonitorAtlas");
        // An unavailable illustration shader must not break the monitor's gameplay/other screen families.
        atlasSurface=atlasShader?new Material(atlasShader):new Material(uiSurface);
        atlasSurface.name="Monitor atlas · shaded illustration";
        if(!atlasShader)Debug.LogWarning("[CapsuleMonitor] Atlas shader missing: using plain illustration fallback.");
        for(int i=0;i<6;i++)
        {
            var mesh=solid.Build(i);ownedMeshes.Add(mesh);
            var parent=i==0?atlasFigure:i==1?atlasShell:i==5?atlasCore:atlasBolts[i-2];
            RedShapes.Mesh(i==0?"Machined cutaway":"Atlas mechanism part "+i,parent,mesh,atlasSurface,Vector3.zero);
        }

        Vector2 P(Vector3 p){var q=solid.Project(p);return new Vector2(q.x,q.y);}
        void Path(Transform parent,string name,Color c,float w,params Vector3[] points)
        {var pts=new Vector2[points.Length];for(int i=0;i<pts.Length;i++)pts[i]=P(points[i]);var r=Stroke(name,parent,c,w,pts);r.transform.localPosition=new Vector3(0,0,-.003f);}
        // Open glass boundary: the front is deliberately cut away to reveal the spindle and core.
        var glass=new Color(.21f,.34f,.39f);
        foreach(float a in new[]{.05f,.9f,1.75f,2.85f})
            Path(atlasShell,"Shell section edge",glass,.00055f,new Vector3(Mathf.Cos(a)*.52f,-.76f,Mathf.Sin(a)*.52f),new Vector3(Mathf.Cos(a)*.52f,.78f,Mathf.Sin(a)*.52f));
        foreach(float y in new[]{-.74f,.77f})
        {
            var pts=new Vector3[40];for(int i=0;i<40;i++){float a=i/39f*Mathf.PI;pts[i]=new Vector3(Mathf.Cos(a)*.52f,y,Mathf.Sin(a)*.52f);}
            Path(atlasShell,"Glass section arc",glass,.00065f,pts);
        }
        // Displaced envelope fragment in restrained red dashed outline, explicitly labelled as another layer.
        for(int i=0;i<11;i++)
        {
            float y=-.72f+i*.135f;
            Path(atlasGhost,"Displaced shell boundary",new Color(.52f,.10f,.14f),.0007f,new Vector3(-.92f,y,-.18f),new Vector3(-.92f,y+.066f,-.18f));
        }
        foreach(float y in new[]{-.73f,.79f})
            Path(atlasGhost,"Displaced shell end",RedLight,.0007f,new Vector3(-.92f,y,-.18f),new Vector3(-.74f,y,-.35f),new Vector3(-.56f,y,-.40f));
        Label("Section notation",atlasFigure,"A—A",.112f,new Vector2(.045f,.02f),new Vector2(-.302f,-.106f),Muted);
        // Each numbered point attaches to a system region; it conveys unavailable access, not measured fault severity.
        Vector3[] nodes={new Vector3(-.06f,-1.23f,-.30f),new Vector3(-.45f,.56f,.17f),new Vector3(.64f,-.01f,-.10f)};
        Vector2[] labels={new Vector2(-.071f,-.105f),new Vector2(-.063f,.095f),new Vector2(-.036f,-.018f)};
        atlasAnchors=new MeshRenderer[3];
        for(int i=0;i<3;i++)
        {
            var a=P(nodes[i]);var b=labels[i];
            Stroke("System leader "+i,atlasFigure,new Color(.38f,.48f,.53f),.00065f,a,new Vector2(b.x-.017f,a.y),new Vector2(b.x-.009f,b.y));
            atlasAnchors[i]=Panel("Source anchor "+i,atlasFigure,a,new Vector2(.003f,.003f),RedLight,-.006f);
            Label("Drawing reference "+i,atlasFigure,(i+1).ToString("00"),.13f,new Vector2(.024f,.021f),b,White,TextAlignmentOptions.Center);
        }
        atlasScan=RedShapes.Node("Atlas diagnostic sweep",atlasFigure,new Vector3(0,0,-.007f));
        Panel("Diagnostic scan cursor",atlasScan,new Vector2(-.175f,0),new Vector2(.18f,.00075f),White,0);
        Panel("Diagnostic scan leading edge",atlasScan,new Vector2(-.268f,0),new Vector2(.003f,.006f),RedLight,0);
    }
}
