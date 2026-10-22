#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Approval-only tabletop layout. Temporary Play Mode geometry; NEVER save or treat as gameplay QA.</summary>
public static partial class SpatialRiftBridgeCommands
{
    static string CompactV2Dir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"..","AuditBackups","20261022-CompactWorkshopDraftV2"));
    const string V2ModuleName = "Draft V2 - Core transfer module";
    static readonly Vector3 V2Eye = new Vector3(0,1.62f,-.98f);
    static readonly System.Collections.Generic.Dictionary<int,Vector3> V2OriginalScales = new System.Collections.Generic.Dictionary<int,Vector3>();

    public static string C3CompactV2Draft(string args)
    {
        if(!Application.isPlaying)return "REFUSED: temporary Play Mode fixture only";
        var init=C3CompactDraft("");if(init.StartsWith("REFUSED"))return init;
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        V2OriginalScales.Clear();
        foreach(var it in w.AllItems)if(it)V2OriginalScales[it.GetInstanceID()]=it.transform.lossyScale;
        V2OriginalScales[w.QACarrier.GetInstanceID()]=w.QACarrier.lossyScale;
        var alloy=CF<Material>(w,"artAlloy");var graphite=CF<Material>(w,"artGraphite");
        var rubber=CF<Material>(w,"artRubber");var red=CF<Material>(w,"artCrimson");

        // Bring fixed machines forward by 10 cm without scaling any part or touching their hinges.
        CF<Transform>(w,"dock").localPosition=new Vector3(-.04f,.86f,-.08f);
        CF<Transform>(w,"leverRoot").localPosition=new Vector3(-.30f,.86f,-.22f);
        CF<Transform>(w,"device").localPosition=new Vector3(.36f,.86f,-.08f);
        var mats=w.Station.Find("Draft relocated work mats");
        foreach(Transform t in mats)if(t.name!="Bench rim")t.localPosition+=Vector3.back*.10f;

        var module=RedShapes.Node(V2ModuleName,w.Station,new Vector3(0,.86f,-.47f));
        RedShapes.Box("Tabletop module deck",module,graphite,new Vector3(0,-.022f,0),new Vector3(1.02f,.044f,.44f));
        RedShapes.Box("Module nonslip surface",module,rubber,new Vector3(0,.003f,0),new Vector3(.99f,.006f,.41f));
        foreach(float x in new[]{-.499f,.499f})
            RedShapes.Box("Brushed edge",module,alloy,new Vector3(x,-.003f,0),new Vector3(.012f,.018f,.43f));
        foreach(float x in new[]{-.38f,.38f})
            RedShapes.Box("Cantilever arm / no floor post",module,alloy,new Vector3(x,-.065f,.16f),new Vector3(.035f,.045f,.36f));

        // Preserve the original functional heads and full-sized two-hand tool. Hide only the old floor posts.
        Transform[] heads={CF<Transform>(w,"holderCradle"),w.QAStands[0],w.QAStands[1]};
        Vector3[] positions={new Vector3(-.26f,.17f,.015f),new Vector3(0,.16f,.10f),new Vector3(.26f,.16f,.015f)};
        for(int i=0;i<heads.Length;i++) {
            heads[i].SetParent(module,false);heads[i].localPosition=positions[i];heads[i].localRotation=Quaternion.identity;
            var baseT=RedShapes.Node("Low holder "+i,module,new Vector3(positions[i].x,0,positions[i].z));
            RedShapes.Cyl("Foot on worktop",baseT,graphite,new Vector3(0,.018f,0),i==0?.17f:.13f,.03f);
            RedShapes.Cyl("Short machined column",baseT,alloy,new Vector3(0,.065f,0),i==0?.057f:.04f,.09f);
            RedShapes.Cyl("Lock collar",baseT,red,new Vector3(0,.055f,0),i==0?.061f:.044f,.013f);
            var label=RedShapes.Node("Holder label",baseT,new Vector3(0,.032f,-.082f));
            RedShapes.Box("Label plate",label,graphite,Vector3.zero,new Vector3(.15f,.055f,.006f));
            RedShapes.Text("Label",label,w.kit.font,i==0?"ОБОЛОЧКА":i==1?"I":"II",i==0?.14f:.25f,
                new Vector2(.145f,.05f),new Vector3(0,0,-.005f),Color.white);
        }
        w.QACarrier.SetParent(module,false);w.QACarrier.localPosition=new Vector3(0,.18f,-.17f);
        w.QACarrier.localRotation=Quaternion.identity;
        foreach(float x in new[]{-.17f,.17f}) {
            RedShapes.Box("Carrier parking clip",module,graphite,new Vector3(x,.074f,-.17f),new Vector3(.025f,.145f,.04f));
            RedShapes.Box("Parking clip lining",module,rubber,new Vector3(x,.149f,-.17f),new Vector3(.032f,.012f,.045f));
        }
        RedShapes.Text("Module name",module,w.kit.font,"ПЕРЕНОС ЯДРА  /  ОБОЛОЧКА  >  I  >  II  >  ПОРТ",.17f,
            new Vector2(.94f,.05f),new Vector3(0,-.028f,-.224f),Color.white);
        CF<Transform>(w,"wing").gameObject.SetActive(false);
        CF<Transform>(w,"wingLight").localPosition=new Vector3(0,1.9f,-.6f);

        var stance=RedShapes.Node("EditorOnly V2 eye reference / NOT safety zone",w.Root,new Vector3(0,.012f,V2Eye.z));
        RedShapes.Mesh("Player reference ring",stance,RedShapes.Torus(.13f,.003f),alloy,Vector3.zero);
        RedShapes.Text("Player marker",stance,w.kit.font,"ИГРОК",.22f,new Vector2(.28f,.06f),new Vector3(0,.006f,-.20f),Color.white)
            .transform.localRotation=Quaternion.Euler(90,0,0);
        foreach(var t in w.Root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
        return "V2 APPROVAL MOCKUP ONLY. Stage switch is an Editor seed, not an implemented animation.\n"+C3CompactV2Mode("work");
    }

    public static string C3CompactV2Mode(string args)
    {
        if(!Application.isPlaying)return "REFUSED";
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        var module=w&&w.Station?w.Station.Find(V2ModuleName):null;
        if(!module||w.enabled)return "REFUSED: V2 fixture required";
        bool core=args.Trim()=="core";
        // Reset only temporary item transforms, not saved progress. All state seeds are visibly labelled.
        for(int i=0;i<CompactParts.Length;i++) {
            var it=w.Item(CompactParts[i]);it.StopAllCoroutines();it.gameObject.SetActive(true);
            it.Place(w.Root,CompactHomes[i],Quaternion.identity,true);
        }
        C3CompactOpen("");
        module.gameObject.SetActive(core);
        CF<Transform>(w,"repairSurface").gameObject.SetActive(!core);
        if(core) {
            w.QALid.SetValue(0);w.QADeviceLid.SetValue(0);
            foreach(var p in new[]{RedPart.Gyro,RedPart.Power,RedPart.Cooling,RedPart.Pressure,RedPart.Ring}) {
                string socket=p==RedPart.Gyro?"Gyro bay":p==RedPart.Ring?"Ring seat":"Cartridge "+p;
                w.Item(p).Place(w.QASocket(socket),Vector3.zero,Quaternion.identity,true);
            }
            w.Item(RedPart.Shell).Place(CF<Transform>(w,"holderCradle"),Vector3.zero,Quaternion.identity,true);
            var halves=CF<Transform[]>(w,"shellHalves");
            for(int i=0;i<halves.Length;i++)halves[i].localRotation=Quaternion.Euler(0,0,(i==0?1:-1)*42);
            w.QACore.gameObject.SetActive(true);
        } else {
            foreach(var half in CF<Transform[]>(w,"shellHalves"))half.localRotation=Quaternion.identity;
        }
        return (core?"CORE TRANSFER":"REPAIR / OPEN ACCESS")+" — visual state only\n"+C3CompactV2Inspect("");
    }

    public static string C3CompactV2Inspect(string args)
    {
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!Application.isPlaying||!w||!w.Station||!w.Station.Find(V2ModuleName))return "REFUSED";
        bool core=w.Station.Find(V2ModuleName).gameObject.activeSelf;
        var sb=new StringBuilder("EDITOR-ONLY COMPOSITION CHECK. NOT PLAYTHROUGH OR ROOM PLACEMENT VALIDATION.\n");
        Bounds b=default;bool first=true;
        foreach(var r in w.Root.GetComponentsInChildren<MeshRenderer>()) {
            if(!r.enabled||r.GetComponent<TMPro.TMP_Text>()||r.GetComponentInParent<ParticleSystem>()||
                r.GetComponentsInParent<Transform>().Any(t=>t.name.StartsWith("EditorOnly")))continue;
            if(first){b=r.bounds;first=false;}else b.Encapsulate(r.bounds);
        }
        sb.AppendLine($"State={(core?"core":"work")}; mesh width={b.size.x:F3}m depth={b.size.z:F3}m height={b.size.y:F3}m; min={b.min:F3}; max={b.max:F3}");
        sb.AppendLine($"Illustrative eye={V2Eye:F3}; horizontal Z distance to front edge={b.min.z-V2Eye.z:F3}m, rear edge={b.max.z-V2Eye.z:F3}m. Eye is NOT a measured head/body position.");
        int changed=0;
        foreach(var it in w.AllItems)if(it&&V2OriginalScales.TryGetValue(it.GetInstanceID(),out var scale)) {
            if((it.transform.lossyScale-scale).sqrMagnitude>1e-8f){changed++;sb.AppendLine("SCALE CHANGED: "+it.name);}
        }
        if((w.QACarrier.lossyScale-V2OriginalScales[w.QACarrier.GetInstanceID()]).sqrMagnitude>1e-8f)changed++;
        sb.AppendLine("Changed item/carrier scales="+changed);
        sb.AppendLine("Old floor wing active="+CF<Transform>(w,"wing").gameObject.activeInHierarchy);
        sb.AppendLine("Carrier nominal swept width at outer holder X +/-0.26 plus collider half-width 0.27 = 1.06m; excludes hand volumes, tilt and body clearance.");
        foreach(var target in new[]{CF<Transform>(w,"leverRoot"),w.QADeviceLid.pivot,w.QAPort})
            sb.AppendLine($"{target.name} position={target.position:F3}; horizontal distance from illustrative eye={Vector2.Distance(new Vector2(V2Eye.x,V2Eye.z),new Vector2(target.position.x,target.position.z)):F3}m");
        foreach(var pair in new[]{("Container lid",w.QALid),("Diagnostic lid",w.QADeviceLid)}) {
            float old=pair.Item2.value,lo=float.PositiveInfinity,hi=float.NegativeInfinity;
            for(int i=0;i<=110;i++) {
                pair.Item2.SetValue(Mathf.Lerp(0,pair.Item2.max,i/110f));
                foreach(var r in pair.Item2.pivot.GetComponentsInChildren<MeshRenderer>(true)) {
                    if(!r.enabled||r.GetComponent<TMPro.TMP_Text>())continue;
                    lo=Mathf.Min(lo,r.bounds.min.x);hi=Mathf.Max(hi,r.bounds.max.x);
                }
            }
            pair.Item2.SetValue(old);sb.AppendLine($"{pair.Item1} X sweep, 111 samples: [{lo:F3},{hi:F3}]m within +/-0.575={lo>=-.575f&&hi<=.575f}");
        }
        sb.AppendLine("142cm rails represent only the conservative aisle width. Room depth and fixed right-side bench unmeasured; no furniture exclusion override. No safe-fit claim.");
        Directory.CreateDirectory(CompactV2Dir);File.WriteAllText(System.IO.Path.Combine(CompactV2Dir,core?"core_geometry.txt":"work_geometry.txt"),sb.ToString());
        return sb.ToString();
    }

    public static string C3CompactV2Shot(string args)
    {
        if(!Application.isPlaying)return "REFUSED";
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!w||!w.Station||!w.Station.Find(V2ModuleName))return "No V2 fixture";
        var p=args.Split('|');string label=p[0],view=p.Length>1?p[1]:"quarter";
        if(label.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)return "Invalid label";
        bool core=w.Station.Find(V2ModuleName).gameObject.activeSelf;
        Vector3 from=new Vector3(1.65f,2.3f,-2.75f),to=new Vector3(0,1.12f,.02f);float fov=48;
        if(view=="player"){from=V2Eye;to=new Vector3(0,1.05f,-.03f);fov=90;}
        if(view=="close"){from=new Vector3(.90f,1.75f,-1.60f);to=new Vector3(0,1.02f,-.28f);fov=52;}
        if(view=="top"){from=new Vector3(0,4,-.12f);to=new Vector3(0,0,-.12f);}
        var go=new GameObject("EditorOnly_CompactV2Capture"){hideFlags=HideFlags.HideAndDontSave};
        var c=go.AddComponent<Camera>();c.enabled=false;c.nearClipPlane=.02f;c.farClipPlane=30;c.fieldOfView=fov;
        int width=view=="top"?1200:view=="quarter"?1280:1600,height=view=="top"||view=="quarter"?1440:1200;
        c.cullingMask=1<<30;c.aspect=(float)width/height;c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.105f,.13f,.16f);
        c.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,view=="top"?Vector3.forward:Vector3.up));
        if(view=="top"){c.orthographic=true;c.orthographicSize=1.21f;}
        var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var old=RenderTexture.active;var oldEye=w.EditorGuidanceEye;Texture2D tex=null;
        try {
            w.EditorSetGuidanceEye(c.transform);
            CF<Transform>(w,"guideCursor").gameObject.SetActive(false);CF<Transform>(w,"guideSecondCursor").gameObject.SetActive(false);
            CF<TMPro.TextMeshPro>(w,"guideHeading").text=core?"ПЕРЕНОС ЯДРА":"СВОБОДНЫЙ ДОСТУП";
            CF<TMPro.TextMeshPro>(w,"statusHint").text=core?"Оболочка > I > II > порт\nКороткие держатели на столе":"Открытая площадка для ремонта\nБез напольных стоек перед игроком";
            CF<TMPro.TextMeshPro>(w,"guideControl").text="ЧЕРНОВИК V2";
            CF<TMPro.TextMeshPro>(w,"guideControlHelp").text="Компоновка, не игровая проверка";
            c.targetTexture=rt;c.Render();RenderTexture.active=rt;
            tex=new Texture2D(width,height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,width,height),0,0);tex.Apply();
            Directory.CreateDirectory(CompactV2Dir);string path=System.IO.Path.Combine(CompactV2Dir,label+".png");File.WriteAllBytes(path,tex.EncodeToPNG());return path;
        } finally {w.EditorSetGuidanceEye(oldEye);c.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(tex)Object.DestroyImmediate(tex);Object.DestroyImmediate(go);}
    }
}
#endif
