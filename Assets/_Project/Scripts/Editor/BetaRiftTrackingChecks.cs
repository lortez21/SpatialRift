#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using Object = UnityEngine.Object;

/// <summary>Explicit Play Mode checks of injected pose math and state. Not a test of real Quest tracking.</summary>
public static class BetaRiftTrackingChecks
{
    struct LocalPose
    {
        public Transform target;
        public Vector3 position, scale;
        public Quaternion rotation;
        public LocalPose(Transform t) { target = t; position = t.localPosition; rotation = t.localRotation; scale = t.localScale; }
        public void Restore()
        {
            if (!target) return;
            target.localPosition = position; target.localRotation = rotation; target.localScale = scale;
        }
        public bool Matches() => target && Vector3.Distance(target.localPosition, position) < .00001f
            && SameRotation(target.localRotation, rotation) && Vector3.Distance(target.localScale, scale) < .00001f;
    }

    struct WorldPose
    {
        public Transform target;
        public Vector3 position;
        public Quaternion rotation;
        public WorldPose(Transform t) { target = t; position = t.position; rotation = t.rotation; }
        public bool Matches() => target && Vector3.Distance(target.position, position) < .0001f
            && SameRotation(target.rotation, rotation);
    }

    /// <summary>
    /// Synchronous to avoid simulator/TPD updates between synthetic samples. Invoke via reflection from Assembly-CSharp,
    /// since this file belongs to Assembly-CSharp-Editor. Every rig transform and bootstrap field is restored in finally.
    /// </summary>
    public static void Run(Action<bool, string> check)
    {
        if (check == null) throw new ArgumentNullException(nameof(check));
        if (!Application.isPlaying) throw new InvalidOperationException("Beta tracking checks are Play Mode only; they never author or save a scene.");
        var origin = Object.FindFirstObjectByType<XROrigin>();
        var boot = origin ? origin.GetComponent<QuestTrackingBootstrap>() : null;
        Require(origin && boot && origin.Camera && origin.CameraFloorOffsetObject, check, "tracking checks: existing rig and bootstrap present");
        Require(boot.startupForward, check, "tracking checks: authored dedicated startup-forward marker present");
        var grips = origin.GetComponentsInChildren<GripHandVisualPose>(true);
        Require(grips.Length == 2 && grips.Count(g => g.hand == XRNode.LeftHand) == 1
            && grips.Count(g => g.hand == XRNode.RightHand) == 1, check, "tracking checks: exactly one existing grip visual per side");

        var transforms = origin.GetComponentsInChildren<Transform>(true).Concat(new[] { boot.startupForward }).Distinct()
            .Select(t => new LocalPose(t)).ToArray();
        var bootFields = typeof(QuestTrackingBootstrap).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(f => !f.IsInitOnly).ToDictionary(f => f, f => CloneArray(f.GetValue(boot)));
        var providers = origin.GetComponentsInChildren<LocomotionProvider>(true);
        var providerEnabled = providers.Select(p => p.enabled).ToArray();
        var body = origin.GetComponentInChildren<XRBodyTransformer>(true);
        bool bodyEnabled = body && body.enabled;
        var capsule = origin.GetComponent<CharacterController>();
        float capsuleHeight = capsule ? capsule.height : 0;
        Vector3 capsuleCenter = capsule ? capsule.center : Vector3.zero;
        bool oldReady = boot.Ready;
        int oldCount = boot.StartupAlignmentCount;
        bool finished = false;
        try
        {
            CheckBootstrap(origin, boot, check);
            CheckGripVisuals(origin, grips, check);
            finished = true;
        }
        finally
        {
            // Release any temporary test gate before restoring its exact pre-test state.
            boot.EditorResetTrackingState();
            foreach (var entry in bootFields) entry.Key.SetValue(boot, entry.Value);
            if (body) body.enabled = bodyEnabled;
            for (int i = 0; i < providers.Length; i++) if (providers[i]) providers[i].enabled = providerEnabled[i];
            foreach (var pose in transforms) pose.Restore();
            if (capsule) { capsule.height = capsuleHeight; capsule.center = capsuleCenter; }
            Physics.SyncTransforms();
        }
        if (finished)
        {
            check(transforms.All(p => p.Matches()), "tracking checks restore all rig/forward-marker local transforms");
            check(boot.Ready == oldReady && boot.StartupAlignmentCount == oldCount,
                "tracking checks restore bootstrap Ready and startup count; no state leaks into gameplay");
            check((!body || body.enabled == bodyEnabled) && providers.Select(p => p.enabled).SequenceEqual(providerEnabled),
                "tracking checks restore body and locomotion enabled states");
        }
        Debug.Log("[BetaRiftTracking] Synthetic Editor tracking/pose checks finished; real Floor/recenter/controller fit still requires Quest.");
    }

