#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    static C3MonitorReviewObserver FindMonitorReviewObserver() => Resources.FindObjectsOfTypeAll<C3MonitorReviewObserver>()
        .Where(o => o && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded)
        .OrderByDescending(o => o.ObservedStates).FirstOrDefault();

    public static string C3MonitorWatch(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var existing = FindMonitorReviewObserver();
        if (existing) return "Already observing. " + existing.Summary;
        var observer = new GameObject("EditorOnly_MonitorReviewObserver") { hideFlags = HideFlags.DontSave }
            .AddComponent<C3MonitorReviewObserver>();
        observer.BeginRun(args);
        return "Passive monitor review started. No screen, progression, selection or lighting is changed. " + observer.Summary;
    }

    public static string C3MonitorReport(string args)
    {
        var observer = FindMonitorReviewObserver();
        return observer ? observer.SaveReport() : "Monitor observer not running; start C3MonitorWatch before a fresh non-fast C3QA.";
    }

    /// <summary>Optional filename label. Captures the currently earned presentation without changing screens.</summary>
    public static string C3MonitorShot(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var monitor = Object.FindFirstObjectByType<CapsuleMonitor>(FindObjectsInactive.Include);
        if (!monitor || !monitor.displayRoot || !monitor.displayRoot.gameObject.activeInHierarchy)
            return "REFUSED: no active monitor display";
        if (monitor.reality && monitor.reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: laboratory is hidden in Reality Mode; no visibility is forced";
        var label = string.IsNullOrWhiteSpace(args) ? "current_" + monitor.Current : args.Trim();
        return C3MonitorReviewCapture.Pair(monitor, label) + "\n" + C3MonitorReviewCapture.State(monitor);
    }

    /// <summary>Screen name only. Isolated visual fixture, never acceptance evidence; restart Play before QA.</summary>
    public static string C3MonitorPreview(string args)
        => C3MonitorSuitePreview(args);

    /// <summary>"Screen" or "Screen|label". Suite fixture captures are unique and do not overwrite past gates.</summary>
    public static string C3MonitorSuitePreview(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required; restart it after preview before acceptance QA";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running || FindMonitorReviewObserver())
            return "REFUSED: do not mix a visual fixture with an active QA run or monitor observer";
        var fields = (args ?? "").Split('|');
        if (!Enum.TryParse(fields[0].Trim(), true, out CapsuleMonitor.Screen screen) || !Enum.IsDefined(typeof(CapsuleMonitor.Screen), screen)
            || screen == CapsuleMonitor.Screen.Off)
            return "Use Idle, Diagnostic, AwaitPhase, Stabilize, Complete, Released or Delivered (fixture only).";
        var monitor = Object.FindFirstObjectByType<CapsuleMonitor>(FindObjectsInactive.Include);
        var director = Object.FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        if (!monitor || !monitor.displayRoot) return "REFUSED: monitor not bound";
        if (monitor.reality && monitor.reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: return to Laboratory before a fixture; hidden laboratory objects are not forced on";
        if (Enumerable.Range(0, 3).Any(i => monitor.SliderInteractable(i) && monitor.SliderInteractable(i).isSelected))
            return "REFUSED: release held monitor controls before the fixture";
        var previousScreen = monitor.Current;
        bool monitorEnabled = monitor.enabled, directorEnabled = director && director.enabled;
        var label = C3MonitorReviewCapture.UniqueLabel("FIXTURE_" + screen + (fields.Length > 1 ? "_" + fields[1] : ""));
        var report = new StringBuilder("VISUAL FIXTURE ONLY: " + screen + "\n");
        int pass = 0, fail = 0;
        void Check(string key, bool ok, string message) { if (ok) pass++; else fail++; report.AppendLine((ok ? "PASS " : "FAIL ") + message); }
        try
        {
            if (director) director.enabled = false;
            monitor.enabled = false;
            monitor.SetScreen(screen, true);
            C3MonitorSuiteValidation.Presentation(monitor, Check);
            var shots = C3MonitorReviewCapture.Pair(monitor, label);
            C3MonitorSuiteValidation.AtlasShader(monitor, Check);
            var path = System.IO.Path.Combine(C3MonitorReviewCapture.Root, "QA", label + "_fixture.txt");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.WriteAllText(path, "FIXTURE " + pass + " pass / " + fail + " fail\n" + report);
            return shots + "\nFIXTURE " + pass + " pass / " + fail + " fail | " + path
                + "\nFIXTURE ONLY: requested Screen, existing model values; not earned progression or release animation."
                + "\nPrevious screen and component enabled flags restored synchronously. STOP and restart Play before acceptance QA.";
        }
        finally
        {
            try { if (monitor) monitor.SetScreen(previousScreen, true); }
            finally
            {
                if (monitor) monitor.enabled = monitorEnabled;
                if (director) director.enabled = directorEnabled;
            }
        }
    }
}

/// <summary>Separate-camera renders only: no global lighting, scene-layer, visibility or player-camera changes.</summary>
static class C3MonitorReviewCapture
{
    internal static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261011-Cycle3-MonitorSuite"));
    internal static string UniqueLabel(string prefix) => Safe(prefix) + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")
        + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);

    internal static string State(CapsuleMonitor monitor)
    {
        var presenter = Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        var shown = monitor.Shown;
        return "Screen=" + monitor.Current + " | title=" + monitor.TitleText + " | action=" + monitor.ActionText
            + " | systems=" + string.Join(" / ", Enumerable.Range(0, 3).Select(monitor.SystemStatusText))
            + " | actual=" + shown.power.ToString("F2") + "/" + shown.cooling.ToString("F2") + "/" + shown.pressure.ToString("F2")
            + " | hold=" + monitor.Hold.ToString("F3") + " | committed=" + monitor.Committed
            + " | actual text=" + string.Join(" / ", Enumerable.Range(0, 3).Select(monitor.ActualValueText))
            + " | hold text=" + monitor.HoldText + " | hint=" + monitor.HintText + " | release text=" + monitor.ReleasePhaseText
            + " | detail=" + monitor.BodyText
            + " | release=" + (presenter ? presenter.Phase : "missing");
    }

    internal static string Pair(CapsuleMonitor monitor, string label)
    {
        label = Safe(label);
        var close = Shot(monitor, label + "_close", false);
        var context = Shot(monitor, label + "_context", true);
        var metadata = Path.Combine(Root, "Outputs", label + ".txt");
        File.WriteAllText(metadata, State(monitor) + "\nSame-frame close and context renders, existing scene lights and visibility.\n"
            + "Perspective cameras are not the XR player's actual eyes; headset legibility is not certified.\n" + close + "\n" + context);
        return "saved " + close + "\nsaved " + context;
    }

    internal static Vector3 CameraPosition(CapsuleMonitor monitor, bool context)
    {
        var display = monitor.displayRoot;
        float screenWidth = Mathf.Max(.1f, Mathf.Abs(display.lossyScale.x) * monitor.size.x);
        float screenHeight = Mathf.Max(.05f, Mathf.Abs(display.lossyScale.y) * monitor.size.y);
        float fov = context ? 57f : 43f;
        float fit = Mathf.Max(screenHeight * .5f, screenWidth * .5f / (16f / 9f))
            / Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
        float distance = fit * (context ? 2.15f : 1.16f);
        var position = display.position - display.forward * distance;
        if (context) position += display.right * (-screenWidth * .20f) + display.up * (screenHeight * .20f);
        return position;
    }

    static string Shot(CapsuleMonitor monitor, string label, bool context)
    {
        const int width = 1920, height = 1080;
        var display = monitor.displayRoot;
        var position = CameraPosition(monitor, context);
        var cameraObject = new GameObject("EditorOnly_MonitorReviewCamera") { hideFlags = HideFlags.HideAndDontSave };
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false; camera.fieldOfView = context ? 57f : 43f; camera.aspect = width / (float)height;
        camera.nearClipPlane = .015f; camera.farClipPlane = 80; camera.allowMSAA = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f, .025f, .03f);
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(display.position - position, display.up));
        var previousRT = RenderTexture.active;
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
        Texture2D texture = null;
        try
        {
            camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
            texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            var path = Path.Combine(Root, "Outputs", label + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, texture.EncodeToPNG());
            return path;
        }
        finally
        {
            camera.targetTexture = null; RenderTexture.active = previousRT; RenderTexture.ReleaseTemporary(target);
            if (texture) Object.DestroyImmediate(texture);
            Object.DestroyImmediate(cameraObject);
        }
    }

    static string Safe(string label)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(label.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
    }
}

