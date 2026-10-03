#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;
using Unity.XR.CoreUtils;
using UnityEngine.XR;

public static class BetaRiftAudit
{
    public static void Apply()
    {
        var scene=SceneManager.GetActiveScene();
        if(Application.isPlaying||scene.name!="Maingame_MR")throw new System.InvalidOperationException("Apply only to stopped Maingame_MR");
        var origin=Object.FindFirstObjectByType<XROrigin>();
        var boot=origin.GetComponent<QuestTrackingBootstrap>();
        if(!boot||!boot.entrance)throw new System.InvalidOperationException("Existing measured startup references required");
        var marker=GameObject.Find("QuestStartupForward");
        if(!marker){marker=new GameObject("QuestStartupForward");Undo.RegisterCreatedObjectUndo(marker,"Author startup forward");}
        Undo.RecordObject(marker.transform,"Author startup forward");
        marker.transform.SetPositionAndRotation(boot.spawnFloor,Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(boot.entrance.position-boot.spawnFloor),Vector3.up));
        Undo.RecordObject(boot,"Configure Beta startup");boot.startupForward=marker.transform;boot.floorHeightCorrection=.18f;
        PrefabUtility.RecordPrefabInstancePropertyModifications(boot);
        var space=origin.CameraFloorOffsetObject.transform;
        ConfigureHand(space.Find("Left Controller/Left Hand Model MR"),origin,XRNode.LeftHand);
        ConfigureHand(space.Find("Right Controller/RightHandOffset"),origin,XRNode.RightHand);
        var shard=Object.FindFirstObjectByType<BlueShardGrabSequence>(FindObjectsInactive.Include);
        var box=shard.GetComponent<BoxCollider>();
        const float targetHeight=4.2774915695f*.7f;
        float ratio=targetHeight/box.size.y;
        // Resize visible geometry about its existing collider centre. Root flight poses,
        // socket snap, palm attach and spawn VFX stay exactly where they were authored.
        if(Mathf.Abs(ratio-1)>.00001f)
        {
            var meshes=shard.GetComponentsInChildren<MeshRenderer>(true).Select(r=>r.transform).ToArray();
            if(meshes.Any(t=>t.parent!=shard.transform))throw new System.InvalidOperationException("Unexpected crystal hierarchy; no partial resize allowed");
            var activeMesh=shard.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.gameObject.activeSelf);
            var meshCentre=activeMesh.GetComponent<MeshFilter>().sharedMesh.bounds.center;
            var worldCentre=activeMesh.transform.TransformPoint(meshCentre);
            var pivot=shard.transform.InverseTransformPoint(worldCentre);
            foreach(var t in meshes)
            {
                Undo.RecordObject(t,"Resize physical crystal to 70 percent");
                t.localPosition=pivot+(t.localPosition-pivot)*ratio;t.localScale*=ratio;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
            }
            Undo.RecordObject(box,"Match smaller physical crystal collider");box.center=pivot+(box.center-pivot)*ratio;box.size*=ratio;
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            if(Vector3.Distance(activeMesh.transform.TransformPoint(meshCentre),worldCentre)>.00001f)throw new System.InvalidOperationException("Crystal centre moved during resize");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[BetaAudit] APPLIED: Floor correction=.18, dedicated startup forward, left/right grip visuals, physical crystal+collider=.70 around unchanged centre. Root/attach/snap/flight/VFX unchanged. Scene UNSAVED.");
    }
    static void ConfigureHand(Transform visual,XROrigin origin,XRNode hand)
    {
        if(!visual)throw new System.InvalidOperationException("Expected authored hand visual missing: "+hand);
        var grip=visual.GetComponent<GripHandVisualPose>();
        if(!grip){grip=Undo.AddComponent<GripHandVisualPose>(visual.gameObject);grip.Configure(origin,hand);}
        else{Undo.RecordObject(grip,"Configure grip origin");grip.origin=origin;grip.hand=hand;}
        PrefabUtility.RecordPrefabInstancePropertyModifications(grip);
    }
    public static void Inspect()
    {
        var scene=SceneManager.GetActiveScene();
        var s=new StringBuilder("[BetaAudit] BEGIN playing="+Application.isPlaying+" dirty="+scene.isDirty+"\n");
        foreach(var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            s.AppendLine("CANVAS "+QuestStartupAudit.Path(canvas.transform)+" active="+canvas.gameObject.activeInHierarchy+" world="+canvas.transform.position+" scale="+canvas.transform.lossyScale+" rect="+((RectTransform)canvas.transform).rect);
            foreach(var graphic in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                s.AppendLine("GRAPHIC "+QuestStartupAudit.Path(graphic.transform)+" enabled="+graphic.enabled+" color="+graphic.color+" material="+graphic.material.name);
        }
        foreach(var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(b&&new[]{"Overlay","Composition","Fade","Debug"}.Any(term=>b.GetType().Name.Contains(term)))s.AppendLine("OVERLAY "+QuestStartupAudit.Path(b.transform)+" active="+b.gameObject.activeInHierarchy+" "+EditorJsonUtility.ToJson(b));
        var rig=Object.FindFirstObjectByType<XROrigin>();
        foreach(var r in rig.GetComponentsInChildren<Renderer>(true))
            s.AppendLine("RIG_RENDERER "+QuestStartupAudit.Path(r.transform)+" active="+r.gameObject.activeInHierarchy+" enabled="+r.enabled+" bounds="+r.bounds+" materials="+string.Join(",",r.sharedMaterials.Where(m=>m).Select(m=>m.name+"/"+m.shader.name)));
        foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            if(r.transform.position.z>-9||r.transform.position.z<-26)continue;
            var filter=r.GetComponent<MeshFilter>();
            s.AppendLine("ENTRANCE_RENDERER "+QuestStartupAudit.Path(r.transform)+" active="+r.gameObject.activeInHierarchy+" enabled="+r.enabled+" bounds="+r.bounds+" mesh="+(filter&&filter.sharedMesh?filter.sharedMesh.name:"none")+" materials="+string.Join(",",r.sharedMaterials.Where(m=>m).Select(m=>m.name+"/"+m.shader.name)));
        }
        var shard=Object.FindFirstObjectByType<BlueShardGrabSequence>(FindObjectsInactive.Include);
        s.AppendLine("SHARD "+QuestStartupAudit.Path(shard.transform)+" localScale="+shard.transform.localScale+" worldScale="+shard.transform.lossyScale);
        foreach(var r in shard.GetComponentsInChildren<Renderer>(true))s.AppendLine("SHARD_RENDERER "+QuestStartupAudit.Path(r.transform)+" bounds="+r.bounds+" scale="+r.transform.lossyScale);
        foreach(var c in shard.GetComponentsInChildren<Collider>(true))s.AppendLine("SHARD_COLLIDER "+QuestStartupAudit.Path(c.transform)+" "+EditorJsonUtility.ToJson(c));
        var grab=shard.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        s.AppendLine("GRAB "+EditorJsonUtility.ToJson(grab));
        if(grab.attachTransform)s.AppendLine("ATTACH "+QuestStartupAudit.Path(grab.attachTransform)+" local="+grab.attachTransform.localPosition+" rot="+grab.attachTransform.localEulerAngles);
        s.AppendLine("[BetaAudit] END");Debug.Log(s.ToString());
    }
}
#endif
