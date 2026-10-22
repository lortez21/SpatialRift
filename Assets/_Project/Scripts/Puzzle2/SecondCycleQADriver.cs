#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Editor-only synthetic QA for cycle 2 (purple). Compiled only in the Editor; created only in
/// Play Mode; never saved. Uses the real controllers' code paths (RealityShiftController X hold,
/// trace scan input, reflector Trigger presses, XRI manual select on the right Near/Far
/// interactor). This is NOT a Quest test: no real controllers, passthrough, MRUK room or 72 Hz.
/// </summary>
public sealed class SecondCycleQADriver : MonoBehaviour
{
    public static string Status = "Idle";
    public static bool Running;
    public static string ReportPath;
    public string runLabel = "run";
    public bool runBlueFirst = true;
    public bool captureShots = true;

    GeneratorPuzzleController gen;
    RealityShiftController reality;
    PortalProgressController portal;
    GameProgress progress;
    PhaseTraceNetwork traces;
    PhaseShardSequence shard;
    ShardMaterializer materializer;
    BeamRouter beam;
    XROrigin origin;
    Camera eye;
    TrackedPoseDriver poseDriver, handPoseDriver;
    NearFarInteractor hand;
    LocomotionProvider[] locomotion;
    bool[] locomotionWas;
    readonly StringBuilder report = new StringBuilder();
    int pass, fail, errors;
    readonly List<string> failures = new List<string>();
    readonly HashSet<string> overlaps = new HashSet<string>();
    readonly HashSet<PhaseShardSequence.ShardState> seenStates = new HashSet<PhaseShardSequence.ShardState>();
    readonly HashSet<ShardMaterializer.Phase> seenPhases = new HashSet<ShardMaterializer.Phase>();
    bool follow; Vector3 prevCenter;
    float maxAccent, maxCoilSpeed;

