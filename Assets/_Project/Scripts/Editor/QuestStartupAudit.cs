#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;
using Unity.XR.CoreUtils;

public sealed class QuestStartupAudit : EditorWindow
{
    [MenuItem("Tools/Spatial Rift/Quest startup audit")]
    static void Open() => GetWindow<QuestStartupAudit>("Quest Startup");
    void OnGUI()
    {
        GUILayout.Label("Height, hands and doorway diagnostics only");
        if (GUILayout.Button("Inspect current scene (read only)")) Inspect();
        if (GUILayout.Button("Inspect Beta panels / shard (read only)")) BetaRiftAudit.Inspect();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Apply Beta Rift changes (UNSAVED)"))BetaRiftAudit.Apply();
        using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            if(GUILayout.Button("Run Beta Rift full-cycle checks"))BetaRiftRegression.Get().Run();
        if (GUILayout.Button(EditorApplication.isPlaying ? "STOP Play Mode" : "START Play Mode"))
            EditorApplication.isPlaying = !EditorApplication.isPlaying;
        using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if(GUILayout.Button("Enable simulator for runtime audit only"))
            {
                var sim=UnityEngine.Object.FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>(FindObjectsInactive.Include);
                sim.gameObject.SetActive(true);
                var origin=UnityEngine.Object.FindFirstObjectByType<XROrigin>();
                if(!origin.GetComponent<EditorSimulatorPose>())origin.gameObject.AddComponent<EditorSimulatorPose>();
            }
            if(GUILayout.Button("Trace real locomotion through first doorway"))
            {
                var origin=UnityEngine.Object.FindFirstObjectByType<XROrigin>();
                if(!origin.GetComponent<QuestStartupPlayProbe>())origin.gameObject.AddComponent<QuestStartupPlayProbe>();
            }
            if(GUILayout.Button("Trace locomotion into entrance airlock"))
            {
                var origin=UnityEngine.Object.FindFirstObjectByType<XROrigin>();
                var probe=origin.GetComponent<QuestStartupPlayProbe>();
                if(probe)UnityEngine.Object.DestroyImmediate(probe);
                origin.gameObject.AddComponent<QuestStartupPlayProbe>().gatewayRoute=true;
            }
        }
        if(GUILayout.Button("Inspect entrance geometry (read only)")) InspectEntrance();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if(GUILayout.Button("Fix verified airlock collider (UNSAVED)")) FixAirlock();
            if(GUILayout.Button("Apply tracked startup calibration (UNSAVED)")) ApplyStartup();
        }
        using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
            // The original video checks describe the retired three-anchor/setup-button contract.
            if(GUILayout.Button("Run current Quest checks (full first cycle)")) BetaRiftRegression.Get().Run();
    }
    static void ApplyStartup()
    {
        if(SceneManager.GetActiveScene().name!="Maingame_MR")throw new InvalidOperationException("Unexpected scene");
        var origin=UnityEngine.Object.FindFirstObjectByType<XROrigin>();
        var gateway=GameObject.Find("LabRoot/Room_Entrance/Pf_Lab_Gateway");
        var ground=Physics.RaycastAll(origin.transform.position+Vector3.up*.2f,Vector3.down,5,~0,QueryTriggerInteraction.Ignore)
            .Where(h=>!h.transform.IsChildOf(origin.transform)&&h.normal.y>.95f&&h.transform.name.Contains("Floor"))
            .OrderBy(h=>h.distance).First();
        var startup=origin.GetComponent<QuestTrackingBootstrap>();if(!startup)startup=Undo.AddComponent<QuestTrackingBootstrap>(origin.gameObject);
        Undo.RecordObject(startup,"Configure floor-derived standing startup");
        startup.origin=origin;startup.entrance=gateway.transform;startup.spawnFloor=ground.point;
        startup.font=UnityEngine.Object.FindFirstObjectByType<RealityShiftController>().guidanceFont;
        PrefabUtility.RecordPrefabInstancePropertyModifications(startup);EditorSceneManager.MarkSceneDirty(origin.gameObject.scene);
        Debug.Log($"[QuestVideo] Startup configured from measured floor {Path(ground.transform)} at {ground.point:F4}; route={Path(gateway.transform)}; one Origin retained. Scene not saved.");
    }
    public static string Path(Transform t) => t.parent ? Path(t.parent)+"/"+t.name : t.name;
    static void FixAirlock()
    {
        if(SceneManager.GetActiveScene().name!="Maingame_MR")throw new InvalidOperationException("Unexpected scene");
        var gateway=GameObject.Find("LabRoot/Room_Entrance/Pf_Lab_Gateway");
        var box=gateway.GetComponent<BoxCollider>();var filter=gateway.GetComponent<MeshFilter>();
        if(!box || !filter || !filter.sharedMesh || gateway.GetComponent<Rigidbody>())throw new InvalidOperationException("Gateway geometry differs from audit");
        Undo.RecordObject(box,"Remove solid airlock volume obstruction");box.enabled=false;PrefabUtility.RecordPrefabInstancePropertyModifications(box);
        var mesh=gateway.GetComponent<MeshCollider>();if(!mesh)mesh=Undo.AddComponent<MeshCollider>(gateway);
        Undo.RecordObject(mesh,"Preserve airlock shell collision");mesh.sharedMesh=filter.sharedMesh;mesh.convex=false;mesh.isTrigger=false;mesh.enabled=true;
        PrefabUtility.RecordPrefabInstancePropertyModifications(mesh);EditorSceneManager.MarkSceneDirty(gateway.scene);
        Debug.Log($"[QuestFix] Airlock solid BoxCollider disabled; non-convex shell MeshCollider uses {mesh.sharedMesh.name}. Animated door colliders and all other physics retained. Scene NOT saved.");
    }
    public static void InspectEntrance()
    {
        var entrance=GameObject.Find("LabRoot/Room_Entrance");
        var s=new StringBuilder("[QuestEntrance] BEGIN\n");
        foreach(var b in entrance.GetComponentsInChildren<MonoBehaviour>(true))
            if(b)s.AppendLine($"SCRIPT {Path(b.transform)} {b.GetType().Name} {EditorJsonUtility.ToJson(b)}");
        foreach(var r in entrance.GetComponentsInChildren<Renderer>(true))
            if(r.name.Contains("Door"))s.AppendLine($"RENDERER {Path(r.transform)} bounds={r.bounds}");
        foreach(float x in new[]{-.577f,1.0f,1.3f,1.5f,1.62f,1.85f,2.1f,2.5f,3f})
            foreach(var h in Physics.RaycastAll(new Vector3(x,.8f,-21.684f),Vector3.down,2,~0,QueryTriggerInteraction.Ignore))
                s.AppendLine($"GROUND x={x:F3} hit={h.point:F4} {Path(h.transform)}");
        foreach(float y in new[]{.02f,.08f,.12f,.2f,.35f,.5f,1f,1.65f,2.5f})
            foreach(var h in Physics.RaycastAll(new Vector3(.5f,y,-21.684f),Vector3.right,2.5f,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance))
                s.AppendLine($"ACROSS y={y:F3} hit={h.point:F4} normal={h.normal:F3} {Path(h.transform)} {h.collider.GetType().Name}");
        s.AppendLine("[QuestEntrance] END");Debug.Log(s.ToString());
    }
    static string Pose(Transform t) => $"{Path(t)} local={t.localPosition:F4} rot={t.localEulerAngles:F2} scale={t.localScale:F4} world={t.position:F4} worldScale={t.lossyScale:F4}";
    public static void Inspect()
    {
        var scene=SceneManager.GetActiveScene();
        if(scene.name!="Maingame_MR") throw new InvalidOperationException("Expected Maingame_MR, found "+scene.name);
        var s=new StringBuilder();
        s.AppendLine($"[QuestAudit] BEGIN playing={Application.isPlaying} scene={scene.path} dirty={scene.isDirty}");
        foreach(var root in scene.GetRootGameObjects())s.AppendLine("ROOT "+Pose(root.transform)+" active="+root.activeSelf+" tag="+root.tag);
        foreach(var origin in UnityEngine.Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            s.AppendLine($"ORIGIN {Pose(origin.transform)} requested={origin.RequestedTrackingOriginMode} current={origin.CurrentTrackingOriginMode} cameraYOffset={origin.CameraYOffset} cameraInOrigin={origin.CameraInOriginSpacePos:F4} floorOffset={Pose(origin.CameraFloorOffsetObject.transform)}");
            foreach(var t in origin.GetComponentsInChildren<Transform>(true))
            {
                if(t.name.Contains("b_"))continue;
                if(t.name.Contains("Hand")||t.name.Contains("Controller")||t.name.Contains("Camera")||t.name.Contains("Attach")||t.name.Contains("Locomotion"))
                    s.AppendLine("RIG "+Pose(t)+" active="+t.gameObject.activeInHierarchy);
            }
            foreach(var comp in origin.GetComponentsInChildren<Component>(true))
            {
                if(!comp){s.AppendLine("MISSING SCRIPT");continue;}
                var name=comp.GetType().Name;
                if(comp is Transform||name.Contains("Renderer"))continue;
                if(name.Contains("TrackedPose")||name.Contains("MoveProvider")||name.Contains("BodyTransformer")||name.Contains("CharacterController")||name.Contains("OVRManager"))
                    s.AppendLine("COMPONENT "+Path(comp.transform)+" "+name+" "+EditorJsonUtility.ToJson(comp));
            }
            foreach(var rend in origin.GetComponentsInChildren<Renderer>(true))
                s.AppendLine($"HAND_RENDERER {Path(rend.transform)} enabled={rend.enabled} active={rend.gameObject.activeInHierarchy} bounds={rend.bounds} localBounds={rend.localBounds}");
            var p=origin.transform.position;
            foreach(var c in Physics.OverlapSphere(p,5,~0,QueryTriggerInteraction.Ignore))
                s.AppendLine("NEAR_START "+ColliderInfo(c));
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*3,Vector3.down,10,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance))
                s.AppendLine($"FLOOR_RAY {Path(hit.transform)} type={hit.collider.GetType().Name} point={hit.point:F4} normal={hit.normal:F3}");
        }
        foreach(var door in UnityEngine.Object.FindObjectsByType<ARAutoDoor>(FindObjectsInactive.Include,FindObjectsSortMode.None))
        {
            s.AppendLine("DOOR "+Pose(door.transform)+" "+EditorJsonUtility.ToJson(door));
            foreach(var c in door.GetComponentsInChildren<Collider>(true))s.AppendLine(ColliderInfo(c));
            foreach(var c in Physics.OverlapBox(door.transform.position+Vector3.up, new Vector3(1.2f,1.3f,1.2f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                if(!c.transform.IsChildOf(door.transform))s.AppendLine("NEAR_DOOR "+ColliderInfo(c));
        }
        foreach(var b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(b.GetType().Name.Contains("Simulat")||b.GetType().Name=="OVRManager")
                s.AppendLine("SIM_OR_META "+Path(b.transform)+" tag="+b.tag+" enabled="+b.enabled+" "+b.GetType().FullName+" "+EditorJsonUtility.ToJson(b));
        s.AppendLine("[QuestAudit] END");
        Debug.Log(s.ToString());
    }
    static string ColliderInfo(Collider c)=>$"COLLIDER {Path(c.transform)} type={c.GetType().Name} enabled={c.enabled} trigger={c.isTrigger} active={c.gameObject.activeInHierarchy} {Pose(c.transform)} bounds={c.bounds} data={EditorJsonUtility.ToJson(c)}";
}
#endif