/// <summary>Shared read-only suite assertions, usable by fixtures and the natural-state observer.</summary>
static class C3MonitorSuiteValidation
{
    internal static string Normalize(string value) => (value ?? "").Replace("\r", "").Replace("\n", " ");
    internal static TMP_Text[] VisibleTexts(CapsuleMonitor monitor) => monitor.displayRoot.GetComponentsInChildren<TMP_Text>(false)
        .Where(t => t && t.isActiveAndEnabled && t.color.a > .001f && !string.IsNullOrWhiteSpace(t.text)
            && (!t.GetComponent<Renderer>() || t.GetComponent<Renderer>().enabled)).ToArray();

    internal static void Presentation(CapsuleMonitor monitor, Action<string, bool, string> check)
    {
        var state = monitor.Current;
        var all = monitor.displayRoot.GetComponentsInChildren<Transform>(true);
        var atlas = all.FirstOrDefault(t => t.name == "Repair atlas · art review");
        var standard = all.FirstOrDefault(t => t.name == "Existing screen families");
        bool on = state != CapsuleMonitor.Screen.Off;
        check("atlas family " + state, atlas && atlas.gameObject.activeInHierarchy == (on && state != CapsuleMonitor.Screen.Stabilize),
            state + ": atlas family shown for non-instrument screens only (Off hides both).");
        check("instrument family " + state, standard && standard.gameObject.activeInHierarchy == (state == CapsuleMonitor.Screen.Stabilize),
            state + ": standard instrument family shown only for Stabilize.");
        if (!on) return;
        var texts = VisibleTexts(monitor);
        check("has visible labels " + state, texts.Length > 0, state + ": visible text nodes exist.");
        void Getter(string name, string value) => check("visible getter " + state + name + value,
            !string.IsNullOrWhiteSpace(value) && texts.Any(t => Normalize(t.text) == Normalize(value)),
            state + ": getter " + name + " resolves to a visible label: '" + Normalize(value) + "'.");
        Getter("TitleText", monitor.TitleText);
        if (state != CapsuleMonitor.Screen.Stabilize)
        {
            Getter("ActionText", monitor.ActionText);
            Getter("BodyText", monitor.BodyText);
            var status = Enumerable.Range(0, 3).Select(monitor.SystemStatusText).ToArray();
            foreach (var group in status.GroupBy(s => s))
                check("visible statuses " + state + group.Key, !string.IsNullOrWhiteSpace(group.Key)
                    && texts.Count(t => Normalize(t.text) == Normalize(group.Key)) >= group.Count(),
                    state + ": all " + group.Count() + " status getter(s) '" + group.Key + "' correspond to distinct visible labels.");
        }
        Text(monitor, check);
        AtlasShader(monitor, check);
    }

