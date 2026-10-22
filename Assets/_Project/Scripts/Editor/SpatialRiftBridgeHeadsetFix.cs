#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Object=UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    // Explicit isolated prerequisite fixture, NOT an earned cycle run. Stop Play afterwards.
    public static string HeadsetFixReturnFixture(string label)
    {
        var p=Object.FindFirstObjectByType<PortalProgressController>();
        if(!Application.isPlaying || !p || p.Count!=0 || Cycle3RedQADriver.Running || SecondCycleQADriver.Running)return "REFUSED: fresh Play at 0/3 required";
        var go=new GameObject("EditorOnly_HeadsetReturnPrerequisiteFixture"){hideFlags=HideFlags.DontSave};
        go.AddComponent<HeadsetReturnPrerequisiteFixture>().Begin(p,label);
        return "ISOLATED entry fixture: supplies three arrival events (NOT earned gameplay), then natural activation. Stop Play restores untouched scene.";
    }
    public static string HeadsetFixVisualState(string label)
    {
        var portal=Object.FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var sb=new StringBuilder();
        if(!portal)return "No portal";
        foreach(var r in portal.GetComponentsInChildren<SpriteRenderer>(true))
        {
            var block=new MaterialPropertyBlock();r.GetPropertyBlock(block);
            var m=r.sharedMaterial;
            sb.AppendLine($"{r.name}: enabled={r.enabled} active={r.gameObject.activeInHierarchy} sprite={r.sprite} rendererColor={r.color} blockEmpty={block.isEmpty}");
            foreach(var p in new[]{"_Color","_RendererColor","unity_SpriteColor","unity_SpriteProps","_Flip"})
                sb.AppendLine($" {p}: blockHas={block.HasProperty(p)} block={block.GetVector(p)} material={(m&&m.HasProperty(p)?m.GetVector(p).ToString():"absent")}");
            foreach(var p in new[]{"_Reveal","_FinalePull"})sb.AppendLine($" {p}: blockHas={block.HasProperty(p)} block={block.GetFloat(p)} material={(m&&m.HasProperty(p)?m.GetFloat(p).ToString():"absent")}");
            sb.AppendLine(" textureBlock="+block.GetTexture("_MainTex"));
        }
        var source=C3FinaleReviewCapture.SerializedObjectReference(portal,"activePortal");
        foreach(var s in source.GetComponentsInChildren<ParticleSystem>(true))
        {
            var r=s.GetComponent<ParticleSystemRenderer>();
            sb.AppendLine($"Particle {s.name} active={s.gameObject.activeInHierarchy} enabled={r.enabled} count={s.particleCount} time={s.time} delay={s.main.startDelay.constant} speed={s.main.simulationSpeed} cull={s.main.cullingMode}");
        }
        string file="AuditBackups/20261022-HeadsetFixPass/visual_"+label+".txt";
        File.WriteAllText(file,sb.ToString());return file+"\n"+sb;
    }
}

sealed class HeadsetReturnPrerequisiteFixture : MonoBehaviour
{
    PortalProgressController portal;string label;
    public void Begin(PortalProgressController p,string value){portal=p;label=value;StartCoroutine(Run());}
    IEnumerator Run()
    {
        foreach(var id in new[]{PortalProgressController.ShardId.Blue,PortalProgressController.ShardId.Purple,PortalProgressController.ShardId.Red})
        {portal.ArmShardArrival(id);if(!portal.TryRegisterShard(id))throw new InvalidOperationException("Fixture arrival rejected: "+id);}
        float end=Time.realtimeSinceStartup+20f;
        while(!portal.AllReactionsSettled && Time.realtimeSinceStartup<end)yield return null;
        var reality=Object.FindFirstObjectByType<RealityShiftController>();var rig=reality.origin;var eye=rig.Camera.transform;
        var target=portal.transform.TransformPoint(new Vector3(0,1.69f,1.2f));
        QuestTrackingBootstrap.ApplyYaw(rig,-portal.transform.forward);
        rig.MoveCameraToWorldLocation(new Vector3(target.x,eye.position.y,target.z));
        Physics.SyncTransforms();yield return new WaitForSeconds(.5f);
        bool started=portal.TryActivatePortal();
        File.WriteAllText("AuditBackups/20261022-HeadsetFixPass/entry_fixture_"+label+".txt",
            "ISOLATED PREREQUISITE FIXTURE. Three arrival events supplied, not earned gameplay. Actual portal activation/presentation and real return controller remain production code.\nstarted="+started+" count="+portal.Count+" settled="+portal.AllReactionsSettled+" denial="+portal.Finale.LastDenial+"\nStop Play to discard. Main scene is not saved.");
    }
}
#endif
