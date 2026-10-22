#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    static C3AssemblyReviewObserver FindAssemblyObserver() => Resources.FindObjectsOfTypeAll<C3AssemblyReviewObserver>()
        .Where(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded)
        .OrderByDescending(o => o.ObservedStates).FirstOrDefault();

    public static string C3AssemblyWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = FindAssemblyObserver();
        if (existing) return "Already observing. " + existing.Summary;
        var observer = new GameObject("EditorOnly_AssemblyReviewObserver") { hideFlags = HideFlags.DontSave }
            .AddComponent<C3AssemblyReviewObserver>();
        return "Passive assembly review started. No puzzle state or selection is changed. " + observer.Summary;
    }

    public static string C3AssemblyReport(string args)
    {
        var observer = FindAssemblyObserver();
        return observer ? observer.SaveReport() : "Assembly observer not running; start C3AssemblyWatch before C3QA.";
    }
}

/// <summary>
/// Observes real QA/player-earned states only. Captures a separate workshop-only camera synchronously;
/// its temporary layer and guidance-eye changes are restored before another simulation frame can run.
/// This is not a headset test, and missing cases are explicitly reported rather than counted as passes.
/// </summary>
public sealed class C3AssemblyReviewObserver : MonoBehaviour
{
    const int CaptureLayer = 30;
    const float SettleSeconds = .22f;
    static readonly string[] Coverage = {
        "occupied instrument before extraction", "diagnostic verdict", "diagnostic verdict after 3 seconds",
        "held part with eligible destination", "one of two handles held", "core being carried", "relevant text layouts"
    };
    readonly HashSet<string> observed = new HashSet<string>();
    readonly HashSet<string> checkedKeys = new HashSet<string>();
    readonly HashSet<string> covered = new HashSet<string>();
    readonly Dictionary<string, string> captures = new Dictionary<string, string>();
    readonly StringBuilder records = new StringBuilder();
    string pendingSignature = "", resultKey = "";
    float pendingSince, resultSince;
    int pass, fail;
    bool resultLateCaptured;

    static string ReviewRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261011-Cycle3-AssemblyReview"));
    public int ObservedStates => observed.Count;
    public string Summary => "ASSEMBLY OBSERVER: " + ObservedStates + " stable states / " + pass + " pass / " + fail
        + " fail / " + covered.Count + "/" + Coverage.Length + " coverage categories / " + captures.Count + " captures";

    void LateUpdate()
    {
        var workshop = Object.FindFirstObjectByType<RedWorkshop>(FindObjectsInactive.Include);
        if (!workshop || !workshop.Spawned || !workshop.Visible) return;
        try { Observe(workshop); }
        catch (Exception exception)
        {
            Check("observer exception " + exception.GetType().Name + exception.Message, false, "Observer error: " + exception);
        }
    }