    internal static void Text(CapsuleMonitor monitor, Action<string, bool, string> check)
    {
        foreach (var text in VisibleTexts(monitor))
        {
            text.ForceMeshUpdate();
            string key = text.GetInstanceID() + "|" + text.text;
            check("text " + key, !text.isTextOverflowing && !text.isTextTruncated,
                "Visible text fits: " + text.name + " | " + Normalize(text.text));
            var printable = new StringBuilder();
            bool replaced = false;
            uint missingGlyph = TMP_Settings.missingGlyphCharacter == 0 ? 0x25A1u : (uint)TMP_Settings.missingGlyphCharacter;
            for (int i = 0; i < text.textInfo.characterCount; i++)
            {
                var c = text.textInfo.characterInfo[i];
                if (c.elementType != TMP_TextElementType.Character || c.index < 0 || c.index >= text.text.Length
                    || char.IsLowSurrogate(text.text[c.index])) continue;
                uint source = (uint)char.ConvertToUtf32(text.text, c.index);
                if (char.IsWhiteSpace(text.text[c.index]) || char.IsControl(text.text[c.index]) || source == 0x200B || source == 0xAD) continue;
                printable.Append(char.ConvertFromUtf32((int)source));
                if (c.textElement == null || c.isVisible && c.textElement.glyph == null
                    || (c.character == missingGlyph || c.character == 0x25A1 || c.character == '?') && c.character != source) replaced = true;
            }
            uint[] missing = null;
            bool glyphs = text.font && text.font.HasCharacters(printable.ToString(), out missing, true, false);
            check("glyph " + key, glyphs && !replaced, "Visible glyphs available: " + text.name + " | " + Normalize(text.text)
                + (missing != null && missing.Length > 0 ? " | missing=" + string.Join(",", missing.Select(c => "U+" + c.ToString("X4"))) : ""));
        }
    }

    internal static void AtlasShader(CapsuleMonitor monitor, Action<string, bool, string> check)
    {
        var shader = Resources.Load<Shader>("Cycle3/MonitorAtlas");
        check("atlas shader resource", shader && shader.name == "SpatialRift/MonitorAtlas", "Intended MonitorAtlas shader resource exists.");
        if (shader)
        {
            var messages = ShaderUtil.GetShaderMessages(shader);
            check("atlas shader errors", !ShaderUtil.ShaderHasError(shader)
                && !messages.Any(m => m.severity.ToString() == "Error"),
                "MonitorAtlas has no shader errors. " + string.Join(" | ", messages.Select(m => "[" + m.severity + "] " + m.message)));
            check("atlas shader support", shader.isSupported, "MonitorAtlas supported on current device " + SystemInfo.graphicsDeviceType + ".");
        }
        var cutaways = monitor.displayRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Machined cutaway").ToArray();
        check("atlas renderer count", cutaways.Length == 1, "Exactly one Machined cutaway renderer exists (" + cutaways.Length + ").");
        foreach (var renderer in cutaways)
            check("atlas source material " + monitor.Current, shader && renderer.sharedMaterials.Length > 0
                && renderer.sharedMaterials.All(m => m && m.shader == shader && m.shader.isSupported && m.passCount > 0
                    && !ShaderUtil.ShaderHasError(m.shader) && (!m.HasProperty("_AtlasPhaseDissolve") || m.GetFloat("_AtlasPhaseDissolve") < .5f)),
                "Laboratory cutaway uses intended error-free original atlas shader, not a fallback or phase clone.");
    }
}

