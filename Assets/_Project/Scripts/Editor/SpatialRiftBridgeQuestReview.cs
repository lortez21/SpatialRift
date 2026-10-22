#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;
using InputController = UnityEngine.InputSystem.XR.XRController;

public static partial class SpatialRiftBridgeCommands
{
    static string QuestReviewDir => System.IO.Path.GetFullPath("AuditBackups/20261005-QuestPortalGrip");

    public static string ApplyQuestArrivalDoor(string args)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "Maingame_MR") return "REFUSED: stopped Maingame_MR required";
        var arrival = Object.FindFirstObjectByType<IntroArrival>(FindObjectsInactive.Include);
        var door = Find("LabRoot/Room_Entrance/RE_Walls/Pf_Wall_Door (2)/Pf_Lab_Doors (1)");
        if (!door || !arrival || !arrival.bootstrap || !arrival.bootstrap.startupForward) return "REFUSED: missing authored references";
        var anchor = arrival.transform.Find("ClosedDoorPortalFloorAnchor");
        if (!anchor)
        {
            var go = new GameObject("ClosedDoorPortalFloorAnchor");
            Undo.RegisterCreatedObjectUndo(go, "Anchor arrival portal to closed door");
            anchor = go.transform; anchor.SetParent(arrival.transform, false);
        }
        var intoDoor = Vector3.ProjectOnPlane(door.forward, Vector3.up).normalized;
        if (Vector3.Dot(intoDoor, door.position - arrival.bootstrap.spawnFloor) < 0) intoDoor = -intoDoor;
        var floor = door.position - intoDoor * .9f; floor.y = arrival.bootstrap.spawnFloor.y;
        Undo.RecordObject(anchor, "Position portal before closed door");
        anchor.SetPositionAndRotation(floor, Quaternion.LookRotation(intoDoor, Vector3.up));
        Undo.RecordObject(arrival, "Use fixed portal anchor"); arrival.portalFloorAnchor = anchor;
        Undo.RecordObject(arrival.bootstrap.startupForward, "Face arrival portal at startup");
        arrival.bootstrap.startupForward.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(floor - arrival.bootstrap.spawnFloor, Vector3.up), Vector3.up);
        EditorSceneManager.MarkSceneDirty(scene);
        return $"anchor={Path(anchor)} floor={floor:F3} yaw={anchor.eulerAngles.y:F3}; 0.9 m before {Path(door)}; startup yaw={arrival.bootstrap.startupForward.eulerAngles.y:F3}. Scene pending save.";
    }

    static void SetTracked(InputController device, bool tracked)
    {
        using (StateEvent.From(device, out var state))
        {
            device.isTracked.WriteValueIntoEvent(tracked ? 1f : 0f, state);
            InputState.Change(device, state, InputState.currentUpdateType);
        }
    }

    public static string ApplyQuestShardGrip(string args)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "Maingame_MR") return "REFUSED: stopped Maingame_MR required";
        var roots = Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.gameObject)
            .Concat(Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.gameObject)).ToArray();
        if (roots.Length != 2) return "REFUSED: expected exactly two shards";
        var report = new StringBuilder();
        foreach (var root in roots)
        {
            var grab = root.GetComponent<XRGrabInteractable>();
            var palm = root.GetComponent<ShardPalmGrabTransformer>();
            if (!palm) palm = Undo.AddComponent<ShardPalmGrabTransformer>(root);
            Undo.RecordObject(grab, "Use shard palm grip");
            grab.startingSingleGrabTransformers.Clear();
            grab.startingSingleGrabTransformers.Add(palm);
            PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
            report.AppendLine(root.name + ": grip pose + anatomical palm, existing ease-in=" + grab.attachEaseInTime);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        return report + "Scene changes pending save.";
    }

    public static string CheckQuestArrivalSize(string args)
    {
        if (Application.isPlaying) return "REFUSED: edit mode required";
        var arrival = Object.FindFirstObjectByType<IntroArrival>(FindObjectsInactive.Include);
        var portal = arrival.portal; var tr = portal.transform;
        var pos = tr.position; var rot = tr.rotation; var scale = tr.localScale;
        float height = portal.visualHeight, width = portal.visualWidth;
        bool active = portal.gameObject.activeSelf;
        bool fadeIn = portal.fadeIn.activeSelf, loop = portal.loop.activeSelf, fadeOut = portal.fadeOut.activeSelf;
        var eye = new GameObject("EditorOnly_ArrivalSizeProbe") { hideFlags = HideFlags.HideAndDontSave };
        var originalEye = arrival.origin.Camera.transform;
        var eyePos = originalEye.position; var eyeRot = originalEye.rotation;
        var report = new StringBuilder(); int pass = 0, fail = 0;
        void Check(bool ok, string message) { if (ok) pass++; else fail++; report.AppendLine((ok ? "PASS " : "FAIL ") + message); }
        try
        {
            float floor = arrival.bootstrap.spawnFloor.y;
            var place = typeof(IntroArrival).GetMethod("PlacePortal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Check(arrival.portalFloorAnchor, "fixed closed-door anchor exists");
            var expected = arrival.portalFloorAnchor.position + Vector3.up * (arrival.portalFloorClearance + arrival.arrivalPortalHeight * .5f);
            Check(Vector3.Angle(arrival.bootstrap.startupForward.forward, Vector3.ProjectOnPlane(expected - arrival.bootstrap.spawnFloor, Vector3.up)) < .01f, "startup direction faces the anchored portal");
            foreach (float h in new[] {1.2f, 1.7f, 1.9f})
            foreach (float yaw in new[] {0f, 90f, 180f, 270f})
            {
                eye.transform.SetPositionAndRotation(arrival.bootstrap.spawnFloor + Vector3.up * h, Quaternion.Euler(0, yaw, 0));
                place.Invoke(arrival, new object[] {eye.transform, floor});
                Check(Mathf.Abs(portal.visualHeight - 2.4f) < .001f && portal.visualWidth > 1.6f, "full-size 2.4 m portal, repeated placement does not compound scale");
                Check(Mathf.Abs(tr.position.y - portal.visualHeight * .5f - floor - .08f) < .001f, "floor clearance 8 cm at head height " + h);
                Check(arrival.PortalSpaceClear, "full portal volume clear of geometry: " + arrival.PortalObstacle);
                Check(Vector3.Distance(tr.position, expected) < .001f && Quaternion.Angle(tr.rotation, arrival.portalFloorAnchor.rotation) < .001f, "head yaw " + yaw + " does not change portal position or orientation");
            }
            portal.gameObject.SetActive(true); portal.ShowOpen();
            portal.loop.GetComponent<ParticleSystem>().Simulate(1.5f, true, true);
            var capture = eye.transform.position;
            var target = tr.position;
            report.AppendLine(View(FormattableString.Invariant($"{capture.x:R},{capture.y:R},{capture.z:R}|{target.x:R},{target.y:R},{target.z:R}|90|1280|960|quest_arrival_size_preview")));
            Check(Vector3.Distance(originalEye.position, eyePos) < .00001f && Quaternion.Angle(originalEye.rotation, eyeRot) < .001f, "tracked Main Camera untouched");
            report.AppendLine($"TOTAL {pass} PASS / {fail} FAIL; fixed closed-door placement, startup faces portal.");
            Directory.CreateDirectory(QuestReviewDir);
            File.WriteAllText(System.IO.Path.Combine(QuestReviewDir, "qa_arrival_size.txt"), report.ToString());
            return report.ToString();
        }
        finally
        {
            foreach (var ps in portal.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            portal.HideAll();
            tr.SetPositionAndRotation(pos, rot); tr.localScale = scale;
            portal.visualHeight = height; portal.visualWidth = width;
            portal.fadeIn.SetActive(fadeIn); portal.loop.SetActive(loop); portal.fadeOut.SetActive(fadeOut); portal.gameObject.SetActive(active);
            Object.DestroyImmediate(eye);
        }
    }

    // Synchronous, explicit synthetic pose checks. Real controller fit still needs a Quest retest.
    public static string CheckQuestShardGrip(string args)
    {
        if (!Application.isPlaying) return "REFUSED: Play Mode required";
        var report = new StringBuilder("Quest shard grip: synthetic true-grip samples, not hardware acceptance\n");
        int passes = 0, fails = 0;
        void Check(bool pass, string message) { if (pass) passes++; else fails++; report.AppendLine((pass ? "PASS " : "FAIL ") + message); }
        var grips = Object.FindObjectsByType<GripHandVisualPose>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var sources = Object.FindObjectsByType<BlueShardGrabSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.gameObject)
            .Concat(Object.FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(s => s.gameObject)).ToArray();
        var angles = new[] { new Vector3(-65,0,0), new Vector3(-90,0,0), new Vector3(-65,0,70), new Vector3(-65,45,0), new Vector3(10,135,-70), new Vector3(80,240,120) };
        foreach (var grip in grips)
        {
            var interactor = grip.transform.parent.GetComponentInChildren<NearFarInteractor>(true);
            var controller = grip.transform.parent.gameObject;
            bool controllerActive = controller.activeSelf, interactorEnabled = interactor.enabled;
            bool interactorActive = interactor.gameObject.activeSelf;
            bool allowSelect = interactor.allowSelect;
            controller.SetActive(true); interactor.enabled = true; interactor.allowSelect = true;
            var space = grip.origin.CameraFloorOffsetObject.transform;
            var oldP = grip.transform.localPosition; var oldR = grip.transform.localRotation;
            var oldS = grip.transform.localScale;
            var oldDevice = grip.hand == XRNode.LeftHand ? InputController.leftHand : InputController.rightHand;
            var usage = grip.hand == XRNode.LeftHand ? UnityEngine.InputSystem.CommonUsages.LeftHand : UnityEngine.InputSystem.CommonUsages.RightHand;
            var otherDevices = InputSystem.devices.OfType<InputController>().Where(d => d.usages.Contains(usage)).ToArray();
            foreach (var other in otherDevices) InputSystem.RemoveDeviceUsage(other, usage);
            var rayP = interactor.transform.localPosition; var rayR = interactor.transform.localRotation;
            var rigP = grip.origin.transform.position; var rigR = grip.origin.transform.rotation;
            var device = InputSystem.AddDevice<InputController>("QuestGripAudit");
            InputSystem.SetDeviceUsage(device, usage);
            device.MakeCurrent();
            try
            {
                SetTracked(device, true);
                InputState.Change(device.trackingState, (int)(InputTrackingState.Position | InputTrackingState.Rotation), InputState.currentUpdateType);
                controller.SetActive(true); interactor.gameObject.SetActive(true); interactor.enabled = true;
                foreach (var source in sources)
                {
                    var clone = Object.Instantiate(source); clone.name = "EditorOnly_GripAudit_" + source.name;
                    clone.hideFlags = HideFlags.DontSave;
                    try
                    {
                        foreach (var b in clone.GetComponents<MonoBehaviour>())
                            if (b is BlueShardGrabSequence || b is PhaseShardSequence || b is BlueShardIdleEffect) Object.DestroyImmediate(b);
                        clone.SetActive(true);
                        var grab = clone.GetComponent<XRGrabInteractable>(); grab.enabled = true;
                        foreach (var c in clone.GetComponentsInChildren<Collider>()) c.enabled = true;
                        var transformer = clone.GetComponent<ShardPalmGrabTransformer>();
                        interactor.StartManualInteraction((IXRSelectInteractable)grab);
                        Check(grab.isSelected, source.name + " selected by " + grip.hand);
                        if (!grab.isSelected) continue;
                        transformer.OnLink(grab); transformer.OnGrab(grab);
                        for (int i = 0; i < angles.Length; i++)
                        {
                            var rawP = new Vector3(grip.hand == XRNode.LeftHand ? -.2f : .2f, 1.35f, .5f);
                            var rawR = Quaternion.Euler(angles[i]);
                            InputState.Change(device.devicePosition, rawP, InputState.currentUpdateType); InputState.Change(device.deviceRotation, rawR, InputState.currentUpdateType);
                            device.MakeCurrent();
                            grip.EditorApplyGripPose(rawP, rawR);
                            string side = grip.hand == XRNode.LeftHand ? "l" : "r";
                            var bones = grip.GetComponentsInChildren<Transform>(true);
                            var wrist = bones.Single(t => t.name == "hands:b_" + side + "_hand");
                            var index = bones.Single(t => t.name == "hands:b_" + side + "_index1");
                            var pinky = bones.Single(t => t.name == "hands:b_" + side + "_pinky1");
                            var anatomical = Vector3.Lerp(wrist.position, (index.position + pinky.position) * .5f, .65f)
                                + space.TransformVector(rawR * new Vector3(grip.hand == XRNode.LeftHand ? .05f : -.05f, 0, 0));
                            var pose = new Pose(clone.transform.position, clone.transform.rotation); var scale = clone.transform.localScale;
                            transformer.Process(grab, XRInteractionUpdateOrder.UpdatePhase.Dynamic, ref pose, ref scale);
                            clone.transform.SetPositionAndRotation(pose.position, pose.rotation);
                            float error = Vector3.Distance(ShardVisualGeometry.VisibleBounds(clone).center, anatomical);
                            Check(transformer.UsingPalmPose && error < .001f, source.name + " " + grip.hand + " rotated pose " + i + " palm error=" + error.ToString("F6") + " m");
                            transformer.Process(grab, XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender, ref pose, ref scale);
                            clone.transform.SetPositionAndRotation(pose.position, pose.rotation);
                            Check(Vector3.Distance(ShardVisualGeometry.VisibleBounds(clone).center, anatomical) < .001f, "before-render palm agreement");
                            if (i < 4)
                            {
                                var renderers = grip.GetComponentsInChildren<Renderer>(true);
                                var wasVisible = renderers.Select(r => r.enabled).ToArray();
                                var animators = grip.GetComponentsInChildren<Animator>(true);
                                var oldGrip = animators.Select(a => a.GetFloat("Grip")).ToArray();
                                try
                                {
                                    foreach (var r in renderers) r.enabled = true;
                                    foreach (var a in animators) { a.SetFloat("Grip", 1); a.Update(0); }
                                    var p = anatomical - space.forward * .6f + Vector3.up * .18f;
                                    report.AppendLine(View(FormattableString.Invariant($"{p.x:R},{p.y:R},{p.z:R}|{anatomical.x:R},{anatomical.y:R},{anatomical.z:R}|45|960|720|quest_grip_{source.name}_{grip.hand}_{i}")));
                                }
                                finally
                                {
                                    for (int n = 0; n < renderers.Length; n++) renderers[n].enabled = wasVisible[n];
                                    for (int n = 0; n < animators.Length; n++) { animators[n].SetFloat("Grip", oldGrip[n]); animators[n].Update(0); }
                                }
                            }
                        }
                        SetTracked(device, false);
                        var fallbackPose = new Pose(clone.transform.position, clone.transform.rotation); var fallbackScale = clone.transform.localScale;
                        transformer.Process(grab, XRInteractionUpdateOrder.UpdatePhase.Dynamic, ref fallbackPose, ref fallbackScale);
                        Check(!transformer.UsingPalmPose, "tracking loss uses XRI fallback");
                        SetTracked(device, true);
                    }
                    finally
                    {
                        if (interactor.isPerformingManualInteraction) interactor.EndManualInteraction();
                        Object.DestroyImmediate(clone);
                    }
                }
                Check(Vector3.Distance(rayP, interactor.transform.localPosition) < .00001f && Quaternion.Angle(rayR, interactor.transform.localRotation) < .01f, "aim/ray transform unchanged");
                Check(Vector3.Distance(rigP, grip.origin.transform.position) < .00001f && Quaternion.Angle(rigR, grip.origin.transform.rotation) < .01f, "XR Origin unchanged");
            }
            finally
            {
                InputSystem.RemoveDevice(device);
                foreach (var other in otherDevices) if (other.added) InputSystem.AddDeviceUsage(other, usage);
                if (oldDevice != null && oldDevice.added) oldDevice.MakeCurrent();
                grip.transform.localPosition = oldP; grip.transform.localRotation = oldR; grip.transform.localScale = oldS;
                interactor.allowSelect = allowSelect; interactor.enabled = interactorEnabled; interactor.gameObject.SetActive(interactorActive); controller.SetActive(controllerActive);
            }
        }
        report.AppendLine($"TOTAL {passes} PASS / {fails} FAIL");
        Directory.CreateDirectory(QuestReviewDir);
        File.WriteAllText(System.IO.Path.Combine(QuestReviewDir, "qa_shard_grip.txt"), report.ToString());
        return report.ToString();
    }
}
#endif