    void Observe(RedWorkshop ws)
    {
        var loaded = LoadedPart(ws);
        bool completed = loaded && ws.QAGuideDeviceCompleted && !ws.QADiagnosing;
        string currentResult = completed ? loaded.GetInstanceID() + ":" + ws.P.diagRuns : "";
        if (currentResult != resultKey) { resultKey = currentResult; resultSince = Time.unscaledTime; }
        var held = ws.AllItems.Where(i => i && i.Held).ToArray();
        var signature = ws.QAGuideTitle + "|" + ws.QAGuideDetail + "|" + Id(ws.QAGuideTarget) + "|" + Id(ws.QAGuideSecondaryTarget)
            + "|dest=" + Id(ws.QAGuideDestination) + "|loaded=" + Id(loaded ? loaded.transform : null) + ":" + completed
            + "|device-lid=" + (ws.QADeviceLid.value >= 70f) + ":" + (ws.QADeviceLid.value <= 8f)
            + "|hands=" + string.Join(",", held.Select(i => i.part))
            + "|shell=" + ws.QAShellLatches[0].Held + ws.QAShellLatches[1].Held
            + "|ring=" + ws.QARingGrips[0].Held + ws.QARingGrips[1].Held
            + "|carrier=" + ws.QACarrierHandles[0].isSelected + ws.QACarrierHandles[1].isSelected
            + "|core=" + ws.QACoreState + ":" + ws.P.coreCheckpoint;
        if (signature != pendingSignature) { pendingSignature = signature; pendingSince = Time.unscaledTime; return; }
        if (Time.unscaledTime - pendingSince < SettleSeconds || loaded && loaded.Moving) return;

        if (observed.Add(signature))
        {
            if(ws.P.frameLocked && ws.QADeviceLid.value>=99 && !ws.P.lidClosed)
            {
                CaptureOnce("07_reach_open_lids",ws);
                CaptureOnce("08_reach_lower_eye",ws);
            }
            if(ws.QAOnRepairPad(ws.Item(RedPart.Gyro)) && !ws.P.gyroRepaired)
                CaptureOnce("09_reach_gyro_parked",ws);
            records.AppendLine("\nSTATE " + ObservedStates + " @ " + Time.unscaledTime.ToString("F2") + "s | " + ws.QAGuideTitle);
            records.AppendLine("detail: " + ws.QAGuideDetail + " | count: " + ws.QAGuideCount);
            records.AppendLine("target: " + PathOf(ws.QAGuideTarget) + " | secondary: " + PathOf(ws.QAGuideSecondaryTarget)
                + " | destination: " + PathOf(ws.QAGuideDestination));
            CheckOccupiedInstrument(ws, loaded, signature);
            CheckHeldDestinations(ws, held, signature);
            CheckTwoHands(ws, signature);
            CheckText(ws);
            if (ws.P.frameDocked && !ws.P.frameLocked) CaptureOnce("01_assembly_preparation", ws);
            if (loaded && !ws.QADiagnosing && !completed) CaptureOnce("02_diagnostic_loaded", ws);
            if (completed) { CheckVerdict(ws, loaded, false); CaptureOnce("03_diagnostic_result", ws); }
            if (ws.CoreCarried)
            {
                covered.Add("core being carried");
                var expected = ws.P.coreCheckpoint < 0 ? ws.QAStands[0] : ws.P.coreCheckpoint == 0 ? ws.QAStands[1] : ws.QAPort;
                Check("core destination " + ws.P.coreCheckpoint, ws.QAGuideTarget == expected,
                    "Carried core points to the next checkpoint/port");
                CaptureOnce("06_core_transfer", ws);
            }
        }
        // Independent from the state dedupe: the exact same result must remain intelligible after the old lamp timer.
        if (completed && Time.unscaledTime - resultSince > 3.05f)
        {
            CheckVerdict(ws, loaded, true);
            if (!resultLateCaptured)
            {
                CaptureOnce("03_diagnostic_result", ws, true);
                resultLateCaptured = true;
            }
        }
    }

    void CheckOccupiedInstrument(RedWorkshop ws, RedGrabItem loaded, string state)
    {
        if (!loaded) return;
        covered.Add("occupied instrument before extraction");
        // Pointer identity is checked, not wording: a repair instruction must never target its nested control yet.
        var controls = new List<Transform>();
        switch ((RedPart)loaded.part)
        {
            case RedPart.Gyro: controls.AddRange(ws.QAGyroRings.Select(d => d.transform)); controls.Add(ws.QAGyroTwist.transform); break;
            case RedPart.Power: controls.AddRange(ws.QAPowerCollars.Select(d => d.transform)); controls.Add(ws.QAPowerLatch.transform); break;
            case RedPart.Cooling: controls.Add(ws.QACoolValve.transform); controls.Add(ws.QACoolPump.transform); break;
            case RedPart.Pressure: controls.AddRange(ws.QAPistons.Select(d => d.transform)); break;
            case RedPart.Ring: controls.AddRange(ws.QARingGrips.Select(d => d.transform)); break;
        }
        var repairTitles = new[] { "Настройте гироскоп", "Восстановите питание", "Зафиксируйте питание",
            "Откройте охлаждение", "Прокачайте охлаждение", "Выровняйте давление", "Восстановите кольцо" };
        Check("occupied " + state, !controls.Contains(ws.QAGuideTarget) && !repairTitles.Contains(ws.QAGuideTitle),
            "Occupied diagnostic device does not instruct repair before extraction");
        if (!ws.QAGuideDeviceCompleted && !ws.QADiagnosing)
            Check("readout untested " + state, ws.QADiagnosticResult == "НЕ ПРОВЕРЕНА",
                "Instrument does not manufacture a passed result before its current diagnostic run");
        if (ws.QAGuideDeviceCompleted && !ws.QADiagnosing && ws.QADeviceLid.value >= 70 && !ws.AllItems.Any(i => i && i.Held))
            Check("extract body " + state, ws.QAGuideTarget == loaded.transform && ws.QAGuideCursorLabel == "ЗА КОРПУС",
                "Extraction distinguishes whole-part body pickup from movable repair controls");
    }