/// <summary>Samples naturally earned states. The observer never calls SetScreen, SetSetpoint or any progress API.</summary>
[DefaultExecutionOrder(10000)]
public sealed class C3MonitorReviewObserver : MonoBehaviour
{
    static readonly string[] Expected = {
        "Diagnostic", "AwaitPhase", "Stabilize initial", "Stabilize holding", "Stabilize overpressure", "Complete ready",
        "release calm", "release lock 1", "release lock 2", "release lock 3", "release vent", "release slide", "release stabilise",
        "Released", "Delivered", "visible TMP layout", "slider eligibility", "actual and hold readouts",
        "frontal slider rays", "console-eye slider rays", "visible getter ownership", "atlas shader",
        "release phase wording", "atlas motion endpoints", "dissolve entry", "dissolve hidden", "dissolve return", "dissolve materials restored", "dissolve clipping progress"
    };
    readonly HashSet<string> covered = new HashSet<string>();
    readonly HashSet<string> states = new HashSet<string>();
    readonly HashSet<string> checks = new HashSet<string>();
    readonly HashSet<string> captures = new HashSet<string>();
    readonly HashSet<string> rayChecks = new HashSet<string>();
    readonly StringBuilder records = new StringBuilder();
    string runLabel;
    string signature = "", previousScreen = "";
    float stableSince, screenSince, nextTextCheck;
    int pass, fail;

    readonly Dictionary<Renderer, Material[]> dissolveOriginals = new Dictionary<Renderer, Material[]>();
    readonly Dictionary<Renderer, bool> dissolveRendererEnabled = new Dictionary<Renderer, bool>();
    RealityShiftController.RealityLayer previousLayer = RealityShiftController.RealityLayer.Laboratory;
    float layerSince, transitionRadiusMin = float.PositiveInfinity, transitionRadiusMax = float.NegativeInfinity;
    bool dissolveCycle;
    int transitionSamples;

    public void BeginRun(string label)
    {
        runLabel = C3MonitorReviewCapture.UniqueLabel(string.IsNullOrWhiteSpace(label) ? "natural" : label.Trim());
        records.AppendLine("RUN " + runLabel);
    }

    public int ObservedStates => states.Count;
    public string Summary => "MONITOR OBSERVER: " + states.Count + " stable states / " + pass + " pass / " + fail
        + " fail / " + covered.Count + "/" + Expected.Length + " categories / " + captures.Count + " capture pairs";

    void LateUpdate()
    {
        var monitor = Object.FindFirstObjectByType<CapsuleMonitor>(FindObjectsInactive.Include);
        if (!monitor || !monitor.displayRoot) return;
        try { Observe(monitor); }
        catch (Exception exception) { Check("observer exception " + exception, false, "Observer exception: " + exception); }
    }

    void Observe(CapsuleMonitor monitor)
    {
        var presenter = Object.FindFirstObjectByType<CapsuleLabPresenter>(FindObjectsInactive.Include);
        bool labVisible = !monitor.reality || monitor.reality.Layer == RealityShiftController.RealityLayer.Laboratory;
        ObserveDissolve(monitor);
        var phase = presenter && presenter.ReleaseRunning ? presenter.Phase : "idle";
        string screen = monitor.Current.ToString();
        if (previousScreen != screen) { previousScreen = screen; screenSince = Time.unscaledTime; }
        string next = screen + "|committed=" + monitor.Committed + "|layer=" + (monitor.reality ? monitor.reality.Layer.ToString() : "none") + "|phase=" + phase
            + "|hold=" + (monitor.Hold > .3f) + "|overpressure=" + monitor.Shown.Overpressure
            + "|presentation=" + monitor.TitleText + "|" + monitor.ActionText + "|" + monitor.BodyText;
        if (next != signature) { signature = next; stableSince = Time.unscaledTime; return; }
        // Finish the monitor/director update frame before assertions, including each short lock phase.
        if (Time.unscaledTime - stableSince < .12f) return;
        if (states.Add(next))
        {
            records.AppendLine("\nSTATE " + states.Count + " @ " + Time.unscaledTime.ToString("F2") + "s | " + C3MonitorReviewCapture.State(monitor));
            CheckSliders(monitor, next);
            if (labVisible && (!monitor.reality || !monitor.reality.dissolve || !monitor.reality.dissolve.Hidden))
            {
                C3MonitorSuiteValidation.Presentation(monitor, Check);
                if (monitor.Current != CapsuleMonitor.Screen.Off) { covered.Add("visible getter ownership"); covered.Add("atlas shader"); }
            }
        }
        if (!labVisible || !monitor.displayRoot.gameObject.activeInHierarchy || monitor.Current == CapsuleMonitor.Screen.Off) return;
        CheckAtlasMotion(monitor, presenter);
        if (Time.unscaledTime >= nextTextCheck) { nextTextCheck = Time.unscaledTime + .3f; CheckText(monitor); }
        switch (monitor.Current)
        {
            case CapsuleMonitor.Screen.Diagnostic:
                if (Time.unscaledTime - screenSince >= .6f) Capture(monitor, "Diagnostic", "01_diagnostic");
                break;
            case CapsuleMonitor.Screen.AwaitPhase:
                Check("unavailable statuses", Enumerable.Range(0, 3).All(i => monitor.SystemStatusText(i) == "Недоступно"),
                    "Damaged monitor honestly reports all three systems unavailable: " + string.Join(" / ", Enumerable.Range(0, 3).Select(monitor.SystemStatusText)));
                Capture(monitor, "AwaitPhase", "02_repair_required");
                break;
            case CapsuleMonitor.Screen.Stabilize:
                Capture(monitor, "Stabilize initial", "03_stabilize_initial");
                Check("hold bounds", monitor.Hold >= 0 && monitor.Hold <= CapsuleStabilizationModel.HoldSeconds + .001f,
                    "Hold remains within the four-second model bounds");
                CheckReadouts(monitor);
                if (!Enumerable.Range(0, 3).Any(i => monitor.SliderInteractable(i) && monitor.SliderInteractable(i).isSelected)) CheckSliderRays(monitor);
                if (monitor.Hold > .3f) Capture(monitor, "Stabilize holding", "04_stabilize_holding");
                if (monitor.Shown.Overpressure) Capture(monitor, "Stabilize overpressure", "05_stabilize_overpressure");
                break;
            case CapsuleMonitor.Screen.Complete:
                if (presenter && presenter.ReleaseRunning)
                {
                    CheckReleasePhase(monitor, phase);
                    Capture(monitor, "release " + phase, "07_release_" + phase);
                }
                else Capture(monitor, "Complete ready", "06_release_ready");
                break;
            case CapsuleMonitor.Screen.Released:
                Capture(monitor, "Released", "08_released");
                break;
            case CapsuleMonitor.Screen.Delivered:
                Capture(monitor, "Delivered", "09_delivered");
                break;
        }
    }

