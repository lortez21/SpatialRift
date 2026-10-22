#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Revision D art pass. Preserves state bindings, interaction, travel, pedestal and collision envelopes.</summary>
public static class Cycle3CapsuleVisualRevision
{
    const string Dir = "Assets/_Project/Cycle3/RevisionD/Capsule";
    static Material body, alloy, rubber, red, label, lens, glass;
    static TMP_FontAsset font;

    public static string Apply()
    {
        if (Application.isPlaying) return "REFUSED: leave Play Mode before applying art";
        var p = UnityEngine.Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        if (!p || !p.installation || !p.view || !p.kit) return "REFUSED: capsule bindings missing";
        System.IO.Directory.CreateDirectory(Dir); AssetDatabase.Refresh();
        body = Lit("Graphite ceramic", new Color(.115f,.14f,.16f), .35f,.46f);
        alloy = Lit("Brushed titanium", new Color(.46f,.53f,.57f), .68f,.66f);
        rubber = Lit("Elastomer seals", new Color(.023f,.03f,.034f), .02f,.27f);
        red = Lit("Crimson enamel", new Color(.32f,.012f,.028f), .25f,.52f);
        label = Lit("Etched porcelain", new Color(.68f,.74f,.75f), .1f,.35f);
        lens = Lit("Recessed red emitter", new Color(.38f,.004f,.014f), .15f,.5f, new Color(.45f,.004f,.018f));
        glass = Lit("Optical containment glass", new Color(.55f,.67f,.72f,.095f), .05f,.94f);
        Transparent(glass); glass.SetFloat("_Cull",2); EditorUtility.SetDirty(glass);
        var kit = p.kit;
        kit.metal = alloy; kit.darkMetal = body; kit.redPaint = red; kit.rubber = rubber;
        kit.panelGlass = Lit("Instrument backplate", new Color(.032f,.008f,.013f), 0,.22f, new Color(.02f,.004f,.008f));
        // Dedicated red assets only: no purple/blue shared material edits.
        foreach (var m in new[] { kit.energy, kit.particle }) SetRed(m);
        var d = p.GetComponent<RedCycleDirector>();
        if (d) { d.phaseColor = new Color(1f,.005f,.026f); SetRed(d.phaseParticleMaterial); EditorUtility.SetDirty(d); }
        var mon = p.GetComponent<CapsuleMonitor>();
        if (mon && mon.uiFont) kit.font = mon.uiFont;
        font = kit.font;
        var inst = p.installation;
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r == p.view.shardMarker || (d && d.redShard && r.transform.IsChildOf(d.redShard.transform)) || r.name.StartsWith("D_")) continue;
            string n = r.name;
            if (n.Contains("Glass")) r.sharedMaterial = glass;
            else if (n.Contains("Lamp") || n.Contains("Beacon") || n.Contains("ReleaseButton")) continue;
            else if (n.Contains("Cable") || n.Contains("Belt") || n.Contains("Seal") || n.Contains("Foot") || n.Contains("Deck")) r.sharedMaterial = rubber;
            else if (n.Contains("Rail") || n.Contains("Bolt") || n.Contains("Collar") || n.Contains("Prong") || n.Contains("Pedestal") || n.Contains("Valve")) r.sharedMaterial = alloy;
            else if (n.Contains("Band") || n.Contains("Lug") || n.Contains("buffer")) r.sharedMaterial = red;
            else r.sharedMaterial = body;
            var f = r.GetComponent<MeshFilter>();
            // Replace coarse box primitives with small manufactured edge bevels; retain the exact bounds.
            if (f && !r.GetComponent<Collider>() && (f.sharedMesh.name == "Cube" || f.sharedMesh.name.StartsWith("D_Box_")) && r.transform.childCount == 0 && r.transform.localScale != Vector3.one)
            {
                var size = r.transform.localScale;
                f.sharedMesh = BoxMesh(size, Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.12f);
                r.transform.localScale = Vector3.one;
            }
            EditorUtility.SetDirty(r);
        }
        var top = inst.GetComponentsInChildren<MeshFilter>(true).First(t=>t.name=="Shell_Cap_Top");
        top.sharedMesh = Profile("Machined upper housing",1.47f,
            new[]{2.055f,2.065f,2.10f,2.12f,2.27f,2.29f,2.36f,2.38f,2.4f},
            new[]{.365f,.38f,.38f,.35f,.29f,.29f,.17f,.17f,.12f},
            new[]{.434f,.45f,.45f,.417f,.345f,.345f,.2f,.2f,.143f});
        var lower = inst.GetComponentsInChildren<MeshFilter>(true).First(t=>t.name=="Cowl_Dome (fixed)");
        lower.sharedMesh = Profile("Machined fixed lower housing",1.47f,
            new[]{.535f,.56f,.62f,.64f,.78f,.80f,.855f,.877f},
            new[]{.15f,.18f,.24f,.24f,.33f,.33f,.363f,.363f},
            new[]{.178f,.214f,.285f,.285f,.392f,.392f,.431f,.431f});

        var fixedArt = Renew(inst,"D_Fixed housing details");
        var movingArt = Renew(p.view.carriage,"D_Moving housing details");
        // Circumferential retaining bands and seals. The lower moving band retains its original trailing opening.
        Ring(movingArt,"Upper flange",alloy,2.075f,.375f,.015f,1.19f);
        Ring(movingArt,"Upper gasket",rubber,2.115f,.355f,.009f,1.19f);
        Ring(movingArt,"Top retainer",alloy,2.355f,.173f,.009f,1.19f);
        Ring(fixedArt,"Lower retaining flange",alloy,.852f,.355f,.012f,1.19f);
        Ring(fixedArt,"Base isolator",rubber,.55f,.178f,.02f,1.19f);
        Ring(fixedArt,"Pedestal contact",alloy,1.204f,.069f,.008f,1f);
        Ring(fixedArt,"Pedestal lens",lens,1.219f,.061f,.0025f,1f);
        // Recessed ribs and service fasteners follow the two housings, not the glass silhouette.
        for(int i=0;i<12;i++)
        {
            float a = i*Mathf.PI/6;
            var upperPos = new Vector3(Mathf.Cos(a)*.331f,2.17f,Mathf.Sin(a)*.393f);
            Box(movingArt,"Upper service rib "+i,alloy,upperPos,new Vector3(.012f,.09f,.025f),Quaternion.Euler(0,-a*Mathf.Rad2Deg,0));
            var b = new Vector3(Mathf.Cos(a)*.35f,2.106f,Mathf.Sin(a)*.416f);
            Cylinder(movingArt,"Captive bolt "+i,rubber,b,.018f,.008f);
            Box(fixedArt,"Lower cooling fin "+i,alloy,new Vector3(Mathf.Cos(a)*.29f,.724f,Mathf.Sin(a)*.345f),new Vector3(.012f,.087f,.023f),Quaternion.Euler(0,-a*Mathf.Rad2Deg,0));
        }
        // Three independent contact blocks, lock-number plates and seam hardware.
        for(int i=0;i<3;i++)
        {
            float y=1f+i*.48f;
            Box(fixedArt,"Lock face "+i,alloy,new Vector3(0,y,-.662f),new Vector3(.32f,.092f,.016f));
            for(int sign=-1;sign<=1;sign+=2)
                Cylinder(fixedArt,"Lock bolt head "+i+sign,rubber,new Vector3(sign*.135f,y,-.674f),.015f,.009f,Quaternion.Euler(90,0,0));
            Text(fixedArt,"Lock id "+i,"0"+(i+1),new Vector3(-.205f,y-.025f,-.613f),Quaternion.Euler(0,90,0),.3f,new Vector2(.06f,.04f),label.color);
        }
        // Laminated guide beds, mechanical carriage blocks and exposed rail running surfaces.
        foreach(float x in new[]{-.41f,.41f})
        {
            Box(fixedArt,"Guide runner",alloy,new Vector3(x,.888f,.56f),new Vector3(.022f,.008f,2.32f));
            for(int i=0;i<8;i++) Cylinder(fixedArt,"Guide countersink",rubber,new Vector3(x,.895f,-.48f+i*.29f),.012f,.004f);
            Box(movingArt,"Slide bearing",body,new Vector3(x,.915f,0),new Vector3(.085f,.055f,.22f));
            Box(movingArt,"Slide wear plate",alloy,new Vector3(x,.947f,0),new Vector3(.078f,.009f,.17f));
        }
        // Inset grille and serial panel. Front = negative X (faces observation window).
        Box(fixedArt,"Service panel",rubber,new Vector3(-.567f,.225f,.28f),new Vector3(.012f,.21f,.63f));
        for(int i=0;i<12;i++) Box(fixedArt,"Intake louver "+i,alloy,new Vector3(-.576f,.22f,.025f+i*.045f),new Vector3(.013f,.13f,.012f));
        Box(fixedArt,"Identification panel",body,new Vector3(-.569f,.22f,-.425f),new Vector3(.015f,.17f,.32f));
        Text(fixedArt,"Identity","C–03  /  CONTAINMENT",new Vector3(-.58f,.246f,-.425f),Quaternion.Euler(0,90,0),.36f,new Vector2(.30f,.08f),new Color(.68f,.75f,.78f));
        Text(fixedArt,"Classification","PHASE ISOLATION  •  07.4",new Vector3(-.58f,.197f,-.425f),Quaternion.Euler(0,90,0),.19f,new Vector2(.30f,.04f),new Color(.38f,.46f,.48f));
        // Slim white service illumination belongs to this machine. It does not recolour the whole room.
        Box(fixedArt,"Task lamp recess",rubber,new Vector3(-.29f,2.546f,0),new Vector3(.045f,.025f,1.05f));
        var white = Lit("Service lamp diffuser",new Color(.6f,.7f,.75f),0,.35f,new Color(.7f,.85f,.95f)*1.5f);
        Box(fixedArt,"Task lamp diffuser",white,new Vector3(-.29f,2.53f,0),new Vector3(.027f,.006f,.98f));
        var lightNode = new GameObject("D_Contained neutral key").transform; lightNode.SetParent(fixedArt,false);
        lightNode.localPosition = new Vector3(-.65f,2.38f,-.15f);
        lightNode.localRotation = Quaternion.LookRotation(new Vector3(.65f,-1.08f,.15f));
        var key=lightNode.gameObject.AddComponent<Light>(); key.type=LightType.Spot; key.spotAngle=75; key.innerSpotAngle=45; key.range=3.2f; key.intensity=3f; key.color=new Color(.79f,.88f,1f); key.shadows=LightShadows.None;
        // Button gains a machined surround and recessed legends while preserving its collider / held movement.
        var buttonArt = Renew(p.releaseButton.parent,"D_Release controls");
        var surround = Ring(buttonArt,"Button guard",alloy,p.releaseButton.localPosition.y,.052f,.009f,1f);
        surround.localPosition=p.releaseButton.localPosition-p.releaseButton.localRotation*Vector3.up*.002f; surround.localRotation=p.releaseButton.localRotation;
        Batch(fixedArt); Batch(movingArt); Batch(buttonArt);
        EditorUtility.SetDirty(kit); EditorUtility.SetDirty(p); EditorUtility.SetDirty(p.view);
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(inst.gameObject.scene);
        return "Capsule Revision D applied: machined housings, bevelled hardware, rail bearings, grille, serial plates, neutral service light; existing colliders / 1.10m travel / state bindings preserved.";
    }

    static Transform Renew(Transform parent,string name)
    {
        var old=parent.Find(name); if(old) UnityEngine.Object.DestroyImmediate(old.gameObject);
        var t=new GameObject(name).transform; t.SetParent(parent,false); return t;
    }
    static void Batch(Transform root)
    {
        // Merge only newly generated non-interactive detail meshes. Existing state-bound parts are excluded.
        var renderers=root.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.GetComponent<MeshFilter>()&&!r.GetComponent<TMP_Text>()).ToArray();
        foreach(var group in renderers.GroupBy(r=>r.sharedMaterial))
        {
            var combines=group.Select(r=>new CombineInstance{mesh=r.GetComponent<MeshFilter>().sharedMesh,transform=root.worldToLocalMatrix*r.transform.localToWorldMatrix}).ToArray();
            var m=new Mesh();m.CombineMeshes(combines,true,true);m=Persist(m,root.name+"_"+group.Key.name);
            RedShapes.Mesh("D_Batched "+group.Key.name,root,m,group.Key,Vector3.zero).shadowCastingMode=ShadowCastingMode.On;
        }
        foreach(var r in renderers)UnityEngine.Object.DestroyImmediate(r.gameObject);
    }
    static Material Lit(string name,Color color,float metal,float smooth,Color? emission=null)
    {
        string path=Dir+"/"+name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,path);}
        m.SetColor("_BaseColor",color); m.SetFloat("_Metallic",metal); m.SetFloat("_Smoothness",smooth);
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor",emission??Color.black); m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
        BaseShaderGUI.SetMaterialKeywords(m, LitGUI.SetMaterialKeywords);
        EditorUtility.SetDirty(m); return m;
    }
    static void Transparent(Material m)
    {
        m.SetFloat("_Surface",1); m.SetFloat("_Blend",0); m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite",0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.SetOverrideTag("RenderType","Transparent"); m.renderQueue=3000;
    }
    static void SetRed(Material m)
    {
        if(!m || !AssetDatabase.GetAssetPath(m).Contains("Cycle3"))return;
        foreach(string prop in new[]{"_BaseColor","_Color","_TintColor"})if(m.HasProperty(prop))m.SetColor(prop,new Color(.9f,.005f,.025f,m.GetColor(prop).a));
        if(m.HasProperty("_EmissionColor"))m.SetColor("_EmissionColor",new Color(.7f,.002f,.016f)); EditorUtility.SetDirty(m);
    }
    static Mesh Persist(Mesh mesh,string name)
    {
        string path=Dir+"/"+name+".asset"; var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        mesh.name=name;
        if(old){EditorUtility.CopySerialized(mesh,old); UnityEngine.Object.DestroyImmediate(mesh); EditorUtility.SetDirty(old);return old;}
        AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    static Mesh Profile(string name,float origin,float[] y,float[] rx,float[] rz)
    {
        var v=new List<Vector3>();var tr=new List<int>();const int n=72;
        for(int row=0;row<y.Length;row++)for(int i=0;i<=n;i++)
        {float a=i*Mathf.PI*2/n;v.Add(new Vector3(rx[row]*Mathf.Cos(a),y[row]-origin,rz[row]*Mathf.Sin(a)));}
        for(int row=0;row<y.Length-1;row++)for(int i=0;i<n;i++)
        {int a=row*(n+1)+i,b=a+n+1;tr.AddRange(new[]{a,b,b+1,a,b+1,a+1});}
        // Capped centre avoids an open hole at the top / underside.
        int end=v.Count;v.Add(new Vector3(0,y[y.Length-1]-origin,0));
        for(int i=0;i<n;i++)tr.AddRange(new[]{end,(y.Length-1)*(n+1)+i+1,(y.Length-1)*(n+1)+i});
        var m=new Mesh();m.SetVertices(v);m.SetTriangles(tr,0);m.RecalculateNormals();m.RecalculateBounds();return Persist(m,name);
    }
    static Mesh BoxMesh(Vector3 size,float bevel)
    {
        string name="D_Box_"+size.ToString("F4").Replace(',','_').Replace(' ','_');
        string path=Dir+"/"+name+".asset";var cached=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(cached)return cached;
        var h=size*.5f;var v=new List<Vector3>();var tr=new List<int>();
        void Face(params Vector3[] p){int start=v.Count;Vector3 c=Vector3.zero;foreach(var x in p)c+=x;
            if(Vector3.Dot(Vector3.Cross(p[1]-p[0],p[2]-p[0]),c)<0)Array.Reverse(p);v.AddRange(p);for(int i=1;i<p.Length-1;i++)tr.AddRange(new[]{start,start+i,start+i+1});}
        Vector3 At(int a,float av,int b,float bv,int c,float cv){var p=Vector3.zero;p[a]=av;p[b]=bv;p[c]=cv;return p;}
        for(int a=0;a<3;a++)for(int s=-1;s<=1;s+=2)
        {int b=(a+1)%3,c=(a+2)%3;Face(At(a,s*h[a],b,-h[b]+bevel,c,-h[c]+bevel),At(a,s*h[a],b,h[b]-bevel,c,-h[c]+bevel),At(a,s*h[a],b,h[b]-bevel,c,h[c]-bevel),At(a,s*h[a],b,-h[b]+bevel,c,h[c]-bevel));}
        for(int a=0;a<3;a++)for(int b=a+1;b<3;b++)for(int sa=-1;sa<=1;sa+=2)for(int sb=-1;sb<=1;sb+=2)
        {int c=3-a-b;Face(At(a,sa*h[a],b,sb*(h[b]-bevel),c,-h[c]+bevel),At(a,sa*h[a],b,sb*(h[b]-bevel),c,h[c]-bevel),At(a,sa*(h[a]-bevel),b,sb*h[b],c,h[c]-bevel),At(a,sa*(h[a]-bevel),b,sb*h[b],c,-h[c]+bevel));}
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            Face(new Vector3(x*h.x,y*(h.y-bevel),z*(h.z-bevel)),new Vector3(x*(h.x-bevel),y*h.y,z*(h.z-bevel)),new Vector3(x*(h.x-bevel),y*(h.y-bevel),z*h.z));
        var m=new Mesh();m.SetVertices(v);m.SetTriangles(tr,0);m.RecalculateNormals();m.RecalculateBounds();return Persist(m,name);
    }
    static MeshRenderer Box(Transform root,string name,Material mat,Vector3 pos,Vector3 size,Quaternion? rot=null)
    {var r=RedShapes.Mesh("D_"+name,root,BoxMesh(size,Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.13f),mat,pos,rot);r.shadowCastingMode=ShadowCastingMode.On;return r;}
    static void Cylinder(Transform root,string name,Material mat,Vector3 pos,float dia,float height,Quaternion? rot=null)
    {
        var g=GameObject.CreatePrimitive(PrimitiveType.Cylinder);g.name="D_"+name;UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(root,false);g.transform.localPosition=pos;g.transform.localRotation=rot??Quaternion.identity;g.transform.localScale=new Vector3(dia,height*.5f,dia);g.GetComponent<Renderer>().sharedMaterial=mat;
    }
    static Transform Ring(Transform root,string name,Material mat,float y,float r,float tube,float ellipse)
    {
        string asset="Ring_"+r+"_"+tube;var m=AssetDatabase.LoadAssetAtPath<Mesh>(Dir+"/"+asset+".asset");
        if(!m)m=Persist(UnityEngine.Object.Instantiate(RedShapes.Torus(r,tube,64,8)),asset);
        return RedShapes.Mesh("D_"+name,root,m,mat,new Vector3(0,y,0),null,new Vector3(1,1,ellipse)).transform;
    }
    static void Text(Transform root,string name,string value,Vector3 pos,Quaternion rot,float size,Vector2 rect,Color c)
    {
        var t=new GameObject("D_"+name).transform;t.SetParent(root,false);t.localPosition=pos;t.localRotation=rot;
        var tx=t.gameObject.AddComponent<TextMeshPro>();tx.font=font;tx.text=value;tx.fontSize=size;tx.color=c;tx.alignment=TextAlignmentOptions.Center;tx.rectTransform.sizeDelta=rect;tx.textWrappingMode=TextWrappingModes.NoWrap;
    }
}
#endif
