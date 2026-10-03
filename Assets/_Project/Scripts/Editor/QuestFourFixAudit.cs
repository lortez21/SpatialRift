#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public sealed class QuestFourFixAudit : EditorWindow
{
    [MenuItem("Tools/Spatial Rift/Quest four fixes %#F10")]
    static void Open()=>GetWindow<QuestFourFixAudit>("Quest four fixes");
    void OnGUI()
    {
        if(GUILayout.Button("Inspect four issues (read only)"))Inspect();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if(GUILayout.Button("Apply floor / anatomical grips / hologram (UNSAVED)"))Apply();
            if(GUILayout.Button("Fit physical collider to actual vertices (UNSAVED)"))FitCollider();
        }
        if(GUILayout.Button(EditorApplication.isPlaying?"STOP Play":"START Play"))EditorApplication.isPlaying=!EditorApplication.isPlaying;
        using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            if(GUILayout.Button("Run four fixes + first cycle regression"))BetaRiftRegression.Get().Run();
        GUILayout.Label(BetaRiftRegression.Status,EditorStyles.wordWrappedLabel);
    }
    void Update(){if(EditorApplication.isPlaying)Repaint();}
    static void Apply()
    {
        if(Application.isPlaying||SceneManager.GetActiveScene().name!="Maingame_MR")throw new System.InvalidOperationException("Stopped Maingame_MR required");
        var rig=Object.FindFirstObjectByType<XROrigin>();var boot=rig.GetComponent<QuestTrackingBootstrap>();
        Undo.RecordObject(rig.transform,"Author XR floor rather than eye height");
        var p=rig.transform.position;p.y=boot.spawnFloor.y;rig.transform.position=p;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig.transform);
        foreach(var grip in rig.GetComponentsInChildren<GripHandVisualPose>(true))
        {
            var bones=grip.GetComponentsInChildren<Transform>(true);
            string side=grip.hand==UnityEngine.XR.XRNode.LeftHand?"l":"r";
            var wrist=bones.Single(t=>t.name=="hands:b_"+side+"_hand");
            var index=bones.Single(t=>t.name=="hands:b_"+side+"_index1");
            var pinky=bones.Single(t=>t.name=="hands:b_"+side+"_pinky1");
            var ix=grip.transform.InverseTransformPoint(index.position);
            var pk=grip.transform.InverseTransformPoint(pinky.position);
            var wr=grip.transform.InverseTransformPoint(wrist.position);
            // OpenXR grip -Z (Unity +Z): little-finger to index/thumb side.
            // +X: out of left palm / into right palm. The mirrored skeletons' ordered cross gives both.
            var z=(ix-pk).normalized;
            var x=Vector3.Cross(ix-wr,pk-wr).normalized;
            var y=Vector3.Cross(z,x).normalized;
            var rotation=Quaternion.Inverse(Quaternion.LookRotation(z,y));
            Debug.Log($"[FourFix] {grip.hand} mesh rotation old={grip.authoredLocalRotation.eulerAngles:F3} new={rotation.eulerAngles:F3}; anatomical grip axes, unchanged position={grip.authoredLocalPosition:F5}");
            Undo.RecordObject(grip,"Match mirrored hand axes to OpenXR grip");
            Undo.RecordObject(grip.transform,"Preview calibrated grip rotation");
            grip.authoredLocalRotation=rotation;grip.transform.localRotation=rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(grip);PrefabUtility.RecordPrefabInstancePropertyModifications(grip.transform);
        }
        var puzzle=Object.FindFirstObjectByType<RingPuzzleController>();var data=new SerializedObject(puzzle);
        var hologram=(GameObject)data.FindProperty("hologramShard").objectReferenceValue;
        var physical=(GameObject)data.FindProperty("physicalShard").objectReferenceValue;
        Debug.Log($"[FourFix] BEFORE hologram={ShardVisualGeometry.VisibleBounds(hologram)} physical={ShardVisualGeometry.VisibleBounds(physical)}");
        foreach(var t in hologram.GetComponentsInChildren<Transform>(true))Undo.RecordObject(t,"Match hologram to physical geometry");
        ShardVisualGeometry.MatchHologram(hologram,physical);
        foreach(var t in hologram.GetComponentsInChildren<Transform>(true))PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        Debug.Log($"[FourFix] AFTER hologram={ShardVisualGeometry.VisibleBounds(hologram)} physical={ShardVisualGeometry.VisibleBounds(physical)}; root floor={rig.transform.position.y:F5}; scene UNSAVED");
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
    static void FitCollider()
    {
        if(Application.isPlaying||SceneManager.GetActiveScene().name!="Maingame_MR")throw new System.InvalidOperationException("Stopped Maingame_MR required");
        var physical=Object.FindFirstObjectByType<RingPuzzleController>().PhysicalShard;
        var box=physical.GetComponent<BoxCollider>();var mesh=physical.GetComponentsInChildren<MeshFilter>(true).Single(m=>m.gameObject.activeSelf);
        using(var data=MeshUtility.AcquireReadOnlyMeshData(mesh.sharedMesh))
        using(var points=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp))
        {
            data[0].GetVertices(points);
            var bounds=new Bounds(box.transform.InverseTransformPoint(mesh.transform.TransformPoint(points[0])),Vector3.zero);
            foreach(var v in points)bounds.Encapsulate(box.transform.InverseTransformPoint(mesh.transform.TransformPoint(v)));
            Debug.Log($"[FourFix] COLLIDER before centre={box.center:F7} size={box.size:F7}; after centre={bounds.center:F7} size={bounds.size+Vector3.one*.01f:F7}; rootScale={box.transform.lossyScale:F7}");
            Undo.RecordObject(box,"Fit crystal collider to existing active physical mesh");box.center=bounds.center;box.size=bounds.size+Vector3.one*.01f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
    }
    static void Inspect()
    {
        var rig=Object.FindFirstObjectByType<XROrigin>();
        var s=new StringBuilder("[FourFix] INSPECT\n");
        s.AppendLine("BOOT "+EditorJsonUtility.ToJson(rig.GetComponent<QuestTrackingBootstrap>()));
        foreach(var t in new[]{rig.transform,rig.CameraFloorOffsetObject.transform,rig.Camera.transform})s.AppendLine(Describe(t));
        s.AppendLine("CC "+EditorJsonUtility.ToJson(rig.GetComponent<CharacterController>()));
        foreach(var grip in rig.GetComponentsInChildren<GripHandVisualPose>(true))
        {
            s.AppendLine("GRIP "+EditorJsonUtility.ToJson(grip));
            foreach(var t in grip.GetComponentsInChildren<Transform>(true))s.AppendLine("HAND "+Describe(t));
        }
        var puzzle=Object.FindFirstObjectByType<RingPuzzleController>();
        var serialized=new SerializedObject(puzzle);
        foreach(var field in new[]{"hologramShard","physicalShard"})
        {
            var go=(GameObject)serialized.FindProperty(field).objectReferenceValue;s.AppendLine(field+" "+Describe(go.transform));
            foreach(var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mf=r.GetComponent<MeshFilter>();
                s.AppendLine("MESH "+Describe(r.transform)+" activeSelf="+r.gameObject.activeSelf+" bounds="+r.bounds+" localbounds="+(mf&&mf.sharedMesh?mf.sharedMesh.bounds.ToString():"none")+" mesh="+(mf&&mf.sharedMesh?AssetDatabase.GetAssetPath(mf.sharedMesh):"none")+" material="+string.Join(",",r.sharedMaterials.Where(m=>m).Select(m=>AssetDatabase.GetAssetPath(m))));
            }
        }
        Debug.Log(s.ToString());
    }
    static string Describe(Transform t)=>QuestStartupAudit.Path(t)+$" p={t.localPosition:F5} e={t.localEulerAngles:F2} s={t.localScale:F5} world={t.position:F5} rotation={t.eulerAngles:F2}";
}
#endif