    void CheckSliders(CapsuleMonitor monitor, string state)
    {
        covered.Add("slider eligibility");
        bool expected = monitor.Current == CapsuleMonitor.Screen.Stabilize && !monitor.Committed
            && (!monitor.reality || monitor.reality.Layer == RealityShiftController.RealityLayer.Laboratory);
        for (int i = 0; i < 3; i++)
        {
            var slider = monitor.SliderInteractable(i);
            Check("slider " + i + " " + state, slider && slider.enabled == expected,
                "Slider " + i + " component enabled only for uncommitted Stabilize (expected " + expected + ")");
            if (slider && !expected)
                Check("slider inactive colliders " + i + " " + state,
                    slider.colliders.All(c => !c || !c.enabled || !c.gameObject.activeInHierarchy),
                    "Inactive slider " + i + " does not leave enabled, active ray-blocking colliders");
        }
    }

    void CheckText(CapsuleMonitor monitor)
    {
        if (C3MonitorSuiteValidation.VisibleTexts(monitor).Length > 0) covered.Add("visible TMP layout");
        C3MonitorSuiteValidation.Text(monitor, Check);
    }

    void CheckReadouts(CapsuleMonitor monitor)
    {
        covered.Add("actual and hold readouts");
        var actual = new[] { monitor.Shown.power, monitor.Shown.cooling, monitor.Shown.pressure };
        for (int i = 0; i < 3; i++)
        {
            string expected = Mathf.RoundToInt(actual[i]).ToString();
            Check("actual " + i + "|" + monitor.ActualValueText(i) + "|" + expected, monitor.ActualValueText(i) == expected,
                "Measured readout " + i + " matches Shown, not setpoint: '" + monitor.ActualValueText(i) + "', expected " + expected);
        }
        string hold = monitor.Hold.ToString("0.0", CultureInfo.CurrentCulture);
        string goal = CapsuleStabilizationModel.HoldSeconds.ToString("0.0", CultureInfo.CurrentCulture);
        Check("hold readout " + monitor.HoldText + "|" + hold,
            monitor.HoldText.Contains(hold) && monitor.HoldText.Contains(goal),
            "Hold readout contains the current accumulated duration and four-second goal: " + monitor.HoldText);
        if (monitor.Shown.Overpressure)
            Check("pressure hint " + monitor.HintText, monitor.HintText.IndexOf("давлен", StringComparison.OrdinalIgnoreCase) >= 0,
                "Overpressure is explicit in the current hint: " + monitor.HintText);
    }

    void CheckReleasePhase(CapsuleMonitor monitor, string phase)
    {
        string text = (monitor.TitleText + " " + monitor.ActionText + " " + monitor.BodyText).ToLowerInvariant();
        bool matches = phase == "calm" ? text.Contains("гироскоп") || text.Contains("останов") || text.Contains("успоко")
            : phase.StartsWith("lock ", StringComparison.Ordinal) ? text.Contains("зам") && text.Contains(phase.Substring(5))
            : phase == "vent" ? text.Contains("давлен") || text.Contains("сброс")
            : phase == "slide" ? text.Contains("оболоч") || text.Contains("отвод")
            : phase == "stabilise" ? text.Contains("оскол") || text.Contains("подготов")
            : phase == "confirm" && (text.Contains("принят") || text.Contains("команд"));
        covered.Add("release phase wording");
        Check("release words " + phase + "|" + text, matches, "Live release phase " + phase + " is named by visible getters: " + text);
        Check("release no repeated command " + phase, !monitor.ActionText.Contains("Перейдите") && !monitor.HintText.Contains("Удерживайте кнопку"),
            "Release " + phase + " does not keep asking for the command already accepted.");
    }

