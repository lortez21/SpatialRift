#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static partial class SpatialRiftBridgeCommands
{
    static string DInvoke(string type,string method)
    {
        var t=typeof(SpatialRiftBridgeCommands).Assembly.GetType(type);
        return t==null ? "NOT READY: "+type : (t.GetMethod(method).Invoke(null,null)?.ToString() ?? "OK "+type+"."+method);
    }
    public static string C3VisualInspect(string a)=>DInvoke("Cycle3RevisionDPortal","Inspect");
    public static string C3VisualAlignSocket(string a)
    {
        if(Application.isPlaying)return "REFUSED: in Play Mode";
        string log=DInvoke("Cycle3RevisionDPortal","AlignTopSocket");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());return log;
    }
    public static string C3VisualPortal(string a)
    {
        if(Application.isPlaying)return "REFUSED: in Play Mode";
        string log=DInvoke("Cycle3RevisionDPortal","Apply");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());return log;
    }
    public static string C3VisualApply(string a)
    {
        if(Application.isPlaying)return "REFUSED: in Play Mode";
        string log=DInvoke("Cycle3MonitorVisualRevision","Apply")+"\n"+Cycle3CapsuleVisualRevision.Apply()+"\n"+DInvoke("Cycle3RevisionDPortal","Apply");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());return log;
    }
    public static string C3VisualCapsule(string a)=>Cycle3CapsuleVisualRevision.Apply();
    public static string C3VisualPortalShot(string a)
    {
        var portal=UnityEngine.Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var fissure=portal.transform.Find("PortalCracks/Crack_Red");
        bool was=fissure.gameObject.activeSelf;var r=fissure.GetComponent<Renderer>();var before=new MaterialPropertyBlock();r.GetPropertyBlock(before);
        var b=new MaterialPropertyBlock();b.SetFloat("_Reveal",.45f);b.SetFloat("_EdgeIntensity",.12f);
        try{fissure.gameObject.SetActive(true);r.SetPropertyBlock(b);return C3Shot("revD_portal_preview|-5.65,1.6,1.45|-5.65,1.6,-1.5|55|0|clean");}
        finally{r.SetPropertyBlock(before);fissure.gameObject.SetActive(was);}
    }
    public static string C3VisualPose(string a)
    {
        if(Application.isPlaying)return "REFUSED: edit preview only";
        var p=UnityEngine.Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        if(!p)return "missing capsule";
        p.view.Apply((CapsuleState)Enum.Parse(typeof(CapsuleState),a),true,CapsuleSubsystem.All);
        return "temporary preview pose "+a+"; restore Damaged before saving";
    }
}
#endif
