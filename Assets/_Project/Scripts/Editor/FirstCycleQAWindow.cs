#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public sealed class FirstCycleQAWindow : EditorWindow
{
    Vector2 scroll;
    [MenuItem("Tools/Spatial Rift/First Cycle QA %#F8")]
    public static void Open()
    {
        var window=GetWindow<FirstCycleQAWindow>("First Cycle QA");
        window.minSize=new Vector2(380,660);
        var main=EditorGUIUtility.GetMainWindowPosition();
        window.position=new Rect(main.x+20,main.y+100,400,700);
    }
    void OnInspectorUpdate() => Repaint();

    void OnGUI()
    {
        scroll=EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox("First-cycle QA. Scene is NEVER saved by this tool.", MessageType.Info);
        if (GUILayout.Button("Inspect scene references (read only)", GUILayout.Height(32))) Inspect();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Apply foundation to UNSAVED scene",GUILayout.Height(32))) FirstCycleSceneSetup.Apply();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Apply REALITY MODE to UNSAVED scene",GUILayout.Height(32))) RealitySceneSetup.Apply();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Apply STAGE 3 UI + lore (UNSAVED)",GUILayout.Height(32))) Stage3SceneSetup.Apply();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if(GUILayout.Button("Apply flight presentation (UNSAVED)",GUILayout.Height(32))) FlightPresentationSetup.Apply();
        if(GUILayout.Button(EditorApplication.isPlaying?"STOP Play Mode":"START Play Mode",GUILayout.Height(32))) EditorApplication.isPlaying=!EditorApplication.isPlaying;
        FirstCycleQADriver.SlowMotion=EditorGUILayout.Toggle("Observe flight / VFX at 0.1x",FirstCycleQADriver.SlowMotion);
        FirstCycleQADriver.FollowCamera=EditorGUILayout.Toggle("QA camera follows flight",FirstCycleQADriver.FollowCamera);
        FirstCycleQADriver.CaptureStage3Screenshots=EditorGUILayout.Toggle("Capture Stage 3 screenshots",FirstCycleQADriver.CaptureStage3Screenshots);
        using(new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if(GUILayout.Button("Move runtime XR Origin to TOMOGRAPH",GUILayout.Height(28))) FirstCycleQADriver.Get().MoveToTomograph();
            if(GUILayout.Button("Move runtime XR Origin to PORTAL",GUILayout.Height(28))) FirstCycleQADriver.Get().MoveToPortal();
            if(GUILayout.Button("Run full cycle + assertions",GUILayout.Height(36))) FirstCycleQADriver.Get().RunFullCycle();
            if(GUILayout.Button("Reality: negative path + calibration only",GUILayout.Height(30))) FirstCycleQADriver.Get().RunRealityOnly();
            if(GUILayout.Button("Reality: visual preview / normal entry",GUILayout.Height(26))) FirstCycleQADriver.Get().PreviewReality();
            if(GUILayout.Button("Inspect real START pose / reset",GUILayout.Height(26))) FirstCycleQADriver.Get().InspectStartPose();
            if(GUILayout.Button("Stage 3: tomograph close-up"))FirstCycleQADriver.Get().PreviewStage3Hologram();
            if(GUILayout.Button("Stage 3: panel close-up"))FirstCycleQADriver.Get().PreviewStage3Panel();
            if(GUILayout.Button("Stage 3: right / left panel preview"))FirstCycleQADriver.Get().PreviewStage3Left();
            if(GUILayout.Button("Solve rings / begin normal scan")) FirstCycleQADriver.Get().Solve();
            if(GUILayout.Button("Materialize (only after solved)")) FirstCycleQADriver.Get().Materialize();
            if(GUILayout.Button("Early release + return")) FirstCycleQADriver.Get().Hold(false);
            if(GUILayout.Button("Hold 2 seconds + full flight")) FirstCycleQADriver.Get().Hold(true);
            if(GUILayout.Button("Assert current state / duplicate protection")) FirstCycleQADriver.Get().AssertResult();
        }
        EditorGUILayout.Space();
        var puzzle=Object.FindFirstObjectByType<RingPuzzleController>();
        var portal=Object.FindFirstObjectByType<PortalProgressController>();
        var shard=Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault();
        if(puzzle) EditorGUILayout.LabelField("Puzzle",puzzle.State.ToString());
        if(portal) EditorGUILayout.LabelField("Portal",$"{portal.Count}/3 | active={portal.IsActive} | settled={portal.IsSettled}");
        if(shard) EditorGUILayout.LabelField("Shard",$"{shard.State} | hold {shard.HoldProgress:P0}");
        var reality=Object.FindFirstObjectByType<RealityShiftController>();
        if(reality)EditorGUILayout.LabelField("Reality",$"{reality.Layer} | {reality.Stage}");
        if(reality&&reality.IsEditorPassthrough)EditorGUILayout.HelpBox("EDITOR simulation — NOT passthrough. F8 hold = phase shift.",MessageType.Info);
        EditorGUILayout.HelpBox(FirstCycleQADriver.Status,MessageType.None);
        EditorGUILayout.HelpBox("QA uses existing XRI manual selection and real game timers. Test hooks and this window are Editor-only. Restart by STOP then START; unsaved scene is retained.",MessageType.Info);
        EditorGUILayout.EndScrollView();
    }

    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
    public static void Inspect()
    {
        var text = new StringBuilder("[FirstCycleQA] Scene inspection\n");
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!t.gameObject.scene.IsValid()) continue;
            if (!(t.name.Contains("Portal") || t.name.Contains("Socket") || t.name.Contains("Shard") || t.name.Contains("Ring") || t.name.Contains("Tomograph") || t.name.Contains("Door"))) continue;
            text.AppendLine($"{Path(t)} active={t.gameObject.activeSelf} world={t.position:F3} rot={t.eulerAngles:F1} scale={t.lossyScale:F3} local={t.localPosition:F3}");
            var r = t.GetComponent<Renderer>();
            if (r) text.AppendLine($"  bounds={r.bounds.center:F3} size={r.bounds.size:F3} localBounds={r.localBounds.center:F3}/{r.localBounds.size:F3} mats={string.Join(",",r.sharedMaterials.Select(m=>m?m.name:"null"))}");
        }
        Debug.Log(text.ToString());
    }
}
#endif
