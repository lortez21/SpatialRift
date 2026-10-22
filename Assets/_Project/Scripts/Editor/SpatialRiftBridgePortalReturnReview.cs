#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using Object = UnityEngine.Object;
using IOPath = System.IO.Path;

public static partial class SpatialRiftBridgeCommands
{
    static PortalReturnReviewDriver ReturnReviewDriver() => Resources.FindObjectsOfTypeAll<PortalReturnReviewDriver>()
        .FirstOrDefault(x => x && x.gameObject.scene.IsValid() && x.gameObject.scene.isLoaded);

    public static string PortalReturnReview(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        if (Cycle3RedQADriver.Running || SecondCycleQADriver.Running) return "REFUSED: cycle QA must finish first";
        var existing = ReturnReviewDriver();
        if (existing) return existing.SaveReport();
        var observer = Resources.FindObjectsOfTypeAll<C3FinaleReviewObserver>()
            .FirstOrDefault(o => o && o.gameObject.scene.IsValid());
        if (observer && !(C3FinaleReviewCapture.Read(observer, "complete") is bool done && done))
            return "REFUSED: finale observer must finish its 20-second stable-loop review and restore the rig first";
        var finale = Object.FindFirstObjectByType<PortalFinaleController>(FindObjectsInactive.Include);
        var reality = Object.FindFirstObjectByType<RealityShiftController>(FindObjectsInactive.Include);
        var entry = Object.FindFirstObjectByType<PortalReturnController>(FindObjectsInactive.Include);
        if (!finale || !finale.IsOpen || finale.AssetPresenter == null || !finale.AssetPresenter.IsStable)
            return "REFUSED: original-family portal must already be naturally open and stable";
        if (!entry || !entry.isActiveAndEnabled || entry.Current != PortalReturnController.ReturnState.Waiting
            || !reality || reality.RunCompleted || !reality.origin || !reality.origin.Camera || !reality.dissolve || !reality.dissolve.labRoot)
            return "REFUSED: fresh waiting return controller and complete laboratory/XR bindings required";
        if (reality.Layer != RealityShiftController.RealityLayer.Laboratory)
            return "REFUSED: laboratory layer required";
        var go = new GameObject("EditorOnly_PortalReturnReview") { hideFlags = HideFlags.DontSave, tag = "EditorOnly" };
        var driver = go.AddComponent<PortalReturnReviewDriver>();
        driver.Begin(args, finale, reality, entry);
        return driver.SaveReport();
    }

    public static string PortalReturnReport(string args)
    {
        var driver = ReturnReviewDriver();
        return driver ? driver.SaveReport() : "No return review exists. PortalReturnReview requires the fully open portal in Play Mode.";
    }
}

/// <summary>
/// Explicit editor simulation only. Disables tracking writers temporarily and supplies
/// camera-local samples to the actual production gate. Never repositions the XR Origin,
/// grants progression, invokes the return transition directly, or restores completed gameplay.
/// </summary>
[DefaultExecutionOrder(160)]
sealed class PortalReturnReviewDriver : MonoBehaviour
{
    sealed class ScreenSnapshot
    {
        public Renderer renderer;
        public Material[] materials;
        public bool enabled;
    }
    sealed class AnimatorSnapshot
    {
        public Animator animator;
        public bool enabled, keepState, writeDefaults;
        public float speed;
    }
    readonly StringBuilder notes = new StringBuilder();
    readonly HashSet<string> passes = new HashSet<string>(), failures = new HashSet<string>();
    readonly List<string> captures = new List<string>();
    readonly List<Object> ownedVisualObjects = new List<Object>();
    readonly List<Object> abortedVisualObjects = new List<Object>();
    ScreenSnapshot[] screenSnapshots = Array.Empty<ScreenSnapshot>();
    AnimatorSnapshot[] animatorSnapshots = Array.Empty<AnimatorSnapshot>();
    PortalFinaleController finale;
    RealityShiftController reality;
    PortalReturnController entry;
    Camera eye;
    CameraOverrideOption activePortalColorOption, activePortalDepthOption;
    bool portalCameraBaselineFound;
    Transform rig, lab;
    Behaviour[] poseDrivers;
    bool[] poseEnabled;
    XRBaseInputInteractor[] hands;
    bool[] handsActive;
    Vector3 eyeLocalPosition, eyeLocalScale, rigPosition, rigScale, desiredWorld;
    Quaternion eyeLocalRotation, rigRotation, desiredRotation;
    HashSet<int> canvasBaseline, networkBaseline;
    GameObject networkRoot;
    int networkChildren, flowCompletions, localCompletions, entryEvents, consoleErrors, expectedCommittedEntries;
    bool networkReady, poseSaved, drivingPose, restored, complete, subscribed;
    bool priorForcedTrackingLoss, priorForcedPassthroughFailure;
    bool captureCommitSnapshot, awaitingAbortRestore, abortRestoreObserved;
    float midCrossingMaxFrame, midCrossingRigDrift;
    int continuityGaps;
    bool injectContinuityGap, continuousCrossMove;
    bool joystickSuccess;
    ContinuousMoveProvider stickProvider;
    XRInputValueReader<Vector2> savedLeftMove, savedRightMove;
    float savedMoveSpeed;
    float startedAt;
    string label, reportFile, phase = "initializing";

    public string Summary => "phase=" + phase + " pass=" + passes.Count + " fail=" + failures.Count
        + " errors=" + consoleErrors + " captures=" + captures.Count + " finished=" + complete + " inputRestored=" + restored;

