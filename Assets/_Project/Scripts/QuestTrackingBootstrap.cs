using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using CommonUsages = UnityEngine.XR.CommonUsages;

/// <summary>Initializes one floor-based tracking space without writing tracked camera/controller poses.</summary>
[DefaultExecutionOrder(-20000)]
[DisallowMultipleComponent]
public sealed class QuestTrackingBootstrap : MonoBehaviour
{
    public XROrigin origin;
    public Transform entrance;
    [Tooltip("Authored world direction for the first automatic alignment. Keep this marker outside the XR rig.")]
    public Transform startupForward;
    public Vector3 spawnFloor;
    [Tooltip("Common head/controller/ray correction after valid Floor tracking. Absolute, never accumulated.")]
    [Min(0)] public float floorHeightCorrection = .18f;
    [Min(.1f)] public float stableTrackingSeconds = .75f;
    // Legacy authoring-tool compatibility only. No startup Canvas or input prompt is created.
    [HideInInspector] public TMPro.TMP_FontAsset font;
    public bool Ready { get; private set; }
    public bool CanInteract => !runtimeEnabled || (Ready && !gated);
    public string Status { get; private set; }
    public int StartupAlignmentCount { get; private set; }
    public bool StartupViewHidden { get; private set; }

    readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
    XRInputSubsystem input;
    LocomotionProvider[] providers;
    bool[] priorEnabled;
    XRBodyTransformer body;
    bool priorBody, gated, runtimeEnabled, rebasing;
    float validSince = -1, nextRequest;
    int rebaseFrame;
    Vector3 stableHead, lastHead, lastForward, rebaseHead, rebaseForward;
    Quaternion stableRotation;
    int savedMask;
    CameraClearFlags savedClear;
    Color savedBackground;

    void Awake()
    {
        if (!origin) origin = GetComponent<XROrigin>();
        if (!HasRig())
        {
            Debug.LogError("[QuestStartup] Missing XR Origin, camera, or separate common Camera Offset. Startup is not configured.", this);
            enabled = false; return;
        }
        providers = origin.GetComponentsInChildren<LocomotionProvider>(true);
        body = origin.GetComponentInChildren<XRBodyTransformer>(true);
#if UNITY_ANDROID && !UNITY_EDITOR
        runtimeEnabled = true;
#endif
        if (!runtimeEnabled) return;
        HideStartupView();
        Gate();
        SetStatus("Waiting for valid Floor tracking. Wear the headset in a lit, configured play space; no controller confirmation is required.");
    }

    bool HasRig() => origin && origin.Camera && origin.CameraFloorOffsetObject
        && origin.CameraFloorOffsetObject.transform != origin.transform
        && origin.CameraFloorOffsetObject.transform != origin.Camera.transform;

    void Gate()
    {
        if (gated || providers == null) return;
        priorEnabled = providers.Select(p => p && p.enabled).ToArray();
        foreach (var p in providers) if (p) p.enabled = false;
        priorBody = body && body.enabled;
        if (body) body.enabled = false;
        gated = true;
    }

    void Release()
    {
        if (!gated) return;
        if (body) body.enabled = priorBody;
        for (int i = 0; i < providers.Length; i++) if (providers[i]) providers[i].enabled = priorEnabled[i];
        gated = false;
    }

    void SetStatus(string text)
    {
        if (Status == text) return;
        Status = text;
        Debug.Log("[QuestStartup] " + text, this);
    }

    static bool Finite(Vector3 p) => IsFinite(p.x) && IsFinite(p.y) && IsFinite(p.z);
    static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    static bool ValidRotation(Quaternion q) => IsFinite(q.x) && IsFinite(q.y) && IsFinite(q.z) && IsFinite(q.w)
        && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > .5f;

