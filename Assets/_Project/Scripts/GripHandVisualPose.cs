using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using InputController = UnityEngine.InputSystem.XR.XRController;

/// <summary>Drives only a hand visual from grip; its aim-root, rays and attach transforms are untouched.</summary>
[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
public sealed class GripHandVisualPose : MonoBehaviour
{
    public XROrigin origin;
    public XRNode hand = XRNode.LeftHand;
    public Vector3 authoredLocalPosition;
    public Quaternion authoredLocalRotation = Quaternion.identity;
    public Vector3 authoredLocalScale = Vector3.one;
    [SerializeField] bool configured;
    public bool HasTrackedPose { get; private set; }

    Renderer[] visuals;
    bool[] visibleBeforeTrackingLoss;
    bool hiddenForTracking;
    Vector3 palmInVisual;
    bool palmCached;
#if UNITY_EDITOR
    bool simulatedAimPose;
    // XRInteractionSimulator uses deviceRotation as an aim frame (+Z forward),
    // not a physical OpenXR grip frame (+Z toward the thumb, -Y along the fingers).
    // Map those visual axes to +Y / +Z respectively. Never change the input device,
    // controller root, ray, attach transform, authored Quest offset, or hand position.
    static readonly Quaternion SimulatorAimToGrip = Quaternion.Euler(-90f, 0f, 0f);
#endif

    /// <summary>Scene-authoring API: captures the existing visual root's authored local offsets before Play.</summary>
    public void Configure(XROrigin trackedOrigin, XRNode handNode)
        => Configure(trackedOrigin, handNode, transform.localPosition, transform.localRotation, transform.localScale);

    public void Configure(XROrigin trackedOrigin, XRNode handNode, Vector3 modelPosition, Quaternion modelRotation, Vector3 modelScale)
    {
        origin = trackedOrigin;
        hand = handNode;
        authoredLocalPosition = modelPosition;
        authoredLocalRotation = modelRotation;
        authoredLocalScale = modelScale;
        configured = true;
    }

    void OnEnable()
    {
        visuals = GetComponentsInChildren<Renderer>(true);
        CachePalm();
        Application.onBeforeRender += BeforeRender;
    }

    // Read the same grip sample as the visible hand, not the controller's pointer/aim pose.
    // Cache a point inside the palm between the wrist and the index/pinky knuckles.
    void CachePalm()
    {
        if (palmCached) return;
        string side = hand == XRNode.LeftHand ? "l" : "r";
        Transform wrist = null, index = null, pinky = null;
        foreach (var bone in GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == "hands:b_" + side + "_hand") wrist = bone;
            if (bone.name == "hands:b_" + side + "_index1") index = bone;
            if (bone.name == "hands:b_" + side + "_pinky1") pinky = bone;
        }
        if (!wrist || !index || !pinky) return;
        palmInVisual = transform.InverseTransformPoint(Vector3.Lerp(wrist.position, (index.position + pinky.position) * .5f, .65f));
        palmCached = true;
    }

    public bool TryGetPalmPose(out Pose pose)
    {
        pose = default;
        if (!isActiveAndEnabled || !configured || !origin || !origin.CameraFloorOffsetObject) return false;
        CachePalm();
        if (!palmCached || !ReadGrip(out var position, out var rotation)) return false;
        var visualRotation = rotation;
#if UNITY_EDITOR
        if (simulatedAimPose) visualRotation *= SimulatorAimToGrip;
#endif
        pose = PalmPose(position, rotation, visualRotation);
        return true;
    }

    Pose PalmPose(Vector3 rawPosition, Quaternion rawRotation, Quaternion visualRotation)
    {
        var space = origin.CameraFloorOffsetObject.transform;
        var modelOffset = visualRotation * authoredLocalRotation * Vector3.Scale(palmInVisual, authoredLocalScale);
        // Put the crystal in the grasp space on the inner side of the palm, not through the wrist.
        // OpenXR grip +X points inward for the left hand and outward for the right hand.
        var graspOffset = visualRotation * new Vector3(hand == XRNode.LeftHand ? .05f : -.05f, 0, 0);
        var position = space.TransformPoint(rawPosition + rawRotation * authoredLocalPosition + modelOffset + graspOffset);
        // The shard's long +Y axis follows grip +Z (towards the thumb).
        return new Pose(position, space.rotation * visualRotation * Quaternion.Euler(90f, 0f, 0f));
    }

    void LateUpdate() => UpdateGripVisual();
    [BeforeRenderOrder(10000)]
    void BeforeRender() => UpdateGripVisual();

    bool ReadGrip(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        var controller = hand == XRNode.LeftHand ? InputController.leftHand : hand == XRNode.RightHand ? InputController.rightHand : null;
        if (controller == null || !controller.added || !controller.isTracked.isPressed) return false;
        var state = (InputTrackingState)controller.trackingState.ReadValue();
        if ((state & (InputTrackingState.Position | InputTrackingState.Rotation)) != (InputTrackingState.Position | InputTrackingState.Rotation)) return false;
        // OpenXR device pose is grip; pointer pose remains owned by the existing controller-root TPD.
        position = controller.devicePosition.ReadValue();
        rotation = controller.deviceRotation.ReadValue();
#if UNITY_EDITOR
        simulatedAimPose = controller is UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRSimulatedController;
#endif
        return Finite(position.x) && Finite(position.y) && Finite(position.z)
            && Finite(rotation.x) && Finite(rotation.y) && Finite(rotation.z) && Finite(rotation.w)
            && rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w > .5f;
    }

    static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

    void UpdateGripVisual()
    {
        if (!isActiveAndEnabled || !configured || !origin || !origin.CameraFloorOffsetObject) return;
        if (!ReadGrip(out var position, out var rotation))
        {
            HasTrackedPose = false;
            HideUntilTrackingReturns();
            return;
        }
        var visualRotation = rotation;
#if UNITY_EDITOR
        if (simulatedAimPose) visualRotation *= SimulatorAimToGrip;
#endif
        ApplyGripPose(position, rotation, visualRotation);
        RestoreVisibility();
        HasTrackedPose = true;
    }

    void ApplyGripPose(Vector3 rawPosition, Quaternion rawRotation, Quaternion visualRotation)
    {
        var trackingSpace = origin.CameraFloorOffsetObject.transform;
        var position = trackingSpace.TransformPoint(rawPosition + rawRotation * authoredLocalPosition);
        var rotation = trackingSpace.rotation * visualRotation * authoredLocalRotation;
        transform.SetPositionAndRotation(position, rotation);
        transform.localScale = authoredLocalScale;
    }

    void HideUntilTrackingReturns()
    {
        if (hiddenForTracking) return;
        visibleBeforeTrackingLoss = new bool[visuals.Length];
        for (int i = 0; i < visuals.Length; i++)
            if (visuals[i]) { visibleBeforeTrackingLoss[i] = visuals[i].enabled; visuals[i].enabled = false; }
        hiddenForTracking = true;
    }

    void RestoreVisibility()
    {
        if (!hiddenForTracking) return;
        for (int i = 0; i < visuals.Length; i++) if (visuals[i]) visuals[i].enabled = visibleBeforeTrackingLoss[i];
        hiddenForTracking = false;
    }

#if UNITY_EDITOR
    public bool EditorApplyGripPose(Vector3 rawPosition, Quaternion rawRotation)
    {
        if (!configured || !origin || !origin.CameraFloorOffsetObject) return false;
        // This QA helper receives a true grip pose, not an XRSimulatedController aim pose.
        ApplyGripPose(rawPosition, rawRotation, rawRotation);
        return true;
    }
#endif

    void OnDisable()
    {
        Application.onBeforeRender -= BeforeRender;
        RestoreVisibility();
        HasTrackedPose = false;
        if (!configured) return;
        transform.localPosition = authoredLocalPosition;
        transform.localRotation = authoredLocalRotation;
        transform.localScale = authoredLocalScale;
    }
}