    void CheckVerdict(RedWorkshop ws, RedGrabItem loaded, bool delayed)
    {
        covered.Add(delayed ? "diagnostic verdict after 3 seconds" : "diagnostic verdict");
        string text = (ws.QAGuideTitle + " " + ws.QAGuideDetail + " " + ws.QAGuideCount).ToLowerInvariant();
        // Rechecking a repaired part intentionally preserves its original P.diag; the latest device result is separate.
        var verdict = ws.QAGuideDiagnosticResult;
        Check("verdict " + loaded.part + ":" + ws.P.diagRuns + ":" + delayed, VerdictLegible(text, verdict),
            "Loaded " + RedWorkshop.Name((RedPart)loaded.part) + ": " + verdict + " has a readable verdict" + (delayed ? " after >3 seconds" : ""));
        Check("local verdict " + loaded.part + ":" + ws.P.diagRuns + ":" + delayed,
            VerdictLegible(ws.QADiagnosticResult.ToLowerInvariant(), verdict) && !string.IsNullOrWhiteSpace(ws.QADiagnosticPart),
            "Local instrument readout: " + ws.QADiagnosticPart + " / " + ws.QADiagnosticResult + (delayed ? " remains after >3 seconds" : ""));
    }

    static bool VerdictLegible(string text, RedDiag verdict) => verdict == RedDiag.Repairable ? text.Contains("ремонт")
        : verdict == RedDiag.Healthy ? text.Contains("исправ") && !text.Contains("неисправ")
        : verdict == RedDiag.Rejected && (text.Contains("непригод") || text.Contains("брак") || text.Contains("замен") || text.Contains("не подлежит"));

    void CheckHeldDestinations(RedWorkshop ws, RedGrabItem[] held, string state)
    {
        // Multi-part synthetic stray selections have no unambiguous primary instruction; report only a single held part.
        if (held.Length != 1) return;
        var item = held[0];
        var eligible = EligibleDestinations(ws, (RedPart)item.part).Where(t => t && t.gameObject.activeInHierarchy).ToArray();
        if (eligible.Length == 0) return;
        covered.Add("held part with eligible destination");
        Check("held destination " + state, ws.QAGuideDestination && eligible.Contains(ws.QAGuideDestination)
            && ws.QAGuideTarget == ws.QAGuideDestination,
            "Held " + item.label + " points to an eligible socket; expected one of " + string.Join(", ", eligible.Select(PathOf)));
        CaptureOnce("04_carried_part_destination", ws);
    }

    static IEnumerable<Transform> EligibleDestinations(RedWorkshop ws, RedPart part)
    {
        var p = ws.P;
        string socket = null;
        if (part == RedPart.Frame && !p.frameDocked) socket = "Frame dock";
        if (part == RedPart.Gyro && p.gyroRepaired && p.frameLocked && !p.lidClosed && !p.gyroInstalled) socket = "Gyro bay";
        if (p.gyroTwisted && !p.lidClosed && p.Repaired(part)
            && (part == RedPart.Power && !p.powerInstalled || part == RedPart.Cooling && !p.coolingInstalled || part == RedPart.Pressure && !p.pressureInstalled)) socket = "Cartridge " + part;
        if (part == RedPart.Ring && p.ringRepaired && p.lidClosed && p.preLatch.All(v => v) && !p.ringMounted) socket = "Ring seat";
        if (part == RedPart.Shell && !p.shellDocked) socket = "Shell cradle";
        if (p.diag[(int)RedPart.Ring] == RedDiag.Repairable)
        {
            if (part == RedPart.PinTriangle && !p.ringPins[0]) socket = "Pin hole Triangle";
            if (part == RedPart.PinCircle && !p.ringPins[1]) socket = "Pin hole Circle";
            if (part == RedPart.PinDiamond && !p.ringPins[2]) socket = "Pin hole Diamond";
        }
        if (socket != null && !ws.QASocketOccupied(socket)) yield return ws.QASocket(socket);
        bool diagnosable = part == RedPart.Gyro || part == RedPart.Power || part == RedPart.Cooling || part == RedPart.Pressure
            || part == RedPart.Ring || part == RedPart.Lens || part == RedPart.Burnt;
        if (diagnosable && ws.QADeviceLid.value >= 70 && !ws.QASocketOccupied("Diagnostic socket")
            && (p.diag[(int)part] == RedDiag.Unknown || p.Repaired(part))) yield return ws.QASocket("Diagnostic socket");
    }

