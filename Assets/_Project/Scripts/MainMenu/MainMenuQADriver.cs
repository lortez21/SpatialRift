#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Meta.XR.MRUtilityKit;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Editor-only synthetic QA for MainMenu_MR → intro portal → Maingame_MR arrival. Created only in Play
/// Mode (never saved) and kept alive across the single scene change. UI is driven through the real
/// Near/Far interactor ray (right on run 1, left on run 2), TrackedDeviceGraphicRaycaster and XRUIInputModule; only the Trigger
/// value is fed through the interactor's own uiPressInput reader (manual mode) because the Editor has no
/// physical controller. NOT a Quest test: no passthrough, real controllers, haptics or 72 Hz.
/// </summary>
public sealed class MainMenuQADriver : MonoBehaviour
{
    public static string Status = "Idle";
    public static bool Running;
    public static string ReportPath;
    public string runLabel = "run";
    /// <summary>true: first run (set test volumes). false: second run (verify persistence, restore defaults).</summary>
    public bool firstRun = true;
    public bool waitForLoopSeam = true;
    public bool captureShots = true;

    const float TestSfx = .55f, TestMusic = .35f;
    static string StatePath => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-MainMenuIntro", "qa_menu_pair_state.txt"));
    readonly StringBuilder report = new StringBuilder();
    int pass, fail, errors;
    readonly List<string> failures = new List<string>();
    static string ShotDir => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-MainMenuIntro", "Screenshots"));

    MainMenuController menu;
    IntroPortalSequence intro;
    XROrigin origin;
    Camera eye;
    NearFarInteractor hand;
    TrackedPoseDriver handPose;
    XRInputButtonReader press;
    Transform qaRay, castOriginWas;
    bool stabilizationWas;
    XRInputButtonReader.InputSourceMode pressModeWas;
    int introCompletedEvents, gameplayEvents;

