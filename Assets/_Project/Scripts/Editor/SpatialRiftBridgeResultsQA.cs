#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string ResultsPolishProps(string args)
    {
        if (Application.isPlaying || SceneManager.GetActiveScene().path != FinalResultsSceneBuilder.ScenePath) return "REFUSED";
        var menu = Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        var light = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(l => l.name == "MenuSoftLight");
        // Idempotent edit: only the formerly root-level light identifies the unpolished scene.
        if (light && light.transform.parent != menu.menuAnchor)
        {
            light.transform.SetParent(menu.menuAnchor, false);
            foreach (var prop in menu.intro.props) if (prop.transform.localPosition.x < 0)
                prop.transform.localPosition += Vector3.left * .11f;
            EditorSceneManager.MarkSceneDirty(menu.gameObject.scene); EditorSceneManager.SaveScene(menu.gameObject.scene);
        }
        return "Prop key light follows menu orientation; left-side clearance increased.";
    }
    public static string ResultsFitValues(string args)
    {
        if (Application.isPlaying || SceneManager.GetActiveScene().path != FinalResultsSceneBuilder.ScenePath) return "REFUSED";
        var ui = Object.FindFirstObjectByType<FinalResultsPresenter>(FindObjectsInactive.Include);
        ui.elapsedText.rectTransform.sizeDelta = new Vector2(620, 200); ui.elapsedText.fontSize = 118;
        ui.elapsedText.rectTransform.anchoredPosition = new Vector2(-205, -24);
        ui.bestText.rectTransform.sizeDelta = new Vector2(375, 80); ui.bestText.fontSize = 50;
        ui.hintText.rectTransform.sizeDelta = new Vector2(375, 80); ui.hintText.fontSize = 50;
        foreach (var text in new[] { ui.elapsedText, ui.bestText, ui.hintText })
        {
            text.overflowMode = TextOverflowModes.Overflow; text.ForceMeshUpdate();
            EditorUtility.SetDirty(text);
        }
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene); EditorSceneManager.SaveScene(ui.gameObject.scene);
        return string.Join("\n", ui.resultsCanvas.GetComponentsInChildren<TMP_Text>().Select(t => t.name + " text=" + t.text + " overflow=" + t.isTextOverflowing + " preferred=" + t.preferredWidth + "/" + t.preferredHeight));
    }
    public static string ResultsChecks(string args)
    {
        var log = new StringBuilder(); int pass = 0, fail = 0;
        void C(string name, bool ok) { if (ok) pass++; else fail++; log.AppendLine((ok ? "PASS " : "FAIL ") + name); }
        var clock = new RunTimingLedger(); clock.Begin(10);
        C("starts from gameplay timestamp", clock.ElapsedAt(15) == 5);
        clock.SetPaused(true, 15); clock.SetPaused(true, 16); clock.SetPaused(false, 20);
        C("pause excluded once", clock.ElapsedAt(25) == 10);
        C("confirmed detailed hint counted", clock.RecordDetailedHint("cycle1.assembly"));
        C("same stage does not count twice", !clock.RecordDetailedHint("cycle1.assembly") && clock.DetailedHints == 1);
        C("empty hint id ignored", !clock.RecordDetailedHint(" "));
        C("second stage independent", clock.RecordDetailedHint("cycle3.repair") && clock.DetailedHints == 2);
        clock.SetPaused(true, 26); clock.SetPaused(false, 29);
        C("backdated crossing excludes later transition pause", clock.Complete(25) && clock.Seconds == 10);
        C("completion once", !clock.Complete(99) && clock.Seconds == 10);
        C("hints blocked after completion", !clock.RecordDetailedHint("late"));
        clock.Begin(100); C("new run resets hints and state", clock.Running && !clock.Completed && clock.DetailedHints == 0);
        clock.SetPaused(true, 105); C("entry while pause interval open", clock.Complete(108) && clock.Seconds == 5);
        clock.Begin(1); clock.SetPaused(true, 2); clock.SetPaused(false, 8); C("entry inside closed pause interval", clock.Complete(5) && clock.Seconds == 1);
        C("zero format", RunTimingLedger.Format(0) == "00:00"); C("minutes format", RunTimingLedger.Format(1122.9) == "18:42");
        C("hour format", RunTimingLedger.Format(3600) == "1:00:00"); C("missing record format", RunTimingLedger.Format(-1) == "—");
        C("NaN format", RunTimingLedger.Format(double.NaN) == "—"); C("infinity format", RunTimingLedger.Format(double.PositiveInfinity) == "—");
        if (!EditorApplication.isPlaying && File.Exists(FinalResultsSceneBuilder.ScenePath))
        {
            var finalScene = EditorSceneManager.OpenPreviewScene(FinalResultsSceneBuilder.ScenePath);
            var menuScene = EditorSceneManager.OpenPreviewScene(MainMenuSceneBuilder.MenuScenePath);
            try
            {
                var resultMenu = finalScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MainMenuController>(true)).Single();
                var originalMenu = menuScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MainMenuController>(true)).Single();
                var ui = resultMenu.results;
                C("result scene carries no XR rig", !finalScene.GetRootGameObjects().Any(g => g.GetComponentInChildren<XROrigin>(true)));
                C("result scene carries no camera", !finalScene.GetRootGameObjects().Any(g => g.GetComponentInChildren<Camera>(true)));
                C("same voice asset", resultMenu.intro.voiceClip == originalMenu.intro.voiceClip && resultMenu.intro.voiceClip);
                C("same spawn/suction clips", resultMenu.intro.spawnClip == originalMenu.intro.spawnClip && resultMenu.intro.suctionClip == originalMenu.intro.suctionClip);
                C("same music", resultMenu.music.clip == originalMenu.music.clip);
                C("same props/order", resultMenu.intro.props.Select(p => p.name + p.suctionOrder).SequenceEqual(originalMenu.intro.props.Select(p => p.name + p.suctionOrder)));
                C("same intro timing", resultMenu.intro.blackEnd == originalMenu.intro.blackEnd && resultMenu.intro.crystalAt == originalMenu.intro.crystalAt && resultMenu.intro.voiceAfterReadable == originalMenu.intro.voiceAfterReadable);
                C("equal button dimensions", ((RectTransform)ui.replayButton.transform).rect.size == ((RectTransform)ui.menuButton.transform).rect.size);
                C("original menu sprites", ui.replayButton.image.sprite == originalMenu.startButton.image.sprite && ui.menuButton.image.sprite == originalMenu.startButton.image.sprite);
                C("independent editable text", ui.elapsedText && ui.bestText && ui.hintText && ui.elapsedText != ui.bestText && ui.hintText != ui.bestText);
                C("valid UI bindings", ui.resultGroup && ui.menuGroup && ui.resultsCanvas && ui.transitionGroup && resultMenu.canvasGroup);
                C("no missing scripts in presentation", !finalScene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Any(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0));
            }
            finally { EditorSceneManager.ClosePreviewScene(finalScene); EditorSceneManager.ClosePreviewScene(menuScene); }
        }
        string result = $"pass={pass} fail={fail}\n" + log;
        string dir = System.IO.Path.GetFullPath("AuditBackups/20261020-FinalResults/QA"); Directory.CreateDirectory(dir);
        File.WriteAllText(System.IO.Path.Combine(dir, "edit_checks.txt"), result); return result;
    }

    public static string ResultsCapture(string label)
    {
        var ui = Object.FindFirstObjectByType<FinalResultsPresenter>(FindObjectsInactive.Include);
        if (!ui) return "no result UI";
        var menu = ui.GetComponent<MainMenuController>();
        var pose = menu.menuAnchor;
        var go = new GameObject("EditorOnly_ResultCapture") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.035f, .055f, .068f);
        cam.fieldOfView = 56; cam.nearClipPlane = .02f; cam.farClipPlane = 10;
        cam.transform.SetPositionAndRotation(pose.position - pose.forward * 1.85f, pose.rotation);
        try { Canvas.ForceUpdateCanvases(); return Render(cam, 1600, 1000, "results_" + label); }
        finally { Object.DestroyImmediate(go); }
    }

    public static string ResultsFlowQA(string branch)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var menu = Object.FindFirstObjectByType<MainMenuController>();
        if (!menu || !menu.results || menu.State != MainMenuController.MenuState.Results) return "REFUSED: natural result screen must be ready";
        var go = new GameObject("EditorOnly_ResultsFlowQA") { hideFlags = HideFlags.DontSave };
        Object.DontDestroyOnLoad(go);
        go.AddComponent<FinalResultsFlowQA>().Begin(branch == "menu", menu);
        return "Started " + branch + " UI-event/scene-flow test (not a physical headset test).";
    }
}

