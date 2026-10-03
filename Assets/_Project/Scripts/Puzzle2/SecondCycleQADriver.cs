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
    void OnDestroy() { Application.logMessageReceived -= OnLog; RestoreRig(); }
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
        locomotion = origin.GetComponentsInChildren<LocomotionProvider>(true);
        locomotionWas = locomotion.Select(l => l.enabled).ToArray();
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
        Check(GameObject.Find("Purple phase traces (runtime)") == null && GameObject.Find("Purple shard flight presentation") == null, "no stale runtime objects");
        Check(FindObjectsByType<RealityShiftController>(FindObjectsSortMode.None).Length == 1 && FindObjectsByType<XROrigin>(FindObjectsSortMode.None).Length == 1
            && FindObjectsByType<Meta.XR.MRUtilityKit.MRUK>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "single RealityShiftController / XR Origin / MRUK");
        Check(RealityShiftController.RegisteredPhaseCount == 1 && progress.SubscriptionCount == 1, "one registered phase, one progress subscription");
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
            var blue = FirstCycleQADriver.Get(); blue.RunFullCycle();
            float until = Time.realtimeSinceStartup + 240;
            while (!(FirstCycleQADriver.Status.StartsWith("PASS") || FirstCycleQADriver.Status.StartsWith("FAILED")) && Time.realtimeSinceStartup < until) yield return null;
            Note("FirstCycleQA: " + FirstCycleQADriver.Status);
            Note($"blue shard: travel {reality.shard.LastTravelSeconds:F3}s, main flight {reality.shard.LastMainFlightSeconds:F3}s, inserted {reality.shard.IsInserted}, snap {reality.shard.SnapPositionError:F6} m, insertions {reality.shard.InsertionCount}");
            Check(FirstCycleQADriver.Status.StartsWith("PASS"), "first cycle synthetic run PASS (FirstCycleQADriver.RunFullCycle)");
            Destroy(blue.gameObject); yield return null; yield return null;
            Bind();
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
        Check(traces.IsTraceVisible(0) && !traces.IsTraceVisible(1) && !traces.IsTraceVisible(2), "only the first trace visible");
        Check(traces.Poses != null && traces.OverlappingPairs == 0 && traces.Poses.Select(p => p.position).Distinct().Count() == 3, "three distinct, separated trace positions");
        Note("trace placement: " + PhaseTracePlacement.LastPlacement);
        var ep = eye.transform.position; Check(traces.Poses != null && traces.Poses.All(p => Vector3.Distance(p.position, ep) > 1f && Vector3.Distance(p.position, ep) < 4.6f), "traces within ray reach");
        yield return Shot("05_purple_reality_mode", eye.transform.position - eye.transform.forward * .3f + Vector3.up * .1f, eye.transform.position + eye.transform.forward * 2f, 80);
        denied = reality.DeniedCount;
        yield return HoldX(.6f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality && reality.DeniedCount > denied, "early return blocked with feedback");
        // Scan sequentially; protection against rescans / wrong order.
        traces.EditorInput(2, true); yield return new WaitForSeconds(.6f);
        Check(traces.Completed == 0, "holding on a not-yet-revealed trace does nothing");
        traces.EditorInput(0, true); yield return new WaitForSeconds(.5f);
        Check(traces.Progress > .2f && traces.Progress < 1f && traces.Completed == 0, "scan progresses only while held (~1 s)");
        yield return Until(() => traces.Completed == 1, 2, "trace 1 scanned");
        traces.EditorInput(-1, false); yield return new WaitForSeconds(.7f);
        Check(traces.LinkVisible(0) && traces.IsTraceVisible(1), "purple line points to trace 2, trace 2 revealed");
        traces.EditorInput(0, true); yield return new WaitForSeconds(.4f);
        Check(traces.Completed == 1 && traces.RejectedRescans > 0, "rescan of trace 1 rejected");
        traces.EditorInput(1, true); yield return Until(() => traces.Completed == 2, 2.5f, "trace 2 scanned");
        traces.EditorInput(-1, false); yield return new WaitForSeconds(.7f);
        traces.EditorInput(2, true); yield return Until(() => traces.Completed == 3, 2.5f, "trace 3 scanned → route stored");
        traces.EditorInput(-1, false); traces.EditorReleaseInput();
        yield return new WaitForSeconds(.8f);
        Check(traces.Complete && traces.Feedback.Contains("Маршрут восстановлен") && traces.SpawnCount == 1 && traces.ScanCount == 3, "panel: route restored, X to return");
        Check(traces.sequence.SequenceEqual(gen.reflectors.Select(r => r.glyph)), "MR order = reflector order (glyphs), not angles");
        yield return Shot("06_three_mr_traces", eye.transform.position - eye.transform.forward * .4f + Vector3.up * .15f, eye.transform.position + eye.transform.forward * 2f, 95);

        // G. Return.
        transitions = reality.TransitionCount;
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory, 5, "return with X after all three traces");
        Check(reality.TransitionCount == transitions + 1 && !reality.IsEditorPassthrough && !reality.dissolve.Hidden, "one return transition; passthrough off");
        Check((origin.transform.position - originPos).sqrMagnitude < 1e-10f && Quaternion.Angle(origin.transform.rotation, originRot) < .01f, "XR Origin unchanged after return");
        Check(reality.dissolve.phaseColor == blueColor && reality.ActivePhase == null, "dissolve colour restored to blue default (purple only within cycle 2)");
        yield return new WaitForSeconds(1.3f);
        Check(gen.Current == GeneratorPuzzleController.Stage.Tuning && gen.RouteApplied && gen.reflectors.All(r => r.Unlocked && r.SymbolActive), "symbols on reflectors, reflectors unlocked, tuning mode");
        Check(gen.terminal.SequenceVisible, "terminal shows the stored sequence");
        yield return Shot("07_restored_route", new Vector3(-13.9f, 1.62f, 5.0f), new Vector3(-15.25f, 1.2f, 6.0f), 50);

        // H. Re-entry keeps data, no duplicates.
        yield return HoldX(.6f);
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && !reality.LoadingRoom, 5, "repeat Reality Shift allowed while tuning");
        Check(traces.SpawnCount == 1 && traces.Completed == 3 && traces.GetComponentsInChildren<PhaseCalibrationTarget>(true).Length == 3 && GameObject.FindObjectsByType<PhaseTraceNetwork>(FindObjectsSortMode.None).Length == 1, "re-entry: no duplicate traces, data kept");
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
        Check(FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "one physical purple shard");
        Check(!materializer.Begin(), "repeat materialization rejected");
        yield return new WaitForSeconds(.6f);
        yield return Shot("12_physical_shard", new Vector3(-13.55f, 1.85f, 3.35f), new Vector3(-14.2f, 1.78f, 3.85f), 45);

        // K. Grab, early release, hold, flight.
        Status = runLabel + ": grab / release / flight";
        Move(new Vector3(-13.75f, 1.65f, 3.2f), shard.VisualCenter); yield return null;
        if (handPoseDriver) { handPoseDriver.enabled = false; handPoseDriver.transform.SetPositionAndRotation(eye.transform.position + eye.transform.forward * .43f + eye.transform.right * .23f - Vector3.up * .3f, Quaternion.LookRotation(eye.transform.forward, Vector3.up)); }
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
        ReleaseManual(); hand.keepSelectedTargetValid = false; shard.EditorBeforeScriptedRelease -= ReleaseManual;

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
        Check(FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1 && GameObject.FindObjectsByType<PhaseShardFlightVFX>(FindObjectsSortMode.None).Length == 1, "no duplicate runtime shard objects");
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
