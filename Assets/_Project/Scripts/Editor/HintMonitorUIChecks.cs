#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string HintUIGraphite(string a)
    {
        if (Application.isPlaying) return "REFUSED: Edit Mode required";
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        if (!p || p.gameObject.scene.path != "Assets/_Project/Scenes/Maingame_MR.unity") return "REFUSED: original hint Canvas required";
        var transforms = p.GetComponentsInChildren<RectTransform>(true);
        var layout = transforms.Select(t => EditorJsonUtility.ToJson(t)).ToArray();
        Undo.RecordObjects(p.GetComponentsInChildren<Component>(true), "Graphite hint UI palette");
        HintMonitorUIBuilder.ApplyGraphitePalette(p); p.EditorPreview(HintStage.FindTomograph, 0);
        Canvas.ForceUpdateCanvases();
        bool layoutUnchanged = layout.SequenceEqual(transforms.Select(t => EditorJsonUtility.ToJson(t)));
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(p.gameObject.scene);
        return "Graphite palette applied. Layout unchanged=" + layoutUnchanged + "; original title/question/icons retained. Runtime sector color limited to progress marks.";
    }

    public static string HintUIOriginalTitle(string a)
    {
        if (Application.isPlaying) return "REFUSED: Edit Mode required";
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        if (!p || p.gameObject.scene.path != "Assets/_Project/Scenes/Maingame_MR.unity") return "REFUSED: original hint Canvas required";
        var title = (RectTransform)p.transform.Find("02_Header/Title");
        Undo.RecordObject(title, "Use original achievements title image");
        HintMonitorUIBuilder.ConfigureOriginalTitle(title);
        Canvas.ForceUpdateCanvases();
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
        AssetDatabase.SaveAssets(); UnityEditor.SceneManagement.EditorSceneManager.SaveScene(p.gameObject.scene);
        Selection.activeGameObject = title.gameObject;
        return "Original achievements PNG installed; same image pixels; transparent margins excluded with UV framing; remaining UI unchanged.";
    }

    public static string HintUIPlayChecks(string a)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>();
        if (!p || !p.CanUse) return "REFUSED: wait for gameplay and an interactable hint monitor";
        if (Object.FindFirstObjectByType<HintMonitorPlayChecks>()) return "already running";
        new GameObject("EditorOnly_HintUIQA") { hideFlags = HideFlags.DontSave }.AddComponent<HintMonitorPlayChecks>().Begin(p);
        return "Started tracked-ray / UI-event tests. Synthetic Editor interaction, not a headset playthrough.";
    }

    public static string HintUIFit(string a)
    {
        if (Application.isPlaying) return "REFUSED: Edit Mode required";
        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        var t = (RectTransform)p.transform.Find("02_Header/Title");
        if (t.GetComponent<TMP_Text>()) t.sizeDelta = new Vector2(1480, 102);
        p.EditorPreview(HintStage.FindTomograph, 0);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(p.gameObject.scene);
        return "Title line box fits original Geologica line height; saved initial locked state.";
    }

    public static string HintUIInspect(string a)
    {
        var es = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        return "EventSystems: " + string.Join("\n", es.Select(s => Path(s.transform) + " active=" + s.gameObject.activeInHierarchy + " modules=" + string.Join(",", s.GetComponents<BaseInputModule>().Select(m => m.GetType().Name))))
            + "\nfont=" + AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HintMonitorUIBuilder.FontPath)
            + "\n" + Status("");
    }

    public static string HintUIChecks(string a)
    {
        var log = new StringBuilder(); int pass = 0, fail = 0;
        void C(string name, bool ok) { if (ok) pass++; else fail++; log.AppendLine((ok ? "PASS " : "FAIL ") + name); }
        var clock = new RunTimingLedger(); var confirmation = new HintConfirmation();
        C("no charge before run starts", !confirmation.Ask("a", true, clock));
        clock.Begin(0);
        C("opening prompt free", confirmation.Ask("a", true, clock) && clock.DetailedHints == 0);
        confirmation.Cancel(); C("No keeps hint locked and free", !clock.HasDetailedHint("a") && clock.DetailedHints == 0 && !confirmation.Pending);
        confirmation.Ask("a", true, clock);
        C("Yes reveals and counts exactly once", confirmation.Confirm("a", true, clock) && clock.HasDetailedHint("a") && clock.DetailedHints == 1);
        C("double Yes ignored", !confirmation.Confirm("a", true, clock) && clock.DetailedHints == 1);
        C("already open stage needs no new payment", !confirmation.Ask("a", true, clock));
        confirmation.Ask("b", true, clock); C("stale prompt rejected after stage changes", !confirmation.Confirm("c", true, clock) && clock.DetailedHints == 1);
        confirmation.Ask("b", true, clock); C("hidden/blocked UI cannot confirm", !confirmation.Confirm("b", false, clock) && clock.DetailedHints == 1);
        confirmation.Ask("b", true, clock); clock.Begin(1);
        C("new run clears opened hints", clock.DetailedHints == 0 && !clock.HasDetailedHint("a"));
        C("same clock new run invalidates pending Yes", !confirmation.Confirm("b", true, clock));
        confirmation.Ask("b", true, clock); var other = new RunTimingLedger(); other.Begin(1);
        C("replacement run ledger rejects stale Yes", !confirmation.Confirm("b", true, other));
        confirmation.Ask("b", true, clock); clock.Complete(2);
        C("completion blocks hints", !confirmation.Confirm("b", true, clock) && clock.DetailedHints == 0);
        clock.Begin(3); C("waiting stages cannot request detail", !confirmation.Ask("waiting", false, clock));
        C("empty id rejected", !confirmation.Ask(" ", true, clock));
        confirmation.Ask("a", true, clock); confirmation.Confirm("a", true, clock);
        confirmation.Ask("b", true, clock); confirmation.Confirm("b", true, clock);
        C("different stages counted separately", clock.DetailedHints == 2);
        C("opening state survives visiting another stage", clock.HasDetailedHint("a") && clock.HasDetailedHint("b"));
        C("hint accounting does not change timer", clock.ElapsedAt(10) == 7);

        var s = new HintProgressSnapshot();
        void R(string label, HintStage expected) => C("route " + label, HintStageResolver.Resolve(s) == expected);
        R("initial", HintStage.FindTomograph);
        s.blueStage = RealityShiftController.CalibrationStage.ShiftRequired; R("blue shift", HintStage.BlueShift);
        s.blueStage = RealityShiftController.CalibrationStage.Anchors; R("blue anchors", HintStage.BlueAnchors);
        s.blueStage = RealityShiftController.CalibrationStage.BarrierOpen; R("blue core", HintStage.BlueCore);
        s.blueStage = RealityShiftController.CalibrationStage.Calibrated; R("blue return", HintStage.BlueReturn);
        s.blueStage = RealityShiftController.CalibrationStage.RingsUnlocked; R("rings", HintStage.BlueRings);
        s.blueSolved = true; R("blue processing", HintStage.BlueProcessing);
        s.blueShardReady = true; R("blue shard", HintStage.BlueShard);
        s.blueTransit = true; R("blue flight", HintStage.ShardTransit);
        s.shards = 1; R("purple unlocked overrides old blue state", HintStage.FindGenerator);
        s.purpleNearby = true; R("purple shift", HintStage.PurpleRoute);
        s.purpleRouteDone = true; R("purple return", HintStage.PurpleReturn);
        s.purpleStage = GeneratorPuzzleController.Stage.Tuning; R("reflectors", HintStage.PurpleReflectors);
        s.purpleStage = GeneratorPuzzleController.Stage.Charging; R("purple charging", HintStage.PurpleProcessing);
        s.purpleStage = GeneratorPuzzleController.Stage.ShardReady; R("purple shard", HintStage.PurpleShard);
        s.purpleTransit = true; R("purple flight", HintStage.ShardTransit);
        s.shards = 2; R("red unlocked overrides purple state", HintStage.FindCapsule);
        s.redStage = RedCycleStage.CapsuleDiagnostic; R("red shift", HintStage.RedShift);
        s.redStage = RedCycleStage.RealityAssembly; R("red frame", HintStage.RedFrame);
        s.redFrameLocked = true; R("red components", HintStage.RedComponents);
        s.redComponentsReady = true; R("red assembly", HintStage.RedAssembly);
        s.redContainerAssembled = true; R("red core", HintStage.RedCore);
        s.redCoreInstalled = true; R("red seal", HintStage.RedSeal);
        s.redSealed = true; R("red return", HintStage.RedReturn);
        s.redStage = RedCycleStage.LabStabilization; R("lab stabilization", HintStage.RedStabilization);
        s.redStage = RedCycleStage.ContainmentRoomUnlocked; R("manual release", HintStage.RedRelease);
        s.redStage = RedCycleStage.ManualRelease; R("opening capsule", HintStage.RedOpening);
        s.redStage = RedCycleStage.RedShardReady; R("red shard", HintStage.RedShard);
        s.redTransit = true; R("red flight", HintStage.ShardTransit);
        s.shards = 3; R("portal activation", HintStage.PortalActivate);
        s.finale = PortalFinaleController.State.Opening; R("portal opening", HintStage.PortalOpening);
        s.finale = PortalFinaleController.State.Open; R("enter portal", HintStage.PortalEnter);
        s.completed = true; R("home", HintStage.Completed);

        var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        C("presenter exists", p); if (p)
        {
            C("all game references bound", p.blue && p.purple && p.red && p.portal && p.reality);
            C("world-space Canvas", p.canvas && p.canvas.renderMode == RenderMode.WorldSpace);
            C("under lab and original wall monitor", p.transform.parent.name == "HintMonitor_Wall" && Path(p.transform).StartsWith("LabRoot/"));
            C("original monitor scale retained", (p.transform.parent.lossyScale - Vector3.one * 2.76f).sqrMagnitude < .00001f);
            C("monitor remains parallel to wall", Quaternion.Angle(p.transform.parent.rotation, Quaternion.Euler(0, 270, 0)) < .01f);
            C("tracked raycaster occlusion enabled", p.raycaster && p.raycaster.checkFor3DOcclusion && p.raycaster.ignoreReversedGraphics);
            C("one existing active EventSystem", Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length == 1);
            C("XR input module exists", Object.FindFirstObjectByType<XRUIInputModule>());
            C("all text original Geologica", p.GetComponentsInChildren<TMP_Text>(true).All(t => t.font == p.font) && p.font.faceInfo.familyName == "Geologica");
            var titleImage = p.transform.Find("02_Header/Title").GetComponent<RawImage>();
            C("original achievements image replaces text heading", titleImage && AssetDatabase.GetAssetPath(titleImage.texture) == HintMonitorUIBuilder.OriginalTitlePath && !titleImage.GetComponent<TMP_Text>());
            C("title image does not intercept clicks", titleImage && !titleImage.raycastTarget);
            C("Geologica source present", p.font.sourceFontFile);
            C("original question mark bound", AssetDatabase.GetAssetPath(p.catalog.questionMark).EndsWith("question-sign_original.png"));
            C("three separate colored icons", p.catalog.themeIcons.Length == 3 && p.catalog.themeIcons.All(x => x) && p.catalog.themeIcons.Distinct().Count() == 3);
            C("equal Yes/No hit areas", ((RectTransform)p.yesButton.transform).rect.size == ((RectTransform)p.noButton.transform).rect.size);
            C("No/Yes navigation cannot submit another control", p.yesButton.navigation.mode == Navigation.Mode.None && p.noButton.navigation.mode == Navigation.Mode.None);
            C("all stages authored once", p.catalog.entries.Length == Enum.GetValues(typeof(HintStage)).Length && p.catalog.entries.Select(e => e.stage).Distinct().Count() == p.catalog.entries.Length);
            C("unique persistent hint ids", p.catalog.entries.Select(e => e.Id).Distinct().Count() == p.catalog.entries.Length);
            C("free transient stages", p.catalog.entries.Where(e => e.stage == HintStage.ShardTransit || e.stage == HintStage.BlueProcessing || e.stage == HintStage.RedOpening || e.stage == HintStage.PortalOpening).All(e => !e.HasDetail));
            if (!Application.isPlaying)
            {
                foreach (var entry in p.catalog.entries)
                {
                    foreach (int state in new[] { 0, 1, 2 })
                    {
                        p.EditorPreview(entry.stage, state); Canvas.ForceUpdateCanvases();
                        var overflow = new List<string>();
                        foreach (var t in p.GetComponentsInChildren<TMP_Text>(true))
                        {
                            t.ForceMeshUpdate(true);
                            if (t.preferredHeight > t.rectTransform.rect.height + 1 || t.isTextOverflowing) overflow.Add(t.name + ":" + t.preferredHeight.ToString("F1"));
                        }
                        C("layout " + entry.stage + "/" + state + (overflow.Count > 0 ? " " + string.Join(",", overflow) : ""), overflow.Count == 0);
                        C("identical open/closed sprite silhouette " + entry.stage + "/" + state, p.taskIcon.sprite == p.detailIcon.sprite);
                        bool Neutral(Color c) => Mathf.Abs(c.r - c.g) < .001f && Mathf.Abs(c.g - c.b) < .001f;
                        C("neutral UI tint except progress marks " + entry.stage + "/" + state,
                            p.GetComponentsInChildren<Graphic>(true).Where(g => !p.progressMarks.Contains(g as Image)).All(g => Neutral(g.color)));
                    }
                }
                p.EditorPreview(HintStage.FindTomograph, 0); Canvas.ForceUpdateCanvases();
                var collider = p.transform.parent.GetComponent<BoxCollider>();
                var buttonPoint = p.openButton.transform.TransformPoint(((RectTransform)p.openButton.transform).rect.center);
                var ray = new Ray(buttonPoint - p.transform.forward * .5f, p.transform.forward);
                C("screen buttons in front of monitor collision", !collider.Raycast(ray, out var hit, .499f));
            }
        }
        log.AppendLine($"TOTAL pass={pass} fail={fail}; playing={Application.isPlaying}");
        Directory.CreateDirectory(HintMonitorUIBuilder.Backup);
        File.WriteAllText(HintMonitorUIBuilder.Backup + (Application.isPlaying ? "/qa_play_static.txt" : "/qa_edit.txt"), log.ToString());
        return log.ToString();
    }

    public static string HintUICapture(string a)
    {
        if (Application.isPlaying) return "REFUSED: screenshot previews in Edit Mode only";
        var parts = a.Split('|'); var p = Object.FindFirstObjectByType<HintMonitorPresenter>(FindObjectsInactive.Include);
        var stage = (HintStage)Enum.Parse(typeof(HintStage), parts[0]); int state = int.Parse(parts[1]); p.EditorPreview(stage, state, state == 2 ? 1 : 0); Canvas.ForceUpdateCanvases();
        var go = new GameObject("Hint screen review camera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.012f, .018f, .026f);
        cam.nearClipPlane = .01f; cam.farClipPlane = 40; cam.orthographic = true; cam.orthographicSize = .75f;
        cam.transform.position = p.transform.position - p.transform.forward * 3; cam.transform.rotation = p.transform.rotation;
        try { return Render(cam, 1600, 1000, parts[2]); } finally { Object.DestroyImmediate(go); }
    }
}
#endif