    void CheckAtlasMotion(CapsuleMonitor monitor, CapsuleLabPresenter presenter)
    {
        if (monitor.Current == CapsuleMonitor.Screen.Stabilize) return;
        var bolts = Enumerable.Range(0, 3).Select(monitor.AtlasBoltFraction).ToArray();
        float shell = monitor.AtlasShellFraction;
        Check("atlas fraction bounds", !float.IsNaN(shell) && shell >= -.001f && shell <= 1.001f
            && bolts.All(f => !float.IsNaN(f) && f >= -.001f && f <= 1.001f),
            "Real-view atlas shell/bolt fractions remain normalized.");
        if (monitor.Current == CapsuleMonitor.Screen.Complete && presenter && !presenter.ReleaseRunning)
        {
            covered.Add("atlas motion endpoints");
            Check("atlas closed endpoint", shell < .02f && bolts.All(f => f < .02f),
                "Settled release-ready atlas matches the closed shell and engaged bolts.");
        }
        if (monitor.Current == CapsuleMonitor.Screen.Released || monitor.Current == CapsuleMonitor.Screen.Delivered)
        {
            covered.Add("atlas motion endpoints");
            Check("atlas open endpoint", shell > .98f && bolts.All(f => f > .98f),
                "Settled released atlas matches the fully shifted shell and all retracted bolts.");
        }
    }