    bool ReadTracking(out Vector3 raw, out Quaternion rotation)
    {
        var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        raw = default; rotation = Quaternion.identity;
        return device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked
            && device.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state)
            && (state & (InputTrackingState.Position | InputTrackingState.Rotation)) == (InputTrackingState.Position | InputTrackingState.Rotation)
            && device.TryGetFeatureValue(CommonUsages.devicePosition, out raw)
            && device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation)
            && Finite(raw) && ValidRotation(rotation);
    }

    void Update()
    {
        if (!runtimeEnabled) return;
        if (input == null || !input.running)
        {
            SubsystemManager.GetSubsystems(inputs);
            var found = inputs.FirstOrDefault(s => s.running);
            if (found != input)
            {
                if (input != null) input.trackingOriginUpdated -= OriginUpdated;
                input = found;
                if (input != null) input.trackingOriginUpdated += OriginUpdated;
            }
        }
        bool floor = input != null && input.running && input.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor;
        bool tracked = ReadTracking(out var raw, out var rotation);
        if (!floor && input != null && input.running && Time.unscaledTime >= nextRequest)
        {
            nextRequest = Time.unscaledTime + 1;
            bool accepted = input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            Debug.Log($"[QuestStartup] FLOOR_REQUEST accepted={accepted} actual={input.GetTrackingOriginMode()} supported={input.GetSupportedTrackingOriginModes()}");
        }
        ProcessTracking(floor, tracked, raw, rotation, Time.unscaledTime);
    }

    void ProcessTracking(bool floor, bool tracked, Vector3 raw, Quaternion rotation, float now)
    {
        if (!floor)
        {
            Gate(); validSince = -1;
            SetStatus("Waiting for Floor mode. If it remains unavailable, check the Quest boundary and physical floor settings."); return;
        }
        if (!tracked || !Finite(raw) || !ValidRotation(rotation))
        {
            Gate(); validSince = -1;
            SetStatus("Head tracking unavailable. Wear the headset and look around the illuminated play space."); return;
        }
        ApplyFloorCorrection();
        if (Ready)
        {
            if (!rebasing && !StartupViewHidden) { Release(); SetStatus("Ready; existing startup direction and absolute floor correction retained."); }
            return;
        }
        Gate();
        // Reject invalid floor data, not a particular adult stature. Never replace raw height with a fixed 1.65 m pose.
        if (raw.y < .45f || raw.y > 2.6f)
        {
            Gate(); validSince = -1;
            SetStatus("Reported head height is outside the startup safety range. Check the physical floor in Quest settings."); return;
        }
        if (validSince < 0 || Vector3.Distance(raw, stableHead) > .06f || Quaternion.Angle(rotation, stableRotation) > 8f)
        {
            validSince = now; stableHead = raw; stableRotation = rotation;
            SetStatus("Valid Floor tracking received; waiting briefly for a stable headset pose before automatic startup alignment.");
        }
        if (now - validSince < stableTrackingSeconds) return;
        if (!TryStartupDirection(out _))
        {
            SetStatus("Startup forward reference is missing or vertical. Assign the scene's forward marker before building."); return;
        }
        if (!TryAlignTrackedStartup(raw, rotation)) return;
        Ready = true;
        StartupAlignmentCount++;
        if (!StartupViewHidden) Release();
        SetStatus("Ready; automatic startup alignment completed without a Canvas or controller confirmation.");
        Debug.Log($"[QuestStartup] START_ALIGNED count={StartupAlignmentCount} rawHead={raw:F3} correction={floorHeightCorrection:F3} origin={origin.transform.position:F3} head={origin.Camera.transform.position:F3} floor={spawnFloor.y:F3} yaw={origin.transform.eulerAngles.y:F2}");
    }

    void HideStartupView()
    {
        if (StartupViewHidden) return;
        var camera = origin.Camera;
        savedMask = camera.cullingMask; savedClear = camera.clearFlags; savedBackground = camera.backgroundColor;
        camera.cullingMask = 0; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
        StartupViewHidden = true;
    }
    void RevealStartupView()
    {
        if (!StartupViewHidden || !origin || !origin.Camera) return;
        origin.Camera.cullingMask = savedMask; origin.Camera.clearFlags = savedClear; origin.Camera.backgroundColor = savedBackground;
        StartupViewHidden = false;
    }
    bool TryAlignTrackedStartup(Vector3 raw, Quaternion rawRotation)
    {
        if (!TryStartupDirection(out var forward)) return false;
        float height = raw.y + floorHeightCorrection;
        if (!StartupSpaceClear(spawnFloor, height, out var obstacle))
        {
            SetStatus("Startup space is blocked by " + obstacle + "; world remains hidden. Check the authored floor spawn.");
            return false;
        }
        // Use the SAME validated sample, never the previous TPD camera Transform from early Update.
        var space = origin.CameraFloorOffsetObject.transform;
        var rawForward = Vector3.ProjectOnPlane(space.rotation * rawRotation * Vector3.forward, Vector3.up);
        if (rawForward.sqrMagnitude < .01f) return false;
        float yaw = Vector3.SignedAngle(rawForward, forward, Vector3.up);
        var capsule = origin.GetComponent<CharacterController>(); bool wasEnabled = capsule && capsule.enabled;
        if (capsule) capsule.enabled = false;
        origin.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * origin.transform.rotation;
        var measuredWorldHead = space.TransformPoint(raw);
        origin.transform.position += new Vector3(spawnFloor.x - measuredWorldHead.x,
            spawnFloor.y - origin.transform.position.y, spawnFloor.z - measuredWorldHead.z);
        if (capsule) capsule.enabled = wasEnabled;
        Physics.SyncTransforms();
        lastHead = space.TransformPoint(raw); lastForward = forward;
        return true;
    }
    public bool StartupSpaceClear(Vector3 floor, float height, out string obstacle)
    {
        obstacle = "";
        var capsule = origin.GetComponent<CharacterController>();
        float radius = Mathf.Max(.15f, capsule ? capsule.radius : .15f);
        float h = Mathf.Max(height + .12f, radius * 2 + .04f);
        foreach (var hit in Physics.OverlapCapsule(floor + Vector3.up * (radius + .025f),
            floor + Vector3.up * (h - radius), radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(origin.transform)) continue;
            obstacle = hit.name; return false;
        }
        return true;
    }

    void ApplyFloorCorrection()
    {
        // The capsule stays on the Origin floor plane; XRI derives its height from the corrected camera.
        // Raising Origin itself would be undone by gravity. MRUK uses this same common tracking-space transform.
        var offset = origin.CameraFloorOffsetObject.transform;
        var p = offset.localPosition;
        float correction = Mathf.Max(0, floorHeightCorrection);
        if (!IsFinite(correction) || Mathf.Abs(p.y - correction) <= .00001f) return;
        p.y = correction;
        offset.localPosition = p;
        Debug.Log($"[QuestStartup] FLOOR_CORRECTION absolute={correction:F3}; shared head/controllers/rays and MRUK tracking space, no tracked local-pose writes.");
    }

    bool TryStartupDirection(out Vector3 forward)
    {
        forward = startupForward ? Vector3.ProjectOnPlane(startupForward.forward, Vector3.up)
            : entrance ? Vector3.ProjectOnPlane(entrance.position - spawnFloor, Vector3.up) : Vector3.zero;
        if (forward.sqrMagnitude < .0001f) return false;
        forward.Normalize(); return true;
    }

    // Existing authoring/regression-tool API. Runtime calls once after stable tracking, never on MR return.
    public void AlignToEntrance()
    {
        if (!HasRig() || !TryStartupDirection(out var forward)) return;
        var camera = origin.Camera.transform;
        ApplyYaw(origin, forward);
        Vector3 delta = spawnFloor - origin.transform.position;
        delta.x = spawnFloor.x - camera.position.x;
        delta.z = spawnFloor.z - camera.position.z;
        origin.transform.position += delta;
        Physics.SyncTransforms();
        lastHead = camera.position;
        lastForward = PhaseRoomPlacement.Horizontal(camera.forward);
    }

    public static void ApplyYaw(XROrigin rig, Vector3 worldForward)
    {
        float yaw = Vector3.SignedAngle(PhaseRoomPlacement.Horizontal(rig.Camera.transform.forward), PhaseRoomPlacement.Horizontal(worldForward), Vector3.up);
        rig.RotateAroundCameraUsingOriginUp(yaw);
    }

    void OriginUpdated(XRInputSubsystem subsystem)
    {
        Debug.Log($"[QuestStartup] ORIGIN_UPDATED mode={subsystem.GetTrackingOriginMode()} previousHead={lastHead:F3} currentHead={origin.Camera.transform.position:F3} origin={origin.transform.position:F3}");
        validSince = -1;
        if (!Ready) return;
        if (!rebasing) { rebaseHead = lastHead; rebaseForward = lastForward; }
        Gate(); rebasing = true; rebaseFrame = Time.frameCount + 2;
    }

    void PreserveWorldPoseAfterRecenter(Vector3 preservedHead, Vector3 preservedForward)
    {
        ApplyFloorCorrection();
        ApplyYaw(origin, preservedForward);
        var delta = preservedHead - origin.Camera.transform.position;
        delta.y = 0;
        origin.transform.position += delta;
        Physics.SyncTransforms();
        lastHead = origin.Camera.transform.position;
        lastForward = PhaseRoomPlacement.Horizontal(origin.Camera.transform.forward);
    }

    void LateUpdate()
    {
        if (!runtimeEnabled || !Ready || input == null || !input.running
            || input.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor || !ReadTracking(out var raw, out _)) return;
        // XROrigin resets Camera Offset on recenter: restore an absolute value, never an increment.
        ApplyFloorCorrection();
        if (rebasing)
        {
            if (Time.frameCount < rebaseFrame) return;
            PreserveWorldPoseAfterRecenter(rebaseHead, rebaseForward);
            rebasing = false; Release();
            Debug.Log($"[QuestStartup] RECENTER_REBASED head={origin.Camera.transform.position:F3} origin={origin.transform.position:F3}; preserved world XZ/yaw, correction={floorHeightCorrection:F3}, startupCount={StartupAlignmentCount}.");
        }
        lastHead = origin.Camera.transform.position;
        lastForward = PhaseRoomPlacement.Horizontal(origin.Camera.transform.forward);
        TryRevealTrackedView(raw);
    }

    bool TryRevealTrackedView(Vector3 raw)
    {
        // TPD must have consumed its valid sample. Do not show the old untracked Transform.
        if (!StartupViewHidden || !Ready || rebasing || StartupAlignmentCount != 1) return false;
        var head = origin.Camera.transform.position;
        if (Vector3.Distance(head, origin.CameraFloorOffsetObject.transform.TransformPoint(raw)) > .12f ||
            !StartupSpaceClear(new Vector3(head.x, spawnFloor.y, head.z), head.y - spawnFloor.y, out _)) return false;
        RevealStartupView(); Release();
        Debug.Log($"[QuestStartup] START_VISIBLE head={head:F3} origin={origin.transform.position:F3}; tracked safe pose, alignmentCount={StartupAlignmentCount}.");
        return true;
    }