    public static SecondCycleQADriver Launch(string label, bool blueFirst)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode required");
        var go = new GameObject("EditorOnly_SecondCycleQA") { hideFlags = HideFlags.DontSave };
        var d = go.AddComponent<SecondCycleQADriver>(); d.runLabel = label; d.runBlueFirst = blueFirst;
        Running = true; Status = "Starting " + label;
        d.StartCoroutine(d.Wrap());
        return d;
    }

    void Awake()
    {
        Application.logMessageReceived += OnLog;
    }
    void OnDestroy() { Application.logMessageReceived -= OnLog; ReleaseControllers(); RestoreRig(); if (measure) Destroy(measure.gameObject); }
    void OnLog(string m, string s, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert)
        { errors++; report.AppendLine("  [console " + t + "] " + m.Split('\n')[0]); }
    }

    void Bind()
    {
        gen = FindFirstObjectByType<GeneratorPuzzleController>(); reality = FindFirstObjectByType<RealityShiftController>();
        portal = FindFirstObjectByType<PortalProgressController>(); progress = FindFirstObjectByType<GameProgress>();
        traces = gen.traces; shard = gen.shard; materializer = gen.materializer; beam = gen.beam;
        origin = FindFirstObjectByType<XROrigin>(); eye = origin.Camera; poseDriver = eye.GetComponent<TrackedPoseDriver>();
        hand = FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(x => Path(x.transform).Contains("Right Controller"));
        handPoseDriver = hand.GetComponentInParent<TrackedPoseDriver>();
        // Bind is called again after the blue driver; retain the ORIGINAL input baseline.
        if(locomotion==null)
        {
            locomotion = origin.GetComponentsInChildren<LocomotionProvider>(true);
            locomotionWas = locomotion.Select(l => l.enabled).ToArray();
        }
    }
    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;

    void Check(bool ok, string label)
    {
        if (ok) { pass++; report.AppendLine("PASS " + label); }
        else { fail++; failures.Add(label); report.AppendLine("FAIL " + label); Debug.LogWarning("[Cycle2QA] FAIL " + label); }
    }
    void Note(string s) { report.AppendLine("     " + s); }
    IEnumerator Until(Func<bool> p, float timeout, string label)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (!p() && Time.realtimeSinceStartup < end) yield return null;
        Check(p(), label);
    }

    IEnumerator Wrap()
    {
        IEnumerator main = All();
        var stack = new Stack<IEnumerator>(); stack.Push(main);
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
        Time.timeScale = 1;
        report.Insert(0, $"Cycle 2 synthetic Editor QA — {runLabel} — {DateTime.Now:yyyy-MM-dd HH:mm:ss}\nPASS {pass} / FAIL {fail} / console errors during run {errors}\n" +
            (failures.Count > 0 ? "Failures:\n  " + string.Join("\n  ", failures) + "\n" : "") + "----\n");
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-Puzzle2-Purple"));
        Directory.CreateDirectory(dir);
        ReportPath = System.IO.Path.Combine(dir, "qa_cycle2_" + runLabel + ".txt");
        File.WriteAllText(ReportPath, report.ToString());
        Status = (fail == 0 && errors == 0 ? "PASS" : "FAILED") + $" {runLabel}: {pass} pass, {fail} fail, {errors} console errors → {ReportPath}";
        Debug.Log("[Cycle2QA] " + Status);
        Running = false;
        RestoreRig();
    }

    // ---------- rig helpers (same approach as the first-cycle QA) ----------
    void Move(Vector3 position, Vector3 target)
    {
        if (poseDriver) poseDriver.enabled = false;
        foreach (var l in locomotion) l.enabled = false;
        eye.transform.position = origin.Origin.transform.TransformPoint(new Vector3(0, 1.65f, 0));
        eye.transform.rotation = Quaternion.LookRotation(target - position, Vector3.up);
        origin.MoveCameraToWorldLocation(position);
    }
    void RestoreRig()
    {
        if (hand && hand.isPerformingManualInteraction && hand.hasSelection) hand.EndManualInteraction();
        if (handPoseDriver) handPoseDriver.enabled = true;
        if (poseDriver) poseDriver.enabled = true;
        if (locomotion != null) for (int i = 0; i < locomotion.Length; i++) if (locomotion[i]) locomotion[i].enabled = locomotionWas[i];
    }
    IEnumerator HoldX(float seconds) { reality.EditorPrimary(true); yield return new WaitForSecondsRealtime(seconds); reality.EditorPrimary(false); yield return null; reality.EditorReleasePrimary(); yield return null; }
    Vector3 GenPos => gen.generatorCenter.position;
    Vector3 Stand => new Vector3(-13.55f, 1.65f, 5.95f);

    // ---------- screenshots (temporary non-XR camera, written outside Assets) ----------
    IEnumerator Shot(string name, Vector3 pos, Vector3 target, float fov = 65)
    {
        if (!captureShots) yield break;
        yield return new WaitForEndOfFrame();
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-Puzzle2-Purple", "Screenshots"));
        Directory.CreateDirectory(dir);
        var go = new GameObject("EditorOnly_QAShotCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = fov; cam.nearClipPlane = .02f; cam.farClipPlane = 60;
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        bool reality = this.reality.Layer != RealityShiftController.RealityLayer.Laboratory;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = reality ? new Color(.035f, .055f, .068f) : new Color(.02f, .02f, .03f);
        var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            var file = System.IO.Path.Combine(dir, runLabel + "_" + name + ".png"); File.WriteAllBytes(file, tex.EncodeToPNG()); Destroy(tex);
            Note("screenshot " + file);
        }
        finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); Destroy(go); }
    }

    /// <summary>Screenshot from the player's actual eye: the Main Camera's current world pose and field of
    /// view, unchanged. The QA camera is only a render target copy; nothing is moved for the picture.</summary>
    IEnumerator ShotEye(string name)
    {
        if (!captureShots) yield break;
        yield return new WaitForEndOfFrame();
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261003-Puzzle2-Purple", "Screenshots"));
        Directory.CreateDirectory(dir);
        var go = new GameObject("EditorOnly_QAEyeShot") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>(); cam.enabled = false;
        cam.CopyFrom(eye); cam.aspect = 16f / 9f;
        // Same URP renderer/settings as the Main Camera (hands and MR layers are drawn by its renderer).
        var srcData = eye.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (srcData)
        {
            var dstData = go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (!dstData) dstData = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            UnityEditor.EditorJsonUtility.FromJsonOverwrite(UnityEditor.EditorJsonUtility.ToJson(srcData), dstData);
        }
        cam.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
        bool realityLayer = reality.Layer != RealityShiftController.RealityLayer.Laboratory;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = realityLayer ? new Color(.035f, .055f, .068f) : new Color(.02f, .02f, .03f);
        var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
        var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            var file = System.IO.Path.Combine(dir, runLabel + "_" + name + ".png"); File.WriteAllBytes(file, tex.EncodeToPNG()); Destroy(tex);
            Note($"screenshot (player eye {eye.transform.position.ToString("F3")}, fov {eye.fieldOfView:F1}°) " + file);
        }
        finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); Destroy(go); }
    }

    // ---------- purple Reality composition (measured from the real eye pose) ----------
    Camera measure;
    Camera Measure()
    {
        if (!measure)
        {
            var go = new GameObject("EditorOnly_QAMeasureCamera") { hideFlags = HideFlags.HideAndDontSave };
            measure = go.AddComponent<Camera>(); measure.enabled = false;
        }
        measure.fieldOfView = eye.fieldOfView; measure.aspect = 16f / 9f; measure.nearClipPlane = .02f; measure.farClipPlane = 60;
        measure.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
        return measure;
    }
    Rect ViewRect(IEnumerable<Vector3> world)
    {
        var cam = Measure(); float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (var w in world)
        {
            var v = cam.WorldToViewportPoint(w); if (v.z <= 0) continue;
            x0 = Mathf.Min(x0, v.x); y0 = Mathf.Min(y0, v.y); x1 = Mathf.Max(x1, v.x); y1 = Mathf.Max(y1, v.y);
        }
        return x0 > x1 ? Rect.zero : Rect.MinMaxRect(x0, y0, x1, y1);
    }
    static IEnumerable<Vector3> PlaneCorners(Transform t, Vector3 localCenter, float halfX, float halfY)
    {
        yield return t.TransformPoint(localCenter + new Vector3(-halfX, -halfY, 0)); yield return t.TransformPoint(localCenter + new Vector3(halfX, -halfY, 0));
        yield return t.TransformPoint(localCenter + new Vector3(halfX, halfY, 0)); yield return t.TransformPoint(localCenter + new Vector3(-halfX, halfY, 0));
    }
    Rect TextRect(TMPro.TextMeshPro text)
    {
        text.ForceMeshUpdate(); var b = text.textBounds;
        return ViewRect(PlaneCorners(text.transform, b.center, Mathf.Max(.005f, b.extents.x), Mathf.Max(.005f, b.extents.y)));
    }
    static IEnumerable<Vector3> BoundsCorners(Bounds b)
    {
        for (int i = 0; i < 8; i++) yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
    }
    static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
    static string R(Rect r) => $"[{r.xMin:F3}..{r.xMax:F3} × {r.yMin:F3}..{r.yMax:F3}]";
    /// <summary>TextMeshPro and PhaseGlyphs read correctly when their +Z points away from the viewer
    /// (dot &gt; 0); a negative dot is the mirrored back side. minDot also limits obliqueness.</summary>
    static bool Readable(Transform t, Vector3 eyePos, float minDot = .9f) =>
        t && Vector3.Dot(t.forward, (t.position - eyePos).normalized) > minDot && t.lossyScale.x > 0 && t.lossyScale.y > 0 && t.lossyScale.z > 0;
    int[] ActiveCandidates() => Enumerable.Range(0, PhaseTraceNetwork.SlotCount).Where(traces.IsCandidateSlot).ToArray();

    Rect lastHubRect; Rect[] lastKeepOut;
    readonly Dictionary<Transform, (TrackedPoseDriver driver, bool was)> heldControllers = new Dictionary<Transform, (TrackedPoseDriver, bool)>();

    /// <summary>Puts both controllers in a head-relative pose (the QA moves the head without the simulator,
    /// which would otherwise leave the simulated hands behind the camera). Offsets: lateral, down, forward (m).</summary>
    IEnumerator HoldControllers(float lateral, float down, float forward)
    {
        var e = eye.transform; var fwd = PhaseRoomPlacement.Horizontal(e.forward); var right = Vector3.Cross(Vector3.up, fwd);
        foreach (var side in new[] { -1, 1 })
        {
            var ctrl = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == (side < 0 ? "Left Controller" : "Right Controller"));
            if (!ctrl) continue;
            var driver = ctrl.GetComponent<TrackedPoseDriver>();
            if (driver && !heldControllers.ContainsKey(ctrl)) heldControllers[ctrl] = (driver, driver.enabled);
            if (driver) driver.enabled = false;
            var pos = e.position + right * (side * lateral) - Vector3.up * down + fwd * forward;
            ctrl.SetPositionAndRotation(pos, Quaternion.LookRotation(e.position + fwd * 2f - Vector3.up * .35f - pos, Vector3.up));
        }
        yield return null; yield return null;
    }
    void ReleaseControllers()
    {
        foreach (var kv in heldControllers) if (kv.Value.driver) kv.Value.driver.enabled = kv.Value.was;
        heldControllers.Clear();
    }

    /// <summary>Hand models (meshes within 0.6 m of the controller; rays excluded), approximated by a sphere
    /// around their bounds, must not cover the hub, its text or indicators in the start view.</summary>
    bool HandsClear(string label, bool record)
    {
        bool clear = true; var cam = Measure();
        foreach (var side in new[] { "Left Controller", "Right Controller" })
        {
            var ctrl = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == side);
            var rends = ctrl ? ctrl.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy && !(r is LineRenderer) && !(r is TrailRenderer) && !(r is ParticleSystemRenderer)
                && Vector3.Distance(r.bounds.center, ctrl.position) < .6f).ToArray() : new Renderer[0];
            if (record) Check(rends.Length > 0, label + ": " + side + " hand model present");
            if (rends.Length == 0) { clear = false; continue; }
            var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
            // The simulator shows only the pinch pointer, so a physical hand proxy (sphere r 0.10 m around the
            // grip: ~19 cm hand length) is used when the rendered model is smaller than a hand.
            float radius = Mathf.Max(.10f, b.extents.magnitude * .75f);
            b.center = Vector3.Lerp(ctrl.position, b.center, .5f);
            Rect hand = ViewRect(new[] { b.center - cam.transform.right * radius - cam.transform.up * radius, b.center + cam.transform.right * radius + cam.transform.up * radius });
            bool ok = !hand.Overlaps(lastHubRect);
            clear &= ok;
            Note($"{label}: {side} hand ≈ sphere r {radius:F2} m at {Vector3.Distance(b.center, eye.transform.position):F2} m, view rect {R(hand)} vs hub {R(lastHubRect)} → {(ok ? "clear" : "OVERLAPS")}");
        }
        bool above = traces.HubRoot.position.y > origin.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Left Controller" || t.name == "Right Controller").Select(t => t.position.y).DefaultIfEmpty(0).Max() + .05f;
        if (record)
        {
            Check(clear, label + ": neither hand covers the hub, its text or indicators");
            Check(above, label + ": hub centre above both controllers (not between the hands)");
        }
        return clear && above;
    }

    /// <summary>Text side, hub distance/height/size, candidate separation, line routing.</summary>
    void CheckComposition(string label, bool startPose)
    {
        var e = eye.transform.position; var hub = traces.HubRoot; var face = traces.HubFace;
        var cam = Measure();
        // Text and symbols face the player (TextMeshPro / PhaseGlyphs read from their −Z side).
        float titleDot = Vector3.Dot(traces.HubTitle.transform.forward, (traces.HubTitle.transform.position - e).normalized);
        float statusDot = Vector3.Dot(traces.HubStatus.transform.forward, (traces.HubStatus.transform.position - e).normalized);
        Note($"{label}: title facing dot {titleDot:F3}, status facing dot {statusDot:F3} (>0 = readable side toward the eye, <0 = mirrored)");
        Check(Readable(traces.HubTitle.transform, e) && Readable(traces.HubStatus.transform, e), label + ": «ФАЗОВЫЙ УЗЕЛ» and the status line face the player's eye (not mirrored)");
        Check(Readable(traces.TargetGlyphRoot(traces.ExpectedGlyph < 0 ? 0 : traces.ExpectedGlyph), e) && ActiveCandidates().All(i => Readable(traces.CandidateGlyphRoot(i), e, .3f)),
            label + ": target symbol and candidate symbols use the same, non-mirrored orientation");
        if (startPose)
        {
            float d = Vector3.Distance(e, hub.position), dy = hub.position.y - e.y;
            Note($"{label}: hub distance {d:F3} m, centre {dy:+0.000;-0.000} m vs eye, frame diameter {traces.FrameDiameter:F3} m");
            Check(d >= 1.25f && d <= 1.45f, label + ": hub 1.25–1.45 m from the head (" + d.ToString("F2") + " m)");
            Check(dy >= -.005f && dy <= .10f, label + ": hub centre at eye level … +0.10 m (" + dy.ToString("F3") + " m)");
            Check(traces.FrameDiameter >= .35f && traces.FrameDiameter <= .45f, label + ": frame visual diameter 0.35–0.45 m (" + traces.FrameDiameter.ToString("F3") + " m)");
            Check(traces.LinkLine(0).widthMultiplier >= traces.BranchLine(0).widthMultiplier * 2f, "restored route sections are thicker than unstable branches");
        }
        // Screen layout of the hub (16:9 view with the Main Camera's FOV from the real eye pose).
        Rect frame = ViewRect(PlaneCorners(hub, Vector3.zero, PhaseTraceNetwork.FrameRadius, PhaseTraceNetwork.FrameRadius));
        Rect title = TextRect(traces.HubTitle), status = TextRect(traces.HubStatus);
        Rect progress = ViewRect(Enumerable.Range(0, PhaseTraceNetwork.TraceCount).SelectMany(i => PlaneCorners(traces.ProgressIndicator(i), Vector3.zero, .02f, .02f)));
        Rect core = ViewRect(PlaneCorners(face, Vector3.zero, PhaseTraceNetwork.TargetGlyphSize + .015f, PhaseTraceNetwork.TargetGlyphSize + .015f));
        Rect hubAll = Union(Union(frame, title), Union(status, progress));
        Note($"{label}: view rects frame {R(frame)} title {R(title)} indicators {R(progress)} status {R(status)}");
        Check(title.yMin > frame.yMax && progress.yMax < frame.yMin && status.yMax < progress.yMin, label + ": title above the frame; three indicators and the status line separately below it");
        if (startPose)
        {
            Check(new Rect(0, 0, 1, 1).Contains(hubAll.min) && new Rect(0, 0, 1, 1).Contains(hubAll.max), label + ": whole hub (frame, text, indicators) inside the start view");
        }
        lastHubRect = hubAll; lastKeepOut = new[] { title, status, progress };
        // Three active candidates.
        var active = ActiveCandidates();
        Check(active.Length == PhaseTraceNetwork.CandidatesPerRound, label + ": three active candidates");
        var fwd = PhaseRoomPlacement.Horizontal(eye.transform.forward);
        var rects = new Dictionary<int, Rect>();
        foreach (int i in active)
        {
            var p = traces.TracePosition(i);
            float hubAngle = PhaseTracePlacement.HubAngle(e, hub.position, p), gap = PhaseTracePlacement.HubAzimuthGap(e, hub.position, p);
            float az = Vector3.SignedAngle(fwd, PhaseRoomPlacement.Horizontal(p - e), Vector3.up);
            var slotT = traces.Target(i).transform;
            rects[i] = ViewRect(PlaneCorners(slotT, Vector3.zero, PhaseTracePlacement.TraceRadius, PhaseTracePlacement.TraceRadius));
            Note($"{label}: candidate slot {i} glyph {traces.SlotGlyph(i)} azimuth {az:F1}°, {hubAngle:F1}° from hub (azimuth gap {gap:F1}°), {Vector3.Distance(e, p):F2} m, view {R(rects[i])}");
            Check(hubAngle >= PhaseTracePlacement.MinimumHubAngle && gap >= PhaseTracePlacement.MinimumHubAzimuthGap, $"{label}: candidate {i} ≥ 18° from the hub direction ({hubAngle:F1}°), not behind/above/below it");
            Check(Mathf.Abs(az) <= PhaseTracePlacement.MaximumAzimuth, $"{label}: candidate {i} inside the ±80° front sector ({az:F1}°)");
            Check(!rects[i].Overlaps(hubAll), $"{label}: candidate {i} does not overlap the hub, its text or indicators on screen");
            if (startPose) Check(rects[i].xMin >= 0 && rects[i].xMax <= 1 && rects[i].yMin >= 0 && rects[i].yMax <= 1, $"{label}: candidate {i} visible from the start pose without turning");
        }
        for (int a = 0; a < active.Length; a++) for (int b = a + 1; b < active.Length; b++)
            {
                var pa = traces.TracePosition(active[a]); var pb = traces.TracePosition(active[b]);
                float ang = Vector3.Angle(pa - e, pb - e);
                Check(ang >= PhaseTracePlacement.MinimumCandidateAngle && !rects[active[a]].Overlaps(rects[active[b]]), $"{label}: candidates {active[a]} / {active[b]} separated ({ang:F1}° ≥ 16°, no screen overlap)");
            }
        // Lines: start outside the frame, never cross the title, status, indicators, core or target symbol.
        var keepOut = new[] { title, status, progress, core };
        int crossings = 0, drawn = 0;
        for (int i = 0; i < PhaseTraceNetwork.SlotCount + PhaseTraceNetwork.TraceCount; i++)
        {
            var line = i < PhaseTraceNetwork.SlotCount ? traces.BranchLine(i) : traces.LinkLine(i - PhaseTraceNetwork.SlotCount);
            if (!line || !line.enabled) continue; drawn++;
            var start = line.GetPosition(0);
            if (Vector3.Distance(Vector3.ProjectOnPlane(start - hub.position, hub.forward), Vector3.zero) < PhaseTraceNetwork.FrameRadius) crossings++;
            for (int s = 0; s + 1 < line.positionCount; s++)
                for (int k = 0; k <= 24; k++)
                {
                    var v = cam.WorldToViewportPoint(Vector3.Lerp(line.GetPosition(s), line.GetPosition(s + 1), k / 24f));
                    if (v.z > 0 && keepOut.Any(r => r.Contains(new Vector2(v.x, v.y)))) { crossings++; s = line.positionCount; break; }
                }
        }
        Check(drawn > 0 && crossings == 0, $"{label}: {drawn} branch/route lines start at the frame edge and avoid text, indicators, core and symbol");
        // A line may end at its own trace but must not run over another active candidate.
        int overOthers = 0;
        for (int i = 0; i < PhaseTraceNetwork.SlotCount + PhaseTraceNetwork.TraceCount; i++)
        {
            var line = i < PhaseTraceNetwork.SlotCount ? traces.BranchLine(i) : traces.LinkLine(i - PhaseTraceNetwork.SlotCount);
            if (!line || !line.enabled) continue;
            int own = i < PhaseTraceNetwork.SlotCount ? i : traces.LockedSlot(i - PhaseTraceNetwork.SlotCount);
            foreach (int j in active)
            {
                if (j == own) continue;
                var r = rects[j]; bool hit = false;
                for (int sgm = 0; sgm + 1 < line.positionCount && !hit; sgm++)
                    for (int k = 0; k <= 24 && !hit; k++)
                    {
                        var v = cam.WorldToViewportPoint(Vector3.Lerp(line.GetPosition(sgm), line.GetPosition(sgm + 1), k / 24f));
                        hit = v.z > 0 && r.Contains(new Vector2(v.x, v.y));
                    }
                if (hit) { overOthers++; Note($"{label}: line {line.name} crosses candidate {j}"); }
            }
        }
        Check(overOthers == 0, label + ": no branch or route line runs over another active candidate");
        Check(Enumerable.Range(0, PhaseTraceNetwork.SlotCount).All(i => traces.IsCandidateSlot(i) || !traces.BranchLine(i).enabled || traces.IsTraceVisible(i)),
            label + ": no unstable branch left on a hidden or locked slot");
        Check(Enumerable.Range(0, traces.Completed).All(traces.LinkVisible), label + ": every restored section still visible (" + traces.Completed + ")");
    }

    // ---------- the run ----------
    IEnumerator All()
    {
        // Editor-only: enable the scene's existing XR Interaction Simulator exactly like the existing
        // BetaRiftRegression / QuestVideoRegression tools do (never a Quest code path).
        var sim = FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>(FindObjectsInactive.Include);
        if (sim) sim.gameObject.SetActive(true);
        var rig = FindFirstObjectByType<XROrigin>();
        if (rig && !rig.GetComponent<EditorSimulatorPose>()) rig.gameObject.AddComponent<EditorSimulatorPose>().hideFlags = HideFlags.DontSave;
        yield return new WaitForSecondsRealtime(3);
        // Wait for the tracked rig / simulated controllers (QuestTrackingBootstrap) like a player would.
        float rigUntil = Time.realtimeSinceStartup + 15;
        while (Time.realtimeSinceStartup < rigUntil && !FindObjectsByType<NearFarInteractor>(FindObjectsSortMode.None).Any(x => Path(x.transform).Contains("Right Controller"))) yield return null;
        Bind();
        Check(hand && hand.isActiveAndEnabled, "right Near/Far interactor available");
        yield return null;
        // A. Fresh scene state (also the Stop→Play reset check).
        Status = runLabel + ": initial / reset state";
        Check(portal.Count == 0 && progress.Current == GameProgress.Stage.BlueCycle && progress.Restored == 0, "0/3, GameProgress at blue cycle");
        Check(gen.Current == GeneratorPuzzleController.Stage.Dormant, "sector 2 locked, generator off (Dormant)");
        Check(gen.reflectors.All(r => r.Step == r.initialStep && r.Step != r.correctStep && !r.Unlocked && !r.SymbolActive), "reflectors scrambled (initial, wrong), locked, symbols inactive");
        Check(!traces.Spawned && FindObjectsByType<PhaseCalibrationTarget>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0, "no MR traces");
        Check(gen.Fill == 0 && gen.presentation.ReceiverFill == 0, "receiver empty");
        Check(!materializer.projector.activeSelf && !materializer.hologram.activeSelf && !shard.gameObject.activeSelf, "projector off, no hologram, no physical purple shard");
        Check(!portal.PurpleRegistered && !portal.PurpleCrackVisible && !portal.PurpleSettled && portal.PurpleReaction.PlayCount == 0, "right socket inactive, Crack_Purple hidden");
        Check(GameObject.Find("Purple branching route (runtime)") == null && GameObject.Find("Purple shard flight presentation") == null, "no stale runtime objects");
        Check(FindObjectsByType<RealityShiftController>(FindObjectsSortMode.None).Length == 1 && FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length == 1
            && FindObjectsByType<Meta.XR.MRUtilityKit.MRUK>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "single RealityShiftController / XR Origin / MRUK");
        // cycle 3 adds its own red phase (RedCycleDirector); the cycle-2 contract is one purple phase + one subscription
        Check(RealityShiftController.RegisteredPhaseCount == 1 + FindObjectsByType<RedCycleDirector>(FindObjectsSortMode.None).Length && progress.SubscriptionCount == 1, "one registered purple phase (plus the cycle-3 red phase when present), one progress subscription");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Purple) && portal.Count == 0, "purple cannot register before blue / without arrival");

        // B. Before 1/3 (pre-blue): generator gated, X far away → no Reality.
        Status = runLabel + ": pre-1/3 gating";
        Check(!gen.IsAvailableAt(GenPos + new Vector3(.8f, .35f, -.8f)), "purple task unavailable next to the generator before 1/3");
        int lockedBefore = gen.reflectors[0].LockedPressCount;
        Check(!gen.reflectors[0].EditorPress() && gen.reflectors[0].LockedPressCount == lockedBefore + 1 && gen.reflectors[0].Step == gen.reflectors[0].initialStep, "reflector Trigger rejected while sector locked");
        Check(gen.terminal.BodyText.Contains("предыдущий сектор"), "terminal: restore the previous sector");

        // C. Synthetic first cycle via the existing first-cycle QA.
        if (runBlueFirst)
        {
            Status = runLabel + ": first cycle (existing FirstCycleQADriver, synthetic)";
            FirstCycleQADriver.SlowMotion = false; FirstCycleQADriver.FollowCamera = false;
            // The existing RealityRoutine contains a stale assertion ("Stage3 missing Room Setup panel":
            // MRGuidancePanel only shows when the network is Ready, so MissingRoom is unreachable —
            // identical in the pre-cycle-2 code). Run the blue calibration success path here with the
            // same Editor input hooks, then the unchanged FirstCycleQADriver full cycle (rings → 1/3).
            yield return BlueCalibration();
            RestoreRig(); // Do not pass a synthetic pose/movement lock into the nested blue driver.
            var blue = FirstCycleQADriver.Get(); blue.RunFullCycle();
            float until = Time.realtimeSinceStartup + 240;
            while (blue && blue.IsRunning && Time.realtimeSinceStartup < until) yield return null;
            Note("FirstCycleQA: " + FirstCycleQADriver.Status);
            Note($"blue shard: travel {reality.shard.LastTravelSeconds:F3}s, main flight {reality.shard.LastMainFlightSeconds:F3}s, inserted {reality.shard.IsInserted}, snap {reality.shard.SnapPositionError:F6} m, insertions {reality.shard.InsertionCount}");
            bool bluePassed = blue && !blue.IsRunning && FirstCycleQADriver.Status.StartsWith("PASS")
                && portal.Count == 1 && reality.shard.IsInserted && reality.shard.InsertionCount == 1;
            Check(bluePassed, "current first-cycle driver completed PASS and delivered exactly one real blue shard");
            if (blue) Destroy(blue.gameObject); yield return null; yield return null;
            Bind();
            // Do not cascade into nonexistent purple traces when the prerequisite failed.
            if (!bluePassed) yield break;
        }
        yield return Until(() => portal.Count == 1, 5, "portal 1/3 after blue");
        yield return Until(() => progress.Current == GameProgress.Stage.PurpleUnlocked && gen.Current == GeneratorPuzzleController.Stage.RouteLost, 3, "1/3 → sector 2 unlocked, generator unstable (RouteLost)");
        Check(progress.StageChangeCount == 1 && progress.SubscriptionCount == 1, "GameProgress recorded 1/3 once, no duplicate subscription");
        yield return Until(() => portal.CrackVisible && !portal.ActivePortalVisible, 6, "blue crack visible, active portal off");
        Check(gen.terminal.BodyText.Contains("рассеян между слоями реальности"), "terminal: route scattered between layers + X prompt");
        Check(gen.reflectors.All(r => !r.Unlocked), "reflectors still locked after 1/3");

        // D. X far from the generator → no Reality, notice.
        Move(new Vector3(-5.65f, 1.65f, 2.6f), new Vector3(-5.65f, 1.5f, -1.5f)); yield return null;
        int denied = reality.DeniedCount, transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Laboratory && reality.TransitionCount == transitions && reality.DeniedCount > denied
            && reality.LastDenial == RealityShiftController.NoPhaseSignal, "X without a nearby task: no Reality, «Фазовый сигнал не обнаружен»");
        var notice = FindFirstObjectByType<PhaseNoticePresenter>();
        Check(notice && notice.IsVisible && notice.Text == RealityShiftController.NoPhaseSignal, "compact world-space notice shown");
        Check(!reality.IsEditorPassthrough, "passthrough never opened without a task");

        // E. Room views + initial damaged beam.
        Move(Stand, GenPos); yield return new WaitForSeconds(.6f);
        Check(beam.SegmentCount >= 1 && beam.StopReason == BeamRouter.Stop.BackFace && beam.CorrectPrefix == 0, "weak beam stops on the back of reflector 1 (damaged route)");
        yield return Shot("01_room_overview", new Vector3(-11.6f, 1.75f, 4.3f), new Vector3(-14.4f, 1.15f, 6.1f), 72);
        yield return Shot("02_generator", new Vector3(-13.6f, 1.65f, 6.2f), new Vector3(-15.15f, 1.15f, 7.05f), 58);
        yield return Shot("03_reflectors_receiver", new Vector3(-13.2f, 2.6f, 8.55f), new Vector3(-13.3f, .95f, 4.6f), 70);
        yield return Shot("04_initial_damaged_beam", new Vector3(-13.3f, 1.75f, 5.2f), new Vector3(-13.0f, 1.25f, 7.05f), 70);

        // F. Purple Reality Mode.
        Status = runLabel + ": purple Reality Mode";
        Vector3 originPos = origin.transform.position; Quaternion originRot = origin.transform.rotation;
        Vector3 eyeAtEntry = eye.transform.position; Quaternion eyeRotAtEntry = eye.transform.rotation;
        Vector3 camLocalPos = eye.transform.localPosition; Quaternion camLocalRot = eye.transform.localRotation;
        Color blueColor = reality.dissolve.phaseColor;
        transitions = reality.TransitionCount;
        reality.EditorPrimary(true);
        yield return Until(() => reality.IsTransitioning, 3, "X near the generator starts the purple shift");
        reality.EditorPrimary(false); reality.EditorReleasePrimary();
        Check(reality.ActivePhase == (IRealityPhase)gen && reality.dissolve.phaseColor != blueColor, "shared RealityShiftController, purple dissolve colour");
        Check(locomotion.All(l => !l.enabled), "locomotion disabled during the shift");
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && !reality.LoadingRoom && traces.Spawned, 8, "Reality reached, room loaded, traces placed");
        Check((origin.transform.position - originPos).sqrMagnitude < 1e-10f && Quaternion.Angle(origin.transform.rotation, originRot) < .01f && reality.OriginShiftError.sqrMagnitude < 1e-10f, "XR Origin pose unchanged (no height / direction change)");
        Check(reality.IsEditorPassthrough && reality.dissolve.Hidden, "laboratory hidden, Editor passthrough stand-in active");
        Check(!FindFirstObjectByType<MRGuidancePanel>().IsVisible, "blue MR panel not shown in the purple task");
        Check(traces.HubRoot && traces.ActiveCandidateCount == 3 && traces.ExpectedGlyph == gen.Sequence[0], "fractured hub shows round-1 target and exactly three candidates");
        Check(Enumerable.Range(0, PhaseTraceNetwork.SlotCount).Where(traces.IsCandidateSlot).Select(traces.SlotGlyph).OrderBy(x => x).SequenceEqual(new[] { 0, 1, 2 }), "round 1 offers one matching glyph and two readable decoys");
        Check(traces.Poses != null && traces.OverlappingPairs == 0 && traces.Poses.Select(p => p.position).Distinct().Count() == PhaseTraceNetwork.SlotCount, "five distinct, separated reusable slot positions");
        Note("trace placement: " + PhaseTracePlacement.LastPlacement);
        var ep = eye.transform.position; Check(traces.Poses != null && traces.Poses.All(p => Vector3.Distance(p.position, ep) > 1f && Vector3.Distance(p.position, ep) < 4.6f), "traces within ray reach");
        Check(Mathf.Abs(Vector3.SignedAngle(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up), Vector3.ProjectOnPlane(traces.HubRoot.position - eye.transform.position, Vector3.up), Vector3.up)) < 5f, "central hub starts directly in front of the player");
        yield return new WaitForSeconds(.55f); // let the three candidate branches complete their reveal before visual evidence
        Check(eye.transform.position == eyeAtEntry && eye.transform.rotation == eyeRotAtEntry, "start view: Main Camera pose identical to the entry pose (nothing moved for the picture)");
        CheckComposition("round 1 / start pose", true);
        // Hands: (1) the XR Interaction Simulator's default hold (±0.10 m, 0.05 m below the eye, 0.30 m ahead) —
        // the pose seen in the manual Editor test; (2) a natural Quest hold (±0.18 m, 0.35 m below, 0.35 m ahead).
        yield return HoldControllers(.10f, .05f, .30f);
        bool simClear = HandsClear("start pose, Editor simulator default hand hold (hands raised in front of the face)", false);
        Note("Editor simulator default hold (0.30 m ahead at eye height): hands " + (simClear ? "clear of" : "overlap") + " the hub — informational, not the natural start pose");
        yield return ShotEye("05a3_start_view_simulator_default_hands");
        yield return HoldControllers(.18f, .35f, .35f);
        HandsClear("start pose, natural Quest hand hold", true);
        yield return ShotEye("05a_start_view_player_eye");
        yield return Shot("05_purple_branching_route_wide_overview", eye.transform.position - eye.transform.forward * .3f + Vector3.up * .1f, eye.transform.position + eye.transform.forward * 2f, 92);
        denied = reality.DeniedCount;
        yield return HoldX(.6f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality && reality.DeniedCount > denied, "early return blocked with feedback");
        // Round 1: a decoy is a real selectable error, but completed progress is not erased.
        int wrong = Enumerable.Range(0, PhaseTraceNetwork.SlotCount).First(i => traces.IsCandidateSlot(i) && i != traces.CurrentCorrectSlot);
        traces.EditorInput(wrong, true);
        yield return Until(() => traces.WrongSelections == 1, 2.5f, "round 1: deliberately wrong glyph resolved after the 1 s hold");
        traces.EditorInput(-1, false);
        yield return ShotEye("05b_wrong_choice_interference");
        Check(traces.Completed == 0 && traces.WrongSelections == 1 && traces.ActiveCandidateCount == 3 && traces.Feedback.Contains("не совпадает"), "wrong glyph produces interference, keeps the same round and all three choices");
        yield return new WaitForSeconds(.5f);
        int correct = traces.CurrentCorrectSlot;
        traces.EditorInput(correct, true); yield return new WaitForSeconds(.5f);
        Check(traces.Progress > .2f && traces.Progress < 1f && traces.Completed == 0, "matching glyph scan progresses only while Trigger is held");
        yield return Until(() => traces.Completed == 1, 2, "round 1 correct glyph accepted"); traces.EditorInput(-1, false);
        yield return Until(() => traces.ActiveCandidateCount == 3, 2, "round 2 presents three new choices after decoys dissolve");
        Check(traces.LinkVisible(0) && traces.IsLockedSlot(traces.LockedSlot(0)) && traces.ExpectedGlyph == gen.Sequence[1], "section 1 remains locked into the network; hub advances to target 2");
        yield return new WaitForSeconds(.55f);
        CheckComposition("round 2", false);
        yield return ShotEye("05c_round2_start_pose");
        // Round 2 uses the far-left slot (−58°): the player turns the head ~18° (allowed by the design).
        // Only the head yaw is emulated for this picture (position unchanged) and restored right after.
        {
            var headRot = eye.transform.rotation;
            eye.transform.rotation = Quaternion.AngleAxis(-18f, Vector3.up) * headRot;
            var visible = ActiveCandidates().All(i => { var v = Measure().WorldToViewportPoint(traces.TracePosition(i)); return v.z > 0 && v.x > .03f && v.x < .97f && v.y > .03f && v.y < .97f; });
            Check(visible, "round 2: all three candidates in view after a small (18°) head turn, no body turn");
            yield return ShotEye("05c2_round2_three_candidates_head_turn_18deg");
            eye.transform.rotation = headRot;
            Check(eye.transform.rotation == eyeRotAtEntry && eye.transform.position == eyeAtEntry, "QA head turn restored exactly (camera pose = entry pose)");
        }
        // Second deliberate error after a restored section: interference only, section 1 is kept.
        int wrong2 = Enumerable.Range(0, PhaseTraceNetwork.SlotCount).First(i => traces.IsCandidateSlot(i) && i != traces.CurrentCorrectSlot);
        traces.EditorInput(wrong2, true);
        yield return Until(() => traces.WrongSelections == 2, 2.5f, "round 2: deliberately wrong glyph resolved");
        traces.EditorInput(-1, false);
        Check(traces.Completed == 1 && traces.LinkVisible(0) && traces.IsLockedSlot(traces.LockedSlot(0)) && traces.ActiveCandidateCount == 3, "error in round 2 does not erase restored section 1");
        yield return new WaitForSeconds(.5f);
        int locked = traces.LockedSlot(0); traces.EditorInput(locked, true); yield return new WaitForSeconds(.35f); traces.EditorInput(-1, false);
        Check(traces.Completed == 1 && traces.Progress == 0 && traces.RejectedRescans > 0, "completed route node cannot be rescanned");
        correct = traces.CurrentCorrectSlot; traces.EditorInput(correct, true); yield return Until(() => traces.Completed == 2, 2, "round 2 correct glyph accepted"); traces.EditorInput(-1, false);
        yield return Until(() => traces.ActiveCandidateCount == 3, 2, "round 3 presents one match and two decoys");
        Check(traces.LinkVisible(1) && traces.ExpectedGlyph == gen.Sequence[2], "section 2 stays visible; hub advances to final target");
        yield return new WaitForSeconds(.55f);
        CheckComposition("round 3", false);
        int routeRestoredEvents = 0;
        Action onRouteRestored = () => routeRestoredEvents++;
        traces.RouteRestored += onRouteRestored;
        correct = traces.CurrentCorrectSlot; traces.EditorInput(correct, true); yield return Until(() => traces.Completed == 3, 2, "round 3 correct glyph completes route");
        traces.EditorInput(-1, false); traces.EditorReleaseInput();
        yield return new WaitForSeconds(.65f);
        Check(traces.Complete && traces.Feedback.Contains("Маршрут восстановлен") && traces.SpawnCount == 1 && traces.ScanCount == 3 && traces.WrongSelections == 2, "three correct sections plus preserved wrong-choice evidence");
        Check(Enumerable.Range(0, PhaseTraceNetwork.TraceCount).All(traces.LinkVisible) && Enumerable.Range(0, PhaseTraceNetwork.SlotCount).All(i => !traces.BranchLine(i).enabled),
            "completion highlight: all three restored sections visible, every decoy gone");
        Check(!gen.CanReturn && !traces.CompletionPromptVisible && routeRestoredEvents == 0, "return waits for the short completion presentation");
        yield return ShotEye("06a_completion_highlight");
        denied = reality.DeniedCount; transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        Check(reality.TransitionCount == transitions && reality.DeniedCount > denied && !gen.RouteApplied, "early X cannot interrupt completion or apply lab route early");
        yield return new WaitForSeconds(.45f);
        Check(traces.IsTraceVisible(traces.LockedSlot(0)) && Vector3.Distance(traces.TracePosition(traces.LockedSlot(0)), traces.HubPose.position)
            < Vector3.Distance(traces.Poses[traces.LockedSlot(0)].position, traces.HubPose.position), "locked nodes fold toward the core");
        yield return ShotEye("06b_completion_collapse");
        yield return Until(() => !traces.HubFace.gameObject.activeSelf, 2, "old text and frames dissolve before return prompt");
        yield return ShotEye("06c_completion_core_pulse");
        yield return Until(() => traces.ReturnReady, 3, "completion reveals the return prompt");
        Check(gen.CanReturn && traces.CompletionPromptVisible && routeRestoredEvents == 1, "return unlocked with a single completion event");
        Check(!traces.HubRoot.gameObject.activeSelf && !Enumerable.Range(0, PhaseTraceNetwork.TraceCount).Any(traces.LinkVisible)
            && !Enumerable.Range(0, PhaseTraceNetwork.SlotCount).Any(traces.IsTraceVisible), "old network, core and candidates fully hidden");
        Check(Readable(traces.ReturnPrompt.transform, eye.transform.position) && traces.ReturnPrompt.text.Contains("Удерживайте X")
            && traces.ReturnPrompt.text.Contains("лабораторию") && !traces.ReturnPrompt.text.Contains("3/3"), "readable explicit hold-X return instruction replaces 3/3 status");
        var promptRect = TextRect(traces.ReturnPrompt);
        Check(promptRect.xMin > 0 && promptRect.xMax < 1 && promptRect.yMin > 0 && promptRect.yMax < 1, "return instruction fits the player eye view");
        yield return ShotEye("06d_return_prompt_player_eye");
        yield return new WaitForSeconds(1.2f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality && reality.TransitionCount == transitions
            && traces.CompletionPromptVisible && !gen.RouteApplied, "prompt persists; no automatic laboratory return");
        Check(eye.transform.localPosition == camLocalPos && eye.transform.localRotation == camLocalRot, "Main Camera local Position/Rotation unchanged during the purple Reality Mode");
        Check(traces.sequence.SequenceEqual(gen.reflectors.Select(r => r.glyph)), "MR order = reflector order (glyphs), not angles");

        // G. Return.
        ReleaseControllers();
        transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory, 5, "return with X after all three traces");
        Check(reality.TransitionCount == transitions + 1 && !reality.IsEditorPassthrough && !reality.dissolve.Hidden, "one return transition; passthrough off");
        Check((origin.transform.position - originPos).sqrMagnitude < 1e-10f && Quaternion.Angle(origin.transform.rotation, originRot) < .01f, "XR Origin unchanged after return");
        yield return new WaitForSeconds(.4f);
        yield return ShotEye("07a_return_lab_player_eye");
        Check(reality.dissolve.phaseColor == blueColor && reality.ActivePhase == null, "dissolve colour restored to blue default (purple only within cycle 2)");
        yield return new WaitForSeconds(1.3f);
        Check(gen.Current == GeneratorPuzzleController.Stage.Tuning && gen.RouteApplied && gen.reflectors.All(r => r.Unlocked && r.SymbolActive), "symbols on reflectors, reflectors unlocked, tuning mode");
        Check(gen.terminal.SequenceVisible, "terminal shows the stored sequence");
        yield return Shot("07_restored_route", new Vector3(-13.9f, 1.62f, 5.0f), new Vector3(-15.25f, 1.2f, 6.0f), 50);

        // H. Re-entry keeps data, no duplicates.
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && !reality.LoadingRoom, 5, "repeat Reality Shift allowed while tuning");
        Check(traces.SpawnCount == 1 && traces.Completed == 3 && traces.GetComponentsInChildren<PhaseCalibrationTarget>(true).Length == PhaseTraceNetwork.SlotCount && GameObject.FindObjectsByType<PhaseTraceNetwork>(FindObjectsSortMode.None).Length == 1, "re-entry: one five-slot network, no duplicates, solved data kept");
        Check(traces.ReturnReady && traces.CompletionPromptVisible && !traces.HubRoot.gameObject.activeSelf
            && !Enumerable.Range(0, PhaseTraceNetwork.TraceCount).Any(traces.LinkVisible) && routeRestoredEvents == 1,
            "re-entry shows only the saved return prompt, without replay or duplicate completion event");
        yield return ShotEye("07b_reentry_return_prompt");
        traces.RouteRestored -= onRouteRestored;
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory, 5, "immediate return (route already known)");
        Check(gen.RouteApplied && gen.reflectors.All(r => r.Unlocked), "repeat shift did not reset obtained data");

        // I. Reflectors: all 8 positions, uniqueness (8^3), deflection without penalty.
        Status = runLabel + ": reflectors and beam";
        foreach (var r in gen.reflectors)
        {
            var seen = new HashSet<int>(); int start = r.Step;
            for (int i = 0; i < 8; i++)
            {
                Check(r.Press(), r.name + " Trigger press " + (i + 1) + " accepted");
                Check(!r.Press(), r.name + " same-frame duplicate rejected");
                yield return null;
                Check(!r.Press(), r.name + " press during the 45° animation rejected");
                yield return Until(() => !r.Rotating, 1, r.name + " 45° animation completes");
                seen.Add(r.Step);
                beam.Trace(); Note($"{r.name} step {r.Step}: segments {beam.SegmentCount}, stop {beam.StopReason}, prefix {beam.CorrectPrefix}");
            }
            Check(seen.Count == 8 && r.Step == start, r.name + ": 8 discrete positions, full cycle returns to start");
        }
        int solvedCount = 0, receiverCount = 0, maxSeg = 0; string solution = "";
        var saved = gen.reflectors.Select(r => r.Step).ToArray();
        for (int a = 0; a < 8; a++) for (int b = 0; b < 8; b++) for (int c = 0; c < 8; c++)
                {
                    gen.reflectors[0].EditorSetStep(a); gen.reflectors[1].EditorSetStep(b); gen.reflectors[2].EditorSetStep(c);
                    beam.Trace(); maxSeg = Mathf.Max(maxSeg, beam.SegmentCount);
                    if (beam.StopReason == BeamRouter.Stop.Receiver) receiverCount++;
                    if (beam.Solved) { solvedCount++; solution = a + "," + b + "," + c; }
                }
        Note($"512 configurations: solved {solvedCount} ({solution}), any receiver hit {receiverCount}, max segments {maxSeg}");
        Check(solvedCount == 1 && receiverCount == 1 && solution == string.Join(",", gen.reflectors.Select(r => r.correctStep)), "exactly one solution among 8^3 configurations");
        Check(maxSeg <= BeamRouter.MaxSegments, "beam segment count bounded");
        // Wall test: every segment of the correct path is unobstructed; wrong R1 deflections stop on walls (no pass-through).
        gen.reflectors[0].EditorSetStep(7); gen.reflectors[1].EditorSetStep(saved[1]); gen.reflectors[2].EditorSetStep(saved[2]); beam.Trace();
        Check(beam.StopReason == BeamRouter.Stop.Wall && beam.EndPoint.z < 9.2f, "beam deflected north stops at the wall (does not pass through)");
        Note("north deflection stop " + beam.EndPoint.ToString("F2"));
        for (int i = 0; i < 3; i++) gen.reflectors[i].EditorSetStep(saved[i]);
        yield return null;
        // Solve with real presses: R1 correct first, R2 wrong → no penalty.
        float fillBefore = gen.Fill; int r1Rot = gen.reflectors[0].RotationCount;
        yield return PressTo(gen.reflectors[0], gen.reflectors[0].correctStep);
        yield return new WaitForSeconds(.6f);
        Check(beam.CorrectPrefix == 1 && gen.CorrectFeedbackCount >= 1, "correct reflection on R1: flash/sound/haptic feedback, segment glows");
        yield return PressTo(gen.reflectors[1], (gen.reflectors[1].correctStep + 2) % 8);
        yield return new WaitForSeconds(.4f);
        Check(gen.reflectors[0].Step == gen.reflectors[0].correctStep && gen.Fill <= fillBefore + .001f, "wrong angle only deflects: no reset, no penalty");
        yield return Shot("08_working_beam_partial", new Vector3(-13.3f, 2.1f, 4.4f), new Vector3(-13.2f, 1.1f, 6.6f), 75);
        yield return PressTo(gen.reflectors[1], gen.reflectors[1].correctStep);
        yield return PressTo(gen.reflectors[2], gen.reflectors[2].correctStep);
        yield return Until(() => beam.Solved, 2, "beam reaches the receiver through 1 → 2 → 3");
        yield return new WaitForSeconds(.8f);
        Check(gen.Fill > .2f && gen.Fill < 1f, "receiver fills gradually");
        yield return Shot("09_working_beam", new Vector3(-13.3f, 2.1f, 4.4f), new Vector3(-13.2f, 1.1f, 6.6f), 75);
        yield return Shot("10_charged_receiver", new Vector3(-13.6f, 1.55f, 3.2f), new Vector3(-14.2f, 1.35f, 3.85f), 50);

        // J. Completion order and materialization.
        Status = runLabel + ": completion + materialization";
        yield return Until(() => gen.Current == GeneratorPuzzleController.Stage.Charging, 4, "receiver full → completion starts");
        Check(gen.reflectors.All(r => !r.Unlocked) && !gen.reflectors[0].Press(), "reflectors locked first");
        Check(gen.presentation.ReceiverFill >= 1f, "receiver charged");
        denied = reality.DeniedCount; transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        Check(reality.TransitionCount == transitions && reality.DeniedCount > denied, "X blocked during completion");
        float until2 = Time.realtimeSinceStartup + 14; bool hologramShot = false;
        while (gen.Current != GeneratorPuzzleController.Stage.ShardReady && Time.realtimeSinceStartup < until2)
        {
            maxAccent = Mathf.Max(maxAccent, gen.presentation.accentLight ? gen.presentation.accentLight.intensity : 0);
            maxCoilSpeed = Mathf.Max(maxCoilSpeed, gen.presentation.CoilSpeed);
            seenPhases.Add(materializer.Current);
            if (!hologramShot && materializer.Current == ShardMaterializer.Phase.Stabilizing) { hologramShot = true; yield return Shot("11_hologram", new Vector3(-13.55f, 1.85f, 3.35f), new Vector3(-14.2f, 1.78f, 3.85f), 45); }
            yield return null;
        }
        Check(gen.Current == GeneratorPuzzleController.Stage.ShardReady, "materialization finished, shard ready");
        Check(gen.presentation.PulseCount == 1 && maxCoilSpeed > 200 && maxAccent > .5f && maxAccent <= gen.presentation.accentPeak + .01f, "pulse, coil spin-up, short non-blinding light accent");
        Check(new[] { ShardMaterializer.Phase.ProjectorOn, ShardMaterializer.Phase.Forming, ShardMaterializer.Phase.Stabilizing, ShardMaterializer.Phase.Revealing, ShardMaterializer.Phase.ProjectorOff }.All(seenPhases.Contains), "projector → hologram → stabilize → physical → projector off");
        Check(materializer.MaterializationCount == 1 && gen.CompletionCount == 1, "one completion, one materialization");
        var meshT = shard.GetComponentInChildren<MeshFilter>().transform;
        Check(materializer.CenterDrift < .002f && materializer.MaxScaleSeen <= meshT.localScale.x + 1e-4f, "hologram/physical same centre, no scale overshoot");
        Check(!materializer.projector.activeSelf && !materializer.hologram.activeSelf && shard.gameObject.activeSelf && shard.Grab.enabled && shard.State == PhaseShardSequence.ShardState.Available, "projector off, hologram gone, physical shard grabbable");
        var mc = shard.GetComponentInChildren<MeshCollider>(); var mr = shard.GetComponentInChildren<MeshRenderer>();
        Check(mc && mc.enabled && mc.convex && mc.transform == meshT && mc.sharedMesh == meshT.GetComponent<MeshFilter>().sharedMesh && mr.transform == meshT, "collider is the crystal mesh itself (same mesh, same transform, convex)");
        Check(shard.GetComponentsInChildren<MeshRenderer>(true).Length == 1, "only the clean central crystal (no debris)");
        Check(FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(x => x.Id == PortalProgressController.ShardId.Purple) == 1, "one physical purple shard");
        Check(!materializer.Begin(), "repeat materialization rejected");
        yield return new WaitForSeconds(.6f);
        yield return Shot("12_physical_shard", new Vector3(-13.55f, 1.85f, 3.35f), new Vector3(-14.2f, 1.78f, 3.85f), 45);

        // K. Grab, early release, hold, flight.
        Status = runLabel + ": grab / release / flight";
        Move(new Vector3(-13.75f, 1.65f, 3.2f), shard.VisualCenter); yield return null;
        if (handPoseDriver) { handPoseDriver.enabled = false; handPoseDriver.transform.SetPositionAndRotation(eye.transform.position + eye.transform.forward * .43f + eye.transform.right * .23f - Vector3.up * .3f, Quaternion.LookRotation(eye.transform.forward, Vector3.up)); }
        bool keepWas = hand.keepSelectedTargetValid;
        hand.keepSelectedTargetValid = true;
        shard.EditorBeforeScriptedRelease -= ReleaseManual; shard.EditorBeforeScriptedRelease += ReleaseManual;
        var home = shard.transform.position;
        hand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)shard.Grab);
        yield return null;
        Check(shard.State == PhaseShardSequence.ShardState.Held && shard.Grab.isSelected, "right Near/Far interactor grabs the purple shard (Grip)");
        denied = reality.DeniedCount; yield return HoldX(.5f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Laboratory && reality.DeniedCount > denied, "X blocked while holding the shard");
        yield return new WaitForSeconds(.2f);
        Check(shard.HoldProgress < 1 && !shard.IsInserted, "early release before 2 s");
        hand.EndManualInteraction();
        yield return Until(() => shard.State == PhaseShardSequence.ShardState.Available, 3, "early release returns home smoothly");
        Check(shard.ReturnCount == 1 && Vector3.Distance(shard.transform.position, home) < .02f && shard.Grab.enabled, "back home, re-grab enabled");
        seenStates.Clear(); overlaps.Clear();
        hand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)shard.Grab);
        yield return null;
        Check(shard.MaxGrabJump < .08f, "no jerk on grab (visual centre jump " + shard.MaxGrabJump.ToString("F3") + " m)");
        yield return new WaitForSeconds(1.0f);
        yield return Shot("13_hold", eye.transform.position + eye.transform.right * .55f + Vector3.up * .05f, shard.VisualCenter, 55);
        follow = true; prevCenter = shard.VisualCenter;
        int framePulses = portal.GetComponentInChildren<PortalFramePulse>(true) ? portal.GetComponentInChildren<PortalFramePulse>(true).PlayCount : 0;
        bool flightShot = false;
        float until3 = Time.realtimeSinceStartup + 25;
        while (!shard.IsInserted && Time.realtimeSinceStartup < until3)
        {
            if (shard.State == PhaseShardSequence.ShardState.Flying && !flightShot && shard.transform.position.x > -9.5f)
            {
                flightShot = true; yield return Shot("14_flight", new Vector3(-9.6f, 2.2f, 2.0f), shard.transform.position, 70);
                denied = reality.DeniedCount; reality.EditorPrimary(true); yield return new WaitForSecondsRealtime(.5f); reality.EditorPrimary(false); reality.EditorReleasePrimary();
                Check(reality.DeniedCount > denied && reality.Layer == RealityShiftController.RealityLayer.Laboratory, "X blocked during flight");
            }
            if (shard.State >= PhaseShardSequence.ShardState.Slipping && shard.Grab.enabled) Check(false, "re-grab must be disabled during flight");
            yield return null;
        }
        follow = false;
        Check(shard.IsInserted && shard.InsertionCount == 1, "shard inserted once");
        Check(new[] { PhaseShardSequence.ShardState.Preparing, PhaseShardSequence.ShardState.Slipping, PhaseShardSequence.ShardState.Signaling, PhaseShardSequence.ShardState.Flying, PhaseShardSequence.ShardState.Approaching, PhaseShardSequence.ShardState.Inserting }.All(seenStates.Contains), "charge → slip → signal → flight → approach → insertion observed");
        Note($"travel {shard.LastTravelSeconds:F2}s, main flight {shard.LastMainFlightSeconds:F2}s, route start index {shard.RouteStartIndex}, snap {shard.SnapPositionError:F6} m / {shard.SnapAngleError:F4}°");
        Check(shard.SnapPositionError < .0001f && shard.SnapAngleError < .01f, "exact landing in the right socket");
        Check(shard.LastMainFlightSeconds > 3.6f && shard.LastMainFlightSeconds < 4.1f && shard.LastTravelSeconds < 7.5f, "flight not longer than needed (~6 s total)");
        Check(overlaps.Count == 0, "flight clearance: no walls/ceiling/furniture/player hit (" + string.Join("; ", overlaps) + ")");
        Check(shard.FlightVFX.LandingCount == 1 && shard.FlightVFX.LaunchCount == 1 && !shard.FlightVFX.TrailEmitting && shard.FlightVFX.ParticleCount <= PhaseShardFlightVFX.MaxParticles, "one launch, one landing effect, bounded particles");
        Check(!shard.Grab.enabled, "re-grab disabled after insertion");
        ReleaseManual(); hand.keepSelectedTargetValid = keepWas; shard.EditorBeforeScriptedRelease -= ReleaseManual; // restore the rig value (was hard-coded false)

        // L. Portal 2/3.
        Status = runLabel + ": portal 2/3";
        Move(portal.transform.TransformPoint(new Vector3(0, 1.95f, 4.2f)), portal.transform.TransformPoint(new Vector3(0, 1.85f, 0)));
        yield return Until(() => portal.PurpleSettled, 10, "purple socket flash, frame pulse, crack reveal, settle");
        var pulse = portal.GetComponentInChildren<PortalFramePulse>(true);
        Check(!pulse || pulse.PlayCount == framePulses + 1, "exactly one purple frame pulse");
        Check(portal.Count == 2 && portal.PurpleRegistered && portal.PurpleCrackVisible && portal.CrackVisible, "2/3: Crack_Purple visible and blue crack still visible");
        Check(!portal.ActivePortalVisible && !portal.IsActive && !portal.TryActivatePortal(), "active portal stays off at 2/3");
        int plays = portal.PurpleReaction.PlayCount;
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Purple) && portal.Count == 2 && portal.PurpleReaction.PlayCount == plays, "duplicate purple registration rejected, no duplicate effects");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Red), "red (cycle 3) cannot register");
        Check(progress.Current == GameProgress.Stage.AwaitingRed && progress.Restored == 2 && gen.Current == GeneratorPuzzleController.Stage.Delivered, "GameProgress: 2/3, awaiting cycle 3 (not created)");
        Check(GameObject.Find("Portal_Active_Purple") == null || !GameObject.Find("Portal_Active_Purple").activeInHierarchy, "Portal_Active_Purple not active");
        yield return new WaitForSeconds(1.2f);
        yield return Shot("15_portal_2of3", portal.transform.TransformPoint(new Vector3(0, 1.9f, 3.3f)), portal.transform.TransformPoint(new Vector3(0, 1.75f, 0)), 60);
        Move(Stand, GenPos); yield return null;
        denied = reality.DeniedCount; transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        Check(reality.TransitionCount == transitions && reality.DeniedCount > denied, "after 2/3 no phase task at the generator");
        Check(FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(x => x.Id == PortalProgressController.ShardId.Purple) == 1 && GameObject.FindObjectsByType<PhaseShardFlightVFX>(FindObjectsSortMode.None).Count(v => v.GetComponent<PhaseShardSequence>() && v.GetComponent<PhaseShardSequence>().Id == PortalProgressController.ShardId.Purple) == 1, "no duplicate runtime shard objects");
        Status = runLabel + ": done";
    }

    void ReleaseManual() { if (hand && hand.isPerformingManualInteraction && hand.hasSelection) hand.EndManualInteraction(); }

    IEnumerator BlueCalibration()
    {
        var network = reality.network; var puzzle = reality.puzzle;
        Move(new Vector3(-5.8f, 1.65f, 13.55f), new Vector3(-3.8f, .95f, 13.52f)); yield return null; yield return null;
        yield return Until(() => reality.Stage == RealityShiftController.CalibrationStage.ShiftRequired, 3, "blue: approach requests calibration");
        Vector3 before = origin.transform.position;
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && !reality.LoadingRoom && network.Ready, 8, "blue: Reality + central anomaly + two side anchors");
        Check(reality.ActivePhase == null, "blue: built-in blue phase (no external phase active)");
        for (int i = 0; i < PhaseCalibrationNetwork.AnchorCount; i++) { network.EditorInput(i, true); yield return new WaitForSeconds(1.05f); }
        Check(network.CompletedAnchors == 2, "blue: two anchors connected");
        yield return Until(() => network.BarrierOpen, 3, "blue: barrier opens");
        network.EditorInput(PhaseCalibrationNetwork.CoreIndex, true); yield return new WaitForSeconds(2.2f);
        Check(network.Calibrated && network.CalibrationCount == 1, "blue: core stabilized, calibration once");
        network.EditorReleaseInput();
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory, 6, "blue: return to laboratory");
        Check((origin.transform.position - before).sqrMagnitude < 1e-10f, "blue: XR Origin unchanged");
        Check(puzzle.CalibrationGranted && !puzzle.IsSolved, "blue: calibration unlocks rings");
    }

    IEnumerator PressTo(ReflectorUnit r, int step)
    {
        int guard = 0;
        while (r.Step != step && guard++ < 9)
        {
            r.Press();
            yield return null;
            while (r.Rotating) yield return null;
            yield return null;
        }
        Check(r.Step == step, r.name + " turned to step " + step + " with Trigger presses");
    }

    void LateUpdate()
    {
        if (!follow || !shard) return;
        seenStates.Add(shard.State);
        bool travelling = shard.State >= PhaseShardSequence.ShardState.Slipping && shard.State <= PhaseShardSequence.ShardState.Inserting;
        var c = shard.VisualCenter;
        if (travelling)
        {
            var d = c - prevCenter; float len = d.magnitude;
            if (len > .0001f)
                foreach (var hit in Physics.SphereCastAll(prevCenter, .08f, d / len, len, ~0, QueryTriggerInteraction.Ignore))
                {
                    var t = hit.collider.transform;
                    if (t.IsChildOf(shard.transform) || t.IsChildOf(origin.transform) || t.IsChildOf(portal.transform)) continue;
                    if (t.GetComponentInParent<ARAutoDoor>()) continue; // door leaves are opened by the transit request
                    overlaps.Add(Path(t));
                }
        }
        prevCenter = c;
    }
}
#endif
