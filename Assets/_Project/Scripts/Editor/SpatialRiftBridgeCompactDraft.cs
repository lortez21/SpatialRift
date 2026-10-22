#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Approval mockup ONLY. No runtime placement rules or saved scenes are changed.</summary>
public static partial class SpatialRiftBridgeCommands
{
    static string CompactDir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"..","AuditBackups","20261022-CompactWorkshopDraft"));
    static T CF<T>(RedWorkshop w,string n) => (T)typeof(RedWorkshop).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(w);
    static readonly RedPart[] CompactParts = { RedPart.Frame,RedPart.Gyro,RedPart.Power,RedPart.Cooling,RedPart.Pressure,RedPart.Ring,RedPart.Lens,RedPart.Burnt,RedPart.Shell,RedPart.Cassette };
    static readonly Vector3[] CompactHomes = {
        new Vector3(-.33f,1.76f,.45f),new Vector3(-.36f,1.50f,.36f),
        new Vector3(-.40f,1.21f,.23f),new Vector3(-.13f,1.21f,.23f),new Vector3(.13f,1.21f,.23f),
        new Vector3(.20f,1.76f,.45f),new Vector3(.17f,1.50f,.36f),new Vector3(.40f,1.21f,.23f),
        new Vector3(-.07f,1.50f,.36f),new Vector3(.38f,1.50f,.36f) };

    public static string C3CompactDraft(string args)
    {
        if(!Application.isPlaying) return "REFUSED: Play Mode required; fixture is temporary.";
        var result=C3FPreview(""); if(result.StartsWith("REFUSED")) return result;
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        w.enabled=false; w.StopAllCoroutines();
        w.Root.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        foreach(var l in w.Root.GetComponentsInChildren<Light>(true)) l.cullingMask=1<<30;
        var rack=CF<Transform>(w,"storageRack"); rack.Find("Rack structure").gameObject.SetActive(false);
        var bays=CF<Transform[]>(w,"storageBays");
        var homes=CF<Vector3[]>(w,"homeLocal");
        var structure=RedShapes.Node("Compact rack mockup / three shallow tiers",rack,Vector3.zero);
        var metal=CF<Material>(w,"artAlloy"); var dark=CF<Material>(w,"artGraphite");
        var rubber=CF<Material>(w,"artRubber"); var red=CF<Material>(w,"artCrimson");
        foreach(var x in new[]{-.535f,.535f}) {
            RedShapes.Box("Narrow upright",structure,metal,new Vector3(x,.93f,.695f),new Vector3(.025f,1.84f,.03f));
            RedShapes.Box("Rack foot",structure,dark,new Vector3(x,.02f,.47f),new Vector3(.055f,.04f,.49f));
        }
        foreach(var tier in new[]{new Vector3(1.07f,.26f,.24f),new Vector3(1.39f,.36f,.28f),new Vector3(1.65f,.45f,.43f)}) {
            RedShapes.Box("Open shelf",structure,dark,new Vector3(0,tier.x-.012f,tier.y),new Vector3(1.06f,.024f,tier.z));
            RedShapes.Box("Shelf rim",structure,metal,new Vector3(0,tier.x-.018f,tier.y-tier.z*.5f),new Vector3(1.06f,.032f,.012f));
        }
        for(int i=0;i<CompactParts.Length;i++) {
            var item=w.Item(CompactParts[i]); var h=CompactHomes[i];
            homes[(int)CompactParts[i]]=h; item.Place(w.Root,h,Quaternion.identity,true);
            bays[i].localPosition=h;
            // Keep the existing open cradles and original-size instruments; just rebuild their small label mounts.
            var label=bays[i].Find("Bay identification");
            bool top=i==0||i==5, mid=i==1||i==6||i==8||i==9;
            float shelf=top?1.65f:mid?1.39f:1.07f;
            float front=top?.222f:mid?.205f:.125f;
            float labelY=top?shelf-.025f:mid?1.405f:1.335f;
            label.localPosition=new Vector3(0,labelY-h.y,front-h.z);
            var hanging=label.Find("Hanging label mount"); if(hanging)hanging.gameObject.SetActive(false);
        }
        // Keep the original left-folding hinge and bring the container inward, including its whole lid sweep.
        CF<Transform>(w,"dock").localPosition=new Vector3(-.04f,.86f,.02f);
        CF<Transform>(w,"leverRoot").localPosition=new Vector3(-.30f,.86f,-.12f);
        var device=CF<Transform>(w,"device");device.localPosition=new Vector3(.36f,.86f,.02f);
        device.localRotation=Quaternion.Euler(0,-12,0);
        var oldSurface=w.Station.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Workshop finish / Working surface");
        oldSurface.gameObject.SetActive(false);
        var surface=RedShapes.Node("Draft relocated work mats",w.Station,Vector3.zero);
        RedShapes.Box("Assembly mat",surface,rubber,new Vector3(-.04f,.868f,.015f),new Vector3(.39f,.009f,.44f));
        RedShapes.Box("Diagnostic mat",surface,rubber,new Vector3(.36f,.868f,.015f),new Vector3(.35f,.009f,.40f));
        RedShapes.Mesh("Registration rim",surface,RedShapes.Torus(.173f,.0025f),metal,new Vector3(-.04f,.875f,.02f));
        foreach(float x in new[]{-.548f,.548f})RedShapes.Box("Bench rim",surface,metal,new Vector3(x,.858f,0),new Vector3(.015f,.01f,.53f));
        // Preserve the existing shell cradle, both numbered stands and full-size two-hand carrier.
        var wing=CF<Transform>(w,"wing");
        wing.Find("Shell cradle").localPosition=new Vector3(-.28f,0,-.87f);
        w.QAStands[0].parent.localPosition=new Vector3(0,0,-1.07f);
        w.QAStands[1].parent.localPosition=new Vector3(.28f,0,-.87f);
        w.QACarrier.localPosition=new Vector3(0,1.08f,-.76f);
        typeof(RedWorkshop).GetField("carrierHome",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(w,w.QACarrier.localPosition);
        CF<Transform>(w,"wingLight").localPosition=new Vector3(0,2,-.8f);
        // Replace dynamic objective with a conspicuously labelled visual-review screen.
        foreach(var t in w.QAStatusPanel.GetComponentsInChildren<TMPro.TextMeshPro>(true)) {
            if(t.name=="Title")t.text="R-03 / КОМПАКТНЫЙ СТЕНД";
            else if(t.name=="Objective")t.text="ЧЕРНОВИК КОМПОНОВКИ\nРазмер деталей сохранён";
            else if(t.name=="Counts")t.text="Не проверка игрового прохождения";
        }
        foreach(var t in w.Root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        // Reference rails indicate only the measured minimum aisle WIDTH. They do not reconstruct the room.
        var rails=RedShapes.Node("EditorOnly minimum aisle width / NOT room scan",w.Root,Vector3.zero);
        foreach(float x in new[]{-.71f,.71f}) {
            RedShapes.Box("142cm aisle reference",rails,red,new Vector3(x,.007f,-.20f),new Vector3(.012f,.008f,2.55f));
        }
        foreach(var t in rails.GetComponentsInChildren<Transform>())t.gameObject.layer=30;
        var title=RedShapes.Text("Aisle width",rails,w.kit.font,"142 СМ — МИНИМАЛЬНАЯ ШИРИНА ПРОХОДА",.23f,new Vector2(1.35f,.06f),new Vector3(0,.012f,.97f),Color.white);
        title.transform.localRotation=Quaternion.Euler(90,0,0);title.gameObject.layer=30;
        return "DRAFT ONLY. No scene saved, no runtime rules changed.\n"+C3CompactInspect("");
    }

    public static string C3CompactOpen(string args)
    {
        if(!Application.isPlaying)return "REFUSED";
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!w||!w.Root||w.enabled)return "REFUSED: compact visual fixture required";
        CF<Transform>(w,"container").gameObject.SetActive(true);
        CF<Transform>(w,"containerCage").gameObject.SetActive(true);
        w.Item(RedPart.Frame).gameObject.SetActive(false);
        w.QALid.StopAllCoroutines();w.QADeviceLid.StopAllCoroutines();
        w.QALid.SetValue(110); w.QADeviceLid.SetValue(100);
        foreach(var leg in w.QALegs)leg.SetValue(-95);
        w.QAStatusPanel.GetComponentsInChildren<TMPro.TextMeshPro>().First(t=>t.name=="Objective").text="ОТКРЫТЫЕ КРЫШКИ\nВизуальная проверка доступа";
        return "Open-state VISUAL MOCKUP, NOT earned progression.\n"+C3CompactInspect("");
    }

    public static string C3CompactInspect(string args)
    {
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!w||!w.Root)return "No fixture";
        var b=new Bounds();bool first=true;var report=new StringBuilder();
        foreach(var r in w.Root.GetComponentsInChildren<MeshRenderer>()) {
            if(!r.enabled||r.GetComponent<TMPro.TMP_Text>()||r.transform.GetComponentInParent<ParticleSystem>())continue;
            if(r.transform.GetComponentsInParent<Transform>().Any(t=>t.name.StartsWith("EditorOnly")))continue;
            if(first){b=r.bounds;first=false;}else b.Encapsulate(r.bounds);
        }
        report.AppendLine($"Visible mesh AABB width={b.size.x:F3}m depth={b.size.z:F3}m height={b.size.y:F3}m min={b.min:F3} max={b.max:F3}");
        report.AppendLine("Not a safety certification: no room depth, moving hands, user reach, MRUK fit or gameplay tested.");
        foreach(var p in CompactParts){var item=w.Item(p);report.AppendLine($"{p}: position={item.transform.localPosition:F3} scale={item.transform.localScale:F3}");}
        Directory.CreateDirectory(CompactDir);File.WriteAllText(System.IO.Path.Combine(CompactDir,"draft_geometry.txt"),report.ToString());
        return report.ToString();
    }

    public static string C3CompactSweep(string args)
    {
        if(!Application.isPlaying)return "REFUSED";
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!w||!w.Root||w.enabled)return "REFUSED: temporary compact fixture required";
        var output=new StringBuilder("DRAFT DIMENSION CHECKS ONLY. No user hand volume or room collision certification.\n");
        foreach(var pair in new[]{("Container lid",w.QALid), ("Diagnostic lid",w.QADeviceLid)}) {
            float old=pair.Item2.value,lo=float.PositiveInfinity,hi=float.NegativeInfinity;
            for(int i=0;i<=110;i++) {
                pair.Item2.SetValue(Mathf.Lerp(0,pair.Item2.max,i/110f));
                foreach(var r in pair.Item2.pivot.GetComponentsInChildren<MeshRenderer>(true)) {
                    if(!r.enabled||r.GetComponent<TMPro.TMP_Text>())continue;
                    lo=Mathf.Min(lo,r.bounds.min.x);hi=Mathf.Max(hi,r.bounds.max.x);
                }
            }
            pair.Item2.SetValue(old);
            output.AppendLine($"{pair.Item1}, 111 angular samples: world X [{lo:F3}, {hi:F3}] m; within target +/-0.575m={lo>=-.575f&&hi<=.575f}");
        }
        output.AppendLine("Carrier collider half-width=0.270m; outer checkpoint X=+/-0.280m; nominal X extrema=+/-0.550m. This excludes hands and arbitrary player rotation.");
        output.AppendLine("Part storage origins: 1.21m / 1.50m / 1.76m above floor. Upper-tier reach needs review, not assumed comfortable.");
        var itemBounds=new System.Collections.Generic.Dictionary<RedPart,Bounds>();
        foreach(var part in CompactParts){
            var item=w.Item(part);Bounds b=default;bool first=true;
            foreach(var r in item.GetComponentsInChildren<MeshRenderer>()) {
                if(!r.enabled||r.GetComponent<TMPro.TMP_Text>())continue;
                if(first){b=r.bounds;first=false;}else b.Encapsulate(r.bounds);
            }
            if(!first)itemBounds[part]=b;
        }
        int overlaps=0;var parts=itemBounds.Keys.ToArray();
        for(int a=0;a<parts.Length;a++)for(int b=a+1;b<parts.Length;b++)if(itemBounds[parts[a]].Intersects(itemBounds[parts[b]])){
            overlaps++;output.AppendLine($"REVIEW loose-part AABB overlap: {parts[a]} / {parts[b]}");
        }
        output.AppendLine("Loose-part AABB overlap count="+overlaps+" (not colliders / grasp clearance)");
        File.WriteAllText(System.IO.Path.Combine(CompactDir,"draft_sweep_checks.txt"),output.ToString());return output.ToString();
    }

    public static string C3CompactShot(string args)
    {
        if(!Application.isPlaying)return "REFUSED";
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!w||!w.Root)return "No fixture";
        var p=args.Split('|');string label=p[0],view=p.Length>1?p[1]:"front";
        if(label.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)return "Invalid label";
        Vector3 from=new Vector3(1.7f,2.4f,-3.0f),to=new Vector3(0,1.05f,-.12f);float fov=48;
        if(view=="player"){from=new Vector3(0,1.62f,-1.60f);to=new Vector3(0,1.28f,.12f);fov=80;}
        if(view=="front"){from=new Vector3(0,1.85f,-3.1f);to=new Vector3(0,1.13f,-.13f);fov=48;}
        if(view=="top"){from=new Vector3(0,4,-.22f);to=new Vector3(0,0,-.22f);}
        var go=new GameObject("EditorOnly_CompactCapture"){hideFlags=HideFlags.HideAndDontSave};
        var c=go.AddComponent<Camera>();c.enabled=false;c.nearClipPlane=.02f;c.farClipPlane=30;c.fieldOfView=fov;
        int width=view=="top"?1100:view=="quarter"?1280:1500,height=view=="top"||view=="quarter"?1440:1200;
        c.cullingMask=1<<30;c.aspect=(float)width/height;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.105f,.13f,.16f);
        c.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,view=="top"?Vector3.forward:Vector3.up));
        if(view=="top"){c.orthographic=true;c.orthographicSize=1.58f;}
        var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var old=RenderTexture.active;var oldEye=w.EditorGuidanceEye;Texture2D tex=null;
        try {
            w.EditorSetGuidanceEye(c.transform);
            CF<Transform>(w,"guideCursor").gameObject.SetActive(false);
            CF<Transform>(w,"guideSecondCursor").gameObject.SetActive(false);
            CF<TMPro.TextMeshPro>(w,"guideHeading").text="ЧЕРНОВИК КОМПОНОВКИ";
            CF<TMPro.TextMeshPro>(w,"statusHint").text="Размер деталей сохранён.\nИгровые проверки — после согласования.";
            CF<TMPro.TextMeshPro>(w,"guideControl").text="113 СМ";
            CF<TMPro.TextMeshPro>(w,"guideControlHelp").text="Только ширина конструкции";
            c.targetTexture=rt;c.Render();RenderTexture.active=rt;
            tex=new Texture2D(width,height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();
            Directory.CreateDirectory(CompactDir);string path=System.IO.Path.Combine(CompactDir,label+".png");File.WriteAllBytes(path,tex.EncodeToPNG());return path;
        } finally {w.EditorSetGuidanceEye(oldEye);c.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(tex)Object.DestroyImmediate(tex);Object.DestroyImmediate(go);}
    }
}
#endif
