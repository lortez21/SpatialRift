#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string C3CompactLiveQA(string args)
    {
        if(!Application.isPlaying || Cycle3RedQADriver.Running)return "REFUSED";
        var qa=Cycle3RedQADriver.Launch(args,true);qa.recordRelease=false;
        return "full gameplay QA started, stills enabled";
    }
    // Captures existing runtime state. Does not seed progress, move geometry or substitute screen text.
    public static string C3CompactLiveShot(string args)
    {
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!Application.isPlaying || !w || !w.Root)return "REFUSED";
        var p=args.Split('|');var label=p[0];var view=p.Length>1?p[1]:"front";
        if(label.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0)return "Invalid label";
        var from=new Vector3(0,1.8f,-2.7f);var to=new Vector3(0,1.2f,.12f);float fov=52;
        if(view=="panel"){from=new Vector3(0,2,-.75f);to=w.Root.InverseTransformPoint(w.QAStatusPanel.position);fov=42;}
        if(view=="core"){from=new Vector3(.8f,1.8f,-1.65f);to=new Vector3(0,1.06f,-.28f);fov=57;}
        var go=new GameObject("EditorOnly_CompactLiveCapture"){hideFlags=HideFlags.HideAndDontSave};
        var c=go.AddComponent<Camera>();c.enabled=false;c.nearClipPlane=.02f;c.farClipPlane=30;c.fieldOfView=fov;
        c.transform.position=w.Root.TransformPoint(from);c.transform.rotation=Quaternion.LookRotation(w.Root.TransformPoint(to)-c.transform.position,w.Root.up);
        c.clearFlags=CameraClearFlags.SolidColor;c.backgroundColor=new Color(.035f,.055f,.068f);
        if(w.Root.gameObject.layer==30)c.cullingMask=1<<30;
        var rt=RenderTexture.GetTemporary(1500,1100,24,RenderTextureFormat.ARGB32);var old=RenderTexture.active;Texture2D tex=null;
        var guides=new[]{CF<Transform>(w,"guideCursor"),CF<Transform>(w,"guideSecondCursor")};
        var visible=guides.Select(t=>t && t.gameObject.activeSelf).ToArray();
        try
        {
            foreach(var guide in guides)if(guide)guide.gameObject.SetActive(false);
            c.targetTexture=rt;c.aspect=1500f/1100;c.Render();RenderTexture.active=rt;
            tex=new Texture2D(1500,1100,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1500,1100),0,0);tex.Apply();
            var dir="AuditBackups/20261022-CompactRuntimeIntegration";Directory.CreateDirectory(dir);
            var file=System.IO.Path.GetFullPath(System.IO.Path.Combine(dir,label+".png"));File.WriteAllBytes(file,tex.EncodeToPNG());return file;
        }
        finally{for(int i=0;i<guides.Length;i++)if(guides[i])guides[i].gameObject.SetActive(visible[i]);c.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);if(tex)Object.Destroy(tex);Object.Destroy(go);}
    }
    public static string C3CompactLiveInspect(string args)
    {
        var w=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!Application.isPlaying || !w || !w.Root)return "REFUSED";
        var report=new StringBuilder("Runtime compact workshop geometry (not headset reach certification)\n");
        var method=typeof(RedWorkshop).GetMethod("TrayGeometryBounds",BindingFlags.Instance|BindingFlags.NonPublic);
        object[] input={w.Root,Matrix4x4.identity,null,default(Bounds)};
        if((bool)method.Invoke(w,input))report.AppendLine("Visible geometry + enabled colliders, root-local: "+input[3]);
        foreach(var pair in new[]{("Container lid",w.QALid),("Diagnostic lid",w.QADeviceLid)})
        {
            float saved=pair.Item2.value,lo=float.PositiveInfinity,hi=float.NegativeInfinity;
            for(int i=0;i<=110;i++)
            {
                pair.Item2.SetValue(Mathf.Lerp(pair.Item2.min,pair.Item2.max,i/110f));
                foreach(var filter in pair.Item2.pivot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(!filter.sharedMesh || filter.GetComponent<TMPro.TMP_Text>())continue;
                    var b=filter.sharedMesh.bounds;var matrix=w.Root.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    for(int corner=0;corner<8;corner++)
                    {
                        var point=matrix.MultiplyPoint3x4(new Vector3((corner&1)==0?b.min.x:b.max.x,(corner&2)==0?b.min.y:b.max.y,(corner&4)==0?b.min.z:b.max.z));
                        lo=Mathf.Min(lo,point.x);hi=Mathf.Max(hi,point.x);
                    }
                }
            }
            pair.Item2.SetValue(saved);report.AppendLine($"{pair.Item1}: 111 poses, X=[{lo:F3},{hi:F3}]");
        }
        report.AppendLine("Carrier local scale="+w.QACarrier.localScale);
        report.AppendLine("Targeting:\n"+w.QATargetingAudit());
        var path="AuditBackups/20261022-CompactRuntimeIntegration/runtime_geometry.txt";
        File.WriteAllText(path,report.ToString());return report.ToString();
    }
    public static string C3CompactRestoreQA(string args)
    {
        var source=Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if(!Application.isPlaying || !source || Cycle3RedQADriver.Running)return "REFUSED";
        var previous=RedCycleSession.Workshop;var lab=RedCycleSession.Lab;var sourceEnabled=source.enabled;
        int passes=0,failures=0;var report=new StringBuilder("Isolated progress restoration fixtures; NOT earned gameplay / not a headset test.\n");
        void Check(bool ok,string name){if(ok)passes++;else failures++;report.AppendLine((ok?"PASS ":"FAIL ")+name);}
        source.enabled=false;
        try
        {
            for(int stage=0;stage<4;stage++)
            {
                var p=new RedWorkshopProgress {frameDocked=true,frameLocked=true,levelled=true,legs=new[]{true,true,true},
                    gyroRepaired=true,gyroInstalled=true,gyroTwisted=true,powerRepaired=true,coolingRepaired=true,pressureRepaired=true,
                    powerInstalled=true,coolingInstalled=true,pressureInstalled=true,lidClosed=true,preLatch=new[]{true,true,true},
                    ringRepaired=true,ringMounted=true,ringPins=new[]{true,true,true},shellDocked=stage>0,shellOpen=stage>0,
                    clamps=new[]{stage>0,stage>0},coreCheckpoint=stage==0?-1:stage==1?0:2,coreInstalled=stage>=2,transferModuleDeployed=stage==2};
                Check(RedCycleSession.TryRestore(p),"record valid and cloned: "+stage);
                var go=new GameObject("EditorOnly_ModuleRestore_"+stage){hideFlags=HideFlags.DontSave};
                try
                {
                    var w=go.AddComponent<RedWorkshop>();w.kit=source.kit;
                    var pose=new Pose(new Vector3(300+stage*5,0,300),Quaternion.identity);
                    var homes=(Vector3[])typeof(RedWorkshopPlacement).GetMethod("Homes",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{pose});
                    w.Spawn(new RedWorkshopPlacement.Layout{station=pose,side=1,homes=homes,floor=0});
                    bool open=stage==1||stage==2;
                    Check(w.TransferModuleReady==open && w.QARepairPad.gameObject.activeInHierarchy!=open,"restored module/repair pad visibility: "+stage);
                    Check(!w.TransferModuleBusy && w.QACarrierParked,"stable restored carrier and no pending motion: "+stage);
                    if(stage==1)Check(w.P.transferModuleDeployed && w.QACore.parent==w.QAStands[0],"legacy checkpoint migrates to accessible stand I");
                    if(stage>=2)Check(w.QACore.parent==w.QASocket("Gyro bay"),"installed core remains in container when module state is restored: "+stage);
                }
                finally{Object.DestroyImmediate(go);}
            }
        }
        finally{RedCycleSession.EditorReplace(previous,lab);source.enabled=sourceEnabled;}
        report.AppendLine($"TOTAL {passes} PASS / {failures} FAIL");
        File.WriteAllText("AuditBackups/20261022-CompactRuntimeIntegration/restore_qa.txt",report.ToString());return report.ToString();
    }
}
#endif