    void CheckTwoHands(RedWorkshop ws, string state)
    {
        XRBaseInteractable[] pair = null;
        string task = "";
        if (ws.P.shellDocked && ws.P.clamps.All(v => v) && !ws.P.shellOpen)
        { pair = ws.QAShellLatches.Select(d => (XRBaseInteractable)d.Simple).ToArray(); task = "shell"; }
        else if (ws.P.shellOpen && !ws.P.coreInstalled)
        {
            // Return animation deliberately blocks capture; the missing-hand instruction resumes once it finishes.
            if (ws.QACoreState == "Returning")
            {
                Check("core returning " + state, ws.QAGuideTitle == "Ядро возвращается"
                    && !ws.QAGuideTarget && !ws.QAGuideSecondaryTarget,
                    "Returning core explicitly asks the player to wait, without premature pickup targets");
                return;
            }
            pair = ws.QACarrierHandles.Cast<XRBaseInteractable>().ToArray(); task = "carrier";
        }
        else if (ws.P.ringMounted && ws.P.lidPressed && ws.P.finalLatches >= 3 && !ws.P.ringTight)
        { pair = ws.QARingGrips.Select(d => (XRBaseInteractable)d.Simple).ToArray(); task = "ring"; }
        if (pair == null || pair.Count(h => h.isSelected) != 1) return;
        covered.Add("one of two handles held");
        var remaining = pair.First(h => !h.isSelected).transform;
        bool visible = ws.QAGuideTarget == remaining && ws.QAGuideCursorVisible
            || ws.QAGuideSecondaryTarget == remaining && ws.QAGuideSecondaryVisible;
        Check("one hand " + state, visible, task + ": remaining handle is still visibly cued after first grip (" + PathOf(remaining) + ")");
        CaptureOnce("05_remaining_hand_cue", ws);
    }

    void CheckText(RedWorkshop ws)
    {
        foreach (var text in ws.Root.GetComponentsInChildren<TMP_Text>(false))
        {
            if (!text.enabled || !text.gameObject.activeInHierarchy) continue;
            bool relevant = ws.QAStatusPanel && text.transform.IsChildOf(ws.QAStatusPanel)
                || ws.QACompletionPanel && text.transform.IsChildOf(ws.QACompletionPanel);
            for (var t = text.transform; !relevant && t && t != ws.Root; t = t.parent)
                relevant = t.name.IndexOf("locator", StringComparison.OrdinalIgnoreCase) >= 0 || t.name == "Diagnostic readout";
            if (!relevant) continue;
            covered.Add("relevant text layouts");
            text.ForceMeshUpdate();
            Check("text " + PathOf(text.transform) + ":" + text.text, !text.isTextOverflowing && !text.isTextTruncated,
                "Text fits: " + text.name + " | " + text.text.Replace('\n', ' '));
        }
    }

    void Check(string key, bool ok, string message)
    {
        if (!checkedKeys.Add(key)) return;
        if (ok) pass++; else fail++;
        records.AppendLine((ok ? "PASS " : "FAIL ") + message);
    }