sealed class FinalResultsFlowQA : MonoBehaviour
{
    readonly StringBuilder log = new StringBuilder();
    int pass, fail, errors;
    string branch, report;
    string recordBefore;
    bool running;
    public void Begin(bool viaMenu, MainMenuController menu)
    {
        branch = viaMenu ? "menu" : "replay";
        report = System.IO.Path.GetFullPath("AuditBackups/20261020-FinalResults/QA/flow_" + branch + ".txt");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(report));
        recordBefore = PlayerPrefs.GetString(RunResults.BestKey, "");
        running = true; Application.logMessageReceived += OnLog;
        StartCoroutine(Run(viaMenu, menu));
    }
    void Check(string name, bool ok) { if (ok) pass++; else fail++; log.AppendLine((ok ? "PASS " : "FAIL ") + name); Save(); }
    void Save() => File.WriteAllText(report, $"running={running} pass={pass} fail={fail} errors={errors}\n" + log);
    void OnLog(string msg, string trace, LogType type) { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; log.AppendLine(msg); Save(); } }
    IEnumerator Until(Func<bool> condition, float seconds, string name)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        Check(name, condition());
    }
    IEnumerator Run(bool viaMenu, MainMenuController menu)
    {
        var origin = menu.origin; var originPosition = origin.transform.position; var originRotation = origin.transform.rotation;
        var ui = menu.results;
        Check("single original XR rig", Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length == 1);
        Check("result data from completed run", RunResults.HasResult && !RunResults.Clock.Running && ui.elapsedText.text == RunTimingLedger.Format(RunResults.LastSeconds));
        Check("hint display from run", ui.hintText.text == RunResults.LastDetailedHints.ToString());
        Check("one additive results scene", SceneManager.sceneCount == 2 && SceneManager.GetSceneByName(RunResults.ResultsScene).isLoaded);
        Check("props present before choice", menu.intro.props.All(p => p && p.gameObject.activeInHierarchy && !p.Released));
        Canvas.ForceUpdateCanvases();
        Check("text fits", ui.resultsCanvas.GetComponentsInChildren<TMP_Text>().All(t => !t.isTextOverflowing));
        SpatialRiftBridgeCommands.ResultsCapture(branch + "_01_results");
        var propIds = menu.intro.props.Select(p => p.GetInstanceID()).ToArray();
        if (viaMenu)
        {
            int clicks = menu.ClickCount;
            ui.menuButton.onClick.Invoke(); ui.menuButton.onClick.Invoke(); ui.replayButton.onClick.Invoke();
            Check("transition blocks duplicate/cross-button clicks", menu.ClickCount == clicks + 1 && menu.State == MainMenuController.MenuState.Transition && !menu.intro.Running);
            yield return Until(() => menu.State == MainMenuController.MenuState.Main, 5, "menu shown");
            Check("same props across menu transition", propIds.SequenceEqual(menu.intro.props.Select(p => p.GetInstanceID())));
            Check("menu music running", menu.music.Playing);
            Check("no XR recenter across UI transition", Vector3.Distance(origin.transform.position, originPosition) < .00001f && Quaternion.Angle(origin.transform.rotation, originRotation) < .001f);
            Check("no timer while viewing menu", !RunResults.Clock.Running);
            SpatialRiftBridgeCommands.ResultsCapture(branch + "_02_mainmenu");
            menu.settingsButton.onClick.Invoke(); yield return Until(() => menu.State == MainMenuController.MenuState.Settings, 3, "settings retained");
            menu.backButton.onClick.Invoke(); yield return Until(() => menu.State == MainMenuController.MenuState.Main, 3, "back retained");
            menu.startButton.onClick.Invoke(); menu.startButton.onClick.Invoke();
        }
        else { ui.replayButton.onClick.Invoke(); ui.replayButton.onClick.Invoke(); ui.menuButton.onClick.Invoke(); }
        Check("one accepted start", menu.StartAccepted == 1 && menu.intro.Running && menu.State == MainMenuController.MenuState.Starting);
        Check("timer stays stopped during intro", !RunResults.Clock.Running);
        var intro = menu.intro;
        yield return Until(() => intro && intro.VoicePlayed, 7, "original player phrase played");
        Check("phrase exactly once", intro && intro.VoicePlayCount == 1 && intro.voiceClip.name == "VO_Player_WhatIsThis_RU");
        yield return Until(() => intro && intro.PropGoneAt.Count == propIds.Length, 14, "all original props sucked into portal");
        Check("crystal goes first", intro && intro.PropOrder.Count == propIds.Length && intro.PropOrder[0].Contains("Crystal"));
        Check("XR origin not pulled by suction", intro && intro.MaxOriginDrift < .001f);
        yield return Until(() => !menu && SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == SpatialRiftFlow.GameScene, 20, "fresh main game replaces both old scenes");
        yield return Until(() => SpatialRiftFlow.GameplayActive && RunResults.Clock.Running, 30, "timer starts only after arrival completes");
        Check("new run flags clean", !SpatialRiftFlow.IsGameCompleted && SpatialRiftFlow.FinalPortalEnteredAt < 0 && !RunResults.HasResult && RunResults.Clock.DetailedHints == 0);
        var portal = Object.FindFirstObjectByType<PortalProgressController>();
        Check("new puzzle progress 0/3", portal && portal.Count == 0);
        var capsule = Object.FindFirstObjectByType<CapsuleStateController>();
        var red = Object.FindFirstObjectByType<RedCycleDirector>();
        Check("new run capsule starts damaged with no stabilized systems",
            capsule && capsule.CheckpointState == CapsuleState.Damaged
            && capsule.StabilizedSystems == CapsuleSubsystem.None && capsule.ReleaseCount == 0);
        Check("old capsule session checkpoint removed",
            capsule && !CapsuleSession.TryRead(capsule.checkpointKey, out _));
        Check("red workshop record equals new-run defaults",
            JsonUtility.ToJson(RedCycleSession.Workshop) == JsonUtility.ToJson(new RedWorkshopProgress()));
        Check("red laboratory record equals new-run defaults",
            JsonUtility.ToJson(RedCycleSession.Lab) == JsonUtility.ToJson(new RedLabProgress()));
        Check("red shard not offered and workshop has not spawned",
            red && !red.ShardOffered && !red.workshop.Spawned && red.Stage == RedCycleStage.Locked);
        // Consuming an absent handoff is not a new game: a harmless checkpoint must survive it.
        const string checkpointProbe = "editor-results-reentry-probe";
        var workshopBefore = RedCycleSession.Workshop;
        var labBefore = RedCycleSession.Lab;
        int resetsBefore = RedCycleSession.ResetCount;
        CapsuleSession.TryWrite(checkpointProbe,
            new CapsuleCheckpoint(CapsuleState.ReconstructedUnstable, CapsuleSubsystem.Power));
        Check("ordinary entry without a new-game handoff preserves checkpoints",
            !SpatialRiftFlow.ConsumeIntroHandoff()
            && CapsuleSession.TryRead(checkpointProbe, out var retained)
            && retained.state == CapsuleState.ReconstructedUnstable
            && retained.stabilizedSystems == CapsuleSubsystem.Power
            && ReferenceEquals(workshopBefore, RedCycleSession.Workshop)
            && ReferenceEquals(labBefore, RedCycleSession.Lab)
            && resetsBefore == RedCycleSession.ResetCount);
        CapsuleSession.EditorRemove(checkpointProbe);
        Check("no old presentation or floating props", !Object.FindFirstObjectByType<FinalResultsPresenter>() && Object.FindObjectsByType<FloatingProp>(FindObjectsSortMode.None).Length == 0);
        Check("single XR rig after replay", Object.FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length == 1);
        Check("Editor test never overwrites saved best", PlayerPrefs.GetString(RunResults.BestKey, "") == recordBefore);
        Check("no console errors", errors == 0);
        running = false; Save(); Debug.Log($"[FinalResultsQA] {branch}: {pass} pass, {fail} fail, {errors} errors. " + report);
        Application.logMessageReceived -= OnLog; Destroy(gameObject);
    }
    void OnDestroy() { Application.logMessageReceived -= OnLog; }
}
#endif
