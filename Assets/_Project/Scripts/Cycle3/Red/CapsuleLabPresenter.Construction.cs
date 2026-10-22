using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class CapsuleLabPresenter
{
    // Art-only pass. The original carriage, bolts, state-hidden parts and collider envelopes
    // remain authoritative. No asset material/mesh is edited; everything here is instance-owned.
    readonly List<UnityEngine.Object> capsuleArtAssets = new List<UnityEngine.Object>();
    readonly List<Transform> capsuleArtRoots = new List<Transform>();
    readonly Dictionary<Renderer, Material[]> capsuleArtOriginalMaterials = new Dictionary<Renderer, Material[]>();
    readonly Dictionary<Renderer, bool> capsuleArtOriginalEnabled = new Dictionary<Renderer, bool>();
    Material shellCeramic, frameCoat, channelBlack, machinedSteel, oxideRed;

    void BuildCapsuleConstruction()
    {
        if (!installation || !view || !view.carriage || !kit || capsuleArtRoots.Count > 0) return;
        shellCeramic = CapsuleFinish("pearl ceramic", new Color(.32f,.38f,.40f), .3f,.48f);
        frameCoat = CapsuleFinish("structural graphite",new Color(.115f,.15f,.17f),.45f,.38f);
        channelBlack = CapsuleFinish("recesses",new Color(.022f,.032f,.038f),.08f,.3f);
        machinedSteel = CapsuleFinish("satin steel",new Color(.45f,.53f,.57f),.72f,.63f);
        oxideRed = CapsuleFinish("oxblood enamel",new Color(.29f,.014f,.027f),.25f,.44f);
        var originals = installation.GetComponentsInChildren<MeshRenderer>(true);
        var director = GetComponent<RedCycleDirector>();
        foreach (var r in originals)
        {
            if (r.name.StartsWith("D_Lock id") || r.name == "D_Identity" || r.name == "D_Classification"
                || (r.GetComponent<TMPro.TMP_SubMesh>() && r.transform.parent && r.transform.parent.name == "D_Classification"))
            { CapsuleHideRenderer(r); continue; }
            if (r == view.shardMarker || r.GetComponent<TMPro.TMP_Text>() || r.GetComponent<TMPro.TMP_SubMesh>()
                || (director && director.redShard && r.transform.IsChildOf(director.redShard.transform))
                || r.transform.IsChildOf(ringsRoot) || glassRenderers.Contains(r)
                || r == view.releaseButton || r == statusBeacon || lockLamps.Contains(r) || view.statusLamps.Contains(r)) continue;
            string n = r.name;
            Material material;
            if (n.Contains("emitter") || n.Contains("diffuser")) continue;
            if (n.Contains("Shell_Cap") || n.Contains("Cowl_Dome") || n.Contains("Base_Body") || n.Contains("Post_Panel")) material = shellCeramic;
            else if (n.Contains("Cable") || n.Contains("Belt") || n.Contains("Seal") || n.Contains("Foot") || n.Contains("Deck") || n.Contains("Elastomer")) material = channelBlack;
            else if (n.Contains("Rail") || n.Contains("Bolt") || n.Contains("Collar") || n.Contains("Prong") || n.Contains("Pedestal") || n.Contains("Valve") || n.Contains("titanium")) material = machinedSteel;
            else if (n.Contains("Band") || n.Contains("Lug") || n.Contains("buffer")) material = oxideRed;
            else material = frameCoat;
            CapsuleReplaceMaterial(r, material);
        }
        // Preserve the original glass topology, including its trailing opening around the fixed pedestal.
        if (glassRenderers.Length > 0 && glassRenderers[0] && glassRenderers[0].sharedMaterial)
        {
            var glass = new Material(glassRenderers[0].sharedMaterial) { name = "U_CapsuleArt optical glass" };
            capsuleArtAssets.Add(glass);
            glass.SetColor("_BaseColor",new Color(.54f,.68f,.73f,.065f));
            glass.SetFloat("_Metallic",.08f); glass.SetFloat("_Smoothness",.96f);
            foreach (var r in glassRenderers) if (r) CapsuleReplaceMaterial(r,glass);
        }
        var fixedArt = CapsuleArtRoot(installation,"fixed chassis");
        var movingArt = CapsuleArtRoot(view.carriage,"moving carriage");
        // D merged the upper gaskets with the lower shoes. Replace only that visual group so upper
        // seam details can now disappear together with the original missing upper band when damaged.
        var oldMoving = view.carriage.Find("D_Moving housing details");
        if (oldMoving) foreach (var r in oldMoving.GetComponentsInChildren<Renderer>(true)) CapsuleHideRenderer(r);
        var upperBand = view.carriage.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Shell_Band_Upper");
        var upperArt = CapsuleArtRoot(upperBand ? upperBand : view.carriage,"upper seal (state-bound)");
        // Align an art space with the carriage without reparenting a gameplay/state-bound transform.
        upperArt.position = view.carriage.position; upperArt.rotation = view.carriage.rotation;
        CapsuleFrameArt(fixedArt);
        CapsuleCarriageArt(movingArt,upperArt);
        CapsuleLockArt(fixedArt);
        CapsuleBaseArt(fixedArt);
        foreach (var root in capsuleArtRoots.ToArray()) CapsuleBatch(root);
    }

    void CapsuleFrameArt(Transform root)
    {
        // Laminated channel faces and joint shoes remain within the established post/rail envelope.
        foreach (float x in new[]{-.52f,.52f}) foreach (float z in new[]{-.68f,.68f,1.80f})
        {
            float outward = Mathf.Sign(x);
            CapsuleBox(root,"column channel",channelBlack,new Vector3(x+outward*.042f,1.50f,z),new Vector3(.008f,1.90f,.054f));
            CapsuleBox(root,"column liner",machinedSteel,new Vector3(x+outward*.047f,1.50f,z+.020f),new Vector3(.006f,1.87f,.009f));
            foreach (float y in new[]{.57f,2.49f})
            {
                CapsuleBox(root,"joint shoe",shellCeramic,new Vector3(x,y,z),new Vector3(.102f,.14f,.106f));
                CapsuleBox(root,"joint recess",channelBlack,new Vector3(x+outward*.052f,y,z),new Vector3(.005f,.078f,.061f));
                foreach(float dz in new[]{-.023f,.023f}) CapsulePin(root,new Vector3(x+outward*.057f,y,z+dz),outward);
            }
        }
        CapsuleBox(root,"header face",shellCeramic,new Vector3(-.577f,2.615f,.55f),new Vector3(.014f,.107f,2.37f));
        CapsuleBox(root,"header seam",channelBlack,new Vector3(-.586f,2.635f,.59f),new Vector3(.005f,.008f,1.97f));
        CapsuleBox(root,"header red index",oxideRed,new Vector3(-.586f,2.60f,-.49f),new Vector3(.007f,.053f,.12f));
        CapsuleLegend(root,"CONTAINMENT / 03",new Vector3(-.59f,2.61f,.19f),.30f,new Vector2(.82f,.06f));
        // A connected, visible trolley guide. It remains above the clear viewing/reach aperture.
        CapsuleBox(root,"upper rail recess",channelBlack,new Vector3(0,2.523f,.56f),new Vector3(.134f,.033f,2.31f));
        foreach(float x in new[]{-.045f,.045f})
            CapsuleBox(root,"upper running edge",machinedSteel,new Vector3(x,2.500f,.56f),new Vector3(.016f,.016f,2.30f));
        CapsuleBox(root,"drive housing",shellCeramic,new Vector3(0,2.49f,1.59f),new Vector3(.24f,.14f,.22f));
        for(int i=0;i<5;i++) CapsuleBox(root,"drive cooling slit",channelBlack,new Vector3(-.123f,2.493f,1.52f+i*.035f),new Vector3(.007f,.07f,.009f));
    }

    void CapsuleCarriageArt(Transform moving,Transform upper)
    {
        CapsuleBand(upper,"glass clamp",machinedSteel,2.074f,.371f,.010f,.028f,1.19f);
        CapsuleBand(upper,"upper elastomer",channelBlack,2.106f,.353f,.010f,.020f,1.19f);
        CapsuleBand(moving,"crown collar",machinedSteel,2.357f,.176f,.009f,.018f,1.19f);
        CapsuleBand(moving,"crown gasket",channelBlack,2.385f,.137f,.010f,.012f,1.19f);
        // Broad alternating shell lands, not bright fins or oversized bolts around the glass.
        for(int i=0;i<10;i++)
        {
            float a=i*Mathf.PI/5f;
            CapsuleBox(moving,"crown seam",channelBlack,new Vector3(Mathf.Cos(a)*.329f,2.184f,Mathf.Sin(a)*.390f),
                new Vector3(.007f,.105f,.021f),Quaternion.Euler(0,-a*Mathf.Rad2Deg,0));
            CapsuleBox(upper,"clamp bridge",shellCeramic,new Vector3(Mathf.Cos(a)*.371f,2.069f,Mathf.Sin(a)*.442f),
                new Vector3(.024f,.046f,.046f),Quaternion.Euler(0,-a*Mathf.Rad2Deg,0));
        }
        // One structural hanger joins the cap to its trolley, including the damaged silhouette.
        foreach(float x in new[]{-.088f,.088f})
            CapsuleBox(moving,"trolley cheek",machinedSteel,new Vector3(x,2.443f,0),new Vector3(.025f,.11f,.26f));
        CapsuleBox(moving,"trolley bearing case",frameCoat,new Vector3(0,2.47f,0),new Vector3(.205f,.058f,.34f));
        foreach(float x in new[]{-.41f,.41f})
        {
            CapsuleBox(moving,"linear bearing body",shellCeramic,new Vector3(x,.923f,0),new Vector3(.083f,.070f,.255f));
            CapsuleBox(moving,"linear bearing wear land",machinedSteel,new Vector3(x,.963f,0),new Vector3(.077f,.011f,.174f));
            foreach(float z in new[]{-.103f,.103f}) CapsuleBox(moving,"bearing wiper",channelBlack,new Vector3(x,.922f,z),new Vector3(.087f,.043f,.012f));
        }
        // Machine the existing animated rings. Rotation/state logic is still owned by UpdateRings.
        for(int i=0;i<rings.Length;i++)
        {
            if(!rings[i]) continue;
            var old=rings[i].GetComponent<Renderer>(); if(old) CapsuleHideRenderer(old);
            var art=CapsuleArtRoot(rings[i],"inductor "+i);
            CapsuleBand(art,"inductor machined rim",machinedSteel,0,.23f-i*.04f,.008f,.016f,1);
            CapsuleBand(art,"inductor insulator",channelBlack,0,.219f-i*.04f,.004f,.009f,1);
        }
    }

    void CapsuleLockArt(Transform root)
    {
        // Each stationary actuator is separate from its six real moving bolts.
        for(int i=0;i<3;i++)
        {
            float y=1+i*.48f;
            CapsuleBox(root,"lock actuator shell "+i,shellCeramic,new Vector3(0,y,-.627f),new Vector3(.37f,.13f,.097f));
            CapsuleBox(root,"lock actuator face "+i,channelBlack,new Vector3(-.191f,y,-.627f),new Vector3(.012f,.094f,.066f));
            CapsuleBox(root,"lock mechanical index "+i,machinedSteel,new Vector3(-.200f,y-.013f,-.637f),new Vector3(.007f,.040f,.027f));
            CapsuleLegend(root,"0"+(i+1),new Vector3(-.205f,y-.025f,-.613f),.30f,new Vector2(.06f,.04f));
        }
        foreach(var bolt in view.lockBolts)
        {
            if(!bolt) continue;
            var filter=bolt.GetComponent<MeshFilter>(); if(!filter || !filter.sharedMesh) continue;
            var art=CapsuleArtRoot(bolt,"bolt sleeve "+bolt.name);
            var bounds=filter.sharedMesh.bounds;
            CapsuleBox(art,"bolt wiper",channelBlack,bounds.center+Vector3.back*bounds.size.z*.30f,new Vector3(bounds.size.x*1.1f,bounds.size.y*1.12f,.012f));
        }
    }

    void CapsuleBaseArt(Transform root)
    {
        CapsuleBox(root,"recessed service bed",channelBlack,new Vector3(-.566f,.229f,0),new Vector3(.019f,.24f,1.26f));
        CapsuleBox(root,"service door",frameCoat,new Vector3(-.580f,.229f,-.31f),new Vector3(.015f,.199f,.57f));
        CapsuleBox(root,"ventilation cassette",frameCoat,new Vector3(-.580f,.229f,.327f),new Vector3(.015f,.199f,.57f));
        for(int i=0;i<10;i++) CapsuleBox(root,"recessed intake",channelBlack,new Vector3(-.590f,.228f,.079f+i*.050f),new Vector3(.009f,.137f,.027f));
        CapsuleBox(root,"service index",oxideRed,new Vector3(-.591f,.30f,-.31f),new Vector3(.008f,.015f,.48f));
        CapsuleLegend(root,"C–03",new Vector3(-.597f,.235f,-.31f),.43f,new Vector2(.30f,.07f));
        foreach(float z in new[]{-.57f,-.07f,.075f,.574f}) foreach(float y in new[]{.152f,.302f}) CapsulePin(root,new Vector3(-.596f,y,z),-1);
        CapsuleBand(root,"pedestal isolation collar",frameCoat,.935f,.070f,.019f,.045f,1);
        CapsuleBand(root,"pedestal machined seat",machinedSteel,.952f,.073f,.009f,.014f,1);
        CapsuleBand(root,"cradle seat",frameCoat,1.207f,.071f,.011f,.013f,1);
        foreach(float a in new[]{0f,120f,240f})
        {
            float r=a*Mathf.Deg2Rad;
            CapsuleBox(root,"ceramic contact saddle",shellCeramic,new Vector3(Mathf.Cos(r)*.044f,1.223f,Mathf.Sin(r)*.044f),new Vector3(.025f,.018f,.026f),Quaternion.Euler(0,-a,0));
        }
    }

    Material CapsuleFinish(string name,Color color,float metallic,float smoothness)
    {
        var m=new Material(kit.darkMetal) {name="U_CapsuleArt "+name}; capsuleArtAssets.Add(m);
        m.SetColor("_BaseColor",color); m.SetFloat("_Metallic",metallic); m.SetFloat("_Smoothness",smoothness);
        m.SetColor("_EmissionColor",Color.black); return m;
    }
    void CapsuleReplaceMaterial(Renderer r,Material material)
    {
        if(!capsuleArtOriginalMaterials.ContainsKey(r)) capsuleArtOriginalMaterials.Add(r,r.sharedMaterials);
        r.sharedMaterial=material;
    }
    void CapsuleHideRenderer(Renderer r)
    {
        if(!capsuleArtOriginalEnabled.ContainsKey(r)) capsuleArtOriginalEnabled.Add(r,r.enabled);
        r.enabled=false;
    }
    Transform CapsuleArtRoot(Transform parent,string name)
    {
        var t=new GameObject("U_CapsuleArt "+name).transform; t.SetParent(parent,false); capsuleArtRoots.Add(t); return t;
    }
    MeshRenderer CapsuleMesh(Transform parent,string name,Material material,Mesh mesh,Vector3 pos,Quaternion rotation)
    {
        var t=new GameObject(name).transform; t.SetParent(parent,false);t.localPosition=pos;t.localRotation=rotation;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
        var r=t.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.On;return r;
    }
    void CapsuleBox(Transform parent,string name,Material mat,Vector3 pos,Vector3 size,Quaternion? rot=null)
    {
        CapsuleMesh(parent,name,mat,CapsuleBevel(size),pos,rot??Quaternion.identity);
    }
    void CapsulePin(Transform root,Vector3 pos,float side)
    {
        CapsuleBox(root,"captive hex land",machinedSteel,pos,new Vector3(.005f,.020f,.020f));
        CapsuleBox(root,"socket recess",channelBlack,pos+Vector3.right*side*.003f,new Vector3(.002f,.006f,.008f));
    }
    void CapsuleLegend(Transform root,string text,Vector3 pos,float size,Vector2 rect)
    {
        if(!kit.font) return;
        var tx=RedShapes.Text("Etching "+text,root,kit.font,text,size,rect,pos,new Color(.63f,.72f,.74f));
        tx.transform.localRotation=Quaternion.Euler(0,90,0);
    }
    void CapsuleBand(Transform root,string name,Material mat,float y,float radius,float width,float height,float ellipse)
    {
        const int segments=64;
        var vertices=new List<Vector3>();var triangles=new List<int>();
        Vector2[] profile={new Vector2(radius-width,-height*.5f),new Vector2(radius+width,-height*.5f),
            new Vector2(radius+width,height*.5f),new Vector2(radius-width,height*.5f)};
        for(int face=0;face<4;face++)
        {
            int start=vertices.Count;
            for(int i=0;i<=segments;i++)
            {
                float a=i*Mathf.PI*2/segments;
                for(int j=0;j<2;j++){var v=profile[(face+j)%4];vertices.Add(new Vector3(Mathf.Cos(a)*v.x,y+v.y,Mathf.Sin(a)*v.x*ellipse));}
            }
            for(int i=0;i<segments;i++){int a=start+i*2;triangles.AddRange(new[]{a,a+1,a+3,a,a+3,a+2});}
        }
        var mesh=new Mesh {name="U annular "+name};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();capsuleArtAssets.Add(mesh);
        CapsuleMesh(root,name,mat,mesh,Vector3.zero,Quaternion.identity);
    }
    Mesh CapsuleBevel(Vector3 size)
    {
        var h=size*.5f;float bevel=Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.18f;
        var vertices=new List<Vector3>();var triangles=new List<int>();
        void Face(params Vector3[] p)
        {
            int start=vertices.Count;Vector3 c=Vector3.zero;foreach(var x in p)c+=x;
            if(Vector3.Dot(Vector3.Cross(p[1]-p[0],p[2]-p[0]),c)<0) Array.Reverse(p);
            vertices.AddRange(p);for(int i=1;i<p.Length-1;i++)triangles.AddRange(new[]{start,start+i,start+i+1});
        }
        Vector3 At(int a,float av,int b,float bv,int c,float cv){var p=Vector3.zero;p[a]=av;p[b]=bv;p[c]=cv;return p;}
        for(int a=0;a<3;a++)for(int s=-1;s<=1;s+=2)
        {int b=(a+1)%3,c=(a+2)%3;Face(At(a,s*h[a],b,-h[b]+bevel,c,-h[c]+bevel),At(a,s*h[a],b,h[b]-bevel,c,-h[c]+bevel),At(a,s*h[a],b,h[b]-bevel,c,h[c]-bevel),At(a,s*h[a],b,-h[b]+bevel,c,h[c]-bevel));}
        for(int a=0;a<3;a++)for(int b=a+1;b<3;b++)for(int sa=-1;sa<=1;sa+=2)for(int sb=-1;sb<=1;sb+=2)
        {int c=3-a-b;Face(At(a,sa*h[a],b,sb*(h[b]-bevel),c,-h[c]+bevel),At(a,sa*h[a],b,sb*(h[b]-bevel),c,h[c]-bevel),At(a,sa*(h[a]-bevel),b,sb*h[b],c,h[c]-bevel),At(a,sa*(h[a]-bevel),b,sb*h[b],c,-h[c]+bevel));}
        for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
            Face(new Vector3(x*h.x,y*(h.y-bevel),z*(h.z-bevel)),new Vector3(x*(h.x-bevel),y*h.y,z*(h.z-bevel)),new Vector3(x*(h.x-bevel),y*(h.y-bevel),z*h.z));
        var m=new Mesh {name="U beveled casing"};m.SetVertices(vertices);m.SetTriangles(triangles,0);m.RecalculateNormals();m.RecalculateBounds();capsuleArtAssets.Add(m);return m;
    }
    void CapsuleBatch(Transform root)
    {
        // Combine only direct, static art within each moving/state-bound root, never child mechanism roots.
        var renderers=root.Cast<Transform>().Select(t=>t.GetComponent<MeshRenderer>()).Where(r=>r && !r.GetComponent<TMPro.TMP_Text>()).ToArray();
        foreach(var group in renderers.GroupBy(r=>r.sharedMaterial))
        {
            var combines=group.Select(r=>new CombineInstance {mesh=r.GetComponent<MeshFilter>().sharedMesh,transform=root.worldToLocalMatrix*r.transform.localToWorldMatrix}).ToArray();
            var mesh=new Mesh {name="U batched "+group.Key.name};mesh.CombineMeshes(combines,true,true);capsuleArtAssets.Add(mesh);
            CapsuleMesh(root,"Batched "+group.Key.name,group.Key,mesh,Vector3.zero,Quaternion.identity);
        }
        foreach(var r in renderers){r.enabled=false;Destroy(r.gameObject);}
    }
    void DisposeCapsuleConstruction()
    {
        foreach(var pair in capsuleArtOriginalMaterials) if(pair.Key) pair.Key.sharedMaterials=pair.Value;
        foreach(var pair in capsuleArtOriginalEnabled) if(pair.Key) pair.Key.enabled=pair.Value;
        foreach(var root in capsuleArtRoots) if(root) Destroy(root.gameObject);
        foreach(var asset in capsuleArtAssets) if(asset) Destroy(asset);
        capsuleArtRoots.Clear();capsuleArtAssets.Clear();capsuleArtOriginalMaterials.Clear();capsuleArtOriginalEnabled.Clear();
    }
}
