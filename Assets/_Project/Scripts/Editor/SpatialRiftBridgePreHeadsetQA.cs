#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static partial class SpatialRiftBridgeCommands
{
    [Serializable]
    sealed class SavedQAAudioPrefs
    {
        public bool hasMusic, hasSfx;
        public float music, sfx;
    }
    const string QAAudioPrefsKey = "SpatialRift.PreHeadset.AudioPrefs";
    public static string PreHeadsetAudioPrefs(string args)
    {
        if (args == "save")
        {
            var data = new SavedQAAudioPrefs {
                hasMusic = PlayerPrefs.HasKey(SpatialRiftAudioSettings.MusicKey),
                hasSfx = PlayerPrefs.HasKey(SpatialRiftAudioSettings.SfxKey),
                music = SpatialRiftAudioSettings.Music, sfx = SpatialRiftAudioSettings.Sfx };
            var json = JsonUtility.ToJson(data);
            SessionState.SetString(QAAudioPrefsKey, json);
            File.WriteAllText("AuditBackups/20261020-PreHeadsetQA/Before/audio_preferences.json", json);
            return "Saved only the two volume preferences: " + json;
        }
        if (args != "restore") return "Use save or restore";
        var saved = SessionState.GetString(QAAudioPrefsKey, "");
        if (string.IsNullOrEmpty(saved)) return "REFUSED: no captured audio preferences";
        var original = JsonUtility.FromJson<SavedQAAudioPrefs>(saved);
        if (original.hasMusic) PlayerPrefs.SetFloat(SpatialRiftAudioSettings.MusicKey, original.music);
        else PlayerPrefs.DeleteKey(SpatialRiftAudioSettings.MusicKey);
        if (original.hasSfx) PlayerPrefs.SetFloat(SpatialRiftAudioSettings.SfxKey, original.sfx);
        else PlayerPrefs.DeleteKey(SpatialRiftAudioSettings.SfxKey);
        PlayerPrefs.Save();
        var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(MainMenuSceneBuilder.MixerPath);
        SpatialRiftAudioSettings.Apply(mixer);
        return "Restored only captured audio preferences; record/progress not touched. " + saved;
    }

    public static string PreHeadsetMpbChecks(string args)
    {
        int pass = 0, fail = 0;
        var log = new StringBuilder();
        void Check(bool value, string label) { if (value) pass++; else fail++; log.AppendLine((value ? "PASS " : "FAIL ") + label); }
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) return "FAIL missing test shader";
        var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var materials = new[] { material };
            var baseline = new MaterialPropertyBlock(); var actual = new MaterialPropertyBlock();
            baseline.SetColor("_EmissionColor", Color.red); actual.SetColor("_EmissionColor", Color.red);
            Check(C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials), "Identical blocks pass");
            actual.SetColor("_EmissionColor", Color.red * 1.2f);
            Check(!C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials), "Strict comparison rejects emission drift");
            Check(C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials, "_EmissionColor"), "Only explicitly verified animated property may vary");
            Check(C3RetainedFrameSnapshot.EmissionMatches(Color.red * 1.2f, Color.red * 1.2f), "Exact authored emission passes prediction");
            Check(!C3RetainedFrameSnapshot.EmissionMatches(Color.blue, Color.red), "Wrong emission colour rejected");
            Check(!C3RetainedFrameSnapshot.EmissionMatches(Color.red * 2, Color.red), "Wrong emission intensity rejected");
            Check(!C3RetainedFrameSnapshot.EmissionMatches(new Color(float.NaN, 0, 0), Color.red), "Non-finite emission rejected");
            foreach (var property in new[] { "_BaseColor", "_Dissolve", "_Opening", "_FinalePull" })
            {
                actual.Clear(); actual.SetColor("_EmissionColor", Color.red * 1.2f);
                actual.SetFloat(property, .5f);
                Check(!C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials, "_EmissionColor"),
                    "Animation exception does not hide mutation of " + property);
            }
            actual.Clear();
            Check(!C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials, "_EmissionColor"), "Removing block/emission still fails");
            actual.SetFloat("_OtherProperty", 1);
            Check(!C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials, "_EmissionColor"), "Removing emission from non-empty block still fails");
            actual.Clear(); actual.SetColor("_EmissionColor", Color.blue);
            Check(!C3FinaleMpbDiagnostics.ShaderAndOwnedPropertiesEqual(baseline, actual, materials), "Per-slot and non-shard comparisons remain strict");
        }
        finally { UnityEngine.Object.DestroyImmediate(material); }
        var report = $"PASS={pass} FAIL={fail}\n" + log;
        File.WriteAllText("AuditBackups/20261020-PreHeadsetQA/mpb_checks.txt", report);
        return report;
    }

    public static string PreHeadsetMenuInspect(string args)
    {
        var menu = UnityEngine.Object.FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        if (!menu) return "No menu.";
        Canvas.ForceUpdateCanvases();
        var log = new StringBuilder();
        foreach (var slider in new[] { menu.sfxSlider, menu.musicSlider })
        {
            var fill = slider == menu.sfxSlider ? menu.sfxFill : menu.musicFill;
            log.AppendLine(slider.name + " value=" + slider.value);
            foreach (var rect in new[] { (RectTransform)slider.transform, (RectTransform)slider.handleRect.parent,
                slider.handleRect, fill.rectTransform })
                log.AppendLine($"{rect.name}: localPos={rect.localPosition:F5} anchors={rect.anchorMin:F4}/{rect.anchorMax:F4} pivot={rect.pivot:F4} size={rect.rect.size:F4} anchored={rect.anchoredPosition:F4} centerInSlider={slider.transform.InverseTransformPoint(rect.TransformPoint(rect.rect.center)):F4}");
            float x = Mathf.Lerp(fill.rectTransform.rect.xMin, fill.rectTransform.rect.xMax,
                Mathf.Lerp(menu.fillVisibleRange.x, menu.fillVisibleRange.y, slider.normalizedValue));
            var tip = fill.rectTransform.TransformPoint(new Vector3(x, fill.rectTransform.rect.center.y, 0));
            var center = slider.handleRect.TransformPoint(slider.handleRect.rect.center);
            log.AppendLine($"visible fill end vs handle: local delta={slider.transform.InverseTransformVector(center - tip):F4} world={(center - tip).magnitude:F5}");
            log.AppendLine($"fillArt={AssetDatabase.GetAssetPath(fill.sprite)} handleArt={AssetDatabase.GetAssetPath((slider.targetGraphic as Image)?.sprite)}");
        }
        return log.ToString();
    }

    public static string PreHeadsetSeedPreviousQA(string args)
    {
        if (!Application.isPlaying || Cycle3RedQADriver.Running || SecondCycleQADriver.Running)
            return "REFUSED: idle Play Mode required";
        var portal = UnityEngine.Object.FindFirstObjectByType<PortalProgressController>();
        if (!portal || portal.Count != 0) return "REFUSED: fresh 0/3 required";
        // QA metadata only: reproduces a scene-only replay without granting any game progress.
        FirstCycleQADriver.Status = "PASS previous-run sentinel (must not finish a new run)";
        return "Seeded previous QA status only; game still 0/3. Next C3QA must really complete blue.";
    }

    public static string PreHeadsetEnterRed(string args)
    {
        if (!Application.isPlaying || Cycle3RedQADriver.Running || SecondCycleQADriver.Running)
            return "REFUSED: idle Play Mode required";
        var d = UnityEngine.Object.FindFirstObjectByType<RedCycleDirector>();
        if (!d || d.portal.Count != 2 || d.capsule.CheckpointState != CapsuleState.Damaged
            || d.reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: naturally earned 2/3, damaged capsule and laboratory required";
        if (UnityEngine.Object.FindFirstObjectByType<PreHeadsetRedHandoff>()) return "Already preparing.";
        new GameObject("EditorOnly_RedVisualHandoff") { hideFlags = HideFlags.DontSave }
            .AddComponent<PreHeadsetRedHandoff>().Begin(d);
        return "Moving existing XR Origin into sector 3, then holding/releasing real X handler. No progression assignments.";
    }

    public static string PreHeadsetRedStatus(string args)
    {
        var d = UnityEngine.Object.FindFirstObjectByType<RedCycleDirector>();
        if (!d) return "No director";
        return $"playing={Application.isPlaying} paused={EditorApplication.isPaused} scale={Time.timeScale} " +
            $"layer={d.reality.Layer} phase={d.reality.ActivePhase?.PhaseName} stage={d.Stage} " +
            $"shards={d.portal.Count} workshop={d.workshop.Spawned} visible={d.workshop.Visible} " +
            $"cycleQA={Cycle3RedQADriver.Running}/{SecondCycleQADriver.Running} preparing={UnityEngine.Object.FindFirstObjectByType<PreHeadsetRedHandoff>() != null}";
    }
}

