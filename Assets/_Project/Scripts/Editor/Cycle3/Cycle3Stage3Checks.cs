#if UNITY_EDITOR
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Edit-mode checks for cycle 3 stages 3–6: stabilisation model solvability and coupling, progress record
/// validity, and the saved scene bindings (no Play Mode, no scene changes).</summary>
public static class Cycle3Stage3Checks
{
    sealed class R
    {
        public readonly StringBuilder sb = new StringBuilder(); public int pass, fail;
        public void Check(bool ok, string label) { if (ok) pass++; else fail++; sb.AppendLine((ok ? "PASS " : "FAIL ") + label); }
        public void Note(string s) => sb.AppendLine("     " + s);
    }

    public static string RunEditMode()
    {
        var r = new R();
        Model(r);
        Progress(r);
        if (!Application.isPlaying) Scene(r);
        var head = $"Cycle 3 stages 3–6 Edit-mode checks: PASS {r.pass} / FAIL {r.fail}\n";
        var text = head + r.sb;
        var dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AuditBackups", "20261006-Cycle3-Stage3to6"));
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "qa_cycle3_editmode.txt"), text);
        return text;
    }

    static void Model(R r)
    {
        var start = CapsuleStabilizationModel.Target(CapsuleStabilizationModel.StartPower, CapsuleStabilizationModel.StartCooling, CapsuleStabilizationModel.StartRelease);
        r.Check(!start.PowerOk && !start.CoolingOk && !start.PressureOk, $"start setpoints are outside all ranges (P {start.power:F1} C {start.cooling:F1} Pr {start.pressure:F1})");
        var centre = CapsuleStabilizationModel.Target(65f, 56.25f, 45.9f);
        r.Check(centre.AllOk, $"centre solution 65 / 56.25 / 45.9 solves (P {centre.power:F1} C {centre.cooling:F1} Pr {centre.pressure:F1})");
        var qa = CapsuleStabilizationModel.Target(66f, 56f, 46f);
        r.Check(qa.AllOk, "the QA path 66 / 56 / 46 solves");
        r.Note(CapsuleStabilizationModel.Sweep(1f, out int solutions, out float pw, out float cw, out float rw));
        r.Check(solutions > 0, "the coupled system is solvable (grid sweep)");
        r.Check(pw >= 3f && cw >= 3f && rw >= 3f, $"each control has a usable tolerance at the centre (≥3 units): {pw:F1}/{cw:F1}/{rw:F1}");
        r.Check(pw <= 15f && cw <= 15f && rw <= 15f, "tolerances are narrow enough that a random slider position does not solve (≤15 units)");
        // coupling directions (spec §11.2)
        var a = CapsuleStabilizationModel.Target(60, 50, 40); var b = CapsuleStabilizationModel.Target(66, 50, 40);
        r.Check(b.pressure > a.pressure && b.cooling < a.cooling, "raising power raises pressure and lowers effective cooling");
        var c = CapsuleStabilizationModel.Target(60, 60, 40);
        r.Check(c.pressure < a.pressure && c.heat < a.heat, "more cooling lowers heat and slightly lowers pressure");
        var d = CapsuleStabilizationModel.Target(60, 50, 80);
        r.Check(d.pressure < a.pressure && d.power < a.power, "a strong pressure release lowers pressure and slightly reduces effective power");
        // hold accumulation
        float h = 0; for (int i = 0; i < 39; i++) h = CapsuleStabilizationModel.Hold(h, true, .1f);
        r.Check(h < CapsuleStabilizationModel.HoldSeconds, "3.9 s in range is not yet enough");
        h = CapsuleStabilizationModel.Hold(h, true, .15f);
        r.Check(Mathf.Approximately(h, CapsuleStabilizationModel.HoldSeconds), "≈4 s held → complete");
        float decay = CapsuleStabilizationModel.Hold(2f, false, 1f);
        r.Check(decay > 0 && decay < 2f, "leaving the range decays the timer softly (no hard reset)");
        // inertia: displayed values move toward the target without overshoot
        var shown = start; for (int i = 0; i < 300; i++) shown = CapsuleStabilizationModel.Step(shown, centre, 1f / 60f, i / 60f, false);
        r.Check(shown.AllOk, "displayed values converge into the ranges within 5 s");
    }

    static void Progress(R r)
    {
        var p = new RedWorkshopProgress();
        r.Check(p.IsValid && !p.ContainerAssembled && p.RepairedCount == 0 && p.DiagnosedCount == 0, "new workshop record is valid and empty");
        p.frameLocked = true; p.diag[(int)RedPart.Gyro] = RedDiag.Repairable;
        var c = p.Clone(); c.legs[0] = true;
        r.Check(c.frameLocked && c.diag[(int)RedPart.Gyro] == RedDiag.Repairable && !p.legs[0], "Clone is a deep copy");
        var bad = new RedWorkshopProgress(); bad.legs = new bool[2];
        r.Check(!bad.IsValid && !RedCycleSession.TryRestore(bad), "malformed record rejected");
        var bad2 = new RedWorkshopProgress(); bad2.coreCheckpoint = 5;
        r.Check(!bad2.IsValid, "out-of-range checkpoint rejected");
    }

    static void Scene(R r)
    {
        var scene = EditorSceneManager.GetActiveScene();
        r.Check(scene.path == Cycle3Stage3Setup.ScenePath, "main scene open");
        var dir = Object.FindObjectsByType<RedCycleDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        r.Check(dir.Length == 1, "one RedCycleDirector");
        if (dir.Length != 1) return;
        var d = dir[0];
        r.Check(!d.GetComponentsInParent<Transform>(true).Any(t => t.name == "LabRoot"), "director, workshop and controllers live outside LabRoot");
        r.Check(d.capsule && d.capsule.gameObject == d.gameObject && d.progress && d.reality && d.portal && d.workshop && d.monitor && d.presenter && d.access && d.redShard, "director references complete (one capsule state machine, no parallel progress)");
        r.Check(d.phaseParticleMaterial, "red phase particle material bound");
        var mon = d.monitor;
        r.Check(mon.displayRoot && mon.displayRoot.parent && mon.displayRoot.parent.name == "Computer_3" && Vector3.Distance(mon.displayRoot.position, new Vector3(-0.47f, 1.5f, 9.06f)) < 1f, "monitor display on the control-room Computer_3");
        var p = d.presenter;
        r.Check(p.releaseHit && p.releaseButton && !p.releaseHit.transform.IsChildOf(p.releaseButton) && !p.releaseButton.IsChildOf(p.releaseHit.transform), "release hit area is separate from the Stage-2 cap renderer");
        r.Check(d.capsule.view.releaseButton.GetComponentInParent<XRBaseInteractable>() == null, "Stage-2 contract: no interactable on/above the release cap renderer");
        var marker = d.capsule.view.shardMarker;
        r.Check(marker && marker.GetComponentsInChildren<Collider>(true).Length == 0 && marker.GetComponentInParent<XRBaseInteractable>() == null, "Stage-2 contract: shard marker non-interactive (crystal visual)");
        r.Check(p.smokeVents.Length >= 6 && p.interiorLight && p.lockLamps.Length == 3 && p.lockLamps.All(l => l), "presenter bindings: vents, interior light, 3 lock lamps");
        r.Check(d.redShard && !d.redShard.gameObject.activeSelf && d.redShard.Id == PortalProgressController.ShardId.Red && d.redShard.SnapPoint && d.redShard.SnapPoint.name == "ShardSnapPoint_Top", "red shard inactive until release, snaps to the top socket");
        var so = new UnityEditor.SerializedObject(d.portal);
        r.Check(so.FindProperty("supportedShardMask").intValue == 7 && so.FindProperty("redReaction").objectReferenceValue, "portal supports red (mask 7) with its own reaction");
        var crack = d.portal.transform.Find("PortalCracks/Crack_Red");
        r.Check(crack && !crack.gameObject.activeSelf, "Crack_Red exists and is hidden until registration");
        r.Check(d.access.door && !d.access.door.enabled && d.access.doorLamps.Length == 2, "containment door copy present and locked in the saved scene");
        var frame = SpatialRiftBridgeCommands.C3Find("LabRoot/Room_Laboratory/RL_Walls/Pf_Wall_Door (1)").transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Pf_Lab_Door_Frame (1)"));
        r.Check(frame && !frame.gameObject.activeSelf, "frame-only doorway archived (inactive, not deleted)");
        var guides = SpatialRiftBridgeCommands.C3Find("LabRoot/Sector3_CapsuleSector (cycle 3 layout)/Sector3_BlockoutGuides (EditorOnly)");
        r.Check(!guides || (!guides.activeSelf && guides.CompareTag("EditorOnly")), "blockout guides inactive and EditorOnly");
        r.Check(Object.FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "one XR rig");
        var view = d.capsule.view;
        r.Check(view.carriage && (view.openCarriagePosition - view.closedCarriagePosition - new Vector3(0, 0, 1.1f)).magnitude < .001f, "shell travel still +Z 1.10 m (Revision C)");
    }
}
#endif