#if UNITY_EDITOR
    public bool EditorVerifyTrackingGate()
    {
        var before = providers.Select(p => p && p.enabled).ToArray(); bool beforeBody = body && body.enabled;
        Gate(); bool blocked = body && !body.enabled && providers.All(p => !p || !p.enabled); Release();
        return blocked && body.enabled == beforeBody && providers.Select(p => p && p.enabled).SequenceEqual(before);
    }
    public void EditorResetTrackingState()
    {
        Release(); Ready = false; StartupAlignmentCount = 0; validSince = -1; rebasing = false;
    }
    public void EditorHideStartupView() => HideStartupView();
    public void EditorRevealStartupView() => RevealStartupView();
    public bool EditorTryRevealTrackedView(Vector3 raw) => TryRevealTrackedView(raw);
    public void EditorSimulateFloorFrame(bool floor, bool validHmd, Vector3 rawHead, Quaternion rawRotation, float now)
        => ProcessTracking(floor, validHmd, rawHead, rawRotation, now);
    public bool EditorApplyFloorCorrection(bool floor, bool validHmd)
    {
        if (!floor || !validHmd || !HasRig()) return false;
        ApplyFloorCorrection(); return true;
    }
    public bool EditorApplyCorrectionForTest(bool floor, bool tracked) => EditorApplyFloorCorrection(floor, tracked);
    public void EditorSimulateRecenter(Vector3 preservedWorldHead, Vector3 preservedWorldForward)
    {
        PreserveWorldPoseAfterRecenter(preservedWorldHead, preservedWorldForward);
        rebasing = false;
    }
#endif

    void OnDisable()
    {
        if (input != null) input.trackingOriginUpdated -= OriginUpdated;
        input = null;
        Release();
        RevealStartupView();
    }
    void OnDestroy() => OnDisable();
}
