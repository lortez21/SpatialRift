using UnityEngine;
using Unity.XR.CoreUtils;

/// <summary>Exposes the existing XRI tracking space to MRUK. Never creates a camera,
/// reparents anchors, or writes a tracked pose. XRI remains the sole pose owner.</summary>
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(XROrigin))]
public sealed class XriMRUKCameraRig : OVRCameraRig
{
    public Transform leftController;
    public Transform rightController;
    XROrigin origin;

    public override void EnsureGameObjectIntegrity()
    {
        if (!origin) origin = GetComponent<XROrigin>();
        if (!origin || !origin.Camera || !origin.CameraFloorOffsetObject) return;
        var camera = origin.Camera;
        bool wasEnabled = camera.enabled;
        var stereo = camera.stereoTargetEye;
        _centerEyeCamera = _leftEyeCamera = _rightEyeCamera = camera;
        base.EnsureGameObjectIntegrity();
        camera.enabled = wasEnabled;
        if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null)
            camera.stereoTargetEye = stereo;
    }

    protected override Transform ConfigureAnchor(Transform root, string anchorName)
    {
        if (anchorName.Contains("Eye")) return origin.Camera.transform;
        if (anchorName.StartsWith("Left") && leftController) return leftController;
        if (anchorName.StartsWith("Right") && rightController) return rightController;
        return origin.CameraFloorOffsetObject.transform;
    }

    protected override void UpdateAnchors(bool eyes, bool hands) { }
    protected override void Update() { }
}