// Separate visual handoff after QA. Runtime-only and removed on completion/Stop.
sealed class PreHeadsetRedHandoff : MonoBehaviour
{
    RedCycleDirector director;
    public void Begin(RedCycleDirector value) { director = value; StartCoroutine(Run()); }
    IEnumerator Run()
    {
        var reality = director.reality;
        var origin = reality.origin;
        var eye = origin.Camera.transform;
        var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        origin.transform.RotateAround(eye.position, Vector3.up, Vector3.SignedAngle(forward, Vector3.right, Vector3.up));
        origin.MoveCameraToWorldLocation(new Vector3(-1.2f, 1.65f, 7.95f));
        float deadline = Time.realtimeSinceStartup + 12;
        while (!RedCycleSession.Lab.diagnosticShown && Time.realtimeSinceStartup < deadline) yield return null;
        if (!RedCycleSession.Lab.diagnosticShown) { Debug.LogWarning("[PreHeadset] Diagnostic did not finish; handoff stopped."); Destroy(gameObject); yield break; }
        reality.EditorPrimary(false); yield return null;
        reality.EditorPrimary(true);
        yield return new WaitForSecondsRealtime(reality.holdSeconds + .15f);
        reality.EditorPrimary(false); reality.EditorReleasePrimary();
        deadline = Time.realtimeSinceStartup + 8;
        while ((!director.workshop.Visible || reality.IsTransitioning) && Time.realtimeSinceStartup < deadline) yield return null;
        if (director.workshop.Visible && reality.Layer == RealityShiftController.RealityLayer.Reality)
        {
            Selection.activeGameObject = director.workshop.Root.gameObject;
            var view = EditorWindow.GetWindow<SceneView>();
            view.LookAt(director.workshop.StationTop + Vector3.up * .18f,
                Quaternion.LookRotation(Vector3.right + Vector3.down * .22f, Vector3.up), 2.15f, false, true);
            view.Focus(); view.Repaint();
            Debug.Log("[PreHeadset] Red Reality left running for visual inspection; real X released and scene not saved.");
        }
        else Debug.LogWarning("[PreHeadset] Red Reality handoff did not reach visible workshop.");
        Destroy(gameObject);
    }
    void OnDestroy()
    {
        if (director && director.reality) { director.reality.EditorPrimary(false); director.reality.EditorReleasePrimary(); }
    }
}
#endif