    void ObserveDissolve(CapsuleMonitor monitor)
    {
        var reality = monitor.reality;
        if (!reality || !reality.dissolve) return;
        var layer = reality.Layer;
        if (monitor.Current == CapsuleMonitor.Screen.Off && !dissolveCycle) { previousLayer = layer; return; }
        if (layer != previousLayer)
        {
            bool wasTransition = previousLayer == RealityShiftController.RealityLayer.TransitionToReality
                || previousLayer == RealityShiftController.RealityLayer.TransitionToLaboratory;
            if (wasTransition)
            {
                records.AppendLine("DISSOLVE radius " + previousLayer + " min=" + transitionRadiusMin.ToString("F3")
                    + " max=" + transitionRadiusMax.ToString("F3") + " samples=" + transitionSamples);
                if (transitionSamples >= 2)
                {
                    covered.Add("dissolve clipping progress");
                    Check("dissolve radius moves " + reality.TransitionCount + previousLayer,
                        transitionRadiusMax - transitionRadiusMin > .001f, "Global clipping radius advanced during " + previousLayer + ".");
                }
                else records.AppendLine("NOT OBSERVED enough frames to certify clipping progress in " + previousLayer + ".");
            }
            records.AppendLine("DISSOLVE " + previousLayer + " -> " + layer + " @ " + Time.unscaledTime.ToString("F2"));
            previousLayer = layer; layerSince = Time.unscaledTime;
            transitionRadiusMin = float.PositiveInfinity; transitionRadiusMax = float.NegativeInfinity; transitionSamples = 0;
        }
        if (layer == RealityShiftController.RealityLayer.Laboratory)
        {
            if (dissolveCycle)
            {
                if (dissolveOriginals.Count > 0)
                {
                    covered.Add("dissolve materials restored");
                    foreach (var pair in dissolveOriginals)
                    {
                        int rendererId = pair.Key ? pair.Key.GetInstanceID() : 0;
                        Check("restored material " + reality.TransitionCount + rendererId,
                            pair.Key && pair.Key.sharedMaterials.SequenceEqual(pair.Value),
                            "Exact original monitor materials restored: " + (pair.Key ? PathOf(pair.Key.transform) : "missing renderer"));
                        Check("restored enabled " + reality.TransitionCount + rendererId,
                            pair.Key && pair.Key.enabled == dissolveRendererEnabled[pair.Key],
                            "Original renderer-enabled state restored: " + (pair.Key ? pair.Key.name : "missing renderer"));
                    }
                    Check("dissolve no longer hidden " + reality.TransitionCount, !reality.dissolve.Hidden,
                        "Dissolve reports visible after returning to laboratory.");
                    C3MonitorSuiteValidation.AtlasShader(monitor, Check);
                    Capture(monitor, "dissolve materials restored", "12_dissolve_restored");
                }
                else records.AppendLine("NOT OBSERVED pre-shift materials; restoration identity cannot be certified.");
                dissolveCycle = false;
                dissolveOriginals.Clear(); dissolveRendererEnabled.Clear();
            }
            if (dissolveOriginals.Count == 0 && !reality.dissolve.Hidden)
                foreach (var renderer in monitor.displayRoot.GetComponentsInChildren<Renderer>(true))
                { dissolveOriginals[renderer] = renderer.sharedMaterials; dissolveRendererEnabled[renderer] = renderer.enabled; }
            return;
        }

        dissolveCycle = true;
        if (layer == RealityShiftController.RealityLayer.Reality)
        {
            if (Time.unscaledTime - layerSince < .12f) return;
            covered.Add("dissolve hidden");
            Check("monitor renderers hidden " + reality.TransitionCount,
                reality.dissolve.Hidden && monitor.displayRoot.GetComponentsInChildren<Renderer>(true).All(r => !r.enabled),
                "Settled Reality hides every monitor renderer, including the custom atlas.");
            Check("monitor colliders hidden " + reality.TransitionCount,
                monitor.displayRoot.GetComponentsInChildren<Collider>(true).All(c => !c.enabled || !c.gameObject.activeInHierarchy),
                "Settled Reality leaves no active monitor collider.");
            return;
        }

        float radius = Shader.GetGlobalFloat("_RiftPhaseRadius");
        var origin = Shader.GetGlobalVector("_RiftPhaseOrigin");
        bool finite = !float.IsNaN(radius) && !float.IsInfinity(radius)
            && !float.IsNaN(origin.x) && !float.IsInfinity(origin.x)
            && !float.IsNaN(origin.y) && !float.IsInfinity(origin.y)
            && !float.IsNaN(origin.z) && !float.IsInfinity(origin.z);
        Check("dissolve finite " + reality.TransitionCount, finite, "Dissolve origin and clipping radius are finite.");
        if (finite) { transitionRadiusMin = Mathf.Min(transitionRadiusMin, radius); transitionRadiusMax = Mathf.Max(transitionRadiusMax, radius); transitionSamples++; }
        string category = layer == RealityShiftController.RealityLayer.TransitionToReality ? "dissolve entry" : "dissolve return";
        covered.Add(category);
        var expectedShader = Resources.Load<Shader>("Cycle3/MonitorAtlas");
        foreach (var renderer in monitor.displayRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Machined cutaway"))
        {
            var phaseMaterials = renderer.sharedMaterials;
            Check("atlas phase shader " + reality.TransitionCount, expectedShader && phaseMaterials.Length > 0
                && phaseMaterials.All(m => m && m.shader == expectedShader && m.HasProperty("_AtlasPhaseDissolve")
                    && m.GetFloat("_AtlasPhaseDissolve") > .5f && m.shader.isSupported && !ShaderUtil.ShaderHasError(m.shader)
                    && !ShaderUtil.GetShaderMessages(m.shader).Any(message => message.severity.ToString() == "Error")),
                category + ": atlas keeps its vertex-color shader on an enabled phase-dissolve material.");
            if (dissolveOriginals.TryGetValue(renderer, out var originals))
                Check("atlas phase clone " + reality.TransitionCount,
                    phaseMaterials.All(material => !originals.Contains(material)),
                    category + ": atlas phase materials are distinct clones, not mutations of source materials.");
        }
        if (Time.unscaledTime - layerSince >= .12f)
            Capture(monitor, category, layer == RealityShiftController.RealityLayer.TransitionToReality ? "10_dissolve_entry" : "11_dissolve_return");
    }

    void CheckSliderRays(CapsuleMonitor monitor)
    {
        var hands = Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(h => h.isActiveAndEnabled && h.enableFarCasting && h.farInteractionCaster is CurveInteractionCaster).ToArray();
        if (hands.Length == 0) return; // No invented interactor/filter settings; missing coverage remains visible in report.
        var front = C3MonitorReviewCapture.CameraPosition(monitor, false);
        ProbeSliderRays(monitor, front, "frontal", hands);
        var eye = Camera.main;
        if (!eye) return;
        var offset = eye.transform.position - monitor.displayRoot.position;
        float normal = -Vector3.Dot(offset, monitor.displayRoot.forward);
        float side = Mathf.Abs(Vector3.Dot(offset, monitor.displayRoot.right));
        float vertical = Mathf.Abs(Vector3.Dot(offset, monitor.displayRoot.up));
        bool consoleEye = normal > .2f && normal < 2.25f && side < normal * 1.25f && vertical < normal;
        if (consoleEye) ProbeSliderRays(monitor, eye.transform.position, "console-eye", hands);
        else if (rayChecks.Add("eye outside console"))
            records.AppendLine("NOT SAMPLED console-eye rays: actual Camera.main was outside the monitor-facing console region at "
                + eye.transform.position.ToString("F3") + "; waiting for a suitable natural player pose, not counted as a failure.");
    }

    void ProbeSliderRays(CapsuleMonitor monitor, Vector3 origin, string source, NearFarInteractor[] hands)
    {
        // Run once per physical hand's filter configuration and camera source, while none of the sliders is held.
        foreach (var hand in hands)
        {
            var caster = (CurveInteractionCaster)hand.farInteractionCaster;
            string key = source + ":" + hand.GetInstanceID() + ":" + caster.raycastMask.value + ":" + caster.raycastTriggerInteraction;
            if (!rayChecks.Add(key)) continue;
            covered.Add(source == "frontal" ? "frontal slider rays" : "console-eye slider rays");
            records.AppendLine("RAY SAMPLES " + source + " origin=" + origin.ToString("F3") + " using " + PathOf(hand.transform)
                + " physics mask=" + caster.raycastMask.value + " trigger=" + caster.raycastTriggerInteraction
                + " actual caster=" + caster.hitDetectionType + "; straight physics rays, not a replay of its curve/cone/snap-volume filters.");
            for (int i = 0; i < 3; i++)
            {
                var slider = monitor.SliderInteractable(i);
                if (!slider) { Check("ray missing " + key + i, false, "Missing slider " + i); continue; }
                var manager = slider.interactionManager;
                Check("interaction layers " + key + i, (hand.interactionLayers.value & slider.interactionLayers.value) != 0,
                    source + " slider " + i + " shares an interaction layer with " + hand.name);
                foreach (float value in new[] { .1f, .5f, .9f })
                {
                    Vector3 target = monitor.SliderWorldPoint(i, value);
                    var ray = new Ray(origin, (target - origin).normalized);
                    float distance = Vector3.Distance(origin, target) + .06f;
                    bool intersectsOwn = slider.colliders.Any(c => c && c.enabled && c.gameObject.activeInHierarchy && c.Raycast(ray, out _, distance));
                    var hits = Physics.RaycastAll(ray, distance, caster.raycastMask, caster.raycastTriggerInteraction)
                        .Where(h => h.collider && h.collider.enabled && h.collider.gameObject.activeInHierarchy).OrderBy(h => h.distance).ToArray();
                    var first = hits.Length > 0 ? hits[0].collider : null;
                    bool owned = first && manager && manager.TryGetInteractableForCollider(first, out var owner) && ReferenceEquals(owner, slider);
                    string firstOwner = "none";
                    if (first && manager && manager.TryGetInteractableForCollider(first, out var registered)) firstOwner = PathOf(registered.transform);
                    string detail = source + " slider=" + i + " sample=" + value.ToString("F1") + " own collider intersects=" + intersectsOwn
                        + " first=" + (first ? PathOf(first.transform) : "none") + " owner=" + firstOwner;
                    Check("ray " + key + i + ":" + value, intersectsOwn && owned, detail);
                    // Full-scene diagnostics also expose a nearer collider excluded by the actual hand's physics filter.
                    var all = Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance).ToArray();
                    if (all.Length > 0 && all[0].collider != first)
                        records.AppendLine("  FILTERED OUT nearest all-layer hit: " + PathOf(all[0].collider.transform)
                            + " layer=" + all[0].collider.gameObject.layer + " trigger=" + all[0].collider.isTrigger);
                }
            }
        }
    }

