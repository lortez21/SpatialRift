#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Actual Play Mode scene reload and menu/new-run lifecycle, without saving any scene.</summary>
public static class Cycle3Stage2ReloadChecks
{
    public static string Status { get; private set; } = "Idle";
    public static bool Running { get; private set; }
    static AsyncOperation load;
    static int step, pass, fail;
    static double deadline;
    static string key;
    static StringBuilder report;

    public static string Start()
    {
        if (!EditorApplication.isPlaying || Running) return "REFUSED: requires idle Play Mode";
        var c = Object.FindFirstObjectByType<CapsuleStateController>();
        if (!c || c.EditorSimulationActive || !c.SectorAvailable || c.CheckpointState != CapsuleState.Damaged)
            return "REFUSED: run normal cycles 1+2 first; capsule must be Damaged with real 2/3 and no editor override";
        report = new StringBuilder(); pass = fail = 0; key = c.checkpointKey;
        Check(c.TryReconstruct(), "real 2/3 permits reconstruction command");
        foreach (var system in new[] { CapsuleSubsystem.Power, CapsuleSubsystem.Cooling, CapsuleSubsystem.Pressure })
            Check(c.TrySetSubsystemStable(system, true), "confirm " + system + " through guarded API");
        Check(c.CurrentState == CapsuleState.StableLocked && c.CanRelease, "three systems hold StableLocked until manual command");
        Check(c.TryRelease() && !c.TryRelease() && c.ReleaseCount == 1, "manual command releases exactly once");
        Check(CapsuleSession.TryRead(key, out var cp) && cp.state == CapsuleState.Released, "release checkpoint saved immediately");
        Check(c.progress.Portal.Count == 2 && !c.progress.Portal.IsActive, "no red registration or portal activation");
        Running = true; step = 1;
        EditorApplication.update += Poll;
        BeginLoad(SpatialRiftFlow.GameScene);
        return Status;
    }

    static void BeginLoad(string scene)
    {
        Status = "Loading " + scene + " (step " + step + ")";
        deadline = EditorApplication.timeSinceStartup + 90;
        load = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
    }

    static void Poll()
    {
        if (!Running) return;
        try
        {
            if (!EditorApplication.isPlaying) { Check(false, "Play Mode was interrupted"); Finish(); return; }
            if (EditorApplication.timeSinceStartup > deadline) { Check(false, "scene load timeout: " + Status); Finish(); return; }
            if (load != null && !load.isDone) return;
            // Run after Awake/OnEnable/Start of the loaded scene, not inside sceneLoaded.
            var c = Object.FindFirstObjectByType<CapsuleStateController>();
            if (step == 1)
            {
                Check(c && c.CheckpointState == CapsuleState.Released, "actual game scene reload retains capsule checkpoint");
                if (!c) { Finish(); return; }
                Check(c.progress && c.progress.Restored == 0 && c.progress.Portal.Count == 0, "existing cycles keep their scene-local 0/3 reset contract");
                Check(c.CurrentState == CapsuleState.Damaged && !c.CanRelease && !c.ShardAvailable && !c.ContainmentUnlocked,
                    "restored checkpoint cannot bypass live 2/3 gate");
                Check(c.view.carriage.localPosition == c.view.closedCarriagePosition, "reload below 2/3 masks Released with closed Damaged view");
                Check(!c.TryRelease() && !c.TryReconstruct(), "commands blocked below 2/3 even with saved Released");
                int events = 0;
                Action<CapsuleState> listener = _ => events++;
                c.StateChanged += listener;
                c.EditorSetSectorAvailable(true);
                Check(c.CurrentState == CapsuleState.Released && c.view.carriage.localPosition == c.view.openCarriagePosition,
                    "isolated editor prerequisite recheck restores absolute Released pose");
                Check(events == 0 && c.ReleaseCount == 0 && !c.TryRelease(), "restoring checkpoint never replays release event");
                c.EditorSetSectorAvailable(null);
                c.StateChanged -= listener;
                Check(Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1,
                    "actual reload has one XR Origin");
                step = 2; BeginLoad(SpatialRiftFlow.MenuScene);
            }
            else if (step == 2)
            {
                Check(SceneManager.GetActiveScene().name == SpatialRiftFlow.MenuScene, "actual menu scene loaded");
                Check(!CapsuleSession.TryRead(key, out _), "menu load clears capsule session checkpoint");
                step = 3; BeginLoad(SpatialRiftFlow.GameScene);
            }
            else
            {
                Check(c && c.CheckpointState == CapsuleState.Damaged && c.StabilizedSystems == CapsuleSubsystem.None,
                    "new game scene after menu starts with fresh capsule");
                Check(c && !c.EditorSimulationActive && !c.SectorAvailable && c.ReleaseCount == 0,
                    "new run has no test override or release permission");
                Check(!CapsuleSession.TryRead(key, out _), "view initialization does not create a phantom saved checkpoint");
                Finish();
            }
        }
        catch (Exception e) { Check(false, "EXCEPTION " + e); Finish(); }
    }

    static void Check(bool ok, string message)
    {
        if (ok) pass++; else fail++;
        report.AppendLine((ok ? "PASS " : "FAIL ") + message);
    }

    static void Finish()
    {
        Running = false;
        EditorApplication.update -= Poll;
        Status = "PASS " + pass + " / FAIL " + fail;
        Directory.CreateDirectory(SpatialRiftBridgeCommands.C3Stage2Dir);
        File.WriteAllText(System.IO.Path.Combine(SpatialRiftBridgeCommands.C3Stage2Dir, "qa_stage2_actual_scene_reload.txt"),
            "Capsule Stage 2 actual scene/menu reload — " + Status + "\n" + report);
        Debug.Log("[CapsuleStage2ReloadQA] " + Status);
    }
}
#endif