    static object CloneArray(object value) => value is Array array ? array.Clone() : value;
    // Keep the original 0.01-degree tolerance. Normalize in double precision so identical slightly non-unit
    // Unity quaternions do not falsely report ~0.04 degrees through the float Quaternion.Angle implementation.
    static double RotationErrorDegrees(Quaternion a, Quaternion b)
    {
        double aa = (double)a.x * a.x + (double)a.y * a.y + (double)a.z * a.z + (double)a.w * a.w;
        double bb = (double)b.x * b.x + (double)b.y * b.y + (double)b.z * b.z + (double)b.w * b.w;
        if (aa < 1e-12 || bb < 1e-12) return double.PositiveInfinity;
        double dot = Math.Abs(((double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z + (double)a.w * b.w) / Math.Sqrt(aa * bb));
        return 2 * Math.Acos(Math.Min(1, dot)) * 180 / Math.PI;
    }
    static bool SameRotation(Quaternion a, Quaternion b) => RotationErrorDegrees(a, b) < .01;
    static string HierarchyPath(Transform target)
    {
        string path = target.name;
        for (var parent = target.parent; parent; parent = parent.parent) path = parent.name + "/" + path;
        return path;
    }
    static void Require(bool condition, Action<bool, string> check, string label)
    {
        check(condition, label);
        if (!condition) throw new InvalidOperationException(label);
    }

    static void CheckBootstrap(XROrigin origin, QuestTrackingBootstrap boot, Action<bool, string> check)
    {
        var eye = origin.Camera.transform;
        var offset = origin.CameraFloorOffsetObject.transform;
        Vector3 raw = new Vector3(.13f, 1.62f, -.11f);
        Quaternion rawRotation = Quaternion.Euler(0, 65, 0);
        // Editor-only synthetic pose owner. Production bootstrap must never write these local tracked poses.
        eye.localPosition = raw; eye.localRotation = rawRotation;
        var offsetPosition = offset.localPosition; offsetPosition.y = 0; offset.localPosition = offsetPosition;
        boot.EditorResetTrackingState();
        check(Mathf.Abs(boot.floorHeightCorrection - .18f) < .00001f, "serialized shared Floor correction is +0.18 m");
        check(!boot.EditorApplyCorrectionForTest(false, true) && Mathf.Abs(offset.localPosition.y) < .00001f,
            "Device/unknown tracking mode cannot receive the Floor correction");
        check(!boot.EditorApplyCorrectionForTest(true, false) && Mathf.Abs(offset.localPosition.y) < .00001f,
            "invalid HMD tracking cannot receive the Floor correction");
        boot.EditorSimulateFloorFrame(false, true, raw, rawRotation, 0);
        boot.EditorSimulateFloorFrame(true, false, raw, rawRotation, 1);
        check(!boot.Ready && boot.StartupAlignmentCount == 0 && Mathf.Abs(offset.localPosition.y) < .00001f,
            "invalid tracking samples cannot align or promote startup state");

        var shared = new List<Transform> { eye };
        shared.AddRange(origin.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Left Controller" || t.name == "Right Controller"));
        var raySources = RaySourceTransforms(origin);
        Require(raySources.Length >= 2 && raySources.All(t => t.IsChildOf(offset)), check,
            "raw Near/Far cast sources belong to the common tracking-space hierarchy");
        shared.AddRange(raySources);
        foreach (var cached in RayTransforms(origin).Where(t => !t.IsChildOf(offset)))
            Debug.Log($"[BetaRiftTracking] SCHEDULED_XRI_CACHE target={HierarchyPath(cached)} excluded only from synchronous parent-offset inheritance: XRI parents its stabilization/attach cache under XR Origin and updates it later from the tracked source. It remains included in the separate grip-isolation checks.");
        var beforeShared = shared.Distinct().Select(t => new WorldPose(t)).ToArray();
        Vector3 expectedDelta = offset.parent.TransformVector(Vector3.up * .18f);
        check(boot.EditorApplyCorrectionForTest(true, true), "valid Floor/HMD permits the absolute shared correction");
        bool sharedDeltaMatches = beforeShared.All(p => Vector3.Distance(p.target.position - p.position, expectedDelta) < .0001f
            && SameRotation(p.target.rotation, p.rotation));
        if (!sharedDeltaMatches)
            foreach (var p in beforeShared)
                Debug.Log($"[BetaRiftTracking] SHARED_DELTA target={HierarchyPath(p.target)} underOffset={p.target.IsChildOf(offset)} before={p.position:F7} after={p.target.position:F7} actual={p.target.position - p.position:F7} expected={expectedDelta:F7} positionError={Vector3.Distance(p.target.position - p.position, expectedDelta):F8} normalizedRotationError={RotationErrorDegrees(p.target.rotation, p.rotation):F8} unityAngle={Quaternion.Angle(p.target.rotation, p.rotation):F8} beforeRotation={p.rotation:F7} afterRotation={p.target.rotation:F7}");
        check(sharedDeltaMatches, "head, both controller roots and raw ray cast sources receive one common height delta");
        for (int i = 0; i < 20; i++) boot.EditorApplyCorrectionForTest(true, true);
        check(Mathf.Abs(offset.localPosition.y - .18f) < .00001f, "repeated correction is idempotent, not additive");
        check(Vector3.Distance(eye.localPosition, raw) < .00001f && SameRotation(eye.localRotation, rawRotation),
            "height correction does not edit the tracked camera local pose");
        check(Mathf.Abs(origin.CameraInOriginSpaceHeight - (raw.y + .18f)) < .001f,
            "XRI body-height source includes the correction while the origin floor stays separate");

        // Distinct from the entrance vector: this proves that the dedicated marker is the actual direction source.
        boot.startupForward.rotation = Quaternion.Euler(0, 137, 0);
        boot.EditorSimulateFloorFrame(true, true, raw, rawRotation, 2);
        boot.EditorSimulateFloorFrame(true, true, raw, rawRotation, 2 + boot.stableTrackingSeconds * .5f);
        check(!boot.Ready && boot.StartupAlignmentCount == 0, "automatic startup waits for the stable tracking window");
        boot.EditorSimulateFloorFrame(true, true, raw, rawRotation, 2 + boot.stableTrackingSeconds + .01f);
        check(boot.Ready && boot.StartupAlignmentCount == 1, "stable valid tracking aligns automatically exactly once without button input");
        check(Vector3.Dot(PhaseRoomPlacement.Horizontal(eye.forward), PhaseRoomPlacement.Horizontal(boot.startupForward.forward)) > .9999f,
            "startup yaw follows the dedicated forward Transform");
        check(SameRotation(eye.localRotation, rawRotation) && Vector3.Distance(eye.localPosition, raw) < .00001f,
            "startup yaw changes the Origin, not the tracked local head pose");
        check(Mathf.Abs(origin.transform.position.y - boot.spawnFloor.y) < .001f,
            "automatic startup places the Origin floor at the authored scene floor, without raising its capsule by 0.18 m");
        var readyOrigin = new WorldPose(origin.transform);
        for (int i = 0; i < 5; i++) boot.EditorSimulateFloorFrame(true, true, raw, rawRotation, 10 + i);
        check(boot.StartupAlignmentCount == 1 && readyOrigin.Matches(), "ordinary tracking updates/MR return do not repeat startup yaw or spawn relocation");

        Vector3 preservedHead = eye.position, preservedForward = PhaseRoomPlacement.Horizontal(eye.forward);
        Vector3 recenteredRaw = new Vector3(.36f, raw.y, -.41f);
        Quaternion recenteredRotation = Quaternion.Euler(0, -47, 0);
        eye.localPosition = recenteredRaw; eye.localRotation = recenteredRotation;
        offsetPosition = offset.localPosition; offsetPosition.y = 0; offset.localPosition = offsetPosition;
        boot.EditorSimulateRecenter(preservedHead, preservedForward);
        check(Vector3.ProjectOnPlane(eye.position - preservedHead, Vector3.up).magnitude < .001f
            && Vector3.Dot(PhaseRoomPlacement.Horizontal(eye.forward), preservedForward) > .9999f,
            "injected recenter preserves virtual head XZ and yaw");
        check(Mathf.Abs(offset.localPosition.y - .18f) < .00001f && boot.StartupAlignmentCount == 1,
            "recenter restores exactly +0.18 m without repeating startup");
        for (int i = 0; i < 5; i++) boot.EditorSimulateRecenter(preservedHead, preservedForward);
        check(Mathf.Abs(offset.localPosition.y - .18f) < .00001f && boot.StartupAlignmentCount == 1
            && SameRotation(eye.localRotation, recenteredRotation),
            "repeated recenter neither accumulates correction nor overwrites tracked rotation");
        check(!origin.GetComponentsInChildren<Canvas>(true).Any(c => c.name.Contains("Standing calibration")),
            "old startup standing-calibration Canvas is absent");
    }

    static Transform[] RayTransforms(XROrigin origin)
    {
        var result = new List<Transform>();
        foreach (var ray in origin.GetComponentsInChildren<NearFarInteractor>(true))
        {
            result.Add(ray.transform);
            if (ray.farInteractionCaster != null) result.Add(ray.curveOrigin);
            if (ray.attachTransform) result.Add(ray.attachTransform);
        }
        return result.Where(t => t).Distinct().ToArray();
    }

    static Transform[] RaySourceTransforms(XROrigin origin)
    {
        var result = new List<Transform>();
        foreach (var ray in origin.GetComponentsInChildren<NearFarInteractor>(true))
        {
            result.Add(ray.transform);
            if (ray.farInteractionCaster != null) result.Add(ray.farInteractionCaster.castOrigin);
        }
        return result.Where(t => t).Distinct().ToArray();
    }

    static void CheckGripVisuals(XROrigin origin, GripHandVisualPose[] grips, Action<bool, string> check)
    {
        var trackingSpace = origin.CameraFloorOffsetObject.transform;
        var rays = RayTransforms(origin);
        Require(rays.Length >= 2, check, "actual existing Near/Far ray transforms are available for isolation checks");
        foreach (var grip in grips)
        {
            var controller = grip.transform.parent;
            string expectedName = grip.hand == XRNode.LeftHand ? "Left Controller" : "Right Controller";
            Require(controller && controller.name == expectedName && grip.origin == origin, check,
                grip.hand + " visual belongs to its existing, correctly sided controller");
            float side = grip.hand == XRNode.LeftHand ? -1 : 1;
            // Give the existing aim root a deliberately different pose; no input asset or production binding is changed.
            controller.localPosition = new Vector3(side * .38f, 1.25f, .55f);
            controller.localRotation = Quaternion.Euler(20, side * 55, 0);
            var aimBefore = new WorldPose(controller);
            var raysBefore = rays.Select(t => new WorldPose(t)).ToArray();
            Vector3 rawGrip = new Vector3(side * .22f, 1.2f, .4f);
            Quaternion rawRotation = Quaternion.Euler(10, side * 15, -5);
            Vector3 expectedPosition = trackingSpace.TransformPoint(rawGrip + rawRotation * grip.authoredLocalPosition);
            Quaternion expectedRotation = trackingSpace.rotation * rawRotation * grip.authoredLocalRotation;
            Require(grip.EditorApplyGripPose(rawGrip, rawRotation), check, grip.hand + " visual has serialized grip configuration");
            check(Vector3.Distance(grip.transform.position, expectedPosition) < .0001f
                && SameRotation(grip.transform.rotation, expectedRotation),
                grip.hand + " visual follows grip-space pose plus authored mesh offset, not aim-space pose");
            for (int i = 0; i < 20; i++) grip.EditorApplyGripPose(rawGrip, rawRotation);
            check(Vector3.Distance(grip.transform.position, expectedPosition) < .0001f
                && SameRotation(grip.transform.rotation, expectedRotation)
                && Vector3.Distance(grip.transform.localScale, grip.authoredLocalScale) < .00001f,
                grip.hand + " repeated grip updates have no drift or scale change");
            check(aimBefore.Matches() && raysBefore.All(p => p.Matches()),
                grip.hand + " visual correction leaves the actual aim root, Near/Far ray and attach transforms unchanged");
        }
    }
}
#endif