    void Capture(CapsuleMonitor monitor, string category, string name)
    {
        covered.Add(category);
        if (captures.Contains(name)) return;
        if (string.IsNullOrEmpty(runLabel)) BeginRun("");
        var paths = C3MonitorReviewCapture.Pair(monitor, runLabel + "_" + name);
        captures.Add(name);
        records.AppendLine("CAPTURE " + category + "\n" + paths);
        if (!monitor.reality || monitor.reality.Layer == RealityShiftController.RealityLayer.Laboratory)
            C3MonitorSuiteValidation.AtlasShader(monitor, Check);
    }

    void Check(string key, bool ok, string message)
    {
        // An earlier pass must not suppress a later failure of a repeatedly sampled invariant.
        if (!checks.Add(key + "|ok=" + ok)) return;
        if (ok) pass++; else fail++;
        records.AppendLine((ok ? "PASS " : "FAIL ") + message);
    }

    static string PathOf(Transform transform)
    {
        var names = new List<string>();
        for (var t = transform; t; t = t.parent) names.Add(t.name);
        names.Reverse(); return string.Join("/", names);
    }

    public string SaveReport()
    {
        var report = new StringBuilder();
        report.AppendLine(Summary);
        report.AppendLine("Passive naturally-earned monitor states only. Watcher never changes screens, values, gameplay selections or progression.");
        report.AppendLine("Start before a fresh full non-fast C3QA. Fixture previews do not certify any coverage.");
        report.AppendLine("Screens use more enum values than the four presentation families: diagnosis / repair / stabilization / release.");
        report.AppendLine("Release confirm is synchronous (no yielded frame), so it is not an expected screenshot category.");
        report.AppendLine("Actual number strings are compared to rounded Shown; hold text is compared to accumulated model time. Release phase text is logged alongside the presenter phase.");
        report.AppendLine("Atlas family visibility, actual visible getter ownership, glyph coverage and shader errors are checked. Atlas phase clones/flags, global clip progress, hidden renderers and exact material restoration are passively observed.");
        report.AppendLine("The existing synthetic driver manually selects slider interactables and overrides their input ray: it tests drag math, not first-hit XR aiming.");
        report.AppendLine("Additional passive first-hit rays cover slider 10/50/90% from fitted frontal camera and actual Camera.main only when in front of the console.");
        report.AppendLine("Ray samples use each active NearFar hand's physics mask/trigger query and real XRI collider owner. They do not reproduce cone/sphere curves, custom target filters, snap volumes, or current hand pose.");
        report.AppendLine("No headset pixel-density, stereo, passthrough, controller occlusion, frame-time, or XR-ray usability certification.");
        foreach (var category in Expected) report.AppendLine((covered.Contains(category) ? "OBSERVED " : "NOT OBSERVED ") + category);
        report.Append(records);
        var path = Path.Combine(C3MonitorReviewCapture.Root, "QA", "monitor_observer.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, report.ToString());
        if (string.IsNullOrEmpty(runLabel)) BeginRun("");
        var runPath = Path.Combine(C3MonitorReviewCapture.Root, "QA", runLabel + "_observer.txt");
        File.WriteAllText(runPath, report.ToString());
        return report + "\nSaved " + path + "\nSaved run-specific report " + runPath;
    }
}
#endif
