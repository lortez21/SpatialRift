#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    public static string C3Stage2Dir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
        "..", "AuditBackups", "20261005-Cycle3-Stage02-Codex"));

    public static string C3Stage2Apply(string args) => Cycle3Stage2Setup.Apply();
    public static string C3Stage2Materials(string args)
    {
        string result = Cycle3Stage2Setup.RepairPreviewMaterials();
        Directory.CreateDirectory(C3Stage2Dir);
        File.WriteAllText(System.IO.Path.Combine(C3Stage2Dir, "qa_stage2_preview_materials.txt"), result);
        return result;
    }
    public static string C3Stage2Reload(string args) => Cycle3Stage2ReloadChecks.Start();
    public static string C3Stage2ReloadStatus(string args) => (Cycle3Stage2ReloadChecks.Running ? "RUNNING " : "IDLE ") + Cycle3Stage2ReloadChecks.Status;

    public static string C3Stage2PlayerAudit(string args)
    {
        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Temp", "SpatialRiftAndroidScriptCheck", "Assembly-CSharp.dll"));
        if (!File.Exists(path)) return "REFUSED: run CompileAndroid first";
        var sb = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        using (var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(path))
        {
            var types = assembly.MainModule.Types;
            foreach (var name in new[] { "CapsuleStateMachine", "CapsuleCheckpoint", "CapsuleSession", "CapsuleStateController", "CapsuleStateView" })
                Check(types.Any(t => t.Name == name), "Android contains " + name);
            var controller = types.FirstOrDefault(t => t.Name == "CapsuleStateController");
            Check(controller != null && !controller.Methods.Any(m => m.Name.Contains("Editor"))
                && !controller.Fields.Any(f => f.Name.Contains("editorSector")), "Android contains no capsule test override methods or fields");
            var session = types.FirstOrDefault(t => t.Name == "CapsuleSession");
            Check(session != null && !session.Methods.Any(m => m.Name.StartsWith("Editor")), "Android contains no editor checkpoint cleanup API");
            Check(!types.Any(t => t.Name.StartsWith("Cycle3Stage2") || t.Name == "CapsuleStage2Window" || t.Name.StartsWith("SpatialRiftBridge")),
                "Android excludes Stage2 test windows/checks/setup and developer bridge");
            Check(!assembly.MainModule.AssemblyReferences.Any(a => a.Name.StartsWith("UnityEditor")), "Android runtime assembly has no UnityEditor dependency");
        }
        sb.Insert(0, "Capsule Android assembly audit — PASS " + pass + " / FAIL " + fail + "\n");
        Directory.CreateDirectory(C3Stage2Dir);
        File.WriteAllText(System.IO.Path.Combine(C3Stage2Dir, "qa_stage2_android_assembly.txt"), sb.ToString());
        return sb.ToString();
    }

    public static string C3Stage2QA(string args)
    {
        string report = EditorApplication.isPlaying ? Cycle3Stage2Checks.RunLive() : Cycle3Stage2Checks.RunPure();
        Directory.CreateDirectory(C3Stage2Dir);
        string label = string.IsNullOrWhiteSpace(args) ? "run" : System.IO.Path.GetFileName(args.Trim());
        File.WriteAllText(System.IO.Path.Combine(C3Stage2Dir, "qa_stage2_" + label + ".txt"), report);
        return report;
    }

    public static string C3Stage2Inspect(string args)
    {
        var sb = new StringBuilder();
        var all = Object.FindObjectsByType<CapsuleStateController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine("controllers=" + all.Length);
        foreach (var c in all)
        {
            sb.AppendLine($"{Path(c.transform)} available={c.SectorAvailable} saved={c.CheckpointState} effective={c.CurrentState} "
                + $"systems={c.StabilizedSystems} canRelease={c.CanRelease} shardPermission={c.ShardAvailable} "
                + $"events={c.StateChangeCount}/{c.ReleaseCount} editorOverride={c.EditorSimulationActive}");
            sb.AppendLine("key=" + c.checkpointKey + " progress=" + (c.progress ? Path(c.progress.transform) : "MISSING"));
            if (!c.view) { sb.AppendLine("MISSING view"); continue; }
            var v = c.view;
            sb.AppendLine("view=" + Path(v.transform) + " presented=" + v.PresentedState
                + " carriage=" + v.carriage.localPosition.ToString("F3") + " bolts=" + v.lockBolts.Length
                + " damagedParts=" + v.damagedHiddenParts.Length + " lamps=" + v.statusLamps.Length);
        }
        var guides = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(x => x.name == Cycle3Stage1Layout.GuidesName);
        sb.AppendLine(guides ? $"guides: actualTag={guides.tag} active={guides.activeSelf} colliders={guides.GetComponentsInChildren<Collider>(true).Length}" : "guides missing");
        return sb.ToString();
    }

    /// <summary>Play-only captures through real guarded commands with isolated editor prerequisites.</summary>
    public static string C3Stage2Capture(string args)
    {
        if (!EditorApplication.isPlaying) return "REFUSED: enter Play Mode";
        var original = Object.FindFirstObjectByType<CapsuleStateController>();
        if (!original || !original.view || !original.enabled) return "REFUSED: active controller/view missing";
        if (original.EditorSimulationActive) return "REFUSED: stop manual editor simulation before capture";
        var root = new GameObject("EditorOnly_CapsuleStage2Capture") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        root.SetActive(false);
        var controller = root.AddComponent<CapsuleStateController>();
        controller.checkpointKey = "editor-stage2-capture-" + System.Guid.NewGuid().ToString("N");
        controller.progress = original.progress;
        controller.view = original.view;
        var sb = new StringBuilder();
        try
        {
            original.enabled = false;
            root.SetActive(true);
            controller.EditorSetSectorAvailable(true);
            controller.TryRestoreCheckpoint(new CapsuleCheckpoint(CapsuleState.Damaged, CapsuleSubsystem.None));
            void CaptureState(string label)
            {
                sb.AppendLine(C3Stage2Render(label + "_operator", new Vector3(-1.2f, 1.62f, 7.95f), new Vector3(2.75f, 1.47f, 8.08f), 60));
                sb.AppendLine(C3Stage2Render(label + "_front", new Vector3(1.1f, 1.62f, 7.78f), new Vector3(2.75f, 1.4f, 8.14f), 76));
            }
            CaptureState("stage2_1_damaged");
            if (!controller.TryReconstruct()) throw new InvalidOperationException("Reconstruct rejected");
            CaptureState("stage2_2_reconstructed_unstable");
            foreach (var system in new[] { CapsuleSubsystem.Power, CapsuleSubsystem.Cooling, CapsuleSubsystem.Pressure })
                if (!controller.TrySetSubsystemStable(system, true)) throw new InvalidOperationException("Stabilization rejected: " + system);
            CaptureState("stage2_3_stable_locked");
            sb.AppendLine(C3Stage2Render("stage2_3_stable_locked_button_approach", new Vector3(1.5f, 1.62f, 6.35f), new Vector3(2.75f, 1.4f, 7.95f), 70));
            if (!controller.TryRelease()) throw new InvalidOperationException("Release rejected");
            CaptureState("stage2_4_released");
            sb.AppendLine("Editor input simulated 2/3 for capsule only. Real portal unchanged. No final art/animation.");
        }
        finally
        {
            string key = controller.checkpointKey;
            controller.view = null;
            Object.DestroyImmediate(root);
            CapsuleSession.EditorRemove(key);
            original.enabled = true;
            original.RefreshPresentation();
        }
        return sb.ToString();
    }

    static string C3Stage2Render(string name, Vector3 pos, Vector3 target, float fov)
    {
        const int width = 1600, height = 900;
        var dir = System.IO.Path.Combine(C3Stage2Dir, "Screenshots");
        Directory.CreateDirectory(dir);
        var go = new GameObject("EditorOnly_CapsuleStage2Camera") { hideFlags = HideFlags.HideAndDontSave };
        RenderTexture rt = null;
        Texture2D tex = null;
        var previous = RenderTexture.active;
        try
        {
            var camera = go.AddComponent<Camera>();
            camera.nearClipPlane = .02f; camera.farClipPlane = 80; camera.fieldOfView = fov;
            camera.aspect = (float)width / height;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .02f, .03f);
            camera.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
            rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply();
            var path = System.IO.Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            camera.targetTexture = null;
            return path;
        }
        finally
        {
            RenderTexture.active = previous;
            if (tex) Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            if (rt) RenderTexture.ReleaseTemporary(rt);
        }
    }
}
#endif