    void CaptureOnce(string label, RedWorkshop ws, bool replace = false)
    {
        if (captures.ContainsKey(label) && !replace) return;
        var objects = new HashSet<GameObject>();
        foreach (var transform in ws.Root.GetComponentsInChildren<Transform>(true)) objects.Add(transform.gameObject);
        // A held part may currently be parented to an XRI attachment, outside Root, but still belongs to this workshop.
        foreach (var item in ws.AllItems.Where(i => i))
            foreach (var transform in item.GetComponentsInChildren<Transform>(true)) objects.Add(transform.gameObject);
        var layers = objects.ToDictionary(go => go, go => go.layer);
        var cameraObject = new GameObject("EditorOnly_AssemblyCaptureCamera") { hideFlags = HideFlags.HideAndDontSave };
        var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
        camera.nearClipPlane = .02f; camera.farClipPlane = 30; camera.fieldOfView = 73; camera.aspect = 16f / 9;
        camera.cullingMask = 1 << CaptureLayer; camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.105f, .13f, .16f);
        bool instrument = label.EndsWith("_instrument", StringComparison.Ordinal);
        var from = ws.Root.TransformPoint(instrument ? new Vector3(.7f, 1.3f, -.60f) : new Vector3(0, 1.62f, -1.25f));
        var toward = ws.Root.TransformPoint(instrument ? new Vector3(.30f, 1.0f, .02f) : new Vector3(0, 1.12f, .18f));
        if(label.StartsWith("07_reach") || label.StartsWith("08_reach") || label.StartsWith("09_reach"))
        {
            from=ws.Root.TransformPoint(new Vector3(0,label.StartsWith("08_")?1.45f:1.62f,-.9f));
            toward=ws.Root.TransformPoint(new Vector3(0,1.2f,.10f));
            camera.fieldOfView=82;
        }
        if (instrument) camera.fieldOfView = 45;
        camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(toward - from));
        const int width = 1920, height = 1080;
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        var previousRT = RenderTexture.active;
        var previousEye = ws.EditorGuidanceEye;
        Texture2D texture = null;
        try
        {
            foreach (var go in objects) if (go) go.layer = CaptureLayer;
            ws.EditorSetGuidanceEye(camera.transform);
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            var path = Path.Combine(ReviewRoot, "Outputs", label + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, texture.EncodeToPNG());
            captures[label] = path;
            records.AppendLine("CAPTURE " + label + " | " + ws.QAGuideTitle + " | " + path + (replace ? " (updated after >3s result dwell)" : ""));
        }
        finally
        {
            foreach (var pair in layers) if (pair.Key) pair.Key.layer = pair.Value;
            if (ws) ws.EditorSetGuidanceEye(previousEye);
            camera.targetTexture = null; RenderTexture.active = previousRT; RenderTexture.ReleaseTemporary(target);
            if (texture) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(cameraObject);
        }
        // A second view of the exact same earned state, with no simulation frame or input between images.
        if (label == "02_diagnostic_loaded" || label == "03_diagnostic_result")
            CaptureOnce(label + "_instrument", ws, replace);
    }

    static RedGrabItem LoadedPart(RedWorkshop ws)
    {
        var anchor = ws.QASocket("Diagnostic socket");
        if (!anchor || !ws.QASocketOccupied("Diagnostic socket")) return null;
        return anchor.GetComponentsInChildren<RedGrabItem>(false).FirstOrDefault(i => i && !i.Held);
    }
    static int Id(Transform value) => value ? value.GetInstanceID() : 0;
    static string PathOf(Transform value)
    {
        if (!value) return "(none)";
        var parts = new List<string>();
        for (var t = value; t; t = t.parent) parts.Add(t.name);
        parts.Reverse(); return string.Join("/", parts);
    }

    public string SaveReport()
    {
        var output = new StringBuilder(Summary + "\n");
        output.AppendLine("Passive observations of naturally earned states. No progress injection, selection, gameplay camera, global lights or floor changes.");
        output.AppendLine("Images: real runtime workshop, isolated layer-30 camera; solid Editor background is NOT headset passthrough. Original layers and guidance eye restored synchronously.");
        output.AppendLine("Limits: no headset comfort/hand-occlusion or frame-time validation; an unobserved category is NOT a pass.");
        foreach (var category in Coverage) output.AppendLine((covered.Contains(category) ? "OBSERVED " : "NOT OBSERVED ") + category);
        foreach (var capture in captures.OrderBy(c => c.Key)) output.AppendLine("IMAGE " + capture.Key + " " + capture.Value);
        output.Append(records);
        var path = Path.Combine(ReviewRoot, "QA", "assembly_observer.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, output.ToString());
        return Summary + "\n" + path + "\n" + output;
    }
}
#endif