    public static MainMenuQADriver Launch(string label, bool first, bool seam)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode required");
        if (!first) RequireCurrentPairBaseline();
        var go = new GameObject("EditorOnly_MainMenuQA") { hideFlags = HideFlags.DontSave };
        DontDestroyOnLoad(go);
        var d = go.AddComponent<MainMenuQADriver>(); d.runLabel = label; d.firstRun = first; d.waitForLoopSeam = seam;
        Running = true; Status = "Starting " + label;
        d.StartCoroutine(d.Wrap());
        return d;
    }

    const string ArmKey = "SR_MenuQA_Arm";
    const string PairFirstLabelKey = "SR_MenuQA_PairFirstLabel";
    /// <summary>Arms a run that starts automatically at the very beginning of the next Play session.</summary>
    public static void Arm(string args)
    {
        var p = args.Split('|');
        if (p.Length > 1 && p[1].Trim() != "1") RequireCurrentPairBaseline();
        UnityEditor.SessionState.SetString(ArmKey, args);
    }
    static void RequireCurrentPairBaseline()
    {
        string expected = UnityEditor.SessionState.GetString(PairFirstLabelKey, "");
        var saved = File.Exists(StatePath) ? File.ReadAllText(StatePath).Split('|') : Array.Empty<string>();
        if (string.IsNullOrEmpty(expected) || saved.Length < 3 || saved[0] != expected)
            throw new InvalidOperationException("Persistence QA requires a completed first run in this Editor session, then Stop → Play. An old report is not a baseline.");
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoLaunch()
    {
        var a = UnityEditor.SessionState.GetString(ArmKey, "");
        if (string.IsNullOrEmpty(a)) return;
        UnityEditor.SessionState.EraseString(ArmKey);
        var p = a.Split('|');
        var d = Launch(p[0].Trim(), p.Length < 2 || p[1].Trim() == "1", p.Length > 2 && p[2].Trim() == "1");
        if (p.Length > 3) d.captureShots = p[3].Trim() == "1";
    }

    void Awake()
    {
        Application.logMessageReceived += OnLog;
        SpatialRiftFlow.IntroCompleted += OnIntroCompleted;
        SpatialRiftFlow.GameplayStarted += OnGameplay;
    }
    void OnDestroy()
    {
        if (Running) { fail++; failures.Add("ABORTED (Play stopped before the run finished) at: " + Status); Finish(); }
        Application.logMessageReceived -= OnLog;
        SpatialRiftFlow.IntroCompleted -= OnIntroCompleted;
        SpatialRiftFlow.GameplayStarted -= OnGameplay;
        RestorePress();
    }
    void OnIntroCompleted() => introCompletedEvents++;
    void OnGameplay() => gameplayEvents++;
    void OnLog(string m, string s, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
        { errors++; report.AppendLine("  [console " + t + "] " + m.Split('\n')[0]); }
    }

    void Check(bool ok, string label)
    {
        if (ok) { pass++; report.AppendLine("PASS " + label); }
        else { fail++; failures.Add(label); report.AppendLine("FAIL " + label); Debug.LogWarning("[MenuQA] FAIL " + label); }
    }
    void Note(string s) { report.AppendLine("     " + s); }
    IEnumerator Until(Func<bool> p, float timeout, string label)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (!p() && Time.realtimeSinceStartup < end) yield return null;
        Check(p(), label);
    }
    IEnumerator Wait(float s) { float end = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < end) yield return null; }
    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
    static int Count<T>() where T : Component =>
        FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(c => !c.gameObject.name.StartsWith("EditorOnly_"));
    static int CountActive<T>() where T : Behaviour =>
        FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(c => c.isActiveAndEnabled && !c.gameObject.name.StartsWith("EditorOnly_"));

    IEnumerator Wrap()
    {
        var stack = new Stack<IEnumerator>(); stack.Push(All());
        while (stack.Count > 0)
        {
            object next = null; bool more; Exception ex = null;
            try { more = stack.Peek().MoveNext(); if (more) next = stack.Peek().Current; } catch (Exception e) { ex = e; more = false; }
            if (ex != null) { fail++; failures.Add("EXCEPTION " + ex.Message); report.AppendLine("EXCEPTION " + ex); break; }
            if (!more) { stack.Pop(); continue; }
            if (next is IEnumerator nested) stack.Push(nested); else yield return next;
        }
        Finish();
    }

    void Finish()
    {
        RestorePress();
        report.Insert(0, $"Main menu + intro synthetic Editor QA — {runLabel} — {DateTime.Now:yyyy-MM-dd HH:mm:ss}\nPASS {pass} / FAIL {fail} / console errors during run {errors}\n" +
            (failures.Count > 0 ? "Failures:\n  " + string.Join("\n  ", failures) + "\n" : "") + "----\n");
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-MainMenuIntro"));
        Directory.CreateDirectory(dir);
        ReportPath = System.IO.Path.Combine(dir, "qa_menu_" + runLabel + ".txt");
        File.WriteAllText(ReportPath, report.ToString());
        Status = (fail == 0 && errors == 0 ? "PASS" : "FAILED") + $" {runLabel}: {pass} pass, {fail} fail, {errors} console errors → {ReportPath}";
        Debug.Log("[MenuQA] " + Status);
        Running = false;
    }

    // ---------- simulator / controller helpers ----------
    void EnableSimulator()
    {
        // Same Editor-only approach as the existing cycle QA: enable the scene's inactive simulator.
        var sim = FindFirstObjectByType<XRInteractionSimulator>(FindObjectsInactive.Include);
        if (sim) sim.gameObject.SetActive(true);
        var rig = FindFirstObjectByType<XROrigin>();
        if (rig && !rig.GetComponent<EditorSimulatorPose>()) rig.gameObject.AddComponent<EditorSimulatorPose>().hideFlags = HideFlags.DontSave;
    }

    void BindHand()
    {
        origin = FindFirstObjectByType<XROrigin>(); eye = origin.Camera;
        string controller = firstRun ? "Right Controller" : "Left Controller";
        hand = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => Path(x.transform).Contains(controller));
        Check(hand != null, "UI test uses " + controller + " Near/Far interactor");
        handPose = hand ? hand.GetComponentInParent<TrackedPoseDriver>() : null;
        press = hand ? hand.uiPressInput : null;
        // The Editor simulator owns the controller transforms, so the QA points the interactor's own far
        // caster from a QA-owned origin (same raycast, UI module and Button code paths).
        if (hand)
        {
            if (!qaRay) { var go = new GameObject("EditorOnly_QARayOrigin") { hideFlags = HideFlags.DontSave }; DontDestroyOnLoad(go); qaRay = go.transform; }
            castOriginWas = hand.farInteractionCaster.castOrigin;
            qaRay.SetPositionAndRotation(castOriginWas.position, castOriginWas.rotation);
            hand.farInteractionCaster.castOrigin = qaRay;
            // QA input only: the far caster's jitter stabilization would hold small pointer moves still.
            if (hand.farInteractionCaster is UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.InteractionCasterBase cb) { stabilizationWas = cb.enableStabilization; cb.enableStabilization = false; }
        }
        if (press != null) { pressModeWas = press.inputSourceMode; press.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue; }
    }
    void RestorePress()
    {
        if (hand && castOriginWas) hand.farInteractionCaster.castOrigin = castOriginWas;
        if (hand && castOriginWas && hand.farInteractionCaster is UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.InteractionCasterBase cb) cb.enableStabilization = stabilizationWas;
        castOriginWas = null;
        if (press != null) { press.QueueManualState(false, 0, false, false); press.inputSourceMode = pressModeWas; press = null; }
    }

    /// <summary>Point the QA-owned caster origin at a world point; never changes the authored hand pose.</summary>
    void Aim(Vector3 target)
    {
        var from = eye.transform.position + eye.transform.right * (firstRun ? .18f : -.18f) - Vector3.up * .25f + eye.transform.forward * .15f;
        qaRay.SetPositionAndRotation(from, Quaternion.LookRotation(target - from, Vector3.up));
    }
    IEnumerator Press(bool down)
    {
        press.QueueManualState(down, down ? 1 : 0, down, !down);
        yield return null; yield return null; yield return null;
    }
    /// <summary>Waits until the interactor's (stabilized) UI ray really rests on the target point.</summary>
    IEnumerator Settle(Vector3 target, float tolerance, float timeout)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < end)
        {
            if (hand.TryGetCurrentUIRaycastResult(out var rr) && rr.gameObject && (rr.worldPosition - target).magnitude <= tolerance) yield break;
            yield return null;
        }
    }
    IEnumerator Click(Button b, string label)
    {
        if (!b) throw new InvalidOperationException("button gone (scene changed unexpectedly) before " + label);
        var c = Center(b.transform as RectTransform);
        Aim(c); yield return Settle(c, .01f, 1.5f); yield return Wait(.1f);
        var img = b.targetGraphic as Image;
        hand.TryGetCurrentUIRaycastResult(out var rr);
        Note($"{label}: UI hit {(rr.gameObject ? rr.gameObject.name : "none")} at {(rr.gameObject ? (rr.worldPosition - c).magnitude * 1000 : -1):F1} mm from centre");
        Check(img.overrideSprite == b.spriteState.highlightedSprite, label + ": ray hover shows Button_Hover");
        yield return Press(true);
        Check(img.overrideSprite == b.spriteState.pressedSprite, label + ": Trigger down shows Button_Pressed");
        yield return Press(false);
        yield return Wait(.1f);
    }
    static Vector3 Center(RectTransform r) => r.TransformPoint(r.rect.center);
    Vector3 SliderPoint(Slider s, float v)
    {
        var area = s.handleRect.parent as RectTransform;
        var local = new Vector3(Mathf.Lerp(area.rect.xMin, area.rect.xMax, v), area.rect.center.y, 0);
        return area.TransformPoint(local);
    }
    /// <summary>Grab the handle exactly at its centre (no grab offset), drag along the slider, settle, release.</summary>
    IEnumerator Drag(Slider s, float to)
    {
        var authoredOffset = s.handleRect.anchoredPosition;
        var grab = Center(s.handleRect);
        Aim(grab); yield return Settle(grab, .004f, 2f); yield return Wait(.1f);
        hand.TryGetCurrentUIRaycastResult(out var rr0);
        Note($"{s.name}: grab {(rr0.gameObject ? rr0.gameObject.name : "none")} offset {(rr0.worldPosition - grab).magnitude * 1000:F1} mm");
        yield return Press(true);
        float from = s.value;
        for (int i = 1; i <= 30; i++) { Aim(SliderPoint(s, Mathf.Lerp(from, to, i / 30f))); yield return Wait(.03f); }
        var end = SliderPoint(s, to);
        float until = Time.realtimeSinceStartup + 2f;
        while (Time.realtimeSinceStartup < until && Mathf.Abs(s.value - to) > .005f) yield return null; // stabilized ray converges
        yield return Wait(.1f);
        yield return Press(false);
        var area = (RectTransform)s.handleRect.parent;
        var expected = SliderPoint(s, s.normalizedValue) + area.TransformVector(authoredOffset);
        Check(Vector2.Distance(s.handleRect.anchoredPosition, authoredOffset) < .01f
            && Vector3.Distance(Center(s.handleRect), expected) < .0001f,
            s.name + ": handle follows value without changing the authored artwork offset");
        CheckSliderArtwork(s);
        Aim(eye.transform.position + eye.transform.forward * 3 + Vector3.up * 2); // look away
        yield return Wait(.15f);
    }
    // These sprites contain asymmetric transparent margins. Their visible centres are not their
    // RectTransform centres: fill strip y≈277/664, handle ring centre≈(197,184)/384x352.
    // Keep this independent of handle layout offsets so a real visual displacement still fails.
    static Vector3 ArtworkPoint(Image image, Vector2 uv)
    {
        var r = image.rectTransform.rect;
        if (image.preserveAspect && image.sprite)
        {
            float aspect = image.sprite.rect.width / image.sprite.rect.height;
            var size = r.size;
            if (size.x / size.y > aspect) size.x = size.y * aspect;
            else size.y = size.x / aspect;
            r = new Rect(r.center - size * .5f, size);
        }
        return image.rectTransform.TransformPoint(new Vector3(
            Mathf.Lerp(r.xMin, r.xMax, uv.x), Mathf.Lerp(r.yMin, r.yMax, uv.y), 0));
    }
    void CheckSliderArtwork(Slider s)
    {
        var fill = s == menu.sfxSlider ? menu.sfxFill : menu.musicFill;
        var handle = s.targetGraphic as Image;
        var end = ArtworkPoint(fill, new Vector2(
            Mathf.Lerp(menu.fillVisibleRange.x, menu.fillVisibleRange.y, s.normalizedValue), 1 - 277f / 664));
        var ring = ArtworkPoint(handle, new Vector2(197f / 384, 1 - 184f / 352));
        float distance = Vector3.Distance(end, ring);
        Check(distance < .005f, $"{s.name}: visible ring aligned with the painted fill endpoint ({distance * 1000:F2} mm, tolerance 5 mm)");
    }
    float MixerDb(string p) { menu.mixer.GetFloat(p, out var v); return v; }

    IEnumerator Shot(string name, float fov = 80, Vector3? pos = null, Vector3? target = null)
    {
        if (!captureShots) yield break;
        yield return new WaitForEndOfFrame();
        Directory.CreateDirectory(ShotDir);
        // Keep an unmodified Game-view frame next to each diagnostic view. The diagnostic camera below
        // is useful for comparisons, but is not evidence of actual XR eye rendering or hand visibility.
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(ShotDir, runLabel + "_" + name + "_gameview.png"));
        // Hide the simulated hands/rays for the picture only (restored right after).
        var hidden = origin.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (Path(r.transform).Contains("Controller") || Path(r.transform).Contains("Hand"))).ToArray();
        foreach (var r in hidden) r.enabled = false;
        var go = new GameObject("EditorOnly_QAShotCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(eye); cam.fieldOfView = fov; cam.nearClipPlane = .02f; cam.farClipPlane = 80;
        if (pos.HasValue) cam.transform.SetPositionAndRotation(pos.Value, Quaternion.LookRotation(target.Value - pos.Value, Vector3.up));
        else cam.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
        if (cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor.a < .5f) cam.backgroundColor = new Color(.035f, .055f, .068f, 1);
        var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            var file = System.IO.Path.Combine(ShotDir, runLabel + "_" + name + ".png"); File.WriteAllBytes(file, tex.EncodeToPNG()); Destroy(tex);
            Note("screenshot " + file);
        }
        finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); Destroy(go); foreach (var r in hidden) if (r) r.enabled = true; }
    }

    static float WorldWidth(RectTransform r) => r.rect.width * r.lossyScale.x;
    static float WorldHeight(RectTransform r) => r.rect.height * r.lossyScale.y;
    static bool AnyVefectsActive(IntroPortalVFX p) => p && ((p.fadeIn && p.fadeIn.activeInHierarchy) || (p.loop && p.loop.activeInHierarchy) || (p.fadeOut && p.fadeOut.activeInHierarchy));
    static bool UsesVefectsPortal01(IntroPortalVFX p)
    {
        if (!p) return false;
        // Play Mode scene instances do not reliably retain Editor prefab-source links. Compare the
        // actual mesh, shader and texture references with all three purchased source prefabs instead.
        var instances = new[] { p.fadeIn, p.loop, p.fadeOut };
        var suffixes = new[] { "_Fade_In", "", "_Fade_Out" };
        for (int i = 0; i < instances.Length; i++)
        {
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Vefects/Dark Portal VFX URP/VFX/Dark Portal/Particles/Loop/VFX_Dark_Portal_01_Loop" + suffixes[i] + ".prefab");
            if (!instances[i] || !source) return false;
            var r = instances[i].transform.Find("Dark Portal")?.GetComponent<ParticleSystemRenderer>();
            var expected = source.transform.Find("Dark Portal").GetComponent<ParticleSystemRenderer>();
            if (!r || r.mesh != expected.mesh || !r.sharedMaterial || r.sharedMaterial.shader != expected.sharedMaterial.shader) return false;
            foreach (var property in expected.sharedMaterial.GetTexturePropertyNames())
                if (r.sharedMaterial.GetTexture(property) != expected.sharedMaterial.GetTexture(property)) return false;
            if (r.alignment != ParticleSystemRenderSpace.Local) return false;
        }
        return true;
    }
    static bool HandMadePortalPresent() =>
        FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "SpatialRift/RiftPortal");

    // ---------- the run ----------
    IEnumerator All()
    {
        Check(SceneManager.GetActiveScene().name == SpatialRiftFlow.MenuScene, "cold start scene is MainMenu_MR");
        Check(SceneManager.GetActiveScene().buildIndex == 0, "MainMenu_MR is first in the Build scene list");
        EnableSimulator();
        if (!firstRun)
        {
            // Second run: the player starts turned 70° (QA-only rig setup before placement) → the menu must follow the real facing.
            var rig = FindFirstObjectByType<XROrigin>();
            rig.transform.rotation = Quaternion.Euler(0, 70, 0) * rig.transform.rotation;
            Note("run 2 setup: XR Origin pre-rotated 70° before menu placement (simulates the player facing elsewhere at launch)");
        }
        else if (File.Exists(StatePath)) { File.Delete(StatePath); Note("run 1: cleared the previous pair-state file"); }
        menu = FindFirstObjectByType<MainMenuController>(FindObjectsInactive.Include);
        intro = menu.intro;
        BindHand();

        // A. Single XR systems in the menu scene; nothing of the lab yet.
        Check(Count<XROrigin>() == 1, "one XR Origin"); Check(CountActive<Camera>() == 1, "one active camera (Main Camera)");
        Check(Count<EventSystem>() == 1 && FindFirstObjectByType<EventSystem>().GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>(), "one EventSystem with XRUIInputModule");
        Check(Count<AudioListener>() == 1, "one AudioListener"); Check(Count<ARCameraManager>() == 1, "one ARCameraManager (existing, on Main Camera)");
        Check(Count<MRUK>() == 0, "no MRUK in the menu (menu never depends on a saved room)");
        Check(Count<RealityShiftController>() == 0 && GameObject.Find("LabRoot") == null && Count<PortalProgressController>() == 0, "no laboratory before START (no LabRoot, RealityShiftController, PortalSystem)");
        Check(Count<QuestTrackingBootstrap>() == 1 && Count<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>() == 1, "one QuestTrackingBootstrap and one XR Interaction Manager");
        Check(FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Count(x => !x.GetComponentInParent<XRInteractionSimulator>(true)) == 1, "one gameplay InputActionManager in the menu (Editor simulator input is separate)");
        Check(Count<XRInteractionSimulator>() <= 1, "at most one XR Interaction Simulator (inactive in the scene asset)");
        var roots = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(c => c.isRootCanvas && !c.GetComponentInParent<XRInteractionSimulator>(true)).ToArray();
        Note("root canvases: " + string.Join(", ", roots.Select(c => Path(c.transform) + (c.gameObject.activeInHierarchy ? "" : " (inactive)") + " " + c.renderMode)));
        Check(roots.Count(c => c.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>() != null) == 1 && menu.canvasGroup.GetComponent<Canvas>().renderMode == RenderMode.WorldSpace, "exactly one interactive (XR-raycast) World Space Canvas = the menu");
        Check(!FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(i => i.sprite && i.sprite.name.Contains("UI_Kit_Preview")), "UI_Kit_Preview is not used as interface");
        Check(intro.portal.Current == IntroPortalVFX.Phase.Hidden && !AnyVefectsActive(intro.portal) && !intro.Running, "no active portal before START");
        Check(UsesVefectsPortal01(intro.portal), "intro portal = real Vefects VFX_Dark_Portal_01 (Fade In / Loop / Fade Out)");
        Check(!HandMadePortalPresent() && Type.GetType("RiftPortalVisual") == null, "no hand-made Quad/RiftPortal portal anywhere");
        Check(menu.workspace.GetComponentsInChildren<Collider>(true).Length == 0, "workspace props have no colliders (cannot block rays or the player)");
        Check(menu.workspace.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>(true).Length == 0 && menu.workspace.GetComponentsInChildren<Rigidbody>(true).Length == 0, "workspace props are not grabbable (no interactables / rigidbodies)");
        Check(FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).All(l => !l.isActiveAndEnabled || l.shadows == LightShadows.None), "no real-time shadows in the menu");

        // B. Placement + composition size.
        yield return Until(() => menu.State == MainMenuController.MenuState.Main, 12, "menu appears after the tracked view is ready");
        var flat = menu.PlacementForward; var toMenuFlat = Vector3.ProjectOnPlane(menu.PlacedPose.position - menu.PlacementHead, Vector3.up);
        Note($"placement head={menu.PlacementHead:F3} anchor={menu.PlacedPose.position:F3} forward={flat:F3} yaw={menu.PlacedPose.rotation.eulerAngles.y:F1}");
        Check(toMenuFlat.magnitude >= 1.4f && toMenuFlat.magnitude <= 1.6f, $"menu {toMenuFlat.magnitude:F2} m in front of the head (1.4–1.6)");
        Check(Vector3.Angle(toMenuFlat, Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up)) < 3f, "menu is in the direction the player is facing");
        Check(!firstRun ? Mathf.Abs(Mathf.DeltaAngle(menu.PlacedPose.rotation.eulerAngles.y, 70)) < 3f : Mathf.Abs(Mathf.DeltaAngle(menu.PlacedPose.rotation.eulerAngles.y, 0)) < 3f, "menu yaw follows the actual facing (run 2: turned 70°)");
        var mainPanelRt = menu.mainPanel.transform as RectTransform;
        var logoRt = menu.logo.transform as RectTransform;
        var logoImg = logoRt.Find("Logo_SpatialRift") as RectTransform;
        var startRt = menu.startButton.transform as RectTransform;
        float panelW = WorldWidth(mainPanelRt), panelH = WorldHeight(mainPanelRt), logoW = WorldWidth(logoImg), buttonW = WorldWidth(startRt);
        float compTop = logoImg.TransformPoint(new Vector3(0, logoImg.rect.yMax, 0)).y, compBottom = mainPanelRt.TransformPoint(new Vector3(0, mainPanelRt.rect.yMin, 0)).y;
        float buttonsY = (Center(startRt).y + Center(menu.exitButton.transform as RectTransform).y) * .5f;
        float logoOverlap = mainPanelRt.TransformPoint(new Vector3(0, mainPanelRt.rect.yMax, 0)).y - logoImg.TransformPoint(new Vector3(0, logoImg.rect.yMin, 0)).y;
        Note($"sizes: panel {panelW:F2}x{panelH:F2} m, logo {logoW:F2} m, buttons {buttonW:F2} m, composition height {compTop - compBottom:F2} m, logo overlaps panel top by {logoOverlap:F2} m, button column centre {buttonsY - menu.PlacementHead.y:+0.00;-0.00} m vs eyes");
        Check(panelW >= .70f && panelW <= .85f, $"panel width {panelW:F2} m (0.70–0.85)");
        var panelImage = menu.mainPanel.GetComponent<Image>();
        Check(panelImage.preserveAspect && panelImage.type == Image.Type.Simple && Mathf.Abs(panelW / panelH - panelImage.sprite.rect.width / panelImage.sprite.rect.height) < .01f, "portrait panel retains the supplied artwork aspect ratio (no 9-slice flattening)");
        Check(logoW >= .60f && logoW <= .72f, $"logo width {logoW:F2} m (0.60–0.72)");
        Check(Mathf.Abs(buttonW - .60f) < .01f && Mathf.Abs(WorldWidth(menu.settingsButton.transform as RectTransform) - buttonW) < .001f && Mathf.Abs(WorldWidth(menu.exitButton.transform as RectTransform) - buttonW) < .001f, $"three equal 0.60 m buttons ({buttonW:F2})");
        Check(logoRt.GetSiblingIndex() > menu.settingsPanel.transform.GetSiblingIndex() && logoRt.GetSiblingIndex() > mainPanelRt.GetSiblingIndex(), "shared logo draws above both panels (SETTINGS cannot clip its bottom)");
        float d1 = Center(startRt).y - Center(menu.settingsButton.transform as RectTransform).y, d2 = Center(menu.settingsButton.transform as RectTransform).y - Center(menu.exitButton.transform as RectTransform).y;
        Check(Mathf.Abs(d1 - d2) < .002f, $"even button spacing ({d1:F3} / {d2:F3} m)");
        float dy = buttonsY - menu.PlacementHead.y;
        Check(dy <= -.10f && dy >= -.30f, $"button column {dy:F2} m below eye height, within comfortable lower-centre area");
        Check(Vector3.Angle(menu.PlacedPose.rotation * Vector3.forward, flat) < .5f, "menu rotated toward the player once");
        var wsR = menu.workspace.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
        var wsB = new Bounds(menu.menuAnchor.InverseTransformPoint(wsR[0].bounds.center), Vector3.zero);
        foreach (var r in wsR)
        {
            var b = r.localBounds;
            for (int i = 0; i < 8; i++) wsB.Encapsulate(menu.menuAnchor.InverseTransformPoint(r.transform.TransformPoint(new Vector3(
                (i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z))));
        }
        Note($"workspace menu-local bounds {wsB.size.x:F2} m wide, {wsB.size.y:F2} m high");
        Check(wsB.size.x <= 2.05f, $"workspace width {wsB.size.x:F2} m (two compact side clusters)");
        bool overButtons = false;
        foreach (var r in wsR)
        {
            var c = menu.menuAnchor.InverseTransformPoint(r.bounds.center);
            if (Mathf.Abs(c.x) < .37f && c.y > -.32f && c.y < .36f) { overButtons = true; Note("prop over panel: " + Path(r.transform)); }
        }
        Check(!overButtons, "no prop overlaps the panel/buttons area");
        Check(menu.PassthroughRequested && eye.clearFlags == CameraClearFlags.SolidColor && !eye.allowHDR, "passthrough requested via existing ARCameraManager path (transparent clear; Editor stand-in colour)");
        Check(menu.ListenerSetups == 1, "button/slider listeners added exactly once");
        Check(menu.music && menu.music.Playing, "menu music started after the panel appeared");
        var musicSrc = menu.music.sourceA;
        Check(musicSrc.spatialBlend == 0 && musicSrc.outputAudioMixerGroup && musicSrc.outputAudioMixerGroup.name == "Music", "music is 2D on the Music group");
        Check(menu.clickSource.outputAudioMixerGroup && menu.clickSource.outputAudioMixerGroup.name == "SFX" && intro.voice.outputAudioMixerGroup.name == "SFX" && intro.portalAudio.outputAudioMixerGroup.name == "SFX", "click, VO and portal SFX on the SFX group");
        Check(menu.music.volume < intro.voice.volume && menu.music.volume < intro.portalAudio.volume, $"music ({menu.music.volume:F2}) quieter than VO ({intro.voice.volume:F2}) and portal SFX ({intro.portalAudio.volume:F2})");
        if (!firstRun)
        {
            // Persistence (Stop → Play): values the first run set with the ray, recorded in this pair's state file.
            float expSfx = -1, expMusic = -1; string pairLabel = "";
            if (File.Exists(StatePath)) { var parts = File.ReadAllText(StatePath).Split('|'); pairLabel = parts[0]; expSfx = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture); expMusic = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture); }
            Note($"pair state from '{pairLabel}': SFX={expSfx:F3} MUSIC={expMusic:F3}");
            Check(expSfx >= 0 && !string.IsNullOrEmpty(pairLabel) && pairLabel == UnityEditor.SessionState.GetString(PairFirstLabelKey, ""), "pair-state written by the preceding first run in this Editor session");
            Check(Mathf.Abs(menu.sfxSlider.value - expSfx) < .001f && Mathf.Abs(menu.musicSlider.value - expMusic) < .001f, $"volumes persisted across Stop→Play (SFX {menu.sfxSlider.value:F3}, MUSIC {menu.musicSlider.value:F3})");
            Check(Mathf.Abs(MixerDb("SFXVolume") - SpatialRiftAudioSettings.ToDecibels(expSfx)) < .05f && Mathf.Abs(MixerDb("MusicVolume") - SpatialRiftAudioSettings.ToDecibels(expMusic)) < .05f, $"saved volumes applied to the AudioMixer at launch ({MixerDb("SFXVolume"):F1} / {MixerDb("MusicVolume"):F1} dB)");
        }
        var anchorPose = new Pose(menu.menuAnchor.position, menu.menuAnchor.rotation);
        yield return Wait(1f);
        Check(Vector3.Distance(anchorPose.position, menu.menuAnchor.position) < 1e-5f && Quaternion.Angle(anchorPose.rotation, menu.menuAnchor.rotation) < .01f, "menu is world-locked (no follow)");
        yield return Shot("01_main_menu");

        // C. Ray + Trigger: hover/idle, SETTINGS → sliders → BACK.
        int clicks = menu.ClickCount;
        var sc = Center(startRt);
        Aim(sc); yield return Settle(sc, .01f, 1.5f); yield return Wait(.1f);
        Check((menu.startButton.targetGraphic as Image).overrideSprite == menu.startButton.spriteState.highlightedSprite, "START hover via controller ray (Button_Hover)");
        Aim(eye.transform.position + eye.transform.forward * 3 + Vector3.up * 2); yield return Wait(.35f);
        Check((menu.startButton.targetGraphic as Image).overrideSprite == null || (menu.startButton.targetGraphic as Image).overrideSprite == (menu.startButton.targetGraphic as Image).sprite, "START returns to Idle when the ray leaves");
        Check(menu.ClickCount == clicks, "no sound on hover");
        yield return Click(menu.settingsButton, "SETTINGS");
        yield return Until(() => menu.State == MainMenuController.MenuState.Settings, 2, "SETTINGS opens the settings panel in place");
        Check(menu.ClickCount == clicks + 1, "SFX_UI_Click played once for SETTINGS");
        var setRt = menu.settingsPanel.transform as RectTransform;
        Check(!menu.mainPanel.gameObject.activeSelf && menu.settingsPanel.alpha > .99f && Vector3.Distance(Center(setRt), Center(mainPanelRt)) < .001f && Mathf.Abs(WorldWidth(setRt) - panelW) < .001f && Mathf.Abs(WorldHeight(setRt) - panelH) < .001f, "SETTINGS panel replaces the main panel in the same place and size");
        Check(WorldWidth(menu.sfxSlider.transform as RectTransform) >= .30f, $"sliders long enough for the XR ray ({WorldWidth(menu.sfxSlider.transform as RectTransform):F2} m)");
        yield return Shot("02_settings");
        int clicksBeforeSlider = menu.ClickCount;
        float sfxTarget = firstRun ? TestSfx : SpatialRiftAudioSettings.DefaultSfx, musicTarget = firstRun ? TestMusic : SpatialRiftAudioSettings.DefaultMusic;
        yield return Drag(menu.sfxSlider, sfxTarget);
        Check(Mathf.Abs(menu.sfxSlider.value - sfxTarget) < .03f, $"SOUND EFFECTS slider dragged by ray + Trigger to {menu.sfxSlider.value:F3} (target {sfxTarget:F2})");
        Check(Mathf.Abs(MixerDb("SFXVolume") - SpatialRiftAudioSettings.ToDecibels(menu.sfxSlider.value)) < .05f, $"SFX group follows immediately ({MixerDb("SFXVolume"):F1} dB)");
        Check(Mathf.Abs(menu.sfxFill.fillAmount - Mathf.Lerp(menu.fillVisibleRange.x, menu.fillVisibleRange.y, menu.sfxSlider.value)) < .002f, "Slider_Fill matches the SOUND EFFECTS value");
        yield return Drag(menu.musicSlider, musicTarget);
        Check(Mathf.Abs(menu.musicSlider.value - musicTarget) < .03f, $"MUSIC slider dragged by ray + Trigger to {menu.musicSlider.value:F3} (target {musicTarget:F2})");
        Check(Mathf.Abs(MixerDb("MusicVolume") - SpatialRiftAudioSettings.ToDecibels(menu.musicSlider.value)) < .05f, $"Music group follows immediately ({MixerDb("MusicVolume"):F1} dB)");
        Check(Mathf.Abs(menu.musicFill.fillAmount - Mathf.Lerp(menu.fillVisibleRange.x, menu.fillVisibleRange.y, menu.musicSlider.value)) < .002f, "Slider_Fill matches the MUSIC value");
        Check(menu.ClickCount == clicksBeforeSlider, "no click sound on slider movement");
        yield return Shot("02b_settings_after_drag");
        float sfxSet = menu.sfxSlider.value, musicSet = menu.musicSlider.value;
        yield return Click(menu.backButton, "BACK");
        yield return Until(() => menu.State == MainMenuController.MenuState.Main, 2, "BACK returns to the main panel");
        Check(Math.Abs(PlayerPrefs.GetFloat(SpatialRiftAudioSettings.SfxKey) - sfxSet) < .0001f && Math.Abs(PlayerPrefs.GetFloat(SpatialRiftAudioSettings.MusicKey) - musicSet) < .0001f, "volumes saved to PlayerPrefs on leaving SETTINGS");
        if (firstRun)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(StatePath));
            File.WriteAllText(StatePath, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1:R}|{2:R}|{3:O}", runLabel, sfxSet, musicSet, DateTime.Now));
            UnityEditor.SessionState.SetString(PairFirstLabelKey, runLabel);
        }
        yield return Click(menu.settingsButton, "SETTINGS (2nd)");
        yield return Until(() => menu.State == MainMenuController.MenuState.Settings, 2, "SETTINGS opens again");
        Check(Mathf.Abs(menu.sfxSlider.value - sfxSet) < .0001f && Mathf.Abs(menu.musicSlider.value - musicSet) < .0001f, "volumes kept across SETTINGS → BACK → SETTINGS");
        yield return Click(menu.backButton, "BACK (2nd)");
        yield return Until(() => menu.State == MainMenuController.MenuState.Main, 2, "BACK again");
        Check(menu.ClickCount == clicks + 4, $"exactly one click per press, no duplicate listeners ({menu.ClickCount - clicks} for 4 presses)");

        // D. EXIT in the Editor: clear Console message, app keeps running.
        int exits = menu.ExitPressCount;
        bool exitLogged = false; Application.LogCallback exitLog = (m, st, t) => { if (m.Contains("EXIT pressed")) exitLogged = true; };
        Application.logMessageReceived += exitLog;
        yield return Click(menu.exitButton, "EXIT");
        Application.logMessageReceived -= exitLog;
        Check(menu.ExitPressCount == exits + 1 && exitLogged && menu.State == MainMenuController.MenuState.Main, "EXIT logs the Editor message (Application.Quit on Quest)");

        // E. Music loop seam (run 1 only: waits for the scheduled second pass).
        if (waitForLoopSeam && firstRun)
        {
            Status = runLabel + ": waiting for the music loop seam";
            yield return Until(() => menu.music.PassCount >= 2, 75, "music loops: second pass scheduled and started");
            yield return Wait(.3f);
            Check(menu.music.sourceA.isPlaying && menu.music.sourceB.isPlaying, "loop seam overlaps (outgoing tail + incoming fade-in, no gap)");
        }

        // F. START, double press protection, intro timeline.
        Status = runLabel + ": START / intro";
        var camLocal = eye.transform.localPosition; var camLocalRot = eye.transform.localRotation;
        var originPos = origin.transform.position; var originRot = origin.transform.rotation;
        int startClicks = menu.ClickCount;
        Aim(sc); yield return Settle(sc, .01f, 1.5f);
        yield return Press(true); yield return Press(false);
        yield return Press(true); yield return Press(false);              // second START
        var stc = Center(menu.settingsButton.transform as RectTransform); Aim(stc); yield return Wait(.2f);
        yield return Press(true); yield return Press(false);              // SETTINGS right after
        Check(menu.StartAccepted == 1 && intro.Running, $"START accepted exactly once (presses seen {menu.StartPressCount})");
        Check(menu.State == MainMenuController.MenuState.Starting, "other buttons blocked after START");
        Check(menu.ClickCount == startClicks + 1, "one click sound for START");
        Check((menu.startButton.targetGraphic as Image).overrideSprite == menu.startButton.spriteState.disabledSprite && menu.startButton.spriteState.disabledSprite == menu.startButton.spriteState.pressedSprite, "START keeps the Button_Pressed look");
        Aim(eye.transform.position + eye.transform.forward * 3 + Vector3.up * 2);
        bool camChanged = false, originMovedBeforeBlack = false; float lastAlpha = 1; bool propsStayedDuringDissolve = true;
        int propCount = intro.props.Length;
        bool shot3 = false, shot4 = false, shot5 = false, handsInFront = true, facingOk = true;
        float portalAngle = -1; float maxDarken = 0, maxVignette = 0;
        float introDeadline = Time.realtimeSinceStartup + 30;
        var leftHand = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Left Controller");
        var rightHand = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Right Controller");
        while (SceneManager.GetActiveScene().name == SpatialRiftFlow.MenuScene && intro && intro.Running && intro.ActivatedAt < 0 && Time.realtimeSinceStartup < introDeadline)
        {
            float t = intro.Clock;
            if ((eye.transform.localPosition - camLocal).sqrMagnitude > 1e-10f || Quaternion.Angle(eye.transform.localRotation, camLocalRot) > .001f) camChanged = true;
            if (intro.BlackAt < 0 && ((origin.transform.position - originPos).sqrMagnitude > 1e-10f || Quaternion.Angle(origin.transform.rotation, originRot) > .001f)) originMovedBeforeBlack = true;
            if (t > .2f && t < 1.0f) { lastAlpha = menu.canvasGroup.alpha; if (intro.props.Count(p => p && p.gameObject.activeInHierarchy) != propCount) propsStayedDuringDissolve = false; }
            if (portalAngle < 0 && intro.ReadableAt >= 0)
            {
                var d = intro.portalRoot.position - eye.transform.position;
                portalAngle = Vector3.Angle(Vector3.ProjectOnPlane(d, Vector3.up), Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up));
                facingOk = Vector3.Angle(intro.portalRoot.forward, Vector3.ProjectOnPlane(d, Vector3.up)) < 5f;
                foreach (var h in new[] { leftHand, rightHand }) if (h && Vector3.Dot(h.position - eye.transform.position, Vector3.ProjectOnPlane(d, Vector3.up).normalized) >= intro.PortalHeadDistance - .05f) handsInFront = false;
            }
            if (intro.Overlay) { maxDarken = Mathf.Max(maxDarken, intro.Overlay.Darken); maxVignette = Mathf.Max(maxVignette, intro.Overlay.Vignette); }
            if (!shot3 && t >= 2.6f) { shot3 = true; yield return Shot("03_portal01_appeared"); continue; }
            if (!shot4 && t >= 6.2f) { shot4 = true; yield return Shot("04_suction"); continue; }
            if (!shot5 && t >= 9.9f) { shot5 = true; yield return Shot("05_portal_before_black"); continue; }
            yield return null;
        }
        Note($"timeline: spawnSfx={intro.SpawnSfxAt:F2} (+0.43 onset → {intro.SpawnSfxAt + .43f:F2}) portalOpen={intro.PortalOpenedAt:F2} readable={intro.ReadableAt:F2} VO={intro.VoiceAt:F2} suctionSfx={intro.SuctionSfxAt:F2} (+1.42 onset → {intro.SuctionSfxAt + 1.42f:F2}) black={intro.BlackAt:F2} activated={intro.ActivatedAt:F2} growth max {intro.MaxGrowth:F2} haptic pulses {intro.HapticPulses}");
        Note("prop order: " + string.Join(" → ", intro.PropOrder) + " | gone at " + string.Join(", ", intro.PropGoneAt.Select(x => x.ToString("F2"))));
        Check(!camChanged, "Main Camera local pose never written during the intro");
        Check(!originMovedBeforeBlack && intro.MaxOriginDrift < 1e-4f, "XR Origin not moved in the menu scene (no move before black)");
        Check(lastAlpha < .05f && propsStayedDuringDissolve, "canvas dissolved while the workspace props stayed");
        Check(intro.PortalOpenedAt > .7f && intro.PortalOpenedAt < 1.2f && Mathf.Abs(intro.SpawnSfxAt + .43f - intro.PortalOpenedAt) < .2f, "Vefects Portal 01 appears where the menu was, in sync with SFX_IntroPortal_Spawn");
        Check(intro.PortalHeadDistance >= .999f && intro.PortalHeadDistance <= 1.301f, $"portal {intro.PortalHeadDistance:F6} m from the head (1.0–1.3, 1 mm numerical tolerance)");
        Check(portalAngle >= 0 && portalAngle < 5, $"portal straight ahead ({portalAngle:F1}°), free-standing (no lab frame in this scene)");
        Check(facingOk, "portal front faces the player");
        Check(handsInFront, "both virtual hands are in front of the portal");
        Check(intro.VoicePlayCount == 1 && Mathf.Abs(intro.VoiceAt - intro.ReadableAt - .5f) < .1f && intro.voice.spatialBlend == 0, "VO played once, 2D, 0.5 s after scheduled reveal (visual readability needs image review)");
        Check(intro.PropOrder.Count == propCount && intro.PropOrder[0].Contains("Crystal"), "crystal pulled first, then the other props");
        Check(intro.PropGoneAt.Count == propCount && intro.PropGoneAt.All(x => x < intro.BlackAt), "every prop vanished after crossing the portal plane, before black");
        Check(intro.SuctionSfxAt > 0 && intro.SuctionSfxAt < intro.PropGoneAt.Min() + 2f, "SFX_IntroPortal_Suction played during the suction");
        Check(intro.HapticPulses > 0, "haptic pulses sent to the controllers (Editor: API call only)");
        Check(maxDarken > .3f && maxVignette > .6f, $"passthrough darkening + comfort vignette (darken {maxDarken:F2}, vignette {maxVignette:F2})");
        Check(intro.MaxGrowth >= intro.growScale * .95f, "portal reached the configured growth (view coverage needs image review)");
        Check(intro.BlackAt > 9.5f && intro.BlackAt < 12f && intro.ActivatedAt >= intro.BlackAt, $"Maingame_MR activated only under full black (t={intro.ActivatedAt:F2} s)");

        // G. Arrival in Maingame_MR at the EXISTING entrance start.
        Status = runLabel + ": arrival";
        float until = Time.realtimeSinceStartup + 20;
        while (SceneManager.GetActiveScene().name != SpatialRiftFlow.GameScene && Time.realtimeSinceStartup < until) yield return null;
        Check(SceneManager.GetActiveScene().name == SpatialRiftFlow.GameScene && SceneManager.sceneCount == 1, "Maingame_MR loaded (Single); MainMenu_MR unloaded");
        EnableSimulator();
        yield return null;
        var arrival = FindFirstObjectByType<IntroArrival>(FindObjectsInactive.Include);
        BindHand();
        Check(arrival && arrival.HandoffConsumed, "IntroArrival consumed the handoff");
        Check(Count<XROrigin>() == 1 && CountActive<Camera>() == 1 && Count<EventSystem>() == 1 && Count<AudioListener>() == 1, "after the scene change: one XR Origin, one camera, one EventSystem, one AudioListener");
        Check(Count<ARCameraManager>() == 1 && Count<MRUK>() == 1 && Count<RealityShiftController>() == 1 && Count<QuestTrackingBootstrap>() == 1 && Count<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>() == 1 && Count<XRInteractionSimulator>() <= 1, "no duplicated ARCameraManager / MRUK / RealityShiftController / bootstrap / interaction manager / simulator");
        Check(FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Inputs.InputActionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Count(x => !x.GetComponentInParent<XRInteractionSimulator>(true)) == 1, "one gameplay InputActionManager after loading the laboratory");
        Check(Count<MainMenuController>() == 0 && Count<IntroPortalSequence>() == 0 && Count<FloatingProp>() == 0, "menu, props and menu VFX gone with MainMenu_MR");
        var reality = FindFirstObjectByType<RealityShiftController>(FindObjectsInactive.Include);
        var portalCtl = FindFirstObjectByType<PortalProgressController>(FindObjectsInactive.Include);
        var progress = FindFirstObjectByType<GameProgress>(FindObjectsInactive.Include);
        var gen = FindFirstObjectByType<GeneratorPuzzleController>(FindObjectsInactive.Include);
        var portalSystem = portalCtl.transform;
        var permanentActive = portalSystem.Find("Portal_Active_Purple");
        var permanentSurface = portalSystem.Find("FirstCycle_Authored/PortalSurface_Inactive");
        var framePose = new Pose(portalSystem.position, portalSystem.rotation);
        Check(GameObject.Find("LabArrivalSpawn") == null && !FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(t => t.name == "IntroPortal_InFrame"), "no LabArrivalSpawn / IntroPortal_InFrame in Maingame_MR");
        yield return Until(() => arrival.Current >= IntroArrival.Phase.FadingIn, 10, "arrival ready under black");
        var locos = origin.GetComponentsInChildren<LocomotionProvider>(true);
        Check(arrival.LocksActive && locos.All(l => !l.enabled) && !reality.enabled && origin.GetComponentsInChildren<XRBaseInteractor>(true).All(i => !i.allowSelect && !i.allowHover), "during the intro: locomotion/turn, X shift, grab/Trigger and rays locked");
        var boot = arrival.bootstrap;
        var headXZ = new Vector2(arrival.ArrivalHead.x, arrival.ArrivalHead.z); var spawnXZ = new Vector2(boot.spawnFloor.x, boot.spawnFloor.z);
        Note($"arrival head={arrival.ArrivalHead:F3} origin={arrival.ArrivalOrigin:F3} yaw={arrival.ArrivalYaw:F1} bootstrap.spawnFloor={boot.spawnFloor:F3} startupForward={(boot.startupForward ? boot.startupForward.name : "?")} clear={arrival.ArrivalSpaceClear} {arrival.ArrivalObstacle}");
        Check(boot.startupForward && boot.startupForward.name == "QuestStartupForward" && (spawnXZ - new Vector2(-.577f, -21.684f)).magnitude < .01f && Mathf.Abs(boot.floorHeightCorrection - .18f) < .0001f, "existing spawn and +0.18 m correction preserved; QuestStartupForward now faces the closed-door portal");
        Check((headXZ - spawnXZ).magnitude < .05f, "player arrives at the original entrance start");
        Check(Mathf.Abs(arrival.ArrivalOrigin.y - boot.spawnFloor.y) < .01f, "XR Origin base on the entrance floor");
        Check(arrival.AlignmentMoves == 0, "Editor: no XR Origin move at all (bootstrap aligns once on Quest under its own black view)");
        Check(arrival.ArrivalSpaceClear, "capsule clearance at the entrance (no geometry overlap)");
        var originAfter = origin.transform.position; var camLocal2 = eye.transform.localPosition; var camLocalRot2 = eye.transform.localRotation;
        var tp = arrival.portal;
        Check(tp && !tp.transform.IsChildOf(portalSystem) && tp.transform.parent && tp.transform.parent.name == "IntroArrival_System", "temporary portal is NOT a child of PortalSystem (separate IntroArrival_System object)");
        Check(UsesVefectsPortal01(tp) && !HandMadePortalPresent(), "temporary portal = real Vefects Portal 01, no hand-made Quad portal");
        Check(arrival.PortalHeadDistance >= .95f && arrival.PortalHeadDistance <= 1.35f && arrival.PortalSpaceClear, $"temporary portal {arrival.PortalHeadDistance:F2} m in front of the player, clear of doors/walls ({arrival.PortalObstacle})");
        Check(Vector3.Distance(tp.transform.position, portalSystem.position) > 10f, $"temporary portal far from the permanent frame ({Vector3.Distance(tp.transform.position, portalSystem.position):F1} m)");
        yield return Until(() => arrival.Current >= IntroArrival.Phase.Holding, 5, "fade in from black");
        var toPortal = tp.transform.position - eye.transform.position;
        Check(arrival.portalFloorAnchor && Vector3.Distance(tp.transform.position, arrival.portalFloorAnchor.position + Vector3.up * (arrival.portalFloorClearance + tp.visualHeight * .5f)) < .001f, "arrival portal uses the fixed closed-door anchor");
        Check(tp.gameObject.activeInHierarchy && tp.Current == IntroPortalVFX.Phase.Open && Vector3.Angle(Vector3.ProjectOnPlane(toPortal, Vector3.up), Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up)) < 5f, "the separate temporary portal stands straight ahead");
        Check(Vector3.Angle(tp.transform.forward, Vector3.ProjectOnPlane(toPortal, Vector3.up)) < 5f, "temporary portal faces the player");
        Check(Mathf.Abs(tp.visualHeight - 2.4f) < .001f && tp.visualWidth > 1.6f, "arrival-only portal has a full-height 2.4 m silhouette");
        Check(Mathf.Abs(tp.transform.position.y - tp.visualHeight * .5f - arrival.ArrivalOrigin.y - arrival.portalFloorClearance) < .01f, "temporary portal lower edge stays near the floor rather than floating at gaze height");
        foreach (var h in new[] { "Left Controller", "Right Controller" })
        {
            var ht = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == h);
            if (ht) Check(Vector3.Dot(ht.position - eye.transform.position, Vector3.ProjectOnPlane(toPortal, Vector3.up).normalized) < arrival.PortalHeadDistance - .1f, h + " in front of the temporary portal");
        }
        yield return Shot("06_arrival_entrance", 75);
        yield return Shot("07_temporary_portal_in_front", 75);
        yield return Until(() => arrival.Current >= IntroArrival.Phase.Collapsing, 5, "portal becomes unstable then collapses");
        var ca = arrival.collapseAudio;
        Note($"collapse audio: enabled={ca.enabled} active={ca.gameObject.activeInHierarchy} playing={ca.isPlaying} clip={(ca.clip ? ca.clip.name : "null")} group={(ca.outputAudioMixerGroup ? ca.outputAudioMixerGroup.name : "null")} sfxAt={arrival.CollapseSfxAt:F2}");
        Check(ca.enabled && ca.isPlaying && ca.clip && ca.clip.name == "SFX_IntroPortal_Collapse", "SFX_IntroPortal_Collapse plays at the temporary portal");
        Check(ca.outputAudioMixerGroup && ca.outputAudioMixerGroup.name == "SFX" && ca.spatialBlend > .5f, "collapse sound is spatial on the SFX group");
        Check(tp.DisabledAudioSources == 0, "no AudioSource inside the Vefects Portal 01 prefabs (nothing to silence; project sounds only)");
        Check(tp.Current == IntroPortalVFX.Phase.Closing && tp.fadeOut.activeInHierarchy && !tp.loop.activeInHierarchy, "standard Vefects Portal 01 Fade Out used for the collapse");
        yield return Wait(.6f);
        yield return Shot("08_collapse", 75);
        float earlyGrowth = tp.growth;
        yield return Wait(.5f);
        Check(tp.growth < earlyGrowth && tp.growth > .08f, "portal contracts progressively before disappearing");
        yield return Shot("08b_collapse_middle", 75);
        yield return Wait(.4f);
        yield return Shot("08c_collapse_late", 75);
        yield return Until(() => arrival.Current == IntroArrival.Phase.Done, 8, "collapse finished");
        Check((origin.transform.position - originAfter).sqrMagnitude < 1e-8f, "XR Origin not moved after the black frame");
        Check((eye.transform.localPosition - camLocal2).sqrMagnitude < 1e-8f && Quaternion.Angle(eye.transform.localRotation, camLocalRot2) < .01f, "Main Camera local pose untouched during arrival");
        Check(!tp.gameObject.activeInHierarchy && tp.Current == IntroPortalVFX.Phase.Closed && !AnyVefectsActive(tp), "temporary portal and its Vefects instances fully disabled");
        Check(Vector3.Distance(framePose.position, portalSystem.position) < 1e-5f && Quaternion.Angle(framePose.rotation, portalSystem.rotation) < .01f, "permanent PortalSystem frame in its usual place");
        Check(permanentActive && !permanentActive.gameObject.activeSelf, "Portal_Active_Purple stays inactive");
        Check(permanentSurface && permanentSurface.gameObject.activeInHierarchy, "PortalSurface_Inactive stays visible");
        Check(portalCtl.Count == 0 && progress.Restored == 0 && progress.Current == GameProgress.Stage.BlueCycle, "progress exactly 0/3, nothing auto-registered");
        Check(!portalCtl.PurpleRegistered && !portalCtl.PurpleCrackVisible, "sockets empty (purple not registered, Crack_Purple hidden)");
        Check(gen.Current == GeneratorPuzzleController.Stage.Dormant, "cycle 2 initial state (sector locked, generator dormant)");
        Check(reality.Layer == RealityShiftController.RealityLayer.Laboratory && reality.Stage == RealityShiftController.CalibrationStage.NotRequested, "cycle 1 initial state (laboratory, calibration not requested)");
        Check(!arrival.LocksActive && arrival.LocomotionMatchesAuthored && locos.Any(l => l.enabled) && reality.enabled && origin.GetComponentsInChildren<XRBaseInteractor>(true).Any(i => i.allowSelect), "after the intro: locomotion/turn, X shift and interactors restored");
        Check(introCompletedEvents == 1 && gameplayEvents == 1 && SpatialRiftFlow.GameplayActive, "IntroCompleted and GameplayStarted raised exactly once");
        yield return Wait(.5f);
        Check(GameObject.Find("Arrival comfort overlay (runtime)") == null && GameObject.Find("Intro comfort overlay (runtime)") == null, "no leftover overlays");
        yield return Shot("09_lab_after_portal", 75);
        yield return Shot("10_permanent_installation_0of3", 70, portalSystem.position + new Vector3(0, 1.45f, 2.9f), portalSystem.position + new Vector3(0, 1.25f, 0));
        Note("locomotion providers enabled: " + string.Join(", ", locos.Select(l => l.GetType().Name + "=" + l.enabled)));
    }
}
#endif
