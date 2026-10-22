#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class SpatialRiftBridgeCommands
{
    public static string C3VisualEApply(string args)
    {
        if(Application.isPlaying)return "REFUSED: stop Play Mode";
        string log=DInvoke("Cycle3MonitorVisualRevision","Apply")+"\n"+DInvoke("Cycle3RevisionEPortal","Apply");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());return log;
    }
    public static string C3VisualELightningShot(string args)
    {
        if(Application.isPlaying)return "REFUSED: use Edit Mode; runtime final-state frames come from C3QA";
        var portal=Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        if(!portal || !portal.PurpleReaction || !portal.RedReaction)return "REFUSED: missing portal reactions";
        var saved=new List<(GameObject go,bool active,Renderer renderer,MaterialPropertyBlock block)>();
        try
        {
            foreach(var config in new[]{new SerializedObject(portal),new SerializedObject(portal.PurpleReaction),new SerializedObject(portal.RedReaction)})
            {
                bool blue=config.targetObject==portal;
                var r=(Renderer)config.FindProperty(blue?"blueCrackRenderer":"crackRenderer").objectReferenceValue;
                var anchor=(Transform)config.FindProperty(blue?"blueVfxAnchor":"vfxAnchor").objectReferenceValue;
                if(!r || !anchor)continue;
                var prior=new MaterialPropertyBlock();r.GetPropertyBlock(prior);
                saved.Add((r.gameObject,r.gameObject.activeSelf,r,prior));
                var b=new MaterialPropertyBlock();b.SetFloat("_Reveal",config.FindProperty("fullReveal").floatValue);b.SetFloat("_EdgeIntensity",0);
                b.SetFloat("_UseSpatialReveal",1);b.SetVector("_OriginWorld",anchor.position);
                var m=r.sharedMaterial;
                string tint=m.HasProperty("_Tint")?"_Tint":"_Color";
                if(m.HasProperty(tint)){var c=m.GetColor(tint);c.a=config.FindProperty("settledAlpha").floatValue;b.SetColor(tint,c);}
                r.SetPropertyBlock(b);r.gameObject.SetActive(true);
            }
            return C3Shot("revE_lightning_preview|-5.65,1.6,1.45|-5.65,1.6,-1.5|55|0|clean");
        }
        finally {foreach(var s in saved){s.renderer.SetPropertyBlock(s.block);s.go.SetActive(s.active);}}
    }
    public static string C3VisualEUiPreview(string args)
    {
        if(!Application.isPlaying)return "REFUSED: preview requires Play, stop afterwards before real QA";
        var director=Object.FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        var monitor=Object.FindFirstObjectByType<CapsuleMonitor>(FindObjectsInactive.Include);
        director.enabled=false;monitor.enabled=false;
        var screen=(CapsuleMonitor.Screen)System.Enum.Parse(typeof(CapsuleMonitor.Screen),args);
        monitor.SetScreen(screen,true);
        return C3Shot("revE_UI_PREVIEW_"+screen+"|-1.2,1.62,7.95|"+monitor.displayRoot.position.x.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+monitor.displayRoot.position.y.ToString(System.Globalization.CultureInfo.InvariantCulture)+","+monitor.displayRoot.position.z.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|45|0|clean")+"\nVisual fixture only; director and monitor tick disabled; STOP before acceptance QA.";
    }
}
#endif
