#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class SpatialRiftBridgeCommands
{
    /// <summary>Optional review label. Isolated AwaitPhase art fixture; never acceptance/progression evidence.</summary>
    public static string C3MonitorArtPreview(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required; restart Play after the art fixture before acceptance QA.";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running || C3MonitorArtReview.HasObserver())
            return "REFUSED: do not run a visual fixture alongside QA or a passive QA observer.";
        var monitor = Object.FindFirstObjectByType<CapsuleMonitor>(FindObjectsInactive.Include);
        var director = Object.FindFirstObjectByType<RedCycleDirector>(FindObjectsInactive.Include);
        if (!monitor || !monitor.displayRoot) return "REFUSED: monitor display is not bound.";
        if (monitor.reality && monitor.reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: return to Laboratory first; this fixture does not force hidden laboratory objects visible.";
        if (Enumerable.Range(0, 3).Any(i => monitor.SliderInteractable(i) && monitor.SliderInteractable(i).isSelected))
            return "REFUSED: release the selected monitor control before a synchronous visual fixture.";

        var label = C3MonitorArtReview.UniqueLabel(args);
        var review = new C3MonitorArtReview(label);
        var previousScreen = monitor.Current;
        bool monitorEnabled = monitor.enabled, directorEnabled = director && director.enabled;
        string before = C3MonitorArtReview.ProgressSnapshot(monitor);
        try
        {
            if (director) director.enabled = false;
            monitor.enabled = false;
            monitor.SetScreen(CapsuleMonitor.Screen.AwaitPhase, true);
            review.ValidateAwaitPhase(monitor, "initial");
            review.Capture(monitor);
            review.CheckRoundTrips(monitor);
        }
        catch (Exception exception)
        {
            review.Check(false, "Fixture error: " + exception);
        }
        finally
        {
            try { if (monitor) monitor.SetScreen(previousScreen, true); }
            catch (Exception exception) { review.Check(false, "Screen restoration error: " + exception); }
            finally
            {
                if (monitor) monitor.enabled = monitorEnabled;
                if (director) director.enabled = directorEnabled;
            }
            review.Check(monitor && monitor.Current == previousScreen && monitor.enabled == monitorEnabled
                && (!director || director.enabled == directorEnabled), "Previous screen and enabled flags restored.");
            review.Check(monitor && before == C3MonitorArtReview.ProgressSnapshot(monitor),
                "Lab/workshop progress, capsule checkpoint and monitor commit state unchanged by fixture.");
        }
        return review.Save();
    }
}

/// <summary>Editor-only checks and copies. Does not modify scene assets, lights, progression or existing screenshots.</summary>
sealed class C3MonitorArtReview
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261011-Cycle3-MonitorArt"));
    readonly string label;
    readonly StringBuilder records = new StringBuilder();
    readonly List<string> outputs = new List<string>();
    int pass, fail;

    internal C3MonitorArtReview(string label)
    {
        this.label = label;
        records.AppendLine("MONITOR ART FIXTURE: " + label);
        records.AppendLine("AwaitPhase visual fixture only; director and monitor updates disabled synchronously, then restored.");
        records.AppendLine("No scene save, progression injection, light changes, camera rig changes or replacement of earlier captures.");
    }

    internal static bool HasObserver() => Resources.FindObjectsOfTypeAll<MonoBehaviour>().Any(o => o
        && o.gameObject.scene.IsValid() && o.gameObject.scene.isLoaded
        && (o is C3MonitorReviewObserver || o is C3AssemblyReviewObserver || o is C3TargetingAuditObserver));

    internal static string UniqueLabel(string requested)
    {
        string value = string.IsNullOrWhiteSpace(requested) ? "await_phase" : requested.Trim();
        var invalid = Path.GetInvalidFileNameChars();
        value = new string(value.Take(64).Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
        return "ART_" + value + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 10);
    }

    internal static string ProgressSnapshot(CapsuleMonitor monitor) => JsonUtility.ToJson(RedCycleSession.Lab)
        + "|" + JsonUtility.ToJson(RedCycleSession.Workshop)
        + "|" + (monitor.capsule ? monitor.capsule.CheckpointState.ToString() : "no capsule")
        + "|" + monitor.Committed + "|" + monitor.CommitCount;

    internal void Check(bool ok, string message)
    {
        if (ok) pass++; else fail++;
        records.AppendLine((ok ? "PASS " : "FAIL ") + message);
    }

    internal void Capture(CapsuleMonitor monitor)
    {
        // Existing render helper owns camera/RT cleanup and produces a unique new pair, never an old review label.
        records.AppendLine(C3MonitorReviewCapture.Pair(monitor, label));
        var destination = Path.Combine(Root, "Outputs");
        Directory.CreateDirectory(destination);
        foreach (string suffix in new[] { "_close.png", "_context.png", ".txt" })
        {
            string filename = label + suffix;
            string source = Path.Combine(C3MonitorReviewCapture.Root, "Outputs", filename);
            string target = Path.Combine(destination, filename);
            File.Copy(source, target, false);
            outputs.Add(target);
            records.AppendLine("ARCHIVED " + target);
        }
        records.AppendLine("Original uniquely named source captures retained; archive copy uses overwrite=false.");
    }

    internal void ValidateAwaitPhase(CapsuleMonitor monitor, string stage)
    {
        Check(monitor.Current == CapsuleMonitor.Screen.AwaitPhase && monitor.displayRoot.gameObject.activeInHierarchy,
            stage + ": AwaitPhase display is active.");
        CheckFamilyVisibility(monitor, CapsuleMonitor.Screen.AwaitPhase, stage);
        ValidateAtlasShader(monitor, stage);
        var texts = VisibleTexts(monitor);
        Check(texts.Length > 0, stage + ": at least one visible monitor TMP label exists.");
        foreach (var text in texts) ValidateText(text, stage);
        CheckGetter(texts, "TitleText", monitor.TitleText, stage);
        CheckGetter(texts, "ActionText", monitor.ActionText, stage);
        CheckGetter(texts, "BodyText", monitor.BodyText, stage);
        var statuses = Enumerable.Range(0, 3).Select(monitor.SystemStatusText).ToArray();
        Check(statuses.All(s => s == "Недоступно"), stage + ": three unavailable system getters are honest: " + string.Join(" / ", statuses));
        foreach (var group in statuses.GroupBy(s => s))
            Check(!string.IsNullOrEmpty(group.Key) && texts.Count(t => t.text == group.Key) >= group.Count(),
                stage + ": status getters map to at least " + group.Count() + " distinct visible TMP nodes: '" + group.Key + "'.");
        CheckNoSliders(monitor, stage);
        records.AppendLine("STATE " + stage + " | " + C3MonitorReviewCapture.State(monitor));
    }

    void CheckGetter(TMP_Text[] texts, string name, string value, string stage)
    {
        var matches = texts.Where(t => Normalize(t.text) == Normalize(value)).ToArray();
        Check(!string.IsNullOrWhiteSpace(value) && matches.Length > 0,
            stage + ": " + name + " is the actual visible text: '" + value + "' | " + string.Join("; ", matches.Select(t => PathOf(t.transform))));
    }

    void ValidateAtlasShader(CapsuleMonitor monitor, string stage)
    {
        var shader = Resources.Load<Shader>("Cycle3/MonitorAtlas");
        Check(shader && shader.name == "SpatialRift/MonitorAtlas", stage + ": intended atlas shader exists at Resources/Cycle3/MonitorAtlas.");
        if (shader)
        {
            var messages = ShaderUtil.GetShaderMessages(shader);
            bool messageError = messages.Any(message => string.Equals(message.severity.ToString(), "Error", StringComparison.OrdinalIgnoreCase));
            Check(!ShaderUtil.ShaderHasError(shader) && !messageError, stage + ": atlas shader has no reported compile/import errors.");
            Check(shader.isSupported, stage + ": atlas shader is supported on the current graphics device (" + SystemInfo.graphicsDeviceType + ").");
            foreach (var message in messages)
                records.AppendLine("SHADER " + stage + " [" + message.severity + "] " + message.message);
        }
        var cutaways = monitor.displayRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Machined cutaway").ToArray();
        Check(cutaways.Length == 1, stage + ": exactly one Machined cutaway renderer exists (found " + cutaways.Length + ").");
        foreach (var renderer in cutaways)
        {
            Check(renderer.enabled && renderer.gameObject.activeInHierarchy, stage + ": Machined cutaway renderer is active and enabled.");
            var materials = renderer.sharedMaterials;
            Check(shader && materials.Length > 0 && materials.All(material => material && material.shader == shader
                    && material.shader.isSupported && material.passCount > 0 && !ShaderUtil.ShaderHasError(material.shader)),
                stage + ": Machined cutaway uses the intended supported shader, with executable passes and no error/fallback material: "
                + string.Join(" / ", materials.Select(material => material ? material.name + " [" + (material.shader ? material.shader.name : "no shader") + "]" : "null material")));
        }
    }

    static TMP_Text[] VisibleTexts(CapsuleMonitor monitor) => monitor.displayRoot.GetComponentsInChildren<TMP_Text>(false)
        .Where(t => t && t.isActiveAndEnabled && t.gameObject.activeInHierarchy && t.color.a > .001f
            && !string.IsNullOrEmpty(t.text) && (!t.GetComponent<Renderer>() || t.GetComponent<Renderer>().enabled)).ToArray();

    void ValidateText(TMP_Text text, string stage)
    {
        text.ForceMeshUpdate();
        string context = stage + ": " + PathOf(text.transform) + " | " + text.text.Replace('\n', ' ');
        Check(!text.isTextOverflowing && !text.isTextTruncated, "Visible text fits: " + context);
        var characters = new StringBuilder();
        var replacements = new List<string>();
        uint missingGlyph = TMP_Settings.missingGlyphCharacter == 0 ? 0x25A1u : (uint)TMP_Settings.missingGlyphCharacter;
        for (int i = 0; i < text.textInfo.characterCount; i++)
        {
            var info = text.textInfo.characterInfo[i];
            if (info.elementType != TMP_TextElementType.Character || info.index < 0 || info.index >= text.text.Length) continue;
            int index = info.index;
            if (char.IsLowSurrogate(text.text[index])) continue;
            uint source = (uint)char.ConvertToUtf32(text.text, index);
            if (char.IsWhiteSpace(text.text[index]) || char.IsControl(text.text[index]) || source == 0x200B || source == 0x00AD) continue;
            characters.Append(char.ConvertFromUtf32((int)source));
            if (info.textElement == null || info.isVisible && info.textElement.glyph == null
                || (info.character == missingGlyph || info.character == 0x25A1 || info.character == '?') && info.character != source)
                replacements.Add("U+" + source.ToString("X4") + " at " + index);
        }
        uint[] missing = null;
        bool available = text.font && text.font.HasCharacters(characters.ToString(), out missing, true, false);
        Check(available && replacements.Count == 0, "Visible glyph coverage: " + context
            + (missing != null && missing.Length > 0 ? " | absent=" + string.Join(", ", missing.Select(c => "U+" + c.ToString("X4"))) : "")
            + (replacements.Count > 0 ? " | replacement=" + string.Join(", ", replacements) : ""));
    }

    internal void CheckRoundTrips(CapsuleMonitor monitor)
    {
        var baseline = VisibleTexts(monitor).Select(t => t.GetInstanceID()).OrderBy(id => id).ToArray();
        string getters = GetterSnapshot(monitor);
        // Neither SetScreen nor capture yields a simulation frame: no diagnostic/stabilization/release tick runs.
        foreach (CapsuleMonitor.Screen other in Enum.GetValues(typeof(CapsuleMonitor.Screen)))
        {
            if (other == CapsuleMonitor.Screen.AwaitPhase) continue;
            monitor.SetScreen(other, true);
            Check(monitor.Current == other && monitor.displayRoot.gameObject.activeInHierarchy == (other != CapsuleMonitor.Screen.Off),
                "Round-trip: " + other + " correctly controls display visibility.");
            CheckFamilyVisibility(monitor, other, "round-trip " + other);
            if (other != CapsuleMonitor.Screen.Stabilize) CheckNoSliders(monitor, "round-trip " + other);
            monitor.SetScreen(CapsuleMonitor.Screen.AwaitPhase, true);
            var returned = VisibleTexts(monitor).Select(t => t.GetInstanceID()).OrderBy(id => id).ToArray();
            Check(baseline.SequenceEqual(returned) && GetterSnapshot(monitor) == getters,
                "AwaitPhase → " + other + " → AwaitPhase restores exactly the same visible text nodes and getters.");
            CheckNoSliders(monitor, "return from " + other);
        }
        ValidateAwaitPhase(monitor, "after round-trips");
    }

    void CheckNoSliders(CapsuleMonitor monitor, string stage)
    {
        for (int i = 0; i < 3; i++)
        {
            var slider = monitor.SliderInteractable(i);
            Check(slider && !slider.enabled, stage + ": slider " + i + " disabled.");
            Check(slider && slider.colliders.All(c => !c || !c.enabled || !c.gameObject.activeInHierarchy),
                stage + ": slider " + i + " has no enabled collider in the active hierarchy.");
        }
    }

    void CheckFamilyVisibility(CapsuleMonitor monitor, CapsuleMonitor.Screen screen, string stage)
    {
        var roots = monitor.displayRoot.GetComponentsInChildren<Transform>(true);
        var atlas = roots.FirstOrDefault(t => t.name == "Repair atlas · art review");
        var existing = roots.FirstOrDefault(t => t.name == "Existing screen families");
        Check(atlas && atlas.gameObject.activeInHierarchy == (screen == CapsuleMonitor.Screen.AwaitPhase),
            stage + ": repair atlas visible only for AwaitPhase.");
        Check(existing && existing.gameObject.activeInHierarchy == (screen != CapsuleMonitor.Screen.AwaitPhase && screen != CapsuleMonitor.Screen.Off),
            stage + ": existing screen family visibility is complementary, with both hidden when Off.");
    }

    static string Normalize(string text) => (text ?? "").Replace("\r", "").Replace("\n", " ");

    static string GetterSnapshot(CapsuleMonitor monitor) => monitor.TitleText + "|" + monitor.ActionText + "|" + monitor.BodyText
        + "|" + string.Join("|", Enumerable.Range(0, 3).Select(monitor.SystemStatusText));

    static string PathOf(Transform transform)
    {
        var path = new List<string>();
        for (var t = transform; t; t = t.parent) path.Add(t.name);
        path.Reverse(); return string.Join("/", path);
    }

    internal string Save()
    {
        string summary = "MONITOR ART FIXTURE: " + pass + " pass / " + fail + " fail";
        records.Insert(0, summary + "\n");
        records.AppendLine("Visibility means active/enabled/nontransparent TMP, not a guarantee against geometry occlusion or headset illegibility.");
        records.AppendLine("Glyph test reads rendered character sources and searches font fallbacks without requesting new glyph insertion.");
        records.AppendLine("Atlas shader diagnostics run before and after capture/round-trips, including any compilation errors surfaced lazily by rendering. Current-device support is not an Android/Quest build certification.");
        records.AppendLine("STOP and restart Play before acceptance QA. This fixture does not prove earned progression or validate other screens' aesthetic design.");
        string report = Path.Combine(Root, "QA", label + "_validation.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(report));
        using (var stream = new FileStream(report, FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(stream)) writer.Write(records.ToString());
        return summary + "\n" + string.Join("\n", outputs.Select(path => "saved " + path)) + "\nReport " + report
            + "\nFIXTURE ONLY: prior state restored; restart Play before acceptance QA.";
    }
}
#endif