    public void Begin(string requested, PortalFinaleController source, RealityShiftController shift, PortalReturnController controller)
    {
        finale = source; reality = shift; entry = controller; eye = reality.origin.Camera;
        var activeCameraData = eye.GetComponent<UniversalAdditionalCameraData>();
        portalCameraBaselineFound = activeCameraData;
        if (activeCameraData)
        {
            activePortalColorOption = activeCameraData.requiresColorOption;
            activePortalDepthOption = activeCameraData.requiresDepthOption;
        }
        rig = reality.origin.transform; lab = reality.dissolve.labRoot;
        label = Safe(string.IsNullOrWhiteSpace(requested) ? "return" : requested) + "_"
            + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + System.Guid.NewGuid().ToString("N").Substring(0, 6);
        Directory.CreateDirectory(OutputRoot);
        reportFile = IOPath.Combine(OutputRoot, label + "_QA.txt");
        startedAt = Time.realtimeSinceStartup;
        injectContinuityGap = (requested ?? "").Contains("gap");
        joystickSuccess = (requested ?? "").Contains("stick");
        priorForcedTrackingLoss = entry.EditorForceTrackingLoss;
        priorForcedPassthroughFailure = entry.EditorForcePassthroughFailure;
        entry.EditorForceTrackingLoss = false;
        entry.EditorForcePassthroughFailure = false;
        notes.AppendLine("EDITOR SYNTHETIC HMD REVIEW. Uses actual PortalReturnController/LateUpdate and physical-crossing gate.");
        notes.AppendLine(joystickSuccess
            ? "Negative tests use camera-local poses. Final successful entry uses the EXISTING ContinuousMoveProvider with a manual left-stick input; camera-local position is held, no direct rig translation or BeginReturn call."
            : "Temporarily disables TrackedPoseDriver components affecting the eye and assigns CAMERA LOCAL pose only; XR Origin is never written.");
        notes.AppendLine("All capture times are observed runtime samples, not exact animation seeks. Game state stays Home at the end; stop Play to reset.");
        notes.AppendLine("Editor passthrough uses an opaque blue-grey placeholder, not real room footage. This review cannot prove Quest stereo comfort, passthrough permissions/compositor alpha, haptics, perceived audio or headset performance.");
        var veilShader = Resources.Load<Shader>("PortalFinale/ReturnVeil");
        Check("return shader imports without errors", veilShader && veilShader.isSupported && !ShaderUtil.ShaderHasError(veilShader),
            veilShader ? veilShader.name : "Missing Resources/PortalFinale/ReturnVeil shader");
        rigPosition = rig.position; rigRotation = rig.rotation; rigScale = rig.localScale;
        eyeLocalPosition = eye.transform.localPosition; eyeLocalRotation = eye.transform.localRotation; eyeLocalScale = eye.transform.localScale;
        poseSaved = true;
        poseDrivers = eye.GetComponentsInParent<Behaviour>(true)
            .Where(b => b && b.GetType().Name.IndexOf("TrackedPoseDriver", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        poseEnabled = poseDrivers.Select(b => b.enabled).ToArray();
        hands = rig.GetComponentsInChildren<XRBaseInputInteractor>(true);
        handsActive = hands.Select(h => h && h.isActiveAndEnabled).ToArray();
        canvasBaseline = SceneObjects<Canvas>().Select(x => x.GetInstanceID()).ToHashSet();
        networkBaseline = SceneObjects<PhaseCalibrationNetwork>().Select(x => x.GetInstanceID()).ToHashSet();
        networkRoot = reality.network ? C3FinaleReviewCapture.Read(reality.network, "root") as GameObject : null;
        networkChildren = networkRoot ? networkRoot.GetComponentsInChildren<Transform>(true).Length : 0;
        networkReady = reality.network && reality.network.Ready;
        SpatialRiftFlow.GameCompleted += OnFlowComplete;
        SpatialRiftFlow.FinalPortalEntered += OnEntry;
        entry.CompletedOnce += OnLocalComplete;
        Application.logMessageReceived += OnLog;
        subscribed = true;
        foreach (var driver in poseDrivers) driver.enabled = false;
        notes.AppendLine("Temporarily disabled pose writers: " + string.Join(", ", poseDrivers.Select(d => d.GetType().FullName + "@" + d.name)));
        desiredRotation = Quaternion.LookRotation(-finale.transform.forward, finale.transform.up);
        drivingPose = true;
        gameObject.AddComponent<PortalReturnReviewAfterRuntime>().owner = this;
        SetSample(new Vector3(0, PortalHeadCrossingGate.ApertureCenterY, 1.35f));
        StartCoroutine(RunSafely());
    }

    // Runs before production PortalReturnController's LateUpdate (order 220).
    void LateUpdate()
    {
        if (!drivingPose || !eye) return;
        Transform t = eye.transform;
        t.localPosition = t.parent ? t.parent.InverseTransformPoint(desiredWorld) : desiredWorld;
        t.localRotation = t.parent ? Quaternion.Inverse(t.parent.rotation) * desiredRotation : desiredRotation;
        if (captureCommitSnapshot)
        {
            // Capture once, immediately before production commits in the later LateUpdate.
            // Scanning/allocating snapshots of the entire lab on EVERY waiting frame can
            // stall the Editor and invalidate the very HMD continuity gate being tested.
            if (entry.Current == PortalReturnController.ReturnState.PreparingPassthrough)
            {
                CaptureAnimationBaseline();
                captureCommitSnapshot = false;
            }
            else if (entry.Current != PortalReturnController.ReturnState.Waiting) captureCommitSnapshot = false;
        }
        if (phase == "mid_crossing_passthrough_loss" && entry.Current == PortalReturnController.ReturnState.Waiting)
        {
            midCrossingMaxFrame = Mathf.Max(midCrossingMaxFrame, Time.unscaledDeltaTime);
            midCrossingRigDrift = Mathf.Max(midCrossingRigDrift, Vector3.Distance(rig.position, rigPosition));
        }
        if (entry.Current == PortalReturnController.ReturnState.Waiting
            && Time.unscaledDeltaTime > PortalHeadCrossingGate.MaximumSampleSeconds)
        {
            continuityGaps++;
            notes.AppendLine("OBSERVED editor continuity gap: dt=" + Time.unscaledDeltaTime.ToString("F4")
                + " frame=" + Time.frameCount + "; production gate must reject this discontinuity.");
        }
    }

    IEnumerator RunSafely()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(Review());
        try
        {
            while (stack.Count > 0)
            {
                bool moved = false;
                object current = null;
                Exception failure = null;
                try { moved = stack.Peek().MoveNext(); if (moved) current = stack.Peek().Current; }
                catch (Exception error) { failure = error; }
                if (failure != null) { Check("review exception", false, failure.ToString()); break; }
                if (!moved) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (current is IEnumerator nested) { stack.Push(nested); continue; }
                yield return current;
            }
        }
        finally
        {
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            RestoreInput();
            complete = true;
            phase = failures.Count == 0 ? "finished" : "finished_with_failures";
            SaveReport();
            Debug.Log("[PortalReturnReview] " + Summary + "\n" + reportFile);
        }
    }

    IEnumerator Review()
    {
        float y = PortalHeadCrossingGate.ApertureCenterY;
        phase = "negative_gates";
        yield return Hold(.5f);
        yield return Move(new Vector3(.1f, y, .7f), .6f);
        yield return Hold(.4f);
        Check("front approach alone does not enter", WaitingClean(), State());
        yield return Move(new Vector3(1.12f, y, .7f), .5f);
        yield return Hold(.25f);
        yield return Move(new Vector3(1.12f, y, -.25f), .7f);
        yield return Hold(.3f);
        Check("crossing outside aperture rejected", WaitingClean(), State());
        // Move to the rear while still rearward, then approach the plane backwards.
        yield return Move(new Vector3(0, y, -.4f), .5f);
        yield return Hold(.35f);
        yield return Move(new Vector3(0, y, .65f), .8f);
        Check("rear-to-front passage rejected", WaitingClean(), State());
        yield return Hold(.3f);
        entry.EditorForceTrackingLoss = true;
        yield return Move(new Vector3(0, y, -.25f), .7f);
        yield return Hold(.25f);
        entry.EditorForceTrackingLoss = false;
        yield return Hold(.4f);
        Check("tracking loss crossing rejected", WaitingClean() && !entry.Armed, State());
        RequireWaiting();

        phase = "passthrough_failure";
        yield return Move(new Vector3(0, y, .7f), .7f);
        yield return Hold(.4f);
        int failedBefore = entry.FailureCount;
        entry.EditorForcePassthroughFailure = true;
        yield return ContinuousCross(new Vector3(0, y, -.25f),
            PortalReturnController.ReturnState.PreparingPassthrough, "AR-failure crossing accepted");
        Check("AR failure waits before hiding lab", entry.Current == PortalReturnController.ReturnState.PreparingPassthrough
            && lab.gameObject.activeInHierarchy && !reality.RunCompleted, State());
        yield return Until(() => entry.FailureCount > failedBefore, 5.2f, "AR timeout failure callback");
        Check("AR failure preserves laboratory and completion", entry.FailureCount == failedBefore + 1 && WaitingClean()
            && ActiveLabRenderers() > 0 && !SpatialRiftFlow.IsGameCompleted && flowCompletions == 0 && entryEvents == 0, State());
        entry.EditorForcePassthroughFailure = false;
        RequireWaiting();
        yield return Hold(.2f);
        Check("failed-attempt transient objects cleaned", !SceneObjects<Transform>().Any(t => t.name == "PortalReturn_Sound (runtime)"), "No entry sound is constructed before AR readiness.");

        phase = "mid_crossing_passthrough_loss";
        captureCommitSnapshot = true;
        yield return Move(new Vector3(0, y, .7f), .8f);
        yield return Hold(.45f);
        yield return Until(() => entry.Armed, 2, "mid-loss test front gate armed");
        yield return ContinuousCross(new Vector3(0, y, .06f),
            PortalReturnController.ReturnState.Crossing, "mid-loss test crossing accepted");
        expectedCommittedEntries = 1;
        yield return Until(() => entry.Clock >= .4f, 3f, "mid-loss test reached 0.4 seconds");
        RememberOwnedVisuals(abortedVisualObjects);
        CheckScreenPhaseMaterials("aborted crossing at 0.4 seconds");
        Check("animator writers suspended during crossing", animatorSnapshots.Length > 0
            && animatorSnapshots.All(s => s.animator && !s.animator.enabled && s.animator.keepAnimatorStateOnDisable
                && !s.animator.writeDefaultValuesOnDisable && Mathf.Approximately(s.animator.speed, 0)),
            "Captured animators=" + animatorSnapshots.Length + "; material curves cannot write while enabled=false.");
        int beforeMidFailure = entry.FailureCount;
        awaitingAbortRestore = true;
        entry.EditorForcePassthroughFailure = true;
        yield return Until(() => entry.Current == PortalReturnController.ReturnState.Waiting && entry.FailureCount > beforeMidFailure,
            2f, "passthrough loss restores waiting laboratory");
        entry.EditorForcePassthroughFailure = false;
        Check("mid-crossing loss preserves game without completion", WaitingClean() && ActiveLabRenderers() > 0
            && entry.FailureCount == beforeMidFailure + 1 && flowCompletions == 0 && localCompletions == 0 && entryEvents == 0
            && !SpatialRiftFlow.IsGameCompleted, State());
        Check("same-frame abort restoration observed", abortRestoreObserved,
            "Exact material identities and Animator flags checked after production LateUpdate, before the next Animator evaluation.");
        // Allow the steady-loop policy to release its no-longer-needed reveal colour copy.
        yield return null;
        var resumedCamera = eye.GetComponent<UniversalAdditionalCameraData>();
        Check("aborted return restores active portal camera texture requirements",
            portalCameraBaselineFound && resumedCamera && finale.CameraTextureRestorePending
            && resumedCamera.requiresColorOption == activePortalColorOption
            && resumedCamera.requiresDepthOption == activePortalDepthOption,
            "Expected pre-entry colour/depth=" + activePortalColorOption + "/" + activePortalDepthOption
            + "; actual=" + (resumedCamera ? resumedCamera.requiresColorOption + "/" + resumedCamera.requiresDepthOption : "MISSING")
            + "; owner=" + finale.CameraTextureRestorePending);
        RequireWaiting();
        yield return Hold(.2f);
        Check("aborted crossing visuals disposed", abortedVisualObjects.Count > 0 && abortedVisualObjects.All(o => !o),
            "Owned aborted roots/materials/meshes=" + abortedVisualObjects.Count + "; remaining=" + abortedVisualObjects.Count(o => o));
        Check("aborted crossing audio disposed", !SceneObjects<Transform>().Any(t => t.name == "PortalReturn_Sound (runtime)"),
            "Committed attempt sound removed on rollback.");

        phase = "successful_passage";
        yield return Move(new Vector3(0, y, PortalHeadCrossingGate.PlaneZ + 1.1f), 1.2f);
        yield return Hold(.45f);
        Capture("01_approach_far", "Actual eye sample 1.1 portal-local metres in front of the plane; initial live approach response, no crossing.");
        yield return Move(new Vector3(0, y, .65f), 1f);
        yield return Hold(.45f);
        Capture("01b_approach_close", "Actual eye sample near the portal, still in front; stronger live approach response, no crossing.");
        // The synchronous capture can produce a long editor frame. Reacquire the
        // uninterrupted front dwell before testing the production crossing gate.
        yield return Hold(.55f);
        Check("front gate armed after capture", entry.Armed, State());
        if(joystickSuccess) yield return JoystickCross();
        else yield return ContinuousCross(new Vector3(0, y, .06f),
            PortalReturnController.ReturnState.Crossing, "successful crossing accepted");
        expectedCommittedEntries = 2;
        Check("successful entry follows one aborted committed attempt", entry.EntryCount == expectedCommittedEntries && entryEvents == 0 && !reality.RunCompleted,
            "Second physical passage has begun; first committed passage rolled back, completion/time event remains deferred until Home. " + State());
        RememberOwnedVisuals();
        yield return AtClock(.30f, "02_crossing_030", "Peripheral energy fold after actual crossing.");
        yield return AtClock(.80f, "03_crossing_080", "The laboratory retreats while the centre remains readable.");
        CheckScreenPhaseMaterials("successful crossing at 0.8 seconds");
        Capture("03b_room_context", "Independent context camera observing the same live retreat state.", true);
        yield return AtClock(1.30f, "04_crossing_130", "Late laboratory dissolution and diminishing portal field.");
        yield return AtClock(2.20f, "05_trace_220", "Laboratory removed; residual spatial energy decays. Editor placeholder is not real passthrough footage.");
        Capture("05b_trace_context_220", "Independent context-angle camera sees the late spatial trace at the original portal plane, behind the player's current forward gaze. Same live runtime sample; Editor background is a passthrough placeholder.", true);
        yield return Until(() => entry.Completed, 4f, "terminal Home state");
        yield return Hold(.25f);
        Capture("06_home", "Actual terminal Home state; final result scene may be appearing additively. Opaque editor passthrough placeholder.");
        CheckHome();
        phase = "terminal_input_checks";
        reality.EditorPrimary(false);
        yield return Hold(.1f);
        reality.EditorPrimary(true);
        yield return Hold(2f);
        reality.EditorPrimary(false); reality.EditorReleasePrimary();
        yield return Hold(.2f);
        Check("X cannot restart MR after completion", entry.Completed && reality.RunCompleted
            && reality.Layer == RealityShiftController.RealityLayer.Home && !lab.gameObject.activeInHierarchy, State());
        // Additional synthetic head movement cannot emit a second completion.
        yield return Move(new Vector3(0, y, .65f), .65f);
        yield return Move(new Vector3(0, y, .02f), .65f);
        yield return Hold(.2f);
        Check("completion events fire once", flowCompletions == 1 && localCompletions == 1 && entryEvents == 1
            && entry.CompletionCount == 1 && entry.EntryCount == 2 && entry.FailureCount == 2, State());
        CheckHome();
    }

    bool WaitingClean() => entry.Current == PortalReturnController.ReturnState.Waiting && entry.EntryCount == expectedCommittedEntries
        && entry.CompletionCount == 0 && !reality.RunCompleted && reality.Layer == RealityShiftController.RealityLayer.Laboratory
        && lab && lab.gameObject.activeInHierarchy;
    void RequireWaiting()
    {
        if (!WaitingClean()) throw new InvalidOperationException("Negative test unexpectedly left the waiting laboratory state: " + State());
    }
    void SetSample(Vector3 portalLocal) { desiredWorld = finale.transform.TransformPoint(portalLocal); }
    IEnumerator JoystickCross()
    {
        stickProvider=rig.GetComponentsInChildren<ContinuousMoveProvider>(true).FirstOrDefault(p=>p.isActiveAndEnabled);
        if(!stickProvider)throw new InvalidOperationException("No enabled production ContinuousMoveProvider");
        savedLeftMove=stickProvider.leftHandMoveInput; savedRightMove=stickProvider.rightHandMoveInput;
        savedMoveSpeed=stickProvider.moveSpeed;
        // The earlier negative tests move the synthetic camera, not the body. Put the
        // body UNDER that head before testing CharacterController locomotion; a camera
        // several metres from its capsule is not a representative player setup.
        var stagedHead=eye.transform.position;
        var capsule=rig.GetComponent<CharacterController>(); bool capsuleWas=capsule && capsule.enabled;
        if(capsule)capsule.enabled=false;
        rig.position=new Vector3(stagedHead.x,rig.position.y,stagedHead.z);
        eye.transform.position=stagedHead;
        if(capsule)capsule.enabled=capsuleWas;
        Physics.SyncTransforms();
        yield return Hold(.6f);
        notes.AppendLine("JOYSTICK FIXTURE: body staged beneath synthetic HMD before input; local head="+eye.transform.localPosition+"; rig="+rig.position);
        var left=new XRInputValueReader<Vector2>("QA left stick",XRInputValueReader.InputSourceMode.ManualValue);
        var right=new XRInputValueReader<Vector2>("QA right stick",XRInputValueReader.InputSourceMode.ManualValue);
        stickProvider.leftHandMoveInput=left; stickProvider.rightHandMoveInput=right;
        stickProvider.moveSpeed=label.Contains("slow")?.7f:savedMoveSpeed;
        var before=rig.position; var localBefore=eye.transform.localPosition;
        drivingPose=false;
        left.manualValue=Vector2.up;
        float deadline=Time.realtimeSinceStartup+6f;
        float nextDiagnostic=0;var priorRig=rig.position;
        var moveRequested=typeof(PortalReturnController).GetMethod("ContinuousMoveRequested",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        while(entry.Current==PortalReturnController.ReturnState.Waiting && Time.realtimeSinceStartup<deadline)
        {
            yield return null;
            var step=rig.position-priorRig;priorRig=rig.position;
            if(Time.realtimeSinceStartup>=nextDiagnostic || step.magnitude>.025f)
            {
                nextDiagnostic=Time.realtimeSinceStartup+.1f;
                notes.AppendLine($"STICK dt={Time.unscaledDeltaTime:F5} step={step:F5} provider={stickProvider.locomotionState} requested={moveRequested.Invoke(entry,null)} input={left.ReadValue()} {State()}");
            }
        }
        left.manualValue=Vector2.zero;
        Check("joystick moves the real XR Origin",Vector3.Distance(before,rig.position)>.35f,
            "provider="+stickProvider.GetType().Name+"; delta="+(rig.position-before)+"; "+State());
        Check("joystick crossing keeps camera local position",Vector3.Distance(localBefore,eye.transform.localPosition)<.0001f,State());
        Check("joystick accepted by production return gate",entry.Current!=PortalReturnController.ReturnState.Waiting,State());
        if(entry.Current==PortalReturnController.ReturnState.Waiting)throw new InvalidOperationException("Joystick entry failed: "+State());
        // From acceptance onward the return itself must not move the origin.
        rigPosition=rig.position; rigRotation=rig.rotation;
        yield return Until(()=>entry.Current==PortalReturnController.ReturnState.Crossing,2f,"successful joystick crossing committed");
        desiredWorld=eye.transform.position;
        drivingPose=true;
        RestoreStickInput();
    }
    void RestoreStickInput()
    {
        if(!stickProvider || savedLeftMove==null)return;
        stickProvider.leftHandMoveInput=savedLeftMove; stickProvider.rightHandMoveInput=savedRightMove;
        stickProvider.moveSpeed=savedMoveSpeed;
        savedLeftMove=savedRightMove=null;
    }
    IEnumerator ContinuousCross(Vector3 target, PortalReturnController.ReturnState expected, string label)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            int gapsBefore = continuityGaps, entriesBefore = entry.EntryCount, failuresBefore = entry.FailureCount;
            continuousCrossMove = true;
            yield return Move(target, .85f);
            continuousCrossMove = false;
            float deadline = Time.realtimeSinceStartup + 1.5f;
            while (entry.Current != expected && Time.realtimeSinceStartup < deadline) yield return null;
            if (entry.Current == expected)
            {
                Check(label, true, State() + "; attempt=" + (attempt + 1));
                yield break;
            }
            // Never relax the production gate or invoke BeginReturn. Retry a physical path
            // only when an OBSERVED Editor sample gap invalidated an uncommitted attempt.
            bool interrupted = continuityGaps > gapsBefore
                && entry.Current == PortalReturnController.ReturnState.Waiting
                && entry.EntryCount == entriesBefore && entry.FailureCount == failuresBefore;
            if (!interrupted || attempt == 2)
            {
                Check(label, false, State());
                throw new InvalidOperationException(label + " failed without an available continuity retry: " + State());
            }
            notes.AppendLine("INCONCLUSIVE interrupted attempt " + (attempt + 1) + " for " + label
                + "; no transition was accepted. Returning to the front and repeating the real HMD path.");
            yield return Move(new Vector3(0, PortalHeadCrossingGate.ApertureCenterY, .7f), .8f);
            yield return Hold(.45f);
            yield return Until(() => entry.Armed, 2, label + " rearmed after Editor interruption");
        }
    }
    IEnumerator Move(Vector3 targetLocal, float duration)
    {
        Vector3 from = desiredWorld, to = finale.transform.TransformPoint(targetLocal);
        float elapsed = 0;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, .04f);
            desiredWorld = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / duration)));
            if (injectContinuityGap && continuousCrossMove && elapsed / duration > .42f)
            {
                injectContinuityGap = false;
                notes.AppendLine("FAULT INJECTION: one 250ms Editor frame stall during the first intended crossing.");
                System.Threading.Thread.Sleep(250);
            }
            yield return null;
        }
        desiredWorld = to;
        yield return null;
    }
    IEnumerator Hold(float seconds)
    {
        float elapsed = 0;
        while (elapsed < seconds) { elapsed += Mathf.Min(Time.unscaledDeltaTime, .06f); yield return null; }
    }
    IEnumerator Until(Func<bool> condition, float timeout, string check)
    {
        float start = Time.realtimeSinceStartup;
        while (!condition() && Time.realtimeSinceStartup - start < timeout) yield return null;
        Check(check, condition(), State());
        if (!condition()) throw new InvalidOperationException(check + " timed out: " + State());
    }
    IEnumerator AtClock(float seconds, string key, string description)
    {
        yield return Until(() => entry.Clock >= seconds || entry.Completed, 8f, "clock " + seconds.ToString("F2"));
        // Capture the already-evaluated runtime sample. Avoid WaitForEndOfFrame,
        // which can stall editor automation when the Game view loses focus.
        yield return null;
        Capture(key, description);
    }

    void CaptureAnimationBaseline()
    {
        screenSnapshots = lab.GetComponentsInChildren<Renderer>(true)
            .Where(r => r && r.sharedMaterials.Any(m => m && m.name.StartsWith("M_Computer_Screen_", StringComparison.Ordinal)))
            .Select(r => new ScreenSnapshot { renderer = r, materials = r.sharedMaterials, enabled = r.enabled }).ToArray();
        animatorSnapshots = lab.GetComponentsInChildren<Animator>(true)
            .Select(a => new AnimatorSnapshot { animator = a, enabled = a.enabled, keepState = a.keepAnimatorStateOnDisable,
                writeDefaults = a.writeDefaultValuesOnDisable, speed = a.speed }).ToArray();
    }

    void CheckScreenPhaseMaterials(string stage)
    {
        Check("computer screen fixture found", screenSnapshots.Length > 0,
            "Original source materials beginning M_Computer_Screen_: renderers=" + screenSnapshots.Length + ". Includes inactive objects.");
        foreach (var snapshot in screenSnapshots)
        {
            var renderer = snapshot.renderer;
            bool valid = renderer && (!renderer.enabled || renderer.sharedMaterials.All(m => m && m.shader
                && m.shader.name == "SpatialRift/LabPhaseDissolve"));
            Check("computer screen phase material " + stage + " " + (renderer ? renderer.GetInstanceID() : 0), valid,
                (renderer ? C3FinaleReviewCapture.Hierarchy(renderer.transform) + "; enabled=" + renderer.enabled + "; slots="
                    + string.Join(", ", renderer.sharedMaterials.Select(m => m && m.shader ? m.shader.name + " / " + m.name : "MISSING")) : "Missing renderer"));
        }
    }

    internal void ObserveAfterRuntime()
    {
        if (!awaitingAbortRestore || !entry || entry.Current != PortalReturnController.ReturnState.Waiting) return;
        awaitingAbortRestore = false;
        abortRestoreObserved = true;
        Check("aborted crossing restores original screen material identities", screenSnapshots.Length > 0
            && screenSnapshots.All(s => s.renderer && s.renderer.enabled == s.enabled && s.renderer.sharedMaterials.SequenceEqual(s.materials)),
            "Compared each original slot identity at rollback before any next-frame Animator update; screen renderers=" + screenSnapshots.Length);
        Check("aborted crossing restores Animator enabled keep and write-default flags", animatorSnapshots.Length > 0
            && animatorSnapshots.All(s => s.animator && s.animator.enabled == s.enabled
                && s.animator.keepAnimatorStateOnDisable == s.keepState && s.animator.writeDefaultValuesOnDisable == s.writeDefaults
                && Mathf.Approximately(s.animator.speed, s.speed)),
            "Exact enabled, keepAnimatorStateOnDisable, writeDefaultValuesOnDisable and speed compared for " + animatorSnapshots.Length + " animators.");
    }

    void RememberOwnedVisuals(List<Object> destination = null)
    {
        destination = destination ?? ownedVisualObjects;
        if (entry.Visuals == null || !entry.Visuals.Root) return;
        destination.Add(entry.Visuals.Root.gameObject);
        foreach (var renderer in entry.Visuals.Root.GetComponentsInChildren<Renderer>(true))
            destination.AddRange(renderer.sharedMaterials.Where(m => m));
        foreach (var filter in entry.Visuals.Root.GetComponentsInChildren<MeshFilter>(true))
            if (filter.sharedMesh) destination.Add(filter.sharedMesh);
        Check("return visual root independent of laboratory and XR rig", !entry.Visuals.Root.IsChildOf(lab)
            && !entry.Visuals.Root.IsChildOf(rig), C3FinaleReviewCapture.Hierarchy(entry.Visuals.Root));
    }
    int ActiveLabRenderers() => lab ? lab.GetComponentsInChildren<Renderer>(true).Count(r => r && r.enabled && r.gameObject.activeInHierarchy) : -1;
    void CheckHome()
    {
        Check("terminal completion state", entry.Completed && reality.RunCompleted && SpatialRiftFlow.IsGameCompleted
            && reality.Layer == RealityShiftController.RealityLayer.Home, State());
        Check(joystickSuccess?"return does not move XR Origin after joystick entry":"XR Origin pose never changed", Vector3.Distance(rig.position, rigPosition) < .00001f
            && Quaternion.Angle(rig.rotation, rigRotation) < .001f && rig.localScale == rigScale,
            "translation=" + Vector3.Distance(rig.position, rigPosition).ToString("F7") + "; angle=" + Quaternion.Angle(rig.rotation, rigRotation).ToString("F6"));
        Check("laboratory renderers absent", !lab.gameObject.activeInHierarchy && ActiveLabRenderers() == 0, "Active drawing renderers=" + ActiveLabRenderers());
        Check("laboratory colliders absent", lab.GetComponentsInChildren<Collider>(true).All(c => !c || !c.enabled || !c.gameObject.activeInHierarchy), "Disabled laboratory has no active collision objects.");
        Check("existing hand interactors retained", hands.Where((h, i) => handsActive[i]).All(h => h && h.isActiveAndEnabled),
            "baseline active=" + handsActive.Count(v => v) + "; current active=" + hands.Count(h => h && h.isActiveAndEnabled));
        var currentCanvas = SceneObjects<Canvas>().Select(c => c.GetInstanceID()).ToHashSet();
        Check("new Canvases confined to approved result scene", SceneObjects<Canvas>().All(c => canvasBaseline.Contains(c.GetInstanceID())
            || c.gameObject.scene.name == RunResults.ResultsScene), "baseline=" + canvasBaseline.Count + "; current=" + currentCanvas.Count);
        var currentNetworks = SceneObjects<PhaseCalibrationNetwork>().Select(n => n.GetInstanceID()).ToHashSet();
        var currentRoot = reality.network ? C3FinaleReviewCapture.Read(reality.network, "root") as GameObject : null;
        Check("no MR calibration network spawned", currentNetworks.SetEquals(networkBaseline) && currentRoot == networkRoot
            && (reality.network && reality.network.Ready) == networkReady
            && (!currentRoot || currentRoot.GetComponentsInChildren<Transform>(true).Length == networkChildren),
            "Network identities, root and child count compared with pre-return baseline.");
        Check("Editor camera placeholder policy", reality.IsEditorPassthrough && eye.clearFlags == CameraClearFlags.SolidColor
            && Mathf.Abs(eye.backgroundColor.a - 1) < .001f && !eye.allowHDR,
            "Editor background=" + eye.backgroundColor + ". Device branch must use transparent alpha; not measured here.");
        Check("owned return visuals disposed", entry.Visuals == null && ownedVisualObjects.Count > 0 && ownedVisualObjects.All(o => !o),
            "Captured owned roots/materials/meshes=" + ownedVisualObjects.Count + "; live=" + ownedVisualObjects.Count(o => o));
        Check("owned return audio removed", !SceneObjects<Transform>().Any(t => t.name == "PortalReturn_Sound (runtime)"), "No remaining return sound root.");
        Check("no unexpected console errors", consoleErrors == 0, "Errors/exceptions/asserts=" + consoleErrors);
    }

    void Capture(string key, string description, bool context = false)
    {
        const int width = 1280, height = 720;
        var go = new GameObject("EditorOnly_PortalReturnCaptureCamera") { hideFlags = HideFlags.HideAndDontSave, tag = "EditorOnly" };
        Camera capture = go.AddComponent<Camera>();
        capture.CopyFrom(eye); capture.enabled = false;
        capture.aspect = width / (float)height; capture.ResetProjectionMatrix();
        capture.transform.SetPositionAndRotation(eye.transform.position, eye.transform.rotation);
        if (context)
        {
            Vector3 target = finale.transform.TransformPoint(new Vector3(0, 1.58f, .15f));
            Vector3 position = finale.transform.TransformPoint(new Vector3(1.35f, 1.8f, 3.5f));
            capture.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, finale.transform.up));
            capture.fieldOfView = 58;
        }
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        var sourceData = eye.GetComponent<UniversalAdditionalCameraData>();
        if (sourceData)
        {
            data.renderPostProcessing = sourceData.renderPostProcessing;
            data.requiresColorOption = sourceData.requiresColorOption;
            data.requiresDepthOption = sourceData.requiresDepthOption;
            data.volumeLayerMask = sourceData.volumeLayerMask;
            data.antialiasing = sourceData.antialiasing;
        }
        RenderTexture previous = RenderTexture.active;
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
        Texture2D pixels = null;
        try
        {
            capture.targetTexture = rt;
            capture.Render();
            RenderTexture.active = rt;
            pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
            string path = IOPath.Combine(OutputRoot, label + "_" + key + ".png");
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            File.WriteAllText(IOPath.ChangeExtension(path, ".txt"), "LIVE RUNTIME, SYNTHETIC EDITOR HMD INPUT. NOT A HEADSET CAPTURE.\n"
                + description + "\n" + State() + "\nCamera=" + capture.transform.position.ToString("F5")
                + " rotation=" + capture.transform.eulerAngles.ToString("F3") + " FOV=" + capture.fieldOfView
                + "\n1280x720 project-default sRGB readback; no gamma transform, material/renderer override or progression seek.\n"
                + "Editor passthrough background is a placeholder. Context camera=" + context);
            captures.Add(path); notes.AppendLine("CAPTURE " + path + "\n" + State());
        }
        finally
        {
            capture.targetTexture = null; RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            if (pixels) Object.DestroyImmediate(pixels);
            Object.DestroyImmediate(go);
        }
    }

    void RestoreInput()
    {
        if (restored) return;
        RestoreStickInput();
        drivingPose = false;
        if (entry)
        {
            entry.EditorForceTrackingLoss = priorForcedTrackingLoss;
            entry.EditorForcePassthroughFailure = priorForcedPassthroughFailure;
        }
        if (reality) { reality.EditorPrimary(false); reality.EditorReleasePrimary(); }
        if (poseSaved && eye)
        {
            eye.transform.localPosition = eyeLocalPosition;
            eye.transform.localRotation = eyeLocalRotation;
            eye.transform.localScale = eyeLocalScale;
        }
        if (poseDrivers != null)
            for (int i = 0; i < poseDrivers.Length; i++) if (poseDrivers[i]) poseDrivers[i].enabled = poseEnabled[i];
        restored = true;
        if (subscribed)
        {
            SpatialRiftFlow.GameCompleted -= OnFlowComplete;
            SpatialRiftFlow.FinalPortalEntered -= OnEntry;
            if (entry) entry.CompletedOnce -= OnLocalComplete;
            Application.logMessageReceived -= OnLog;
            subscribed = false;
        }
        Check("temporary eye pose and input restored", !eye || !poseSaved || (eye.transform.localPosition == eyeLocalPosition
            && Quaternion.Angle(eye.transform.localRotation, eyeLocalRotation) < .001f
            && poseDrivers.Where((p, i) => p && p.enabled != poseEnabled[i]).Count() == 0),
            "Only test-owned camera pose, synthetic input flags and tracking-driver enable states restored. Terminal gameplay remains untouched.");
    }
    void OnFlowComplete() { flowCompletions++; }
    void OnLocalComplete() { localCompletions++; }
    void OnEntry() { entryEvents++; }
    void OnLog(string message, string stack, LogType kind)
    {
        if (kind != LogType.Error && kind != LogType.Exception && kind != LogType.Assert) return;
        consoleErrors++; notes.AppendLine("CONSOLE " + kind + ": " + message + "\n" + stack);
    }
    void Check(string key, bool success, string detail)
    {
        if ((success ? passes : failures).Add(key)) notes.AppendLine((success ? "PASS " : "FAIL ") + key + ": " + detail);
    }
    string State() => "UTC=" + DateTime.UtcNow.ToString("o") + " frame=" + Time.frameCount + " phase=" + phase
        + " return=" + (entry ? entry.Current.ToString() : "MISSING") + " clock=" + (entry ? entry.Clock.ToString("F4") : "MISSING")
        + " armed=" + (entry && entry.Armed) + " entries=" + (entry ? entry.EntryCount : -1) + " failures=" + (entry ? entry.FailureCount : -1)
        + " completeEvents=" + flowCompletions + "/" + localCompletions + " entryEvents=" + entryEvents
        + " layer=" + (reality ? reality.Layer.ToString() : "MISSING") + " labActive=" + (lab && lab.gameObject.activeInHierarchy)
        + " headLocal=" + (eye && finale ? finale.transform.InverseTransformPoint(eye.transform.position).ToString("F5") : "MISSING")
        + " midCrossingMaxFrame=" + midCrossingMaxFrame.ToString("F4") + " midCrossingRigDrift=" + midCrossingRigDrift.ToString("F6");
    static T[] SceneObjects<T>() where T : Component => Resources.FindObjectsOfTypeAll<T>()
        .Where(t => t && t.gameObject.scene.IsValid() && t.gameObject.scene.isLoaded).ToArray();
    static string Safe(string value) => new string((value ?? "return").Select(c => IOPath.GetInvalidFileNameChars().Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
    static string OutputRoot => IOPath.GetFullPath(IOPath.Combine(Application.dataPath, "..", "AuditBackups", "20261016-Portal-Return", "Outputs"));
    public string SaveReport()
    {
        if (string.IsNullOrEmpty(reportFile)) return Summary;
        File.WriteAllText(reportFile, "PORTAL RETURN REVIEW\n" + Summary + "\nElapsed=" + (Time.realtimeSinceStartup - startedAt).ToString("F2")
            + "s\n" + notes + "\nCURRENT " + State() + "\nCaptures:\n" + string.Join("\n", captures));
        return Summary + "\n" + reportFile;
    }
    void OnDisable()
    {
        if (!complete && !string.IsNullOrEmpty(reportFile)) notes.AppendLine("INTERRUPTED before review completion; restoring only test input and pose.");
        RestoreInput();
        if (!string.IsNullOrEmpty(reportFile)) SaveReport();
    }
    void OnDestroy() { RestoreInput(); }
}

// Observe rollback in the same frame, after the production controller (order 220),
// so resumed PPtr animation cannot advance before material-identity assertions.
[DefaultExecutionOrder(1000)]
sealed class PortalReturnReviewAfterRuntime : MonoBehaviour
{
    internal PortalReturnReviewDriver owner;
    void LateUpdate() { if (owner) owner.ObserveAfterRuntime(); }
}
#endif
