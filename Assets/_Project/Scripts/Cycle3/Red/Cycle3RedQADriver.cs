#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Editor-only synthetic QA for cycle 3 (red), stages 3–6. Compiled only in the Editor, created only in Play Mode,
/// never saved. Drives the REAL handlers: RealityShiftController X hold (EditorPrimary), XRI manual select on the real
/// Near/Far interactors, controller motion for rotary/linear mechanisms, the monitor sliders by ray, the release
/// button by Trigger hold (RedInput.EditorTrigger = the Editor stand-in for the physical Trigger), the shard by Grip
/// hold. 2/3 is reached by the unchanged SecondCycleQADriver (cycles 1 and 2), never granted directly.
/// This is NOT a Quest test: no real controllers, passthrough, MRUK room, hand tracking or 72 Hz.
/// </summary>
public sealed class Cycle3RedQADriver : MonoBehaviour
{
    public static string Status = "Idle";
    public static bool Running;
    public static string ReportPath;
    public string runLabel = "c3";
    public bool captureShots = true;
    public bool recordRelease = true;
    public bool trace, fast;

    RedCycleDirector dir; RedWorkshop ws; CapsuleMonitor monitor; CapsuleLabPresenter presenter; ContainmentAccess access;
    CapsuleStateController capsule; RealityShiftController reality; PortalProgressController portal; GameProgress progress; PhaseShardSequence shard;
    XROrigin origin; Camera eye; TrackedPoseDriver eyeDriver; LocomotionProvider[] locomotion; bool[] locomotionWas;
    NearFarInteractor[] hands = new NearFarInteractor[2]; Transform[] ctrls = new Transform[2];
    readonly Dictionary<Transform, bool> ctrlDriverWas = new Dictionary<Transform, bool>();
    Vector3 eyeLocalPos; Quaternion eyeLocalRot; readonly bool[] keepWas = new bool[2]; bool keepSaved;
    readonly StringBuilder report = new StringBuilder();
    int pass, fail, errors; readonly List<string> failures = new List<string>();
    readonly HashSet<string> guideLayouts = new HashSet<string>();
    readonly HashSet<string> guideOverflows = new HashSet<string>();
    static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AuditBackups", "20261006-Cycle3-Stage3to6"));

    public static Cycle3RedQADriver Launch(string label, bool shots)
    {
        if (!Application.isPlaying) throw new InvalidOperationException("Play Mode required");
        var go = new GameObject("EditorOnly_Cycle3RedQA") { hideFlags = HideFlags.DontSave };
        var d = go.AddComponent<Cycle3RedQADriver>(); d.runLabel = label; d.captureShots = shots; d.recordRelease = shots;
        d.trace = label.Contains("trace"); d.fast = label.Contains("fast");
        Running = true; Status = "Starting " + label;
        d.StartCoroutine(d.Wrap());
        return d;
    }

    void Awake() => Application.logMessageReceived += OnLog;
    void LateUpdate()
    {
        if(!Running || !ws || !ws.Visible || !ws.QAStatusPanel || !ws.QAStatusPanel.gameObject.activeInHierarchy)return;
        foreach(var text in ws.QAStatusPanel.GetComponentsInChildren<TMPro.TextMeshPro>())
        {
            if(string.IsNullOrEmpty(text.text) || !guideLayouts.Add(text.name+"|"+text.text))continue;
            text.ForceMeshUpdate();
            if(text.isTextTruncated || text.isTextOverflowing)guideOverflows.Add(text.name+": "+text.text);
        }
    }
    void OnDestroy() { Application.logMessageReceived -= OnLog; ReleaseAll(); RestoreRig(); }
    void OnLog(string m, string s, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; report.AppendLine("  [console " + t + "] " + m.Split('\n')[0]); }
    }
    void Check(bool ok, string label)
    {
        if (ok) { pass++; report.AppendLine("PASS " + label); }
        else { fail++; failures.Add(label); report.AppendLine("FAIL " + label); Debug.LogWarning("[Cycle3QA] FAIL " + label); }
    }
    void Note(string s) => report.AppendLine("     " + s);
    IEnumerator Until(Func<bool> p, float timeout, string label)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (!p() && Time.realtimeSinceStartup < end) yield return null;
        Check(p(), label);
    }
    IEnumerator Wait(float s) { float end = Time.time + s; while (Time.time < end) yield return null; }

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
        Check(guideLayouts.Count>0 && guideOverflows.Count==0,"UI: workshop guidance fits its panels across "+guideLayouts.Count+" observed text layouts");
        foreach(var overflow in guideOverflows)Note("UI overflow: "+overflow);
        ReleaseAll(); RestoreRig();
        report.AppendLine($"     synthetic stray selections cancelled: {strays}");
        report.Insert(0, $"Cycle 3 (red) synthetic Editor QA — {runLabel} — {DateTime.Now:yyyy-MM-dd HH:mm:ss}\nNOT a headset test: XRI manual interaction + controller transforms in the Editor.\n" +
            $"PASS {pass} / FAIL {fail} / console errors during run {errors}\n" + (failures.Count > 0 ? "Failures:\n  " + string.Join("\n  ", failures) + "\n" : "") + "----\n");
        Directory.CreateDirectory(Dir);
        ReportPath = Path.Combine(Dir, "qa_cycle3_" + runLabel + ".txt");
        File.WriteAllText(ReportPath, report.ToString());
        Status = (fail == 0 && errors == 0 ? "PASS" : "FAILED") + $" {runLabel}: {pass} pass, {fail} fail, {errors} console errors → {ReportPath}";
        Debug.Log("[Cycle3QA] " + Status);
        Running = false;
    }


    // ---------------------------------------------------------------- XRI pipeline diagnostic (temporary cube, outside LabRoot)
    public static string DiagText = "";
    public static void LaunchDiag()
    {
        var go = new GameObject("EditorOnly_Cycle3QADiag") { hideFlags = HideFlags.DontSave };
        var d = go.AddComponent<Cycle3RedQADriver>(); d.captureShots = false; Running = true; Status = "diag";
        d.StartCoroutine(d.Diag());
    }
    IEnumerator Diag()
    {
        var sb = new StringBuilder();
        Bind();
        foreach (var side in new[] { 0, 1 })
        {
            sb.AppendLine("controller " + side + ": " + (ctrls[side] ? PathOf(ctrls[side]) : "MISSING"));
            if (ctrls[side]) foreach (var i in ctrls[side].GetComponentsInChildren<XRBaseInteractor>(true)) sb.AppendLine($"   interactor {PathOf(i.transform)} {i.GetType().Name} enabled={i.enabled} active={i.gameObject.activeInHierarchy} layers={i.interactionLayers.value}");
            if (ctrls[side]) foreach (var g in ctrls[side].GetComponentsInParent<Component>(true).Concat(ctrls[side].GetComponentsInChildren<Component>(true)).Where(c => c && c.GetType().Name.Contains("Group"))) sb.AppendLine("   group " + g.GetType().Name + " on " + PathOf(g.transform));
        }
        Move(new Vector3(-6.5f, 0, 3.4f), new Vector3(-6.5f, 1.4f, 6f)); yield return Wait(.3f);
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube); cube.name = "EditorOnly_DiagCube"; cube.transform.localScale = Vector3.one * .1f;
        cube.transform.position = eye.transform.position + eye.transform.forward * .6f - Vector3.up * .3f;
        var it = RedGrabItem.Make(cube, 0, "diag cube", null, cube.GetComponent<Collider>());
        sb.AppendLine("cube layers=" + it.Grab.interactionLayers.value + " registered=" + (it.Grab.interactionManager ? it.Grab.interactionManager.name : "none"));
        HandAt(1, cube.transform.position + Vector3.up * .02f, Upright); yield return null;
        var start = cube.transform.position;
        Select(1, it.Grab);
        for (int f = 0; f < 40; f++)
        {
            if (f >= 10) ctrls[1].position += Vector3.right * .01f;
            yield return null;
            if (f % 5 == 0 || f < 3) sb.AppendLine($"f{f}: manual={hands[1].isPerformingManualInteraction} hasSel={hands[1].hasSelection} held={it.Held} hand={hands[1].transform.position:F3} cube={cube.transform.position:F3} ctrl={ctrls[1].position:F3}");
        }
        sb.AppendLine("cube moved " + (cube.transform.position - start).ToString("F3") + " (hand moved 0.30 x)");
        Deselect(1); yield return null;
        sb.AppendLine("after deselect held=" + it.Held);
        // pass the hand (with the cube) through a plain XRSimpleInteractable box: does the Poke interactor / group cancel the grab?
        var box = new GameObject("EditorOnly_DiagBox"); box.transform.position = cube.transform.position + Vector3.right * .25f; box.SetActive(false);
        var bc = box.AddComponent<BoxCollider>(); bc.size = Vector3.one * .12f; var simple = box.AddComponent<XRSimpleInteractable>(); simple.colliders.Clear(); simple.colliders.Add(bc); box.SetActive(true);
        var poke = ctrls[1].GetComponentsInChildren<XRPokeInteractor>(true).FirstOrDefault();
        var group = ctrls[1].GetComponent<XRInteractionGroup>();
        HandAt(1, cube.transform.position + Vector3.up * .02f); yield return null;
        Select(1, it.Grab); yield return null;
        for (int f = 0; f < 40; f++)
        {
            ctrls[1].position += Vector3.right * .015f; yield return null;
            if (f % 4 == 0) sb.AppendLine($"p{f}: held={it.Held} nf.hasSel={hands[1].hasSelection} poke.hover={(poke ? poke.interactablesHovered.Count : -1)} poke.sel={(poke ? poke.interactablesSelected.Count : -1)} boxSel={simple.isSelected} boxHover={simple.isHovered} groupActive={(group && group.activeInteractor != null ? group.activeInteractor.transform.name : "none")} hand={hands[1].transform.position:F3}");
        }
        sb.AppendLine("pass-through result: held=" + it.Held + " manual=" + hands[1].isPerformingManualInteraction);
        Deselect(1); yield return null;
        Destroy(box);
        Destroy(cube); ReleaseAll(); RestoreRig();
        DiagText = sb.ToString(); Running = false; Status = "diag done";
        Directory.CreateDirectory(Dir); File.WriteAllText(Path.Combine(Dir, "qa_cycle3_diag.txt"), DiagText);
    }
    static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;

    // ---------------------------------------------------------------- binding / rig
    void Bind()
    {
        dir = FindFirstObjectByType<RedCycleDirector>(); ws = dir.workshop; monitor = dir.monitor; presenter = dir.presenter; access = dir.access;
        capsule = dir.capsule; reality = dir.reality; portal = dir.portal; progress = dir.progress; shard = dir.redShard;
        origin = FindFirstObjectByType<XROrigin>(); eye = origin.Camera; eyeDriver = eye.GetComponent<TrackedPoseDriver>();
        eyeLocalPos = eye.transform.localPosition; eyeLocalRot = eye.transform.localRotation;
        if(locomotion==null)
        {
            locomotion = origin.GetComponentsInChildren<LocomotionProvider>(true);
            locomotionWas = locomotion.Select(l => l.enabled).ToArray();
        }
        foreach (var side in new[] { 0, 1 })
        {
            var name = side == 0 ? "Left Controller" : "Right Controller";
            ctrls[side] = origin.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            hands[side] = ctrls[side] ? ctrls[side].GetComponentsInChildren<NearFarInteractor>(true).FirstOrDefault() : null;
        }
        // A previous synthetic run may leave a manual interaction open or keepSelectedTargetValid changed; normalise for this run.
        for (int i = 0; i < 2; i++)
        {
            if (!hands[i]) continue;
            if (!keepSaved) keepWas[i] = hands[i].keepSelectedTargetValid;
            hands[i].keepSelectedTargetValid = true;
            if (hands[i].isPerformingManualInteraction && hands[i].hasSelection) hands[i].EndManualInteraction();
        }
        keepSaved = true;
    }
    void Move(Vector3 floorPos, Vector3 lookAt)
    {
        if (eyeDriver) eyeDriver.enabled = false;
        foreach (var l in locomotion) if (l) l.enabled = false;
        var pos = new Vector3(floorPos.x, 1.65f, floorPos.z);
        eye.transform.position = origin.Origin.transform.TransformPoint(new Vector3(0, 1.65f, 0));
        eye.transform.rotation = Quaternion.LookRotation(lookAt - pos, Vector3.up);
        origin.MoveCameraToWorldLocation(pos);
    }
    void RestoreRig()
    {
        if (!origin) return;
        if (keepSaved) for (int i = 0; i < 2; i++) if (hands[i]) hands[i].keepSelectedTargetValid = keepWas[i];
        if (eye) { eye.transform.localPosition = eyeLocalPos; eye.transform.localRotation = eyeLocalRot; }
        if (eyeDriver) eyeDriver.enabled = true;
        for (int i = 0; i < locomotion.Length; i++) if (locomotion[i]) locomotion[i].enabled = locomotionWas[i];
        foreach (var kv in ctrlDriverWas) { var d = kv.Key ? kv.Key.GetComponent<TrackedPoseDriver>() : null; if (d) d.enabled = kv.Value; }
        ctrlDriverWas.Clear();
    }
    void Hold(int side)
    {
        var c = ctrls[side]; if (!c) return;
        var d = c.GetComponent<TrackedPoseDriver>();
        if (d && !ctrlDriverWas.ContainsKey(c)) ctrlDriverWas[c] = d.enabled;
        if (d) d.enabled = false;
    }
    /// <summary>Places the interactor (not the controller pivot) at a world point; keeps the controller orientation.</summary>
    void HandAt(int side, Vector3 world, Quaternion? rot = null)
    {
        Hold(side); var c = ctrls[side];
        if (rot.HasValue) c.rotation = rot.Value;
        c.position += world - hands[side].transform.position;
    }
    IEnumerator HandTo(int side, Vector3 world, float speed = .6f)
    {
        Hold(side);
        while (Vector3.Distance(hands[side].transform.position, world) > .002f)
        {
            var p = hands[side].transform.position; var step = Vector3.MoveTowards(p, world, speed * Time.deltaTime);
            ctrls[side].position += step - p; yield return null;
        }
    }
    void Select(int side, IXRSelectInteractable target) { if (hands[side].isPerformingManualInteraction) hands[side].EndManualInteraction(); ClearStray(side); hands[side].StartManualInteraction(target); }
    void Deselect(int side) { if (hands[side] && hands[side].isPerformingManualInteraction) hands[side].EndManualInteraction(); ClearStray(side); }
    /// <summary>Synthetic-only hygiene: a manual select can leave an extra (near-target) selection on the interactor; a real
    /// Grip release ends every selection, so cancel any that remain.</summary>
    void ClearStray(int side)
    {
        var h = hands[side]; if (!h || !h.interactionManager || !h.hasSelection) return;
        foreach (var s in h.interactablesSelected.ToList()) { h.interactionManager.SelectCancel((IXRSelectInteractor)h, s); strays++; }
    }
    int strays;
    void ReleaseAll() { Deselect(0); Deselect(1); RedInput.EditorTrigger.Clear(); }
    Quaternion Upright => Quaternion.LookRotation(PhaseRoomPlacement.Horizontal(eye.transform.forward), Vector3.up);
    IEnumerator HoldX(float seconds = .6f) { reality.EditorPrimary(true); yield return new WaitForSecondsRealtime(seconds); reality.EditorPrimary(false); yield return null; reality.EditorReleasePrimary(); yield return null; }

    // ---------------------------------------------------------------- real-handler helpers
    /// <summary>Grip on a part, carry it so its centre reaches the target, release (the owner decides: socket/tray/return).</summary>
    IEnumerator Put(RedGrabItem it, Transform target, int side = 1, Vector3? offset = null)
    {
        HandAt(side, it.transform.position + Vector3.up * .02f, Upright); yield return null;
        Select(side, it.Grab); yield return Wait(.25f);
        if (!it.Held) { Check(false, "grab " + it.label); Deselect(side); yield break; }
        var goal = target.position + (offset ?? Vector3.zero);
        if (trace) Note($"trace put {it.label}: held={it.Held} sel={hands[side].hasSelection} [{string.Join(",", hands[side].interactablesSelected.Select(x => x.transform.name))}] item {it.transform.position:F3} goal {goal:F3} hand {hands[side].transform.position:F3}");
        for (int k = 0; k < 3; k++)
        {
            var d = goal - it.transform.position; yield return HandTo(side, hands[side].transform.position + d, 1.2f); yield return null;
            if (trace) Note($"   k{k}: held={it.Held} sel={hands[side].hasSelection} item {it.transform.position:F3} dist {Vector3.Distance(it.transform.position, goal):F3} hand {hands[side].transform.position:F3}");
        }
        Deselect(side); yield return Wait(.35f);
        if (trace) Note($"   released: seat={(it.Seat != null)} pos {it.transform.position:F3} parent {(it.transform.parent ? it.transform.parent.name : "-")}");
    }
    IEnumerator Turn(RedDrag d, float degrees, int side = 1, float step = 4f)
    {
        var axis = d.AxisWorld;
        var grip=d.Simple.colliders.First(c=>c).bounds.center;
        HandAt(side, grip + Vector3.up * .01f, Upright); yield return null;
        Select(side, d.Simple); yield return null; yield return null;
        if(d.liftAtAnyDistance && d.remoteLiftDegreesPerMetre!=0)
        {
            yield return HandTo(side,hands[side].transform.position+Vector3.up*(degrees/d.remoteLiftDegreesPerMetre),.4f);
            Deselect(side); yield return Wait(.3f); yield break;
        }
        float done = 0;
        while (Mathf.Abs(done) < Mathf.Abs(degrees))
        {
            float s = Mathf.Sign(degrees) * Mathf.Min(step, Mathf.Abs(degrees) - Mathf.Abs(done));
            ctrls[side].RotateAround(ctrls[side].position, axis, s); done += s; yield return null;
        }
        if (trace) Note($"trace turn {d.label}: asked {degrees}, value {d.value:F1}, held={d.Held}, locked={d.locked}");
        yield return null; Deselect(side); yield return Wait(.3f);
    }
    IEnumerator Slide(RedDrag d, float normalized, int side = 1, bool release = true)
    {
        var axis = d.AxisWorld;
        HandAt(side, d.transform.position + Vector3.up * .01f, Upright); yield return null;
        Select(side, d.Simple); yield return null; yield return null;
        var goal = hands[side].transform.position + axis * normalized * (d.inputLinearLength>0 ? d.inputLinearLength : d.linearLength);
        yield return HandTo(side, goal, .25f); yield return null;
        if (release) { Deselect(side); yield return Wait(.3f); }
    }
    IEnumerator RemoteTurn(RedDrag d, float degrees)
    {
        const int side=1;
        var hand=ws.Station.TransformPoint(new Vector3(.12f,1.18f,-.85f));
        var ray=new Ray(hand,(d.transform.position-hand).normalized);
        HandAt(side,hand,Quaternion.LookRotation(ray.direction)); yield return null;
        RedInput.EditorRayOverride=_=>ray;
        try
        {
            Select(side,d.Simple); yield return null; yield return null;
            Check(d.Held && d.RemoteHeld,"REACH: far grip captures "+d.label+" without approaching mechanism");
            float before=d.value;
            if(d.remoteLiftDegreesPerMetre!=0)
                yield return HandTo(side,hands[side].transform.position+Vector3.up*(degrees/d.remoteLiftDegreesPerMetre),.6f);
            else
                for(float done=0;Mathf.Abs(done)<Mathf.Abs(degrees);)
                {
                    float delta=Mathf.Sign(degrees)*Mathf.Min(5,Mathf.Abs(degrees)-Mathf.Abs(done));
                    ctrls[side].RotateAround(ctrls[side].position,ray.direction,delta); done+=delta; yield return null;
                }
            yield return null;
            float expected=d==ws.QACrank ? Mathf.Min(degrees,720-before) : degrees;
            Check(Mathf.Abs((d.value-before)-expected)<6,"REACH: remote "+d.label+" follows wrist/lift input; crank stops at earned two-turn threshold");
            Deselect(side); yield return Wait(.35f);
        }
        finally { RedInput.EditorRayOverride=null; Deselect(side); }
    }
    IEnumerator Press(RedPress p, int side = 1) { HandAt(side, p.transform.position, Upright); yield return null; Select(side, p.Simple); yield return null; yield return null; Deselect(side); yield return Wait(.3f); }

    void ParkGuideShotHands()
    {
        // Photograph real state with released controllers at the player's sides, not over the instruction board.
        for(int i=0;i<2;i++)HandAt(i,ws.Station.TransformPoint(new Vector3(i==0?-.60f:.60f,.65f,-.65f)),Upright);
    }
    IEnumerator Shot(string name, Vector3 pos, Vector3 target, float fov = 62, string sub = "Screenshots")
    {
        if (!captureShots) yield break;
        yield return new WaitForEndOfFrame();
        var d = Path.Combine(Dir, sub); Directory.CreateDirectory(d);
        var go = new GameObject("EditorOnly_C3Shot") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = .02f; cam.farClipPlane = 60;
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        bool real = reality.Layer != RealityShiftController.RealityLayer.Laboratory;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = real ? new Color(.035f, .055f, .068f) : new Color(.02f, .02f, .03f);
        var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32); var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            var file = Path.Combine(d, runLabel + "_" + name + ".png"); File.WriteAllBytes(file, tex.EncodeToPNG()); Destroy(tex);
            if (sub == "Screenshots") Note("screenshot " + file);
        }
        finally { cam.targetTexture = null; RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt); Destroy(go); }
    }

    // ---------------------------------------------------------------- the run
    IEnumerator All()
    {
        Bind();
        Check(dir && ws && monitor && presenter && access && capsule && reality && portal && progress && shard, "cycle-3 components bound (director, workshop, monitor, presenter, access, red shard)");
        Check(hands[0] && hands[1], "both real Near/Far interactors found");
        Note($"rig Near/Far keepSelectedTargetValid at start: L {keepWas[0]} / R {keepWas[1]} (held parts and mechanisms stay selected while the hand moves only when true)");
        Check(FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "exactly one XR rig");
        if (fast)
        {
            Note("FAST debug mode: CapsuleStateController.EditorSetSectorAvailable(true) instead of cycles 1–2; stage 6 skipped (needs real 2/3). Not a valid acceptance run.");
            capsule.EditorSetSectorAvailable(true); yield return null;
            yield return Stage3(); yield return Stage4(); yield return Stage5();
            capsule.EditorSetSectorAvailable(null);
            yield break;
        }
        // -------- 0. gate before 2/3 (only when starting from 0/3)
        if (portal.Count < 2)
        {
            Check(!capsule.SectorAvailable && monitor.Current == CapsuleMonitor.Screen.Off && access.door && !access.door.enabled, "before 2/3: sector unavailable, monitor off, containment door locked");
            Move(new Vector3(-1.2f, 0, 7.95f), new Vector3(2.75f, 1.4f, 7.78f)); yield return Wait(.5f);
            Check(!dir.IsAvailableAt(eye.transform.position), "before 2/3: red Reality task not available in the control room");
            // Do not let the nested driver's baseline capture our temporary movement lock.
            // Its Finish restores the state it inherited, and the following Bind must see
            // the original production locomotion state for the later joystick-entry test.
            RestoreRig();
            Status = runLabel + ": cycles 1–2 via the unchanged SecondCycleQADriver";
            var two = SecondCycleQADriver.Launch(runLabel + "_c12", true); two.captureShots = false;
            float until = Time.realtimeSinceStartup + 900;
            while (SecondCycleQADriver.Running && Time.realtimeSinceStartup < until) yield return null;
            Note("SecondCycleQA: " + SecondCycleQADriver.Status);
            Check(SecondCycleQADriver.Status.StartsWith("PASS"), "cycles 1–2 synthetic regression PASS (real blue + purple flow)");
            Bind();
        }
        yield return Until(() => portal.Count == 2 && progress.Restored == 2 && capsule.SectorAvailable, 10, "portal 2/3 (earned by cycles 1–2) → sector 3 available");
        if (portal.Count != 2) yield break;
        Check(capsule.CheckpointState == CapsuleState.Damaged && !capsule.ContainmentUnlocked, "capsule starts Damaged; containment locked");
        yield return Stage3();
        yield return Stage4();
        yield return Stage5();
        yield return Stage6();
        yield return Final();
    }

    // ================================================================ STAGE 3 — red Reality Mode
    IEnumerator Stage3()
    {
        Status = runLabel + ": stage 3 (red Reality)";
        // sector discovery + diagnostic on the real monitor
        Move(new Vector3(-6.5f, 0, 3.4f), new Vector3(-5.65f, 1.4f, -1.4f)); yield return Wait(.4f);
        int denied = reality.DeniedCount;
        yield return HoldX();
        Check(reality.Layer == RealityShiftController.RealityLayer.Laboratory && reality.DeniedCount > denied && reality.ActivePhase == null, "X outside sector 3: shift denied (no phase signal), lab stays");
        Move(new Vector3(-1.2f, 0, 7.95f), new Vector3(2.75f, 1.4f, 7.78f)); yield return null;
        yield return Until(() => RedCycleSession.Lab.sectorEntered && monitor.Current == CapsuleMonitor.Screen.Diagnostic, 3, "entering the control room starts the monitor diagnostic");
        yield return Shot("s3_monitor_diagnostic", new Vector3(-1.2f, 1.62f, 7.95f), monitor.displayRoot.position, 55);
        yield return Until(() => RedCycleSession.Lab.diagnosticShown && monitor.Current == CapsuleMonitor.Screen.AwaitPhase, 8, "diagnostic text completes → «ВЫПОЛНИТЕ ФАЗОВЫЙ СДВИГ»");
        Check(Enumerable.Range(0,3).All(i=>monitor.SystemStatusText(i)=="Недоступно")
            && monitor.BodyText.Contains("Компоненты в другом слое") && monitor.ActionText.Contains("Восстановите контейнер"),
            "monitor displays all three unavailable systems, phase displacement and the current repair action");
        Check(access.AlarmActive && !access.door.enabled, "sector alarm active, door still locked");
        Check(dir.Stage == RedCycleStage.CapsuleDiagnostic, "director stage CapsuleDiagnostic");
        yield return Shot("s3_controlroom_alarm", new Vector3(-2.6f, 1.7f, 7.0f), new Vector3(1.5f, 1.3f, 8.0f), 70);
        // enter red Reality
        yield return HoldX();
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && reality.ActivePhase == (IRealityPhase)dir && ws.Spawned && ws.Visible, 6, "X in sector 3: red Reality task starts, workshop spawned");
        Check(reality.dissolve.phaseColor.r > reality.dissolve.phaseColor.b, "dissolve uses the red phase colour");
        Check(RedCycleSession.Workshop.spawnCount == 1, "one workshop spawn");
        var station = ws.Station;
        float dist = Vector3.Distance(new Vector3(station.position.x, 0, station.position.z), new Vector3(eye.transform.position.x, 0, eye.transform.position.z));
        Check(Mathf.Abs(dist-.9f)<.01f && ws.StationTop.y < eye.transform.position.y - .5f, $"no-room preview retains preferred 0.9 m station, below eye level ({dist:F2} m)");
        Check(ws.AllItems.All(i => i.transform.position.y > ws.Station.position.y + .5f), "all parts at reachable heights (≥0.5 m above the floor)");
        yield return Shot("s3_reality_overview", eye.transform.position + Vector3.up * .35f - PhaseRoomPlacement.Horizontal(eye.transform.forward) * .6f, ws.StationTop + Vector3.up * .1f, 78);

        // --- A: frame
        yield return Press(ws.QATransferToggle);ClearModuleHands();yield return Wait(.3f);
        Check(!ws.TransferModuleBusy && !ws.P.transferModuleDeployed,"MODULE: cannot deploy before container is assembled");
        yield return Shot("compact_initial_panel",ws.Station.TransformPoint(new Vector3(0,1.97f,-.9f)),ws.QAStatusPanel.position,42);
        var frame = ws.Item(RedPart.Frame);
        yield return Put(frame, ws.QASocket("Frame dock"));
        Check(ws.P.frameDocked, "A: folding frame placed on the station (Grip → dock)");
        Check(ws.QAGuideTitle=="Разложите опоры" && ws.QAGuideCount.Contains("Опоры 0/3") && ws.QAGuideTarget==ws.QALegs[0].transform,
            "A: first operation shows real 0/3 support count and locates the actual first grip");
        ParkGuideShotHands();
        yield return Shot("s3_frame_guidance", ws.Station.TransformPoint(new Vector3(0,1.55f,-1.15f)), ws.Station.TransformPoint(new Vector3(0,1.16f,.03f)), 57);
        for (int i = 0; i < 3; i++) yield return Turn(ws.QALegs[i], -90);
        Check(ws.P.legs.All(l => l), "A: three legs deployed and locked by rotation");
        Check(ws.QAGuideTitle=="Выровняйте основание" && ws.QAGuideCount.Contains("Опоры 3/3") && ws.QAGuideTarget==ws.QALevel.transform,
            "A: completed supports advance the displayed action to the real level regulator");
        ParkGuideShotHands();
        yield return Shot("s3_level_guidance", ws.Station.TransformPoint(new Vector3(0,1.55f,-1.15f)), ws.Station.TransformPoint(new Vector3(0,1.16f,.03f)), 57);
        yield return Turn(ws.QALevel, -66);
        yield return Until(() => ws.P.frameLocked, 2, "A: level knob centred → frame locked, cage unfolds");
        var lidPlate=ws.QALid.pivot.Find("Lid/Lid plate").GetComponent<Renderer>();
        Check(lidPlate.bounds.max.y<ws.QALid.pivot.position.y+.02f,
            "REACH: open lid parks below its side hinge, not across the lower rack sightline");
        yield return RemoteTurn(ws.QADeviceLid,100);
        yield return RemoteTurn(ws.QADeviceLid,-100);

        // --- local errors: wrong socket, lost item, return while holding
        var burnt = ws.Item(RedPart.Burnt);
        int ejects = ws.EjectCount;
        yield return Put(burnt, ws.QASocket("Gyro bay"));
        Check(ws.EjectCount > ejects && burnt.Seat == null, "wrong part in the gyro bay is rejected locally (eject + hint), nothing else changes");
        var lens = ws.Item(RedPart.Lens); var lensRest = lens.transform.position;
        HandAt(1, lens.transform.position, Upright); yield return null; Select(1, lens.Grab); yield return Wait(.25f);
        denied = reality.DeniedCount; yield return HoldX();
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality && reality.DeniedCount > denied && reality.LastDenial.Contains("Отпустите"), "return blocked while holding a part (local reason)");
        yield return HandTo(1, eye.transform.position + Vector3.down * 3f + eye.transform.forward * 5f, 8f);
        Deselect(1); yield return Wait(.8f);
        Check(Vector3.Distance(lens.transform.position, lensRest) < .05f, "part released far outside the room returns to its safe home");
        lens.transform.position = ws.Root.position + Vector3.down * 3f; yield return Wait(.6f);
        Check(lens.transform.position.y > ws.Root.position.y, "(injected) a part below the floor is recovered by the lost-item guard");

        // --- B/C: diagnosis of every part (Lens + Burnt rejected)
        foreach (var p in new[] { RedPart.Gyro, RedPart.Power, RedPart.Burnt, RedPart.Cooling, RedPart.Pressure, RedPart.Ring, RedPart.Lens })
            yield return Diagnose(p);
        Check(ws.P.diag[(int)RedPart.Lens] == RedDiag.Rejected && ws.P.diag[(int)RedPart.Burnt] == RedDiag.Rejected, "C: lens and burnt cartridge diagnosed as rejected (cannot be repaired)");
        Check(new[] { RedPart.Gyro, RedPart.Power, RedPart.Cooling, RedPart.Pressure, RedPart.Ring }.All(p => ws.P.diag[(int)p] == RedDiag.Repairable), "C: five parts diagnosed repairable");

        // --- mid-way return / re-entry: progress kept, no duplicates
        int placements = ws.PlacementCount; var snapshot = JsonUtility.ToJson(RedCycleSession.Workshop);
        yield return HoldX();
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory && !ws.Visible, 4, "mid-way return to the lab (no progress loss)");
        Check(capsule.CheckpointState == CapsuleState.Damaged, "capsule unchanged until the container is sealed");
        yield return HoldX();
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Reality && ws.Visible && ws.PlacedThisEntry, 6, "re-entry: workshop re-laid-out");
        Check(RedCycleSession.Workshop.spawnCount == 1 && ws.PlacementCount == placements + 1 && FindObjectsByType<RedWorkshop>(FindObjectsSortMode.None).Length == 1, "re-entry creates no duplicates");
        var after = JsonUtility.ToJson(RedCycleSession.Workshop);
        Check(SameProgress(snapshot, after), "re-entry keeps every diagnosis and the frame state");

        // --- D: repairs
        yield return RepairParkingRegression();
        var gyro = ws.QAGyroRings;
        float[] gyroTurn = { -70, 110, -150 };
        yield return RemoteTurn(gyro[0],gyroTurn[0]);
        for (int i = 1; i < 3; i++) yield return Turn(gyro[i], gyroTurn[i], 1, 3f);
        yield return Until(() => ws.P.gyroRepaired, 2, "D: gyroscope repaired by aligning three rings");
        yield return StorePart(RedPart.Gyro);
        yield return ParkPart(RedPart.Power);
        float[] powerTurn = { -90, -180, 90 };
        yield return Press(ws.QAPowerLatch);
        Check(!ws.P.powerRepaired, "D: power latch refuses while the lightning is broken (local feedback)");
        for (int i = 0; i < 3; i++) yield return Turn(ws.QAPowerCollars[i], powerTurn[i], 1, 3f);
        yield return Press(ws.QAPowerLatch);
        yield return Until(() => ws.P.powerRepaired, 2, "D: power cartridge repaired (segments + side latch)");
        yield return StorePart(RedPart.Power);
        yield return ParkPart(RedPart.Cooling);
        yield return Pump(1); // valve still wrong → hiss, no stroke
        Check(ws.P.coolingStrokes == 0, "D: pumping with the valve off the snowflake does nothing");
        yield return Turn(ws.QACoolValve, 180, 1, 4f);
        for (int k = 0; k < 4; k++) yield return Pump(1);
        yield return Until(() => ws.P.coolingRepaired, 2, "D: cooling cartridge repaired (valve + 4 pump strokes, frost)");
        yield return StorePart(RedPart.Cooling);
        yield return ParkPart(RedPart.Pressure);
        // pressure: provoke a skew reset first, then equalise
        yield return Slide(ws.QAPistons[0], .85f);
        yield return Until(() => ws.QAPistons.All(pi => Mathf.Abs(pi.value - .3f) < .03f) && ws.P.pistons.All(v => Mathf.Abs(v - .3f) < .03f), 3, "D: strong piston skew resets all pistons safely (no failure state)");
        Note($"pistons after skew: {string.Join("/", ws.QAPistons.Select(pi => pi.value.ToString("F2")))}");
        yield return Until(()=>ws.QAPistons.All(pi=>!pi.locked),2,"D: pressure handles unlock after safe slip and release");
        yield return Slide(ws.QAPistons[0],.18f);
        Check(Mathf.Abs(ws.QAPistons[0].value-.63f)<.005f && !ws.P.pressureRepaired,
            "D: widened pressure detent snaps one released piston, but never grants all three");
        Check(ws.Root.GetComponentsInChildren<TMPro.TextMeshPro>().Count(t=>t.name=="Local hint" && t.gameObject.activeInHierarchy)<=1,
            "UI: pressure feedback never stacks several floating messages");
        for (int round = 0; round < 6 && !ws.P.pressureRepaired; round++)
        {
            for (int i = 0; i < 3; i++) { float target = .63f, cur = ws.QAPistons[i].value; float step = Mathf.Clamp(target - cur, -.12f, .12f); if (Mathf.Abs(step) > .005f) yield return Slide(ws.QAPistons[i], step); }
            Note("piston repair round "+round+": "+string.Join("/",ws.QAPistons.Select(pi=>$"{pi.value:F3} locked={pi.locked}"))+" rest="+ws.Item(RedPart.Pressure).RestParent.name);
        }
        yield return Until(() => ws.P.pressureRepaired, 2, "D: pressure cartridge repaired (three pistons equalised)");
        yield return StorePart(RedPart.Pressure);
        yield return ParkPart(RedPart.Ring);
        // ring pins (wrong pin first)
        var ring = ws.Item(RedPart.Ring);
        ejects = ws.EjectCount;
        yield return Put(ws.Item(RedPart.PinCircle), ws.QASocket("Pin hole Triangle"));
        Check(ws.EjectCount > ejects && !ws.P.ringPins[0], "D: wrong-shaped pin rejected by the ring hole");
        yield return Put(ws.Item(RedPart.PinTriangle), ws.QASocket("Pin hole Triangle"));
        yield return Put(ws.Item(RedPart.PinCircle), ws.QASocket("Pin hole Circle"));
        yield return Put(ws.Item(RedPart.PinDiamond), ws.QASocket("Pin hole Diamond"));
        yield return Until(() => ws.P.ringRepaired, 2, "D: locking ring restored with three shaped pins");
        Check(ws.P.RepairedCount == 5, "D: 5/5 components repaired");
        yield return StorePart(RedPart.Ring);
        yield return Diagnose(RedPart.Power);

        // --- E: assembly
        yield return Put(ws.Item(RedPart.Gyro), ws.QASocket("Gyro bay"));
        Check(ws.P.gyroInstalled, "E: gyroscope seated in the base");
        yield return Turn(ws.QAGyroTwist, 62, 1, 3f);
        yield return Until(() => ws.P.gyroTwisted, 1, "E: gyroscope turned until the click");
        ejects = ws.EjectCount;
        yield return Put(ws.Item(RedPart.Cooling), ws.QASocket("Cartridge Power"));
        Check(ws.EjectCount > ejects && !ws.P.powerInstalled, "E: cartridge in the wrong symbol sleeve is ejected");
        yield return Put(ws.Item(RedPart.Power), ws.QASocket("Cartridge Power"));
        yield return Put(ws.Item(RedPart.Cooling), ws.QASocket("Cartridge Cooling"));
        yield return Put(ws.Item(RedPart.Pressure), ws.QASocket("Cartridge Pressure"));
        Check(ws.P.powerInstalled && ws.P.coolingInstalled && ws.P.pressureInstalled, "E: three cartridges installed by symbol");
        yield return Turn(ws.QALid, -105, 1, 4f);
        yield return Until(() => ws.P.lidClosed, 1, "E: outer shell (lid) closed");
        var portLocal=ws.Station.InverseTransformPoint(ws.QAPort.position);
        var gyroLocal=ws.Station.InverseTransformPoint(ws.QASocket("Gyro bay").position);
        Check(Vector2.Distance(new Vector2(portLocal.x,portLocal.z),new Vector2(gyroLocal.x,gyroLocal.z))<.002f,
            "REACH: closing side hinge restores core port exactly above the original gyro axis");
        for (int i = 0; i < 3; i++) yield return Press(ws.QALatches[i]);
        Check(ws.P.preLatch.All(x => x), "E: three latches pre-locked");
        yield return Put(ring, ws.QASocket("Ring seat"));
        Check(ws.P.ringMounted && ws.P.ContainerAssembled, "E: locking ring mounted → container assembled");
        yield return Shot("s3_container_assembled", ws.StationTop + new Vector3(0, .45f, 0) - ws.Station.forward * .75f, ws.StationTop + Vector3.up * .15f, 55);

        // --- F: core extraction
        Check(!ws.TransferModuleReady && !ws.QATransferModule.gameObject.activeInHierarchy,"MODULE: repair stage has no obstructing core stands");
        yield return ParkPart(RedPart.Cassette);
        yield return Press(ws.QATransferToggle);
        ClearModuleHands();yield return Wait(.6f);
        Check(ws.TransferModuleBusy && ws.QATransferBlend==0,"MODULE: loose part on repair pad blocks deployment without moving it");
        yield return Press(ws.QATransferToggle);ClearModuleHands();yield return Wait(.1f);
        Check(!ws.TransferModuleBusy && !ws.P.transferModuleDeployed && ws.CanReturn,"MODULE: pending request can be cancelled without hiding or moving a part");
        yield return Press(ws.QATransferToggle);
        yield return StorePart(RedPart.Cassette);
        HandAt(0,ws.Station.TransformPoint(new Vector3(0,1.05f,-.47f)),Upright);
        HandAt(1,ws.Station.TransformPoint(new Vector3(.22f,1.15f,-1f)),Upright);
        yield return null;yield return null;
        float pausedModule=ws.QATransferBlend;
        yield return Wait(.65f);
        Check(ws.TransferModuleBusy && Mathf.Abs(ws.QATransferBlend-pausedModule)<.001f && !ws.CanReturn,"MODULE: hand in travel zone stops motion at its current pose and blocks return");
        ClearModuleHands();
        yield return Until(()=>ws.TransferModuleReady,3,"MODULE: explicit switch and clear hands deploy tabletop holders");
        Check(!ws.QARepairPad.gameObject.activeInHierarchy,"MODULE: repair pad hidden only after clear deployment");
        Check(ws.P.Clone().transferModuleDeployed,"MODULE: deployed state survives progress serialization");
        yield return Shot("compact_module_ready",ws.Station.TransformPoint(new Vector3(.8f,1.8f,-1.6f)),ws.Station.TransformPoint(new Vector3(0,1.2f,-.1f)),64);
        yield return Shot("compact_module_panel",ws.Station.TransformPoint(new Vector3(0,1.97f,-.9f)),ws.QAStatusPanel.position,42);
        yield return Put(ws.Item(RedPart.Shell), ws.QASocket("Shell cradle"));
        Check(ws.P.shellDocked, "F: crystal shell docked in the cradle");
        yield return Slide(ws.QAShellLatches[0], 1f, 0);
        Check(!ws.P.shellOpen, "F: shell latches locked until both clamps are closed");
        yield return Press(ws.QAClamps[0], 1); yield return Press(ws.QAClamps[1], 1);
        Check(ws.P.clamps.All(c => c), "F: two side clamps closed");
        yield return Slide(ws.QAShellLatches[0], 1f, 0, false);
        yield return Wait(.3f);
        Check(ws.QAShellLatches[0].Held && !ws.QAShellLatches[1].Held
            && ws.QAGuideCount.Contains("1/2")
            && ws.QAGuideTarget == ws.QAShellLatches[0].transform
            && ws.QAGuideSecondaryTarget == ws.QAShellLatches[1].transform
            && !ws.QAGuideCursorVisible && ws.QAGuideSecondaryVisible,
            "UI: one shell latch held → 1/2 grip count and visible locator on the free second latch");
        Deselect(0); yield return Wait(.3f);
        Check(!ws.P.shellOpen, "F: one latch alone does not open the shell");
        // both hands at the same time
        var l0 = ws.QAShellLatches[0]; var l1 = ws.QAShellLatches[1];
        HandAt(0, l0.transform.position, Upright); HandAt(1, l1.transform.position, Upright); yield return null;
        Select(0, l0.Simple); Select(1, l1.Simple); yield return null; yield return null;
        var g0 = hands[0].transform.position + l0.AxisWorld * l0.linearLength * 1.05f; var g1 = hands[1].transform.position + l1.AxisWorld * l1.linearLength * 1.05f;
        for (int f = 0; f < 30; f++) { yield return null; ctrls[0].position += (g0 - hands[0].transform.position) * .25f; ctrls[1].position += (g1 - hands[1].transform.position) * .25f; }
        yield return Until(() => ws.P.shellOpen, 2, "F: both shell latches spread simultaneously → core exposed");
        Deselect(0); Deselect(1); yield return Wait(.6f);
        int touches = ws.InterferenceCount;
        HandAt(1, ws.QACore.position, Upright); yield return null; Select(1, ws.QACoreTouch); yield return Wait(.3f); Deselect(1); yield return Wait(.9f);
        Check(ws.InterferenceCount > touches && ws.QACoreState != "Carried", "F: direct touch of the core → interference (spark, haptics, hint), core stays");

        // --- G: two-handed carry with checkpoints
        yield return CarrierGrab();
        yield return Capture();
        yield return Until(() => ws.CoreCarried, 2, "G: core captured by the insulated carrier (two hands)");
        denied = reality.DeniedCount; yield return HoldX();
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality && reality.DeniedCount > denied, "G: return blocked while carrying the core");
        // drop test: one hand releases → core returns to the shell (checkpoint −1)
        Deselect(0); yield return Wait(.8f);
        Check(!ws.CoreCarried && ws.P.coreCheckpoint == -1 && ws.P.coreDrops == 1, "G: one-handed carrying drops the core safely back to its last checkpoint");
        yield return CarrierGrab(); yield return Capture();
        yield return Until(() => ws.CoreCarried, 2, "G: core re-captured");
        yield return CarryTo(ws.QAStands[0].position, .32f);
        yield return Until(() => ws.P.coreCheckpoint == 0, 2, "G: checkpoint stand I reached");
        yield return Wait(.4f);
        Check(!ws.CoreCarried && ws.P.coreCheckpoint == 0, "G: the core rests on stand I (no instant re-pick)");
        yield return Capture(); yield return Until(() => ws.CoreCarried, 2, "G: core lifted from stand I");
        // tilt test → instability → back to stand I
        var pitchAxis = (ctrls[1].position - ctrls[0].position).normalized; // tilt about the hand-to-hand axis (pitches the carrier)
        for (int f = 0; f < 120 && ws.CoreCarried; f++) { foreach (var s in new[] { 0, 1 }) ctrls[s].RotateAround(ctrls[s].position, pitchAxis, f < 20 ? 2.6f : 0); yield return null; }
        yield return Until(() => !ws.CoreCarried && ws.P.coreCheckpoint == 0, 4, "G: excessive tilt destabilises the core → returns to stand I (no fail state)");
        foreach (var s in new[] { 0, 1 }) ctrls[s].rotation = Upright;
        yield return Wait(.7f);
        yield return Capture(); yield return Until(() => ws.CoreCarried, 2, "G: core re-captured at stand I");
        yield return CarryTo(ws.QAStands[1].position, .32f);
        yield return Until(() => ws.P.coreCheckpoint == 1, 2, "G: checkpoint stand II reached");
        yield return Wait(.4f); yield return Capture(); yield return Until(() => ws.CoreCarried, 2, "G: core lifted from stand II");
        yield return CarryTo(ws.QAPort.position, .25f);
        yield return Until(() => ws.P.coreInstalled, 2, "G: core lowered through the port into the container gyroscope");
        Deselect(0); Deselect(1); yield return Wait(.5f);
        Note($"core drops {ws.P.coreDrops}, direct touches {ws.P.directTouches}, wrong sockets {ws.P.wrongSockets}");

        // --- H: sealing
        yield return Press(ws.QAPressPlate);
        Check(!ws.P.lidPressed,"MODULE: sealing waits until transfer module is stowed");
        yield return CarrierGrab();yield return CarryTo(ws.QAParkingCradle,.32f);
        Deselect(0);Deselect(1);yield return Wait(.3f);
        Check(ws.QACarrierParked,"MODULE: original-sized carrier fits the tabletop parking supports");
        yield return Press(ws.QATransferToggle);ClearModuleHands();
        yield return Until(()=>!ws.TransferModuleBusy && !ws.P.transferModuleDeployed,3,"MODULE: empty parked carrier and holders stowed before sealing");
        Check(!ws.QATransferModule.gameObject.activeInHierarchy && ws.QARepairPad.gameObject.activeInHierarchy,"MODULE: clear access restored for press plate, latches and lever");
        yield return Press(ws.QATransferToggle);ClearModuleHands();yield return Wait(.3f);
        Check(!ws.P.transferModuleDeployed && !ws.TransferModuleBusy,"MODULE: completed extraction cannot accidentally redeploy stands during sealing");
        yield return Shot("compact_clear_sealing",ws.Station.TransformPoint(new Vector3(.8f,1.8f,-1.6f)),ws.Station.TransformPoint(new Vector3(0,1.2f,-.1f)),64);
        yield return Press(ws.QALatches[0]);
        Check(ws.P.finalLatches == 0, "H: latches refuse before the press plate (local reason)");
        yield return Press(ws.QAPressPlate);
        Check(ws.P.lidPressed, "H: lid pressed");
        yield return Press(ws.QALatches[1]);
        Check(ws.P.finalLatches == 0 && ws.P.latchOrderErrors == 1, "H: wrong latch order resets the sequence (local error)");
        yield return Wait(.3f);
        for (int i = 0; i < 3; i++) yield return Press(ws.QALatches[i]);
        Check(ws.P.finalLatches == 3, "H: latches closed in order I → II → III");
        // two-handed ring tightening
        var rg0 = ws.QARingGrips[0]; var rg1 = ws.QARingGrips[1];
        var axis = rg0.AxisWorld;
        HandAt(0, rg0.transform.position + Vector3.Cross(axis, Vector3.forward).normalized * .12f, Upright); HandAt(1, rg1.transform.position - Vector3.Cross(axis, Vector3.forward).normalized * .12f, Upright); yield return null;
        Select(1, rg1.Simple); yield return null;
        yield return Wait(.3f);
        Check(!rg0.Held && rg1.Held && ws.QAGuideCount.Contains("1/2")
            && ws.QAGuideTarget == rg0.transform && ws.QAGuideSecondaryTarget == rg1.transform
            && ws.QAGuideCursorVisible && !ws.QAGuideSecondaryVisible,
            "UI: one ring handle held → 1/2 grip count and visible locator on the free paired handle");
        for (int f = 0; f < 20; f++) { ctrls[1].RotateAround(ctrls[1].position, axis, 3f); yield return null; }
        Check(!ws.P.ringTight && ws.P.ringTurn < 1f, "H: one hand cannot tighten the ring");
        Select(0, rg0.Simple); yield return null; yield return null;
        for (int f = 0; f < 40 && !ws.P.ringTight; f++) { ctrls[0].RotateAround(ctrls[0].position, axis, 3f); ctrls[1].RotateAround(ctrls[1].position, axis, 3f); yield return null; }
        yield return Until(() => ws.P.ringTight, 1, "H: ring tightened ~90° with both hands");
        Deselect(0); Deselect(1); yield return Wait(.3f);
        yield return Turn(ws.QALever, -88, 1, 4f);
        yield return Until(() => ws.Sealed && ws.SealPresentationDone, 6, "H: lever to LOCK → container sealed, extras dissolve, completion panel");
        Check(dir.Stage == RedCycleStage.RealityContainerSealed, "director stage RealityContainerSealed");
        yield return Shot("s3_container_sealed", ws.StationTop + new Vector3(0, .5f, 0) - ws.Station.forward * .9f, ws.StationTop + Vector3.up * .25f, 60);
        Check(!ws.QAStands[0].gameObject.activeInHierarchy && !ws.QACarrier.gameObject.activeInHierarchy, "temporary stands and the carrier dissolved after sealing");
        Check(capsule.CheckpointState == CapsuleState.Damaged, "the capsule is not changed while still in Reality (no auto-return)");
        yield return Wait(1.5f);
        Check(reality.Layer == RealityShiftController.RealityLayer.Reality, "no automatic return: still in Reality until X is held");
        yield return HoldX();
        yield return Until(() => reality.Layer == RealityShiftController.RealityLayer.Laboratory, 4, "return to the lab by holding X");
    }

    void ClearModuleHands()
    {
        HandAt(0,ws.Station.TransformPoint(new Vector3(-.22f,1.15f,-1f)),Upright);
        HandAt(1,ws.Station.TransformPoint(new Vector3(.22f,1.15f,-1f)),Upright);
    }

    static bool SameProgress(string a, string b)
    {
        var x = JsonUtility.FromJson<RedWorkshopProgress>(a); var y = JsonUtility.FromJson<RedWorkshopProgress>(b);
        return x.frameLocked == y.frameLocked && x.legs.SequenceEqual(y.legs) && x.diag.SequenceEqual(y.diag) && x.discoveredMask == y.discoveredMask && x.spawnCount == y.spawnCount;
    }

    IEnumerator Diagnose(RedPart p)
    {
        var it = ws.Item(p);
        bool recheck = ws.P.Repaired(p);
        int priorRuns = ws.P.diagRuns;
        yield return Turn(ws.QADeviceLid, 100, 1, 5f);
        yield return Put(it, ws.QASocket("Diagnostic socket"));
        bool seated = ws.QASocketOccupied("Diagnostic socket");
        Check(seated, "C: " + RedWorkshop.Name(p) + " placed in the diagnostic device");
        if (!seated) yield break;
        if(p==RedPart.Ring)
        {
            Physics.SyncTransforms();
            var grip=ws.QADeviceLid.Simple.colliders.First(c=>c && c.enabled);
            foreach(float x in new[]{-.2f,.2f})
            {
                var from=ws.Station.TransformPoint(new Vector3(x,1.25f,-.72f));
                var direction=grip.bounds.center-from;
                bool hit=Physics.Raycast(from,direction.normalized,out var first,direction.magnitude+.05f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
                Check(hit && first.collider==grip,"REACH: front lid handle is first ray hit with ring loaded, hand x="+x);
                if(hit)Note("lid-ray first collider="+PathOf(first.collider.transform));
            }
            Check(ws.QADeviceLid.liftAtAnyDistance && ws.QADeviceLid.remoteLiftDegreesPerMetre==500,
                "REACH: lid uses the same short vertical stroke near and far");
            if(captureShots)yield return Shot("diagnostic_ring_front_handle",ws.Station.TransformPoint(new Vector3(.22f,1.50f,-.82f)),grip.bounds.center+Vector3.up*.12f,68);
        }
        if(recheck)
        {
            Check(ws.QAGuideTitle=="Закройте прибор", "UI: reloaded repaired part is not falsely labelled tested");
            Check(!ws.QAGuideDeviceCompleted && !ws.QADiagnosticResult.Contains("ИСПРАВНА")
                && ws.QAGuideDetail.IndexOf("исправна", StringComparison.OrdinalIgnoreCase)<0,
                "UI: repaired part has no healthy verdict before the real recheck");
        }
        yield return Turn(ws.QADeviceLid, -100, 1, 5f);
        if(recheck) Check(!ws.QAGuideDeviceCompleted && !ws.QADiagnosticResult.Contains("ИСПРАВНА"),
            "UI: closing the lid does not grant a healthy diagnostic result");
        if(p==RedPart.Gyro && !recheck)yield return RemoteTurn(ws.QACrank,740);
        else yield return Turn(ws.QACrank, 740, 1, 8f);
        yield return Until(() => ws.P.diag[(int)p] != RedDiag.Unknown && !ws.QADiagnosing, 4, "C: crank 2 turns → diagnosis of " + RedWorkshop.Name(p));
        if(recheck) Check(ws.P.diagRuns==priorRuns+1 && ws.QAGuideTitle=="Откройте прибор", "UI: completed recheck offers opening only after actual diagnostic run");
        if((p==RedPart.Gyro && !recheck) || (p==RedPart.Power && recheck))
        {
            // The old transient lamp result expires after three seconds; the textual verdict must persist.
            yield return Wait(3.4f);
            string term = recheck ? "исправ" : "ремонт";
            string expected = recheck ? "ИСПРАВНА" : "НУЖЕН РЕМОНТ";
            Check(ws.QAGuideDeviceCompleted && ws.QAGuideTitle=="Откройте прибор"
                && ws.QAGuideDetail.IndexOf(term, StringComparison.OrdinalIgnoreCase)>=0,
                "UI: " + RedWorkshop.Name(p) + " completed verdict persists in guidance after 3.4 s");
            Check(ws.QADiagnosticResult==expected && !string.IsNullOrWhiteSpace(ws.QADiagnosticPart),
                "UI: " + RedWorkshop.Name(p) + " instrument retains the matching result and part name after 3.4 s");
        }
        Note("diagnosis result: " + ws.P.diag[(int)p]);
        yield return Turn(ws.QADeviceLid, 100, 1, 5f);
        yield return Wait(.5f);
        if (ws.P.diag[(int)p] == RedDiag.Rejected) { Check(it.transform.parent == ws.QAEjectTray, "C: rejected part pushed out to the reject tray"); yield break; }
        // take it out and leave it on the station tray
        HandAt(1, it.transform.position, Upright); yield return null; Select(1, it.Grab); yield return Wait(.25f);
        if(p==RedPart.Gyro && !recheck)
        {
            Check(it.Held && it.RestParent==ws.Root && !ws.QASocketOccupied("Diagnostic socket") && it.Seat==null,
                "C: extracted gyroscope releases the diagnostic socket and restores its rack home");
            var rest = it.RestLocalPosition;
            var restRotation = it.RestLocalRotation;
            // Empty space in front of the bench: outside the tray and every assembly socket, above the floor.
            var outside = ws.Station.TransformPoint(new Vector3(0, 1.15f, -.8f));
            for(int k=0;k<3;k++)
            {
                yield return HandTo(1, hands[1].transform.position + outside - it.transform.position, 1.2f);
                yield return null;
            }
            Check(it.Held && Vector3.Distance(it.transform.position,outside)<.03f,
                "C: extracted gyroscope carried to a clear point outside the tray before release");
            Deselect(1);
            yield return Until(() => !it.Held && !it.Moving && it.transform.parent==ws.Root, 2,
                "C: missed outside-tray drop returns the extracted gyroscope to the workshop root");
            Check(it.RestParent==ws.Root && Vector3.Distance(it.transform.localPosition,rest)<.005f
                && Quaternion.Angle(it.transform.localRotation,restRotation)<.5f
                && !ws.QASocketOccupied("Diagnostic socket") && it.Seat==null,
                "C: returned gyroscope matches its rack rest pose, not the now-empty diagnostic socket");
            yield break;
        }
        // Put every diagnosed part back in its labelled storage bay; the next repair explicitly parks it.
        var home=ws.QAStorageHome(p);
        for(int k=0;k<3;k++) { yield return HandTo(1,hands[1].transform.position+home-it.transform.position,1.2f); yield return null; }
        Deselect(1); yield return Wait(.5f);
        Check(Vector3.Distance(it.transform.position,home)<.02f && it.Seat==null,"C: diagnosed part returns to its labelled storage bay");
    }

    IEnumerator StorePart(RedPart part)
    {
        yield return Put(ws.Item(part),ws.Root,offset:ws.QAStorageHome(part)-ws.Root.position);
        yield return Wait(.25f);
        Check(Vector3.Distance(ws.Item(part).transform.position,ws.QAStorageHome(part))<.02f,"REACH: return "+part+" to labelled rack bay");
    }
    IEnumerator ParkPart(RedPart part)
    {
        yield return Put(ws.Item(part),ws.QARepairPad,offset:Vector3.up*.14f);
        yield return Wait(.25f);
        Check(ws.QAOnRepairPad(ws.Item(part)),"REACH: "+part+" released above repair pad settles on it");
    }
    IEnumerator RepairParkingRegression()
    {
        yield return ParkPart(RedPart.Gyro);
        Check(ws.QAGuideTitle=="Настройте гироскоп","REACH: actual parked gyro advances repair guidance");
        var pose=ws.Item(RedPart.Gyro).transform.position;
        yield return Put(ws.Item(RedPart.Power),ws.QARepairPad,offset:Vector3.up*.14f);
        yield return Wait(.4f);
        Check(ws.QAOnRepairPad(ws.Item(RedPart.Gyro)) && Vector3.Distance(pose,ws.Item(RedPart.Gyro).transform.position)<.005f
            && !ws.QAOnRepairPad(ws.Item(RedPart.Power)),"REACH: occupied repair pad refuses second part without moving first");
        yield return StorePart(RedPart.Gyro);
        yield return ParkPart(RedPart.Power);
        yield return StorePart(RedPart.Power);
        // Both extremes of the generous release volume must snap to the same safe pose.
        foreach(float side in new[]{-.32f,.32f})
        {
            yield return Put(ws.Item(RedPart.Gyro),ws.QARepairPad,offset:ws.Station.rotation*new Vector3(side,.23f,-.12f));
            yield return Wait(.25f);
            Check(ws.QAOnRepairPad(ws.Item(RedPart.Gyro)),"REACH: off-centre gyro release snaps safely ("+side+")");
            yield return StorePart(RedPart.Gyro);
        }
        yield return ParkPart(RedPart.Gyro);
    }

    IEnumerator Pump(int side)
    {
        var pump = ws.QACoolPump;
        HandAt(side, pump.transform.position, Upright); yield return null; Select(side, pump.Simple); yield return null; yield return null;
        var a = hands[side].transform.position;
        yield return HandTo(side, a + pump.AxisWorld * pump.linearLength * 1.05f, .5f);
        yield return HandTo(side, a - pump.AxisWorld * pump.linearLength * .05f, .5f);
        Deselect(side); yield return Wait(.25f);
    }

    /// <summary>Approach from above: lift the empty cradle 0.25 m over the core, then lower it onto the core.</summary>
    IEnumerator Capture()
    {
        yield return CarryTo(ws.QACore.position + Vector3.up * .25f, .3f);
        yield return CarryTo(ws.QACore.position, .2f);
    }
    IEnumerator CarrierGrab()
    {
        var h = ws.QACarrierHandles;
        foreach (var s in new[] { 0, 1 }) { ctrls[s].rotation = Upright; HandAt(s, h[s].transform.position); }
        yield return null;
        Select(0, h[0]); Select(1, h[1]); yield return null; yield return null;
    }
    /// <summary>Moves both hands together so the carrier cradle reaches the target (slow and level).</summary>
    IEnumerator CarryTo(Vector3 target, float speed)
    {
        float timeout = Time.time + 12;
        while (Time.time < timeout)
        {
            var d = target - ws.QACradle.position; if (d.magnitude < .03f) break;
            var step = Vector3.ClampMagnitude(d, speed * Time.deltaTime);
            ctrls[0].position += step; ctrls[1].position += step;
            yield return null;
        }
        yield return Wait(.25f);
    }

    // ================================================================ STAGE 4 — lab stabilisation
    IEnumerator Stage4()
    {
        Status = runLabel + ": stage 4 (stabilisation)";
        yield return Until(() => capsule.CheckpointState == CapsuleState.ReconstructedUnstable, 2, "sealed container + return → capsule ReconstructedUnstable (state machine)");
        Check(dir.ReconstructCount == 1 && capsule.StateChangeCount >= 1, "one reconstruction");
        Check(!access.door.enabled && !capsule.ContainmentUnlocked, "containment still locked before stabilisation");
        yield return Wait(.3f);
        Check(presenter.InnerRings && presenter.InnerRings.gameObject.activeInHierarchy, "capsule shell restored: unstable inner gyroscope visible");
        Move(new Vector3(-1.2f, 0, 7.95f), monitor.displayRoot.position); yield return Wait(.5f);
        Check(monitor.Current == CapsuleMonitor.Screen.Stabilize, "monitor switches to the stabilisation screen");
        var t0 = monitor.TargetReadout;
        Check(!t0.PowerOk && !t0.CoolingOk && !t0.PressureOk, "initial values outside all three green ranges");
        yield return Shot("s4_capsule_unstable", new Vector3(-0.6f, 1.7f, 6.9f), new Vector3(2.75f, 1.45f, 7.78f), 55);
        yield return Shot("s4_monitor_unstable", eye.transform.position, monitor.displayRoot.position, 45);
        // wrong attempt: power alone in range does not stabilise
        yield return SetSlider(0, 66);
        yield return Wait(5f);
        Check(capsule.CheckpointState == CapsuleState.ReconstructedUnstable && monitor.Hold < 4f, "one parameter in range is not enough (no commit)");
        Note($"after power 66: P {monitor.Shown.power:F1} C {monitor.Shown.cooling:F1} Pr {monitor.Shown.pressure:F1} heat {monitor.Shown.heat:F1}");
        // overpressure warning example: release at minimum
        yield return SetSlider(2, 0); yield return Wait(2f);
        Note($"release 0 → pressure {monitor.Shown.pressure:F1} warning '{(monitor.Shown.Overpressure ? "overpressure" : "-")}'");
        yield return SetSlider(1, 56); yield return SetSlider(2, 46);
        yield return Wait(1.5f);
        Note($"solution attempt: setpoints {string.Join("/", monitor.Setpoints.Select(v => v.ToString("F1")))} → P {monitor.Shown.power:F1} C {monitor.Shown.cooling:F1} Pr {monitor.Shown.pressure:F1}");
        yield return Shot("s4_monitor_holding", eye.transform.position, monitor.displayRoot.position, 45);
        yield return Until(() => capsule.CheckpointState == CapsuleState.StableLocked, 9, "three values held in range simultaneously ~4 s → Power/Cooling/Pressure confirmed → StableLocked");
        Check(monitor.Committed && monitor.CommitCount == 1 && monitor.Current == CapsuleMonitor.Screen.Complete, "monitor: «СТАБИЛИЗАЦИЯ ЗАВЕРШЕНА», controls locked");
        Check(capsule.CheckpointState != CapsuleState.Released && !shard.gameObject.activeInHierarchy, "the capsule does NOT open automatically; shard not accessible");
        yield return Until(() => access.Unlocked && access.door.enabled && !access.AlarmActive, 2, "containment door unlocked (green lamps), alarm off");
        Check(Enumerable.Range(0, 3).All(i => !monitor.SliderInteractable(i).enabled) && capsule.CheckpointState == CapsuleState.StableLocked, "after commit the sliders are locked (no regression)");
        yield return Shot("s4_monitor_complete", eye.transform.position, monitor.displayRoot.position, 45);
        yield return Shot("s4_capsule_stable", new Vector3(-0.6f, 1.7f, 6.9f), new Vector3(2.75f, 1.45f, 7.78f), 55);
    }

    Vector3 rayTarget; bool rayLogged;
    IEnumerator SetSlider(int i, float value)
    {
        var simple = monitor.SliderInteractable(i);
        Hold(1);
        var c = ctrls[1];
        c.position = eye.transform.position + eye.transform.right * .18f - Vector3.up * .25f + eye.transform.forward * .25f;
        if (!rayLogged)
        {
            rayLogged = true; Transform o = hands[1].transform;
            if (hands[1] is ICurveInteractionDataProvider curve && curve.curveOrigin) o = curve.curveOrigin;
            Note($"ray source: curveOrigin {PathOf(o)} (pose driver on it: {(o.GetComponent<TrackedPoseDriver>() ? "yes" : "no")}); the synthetic run supplies the ray hand→target through RedInput.EditorRayOverride because the Editor cannot pose the aim transform reliably");
        }
        RedInput.EditorRayOverride = by => by == (IXRInteractor)hands[1] ? new Ray(hands[1].transform.position, (rayTarget - hands[1].transform.position).normalized) : (Ray?)null;
        rayTarget = monitor.SliderWorldPoint(i, value / 100f);
        yield return null;
        Select(1, simple); yield return null;
        float aim = value;
        for (int k = 0; k < 40; k++)
        {
            rayTarget = monitor.SliderWorldPoint(i, Mathf.Clamp01(aim / 100f)); yield return null; yield return null;
            float err = value - monitor.Setpoints[i]; if (Mathf.Abs(err) < .6f) break;
            aim = Mathf.Clamp(aim + err * .8f, 0, 100);
        }
        Deselect(1); yield return null;
        RedInput.EditorRayOverride = null;
        Note($"slider {i} → setpoint {monitor.Setpoints[i]:F1} (asked {value})");
    }
    void Aim(Vector3 target)
    {
        var c = ctrls[1]; Transform o = hands[1].transform;
        if (hands[1] is ICurveInteractionDataProvider curve && curve.curveOrigin) o = curve.curveOrigin;
        var rel = Quaternion.Inverse(c.rotation) * o.rotation;
        c.rotation = Quaternion.LookRotation(target - o.position, Vector3.up) * Quaternion.Inverse(rel);
    }

    // ================================================================ STAGE 5 — manual release
    IEnumerator Stage5()
    {
        Status = runLabel + ": stage 5 (manual release)";
        // denial from the control room through the window
        Move(new Vector3(-1.2f, 0, 7.95f), new Vector3(2.45f, 1.06f, 6.7f)); yield return Wait(.3f);
        int denied = presenter.DeniedPresses;
        yield return TriggerHold(presenter.releaseHit, 1.4f);
        Check(presenter.DeniedPresses > denied && !presenter.ReleaseRunning && capsule.CheckpointState == CapsuleState.StableLocked, "release denied from the control room (outside the containment room / through the window)");
        // walk in through the unlocked door
        var leaf = access.door.transform.Find("LD_Door_01"); var leafClosed = leaf ? leaf.localPosition : Vector3.zero; var leafRot = leaf ? leaf.localRotation : Quaternion.identity;
        Move(new Vector3(-1.6f, 0, 3.33f), new Vector3(1f, 1.4f, 3.33f));
        yield return Until(() => leaf && ((leaf.localPosition - leafClosed).magnitude > .3f || Quaternion.Angle(leaf.localRotation, leafRot) > 20f), 5, "unlocked containment door opens on approach (copied corridor door animation)");
        Note($"door leaf moved {(leaf ? (leaf.localPosition - leafClosed).magnitude : 0):F2} m");
        yield return Shot("s5_door_open", new Vector3(-2.6f, 1.7f, 3.33f), new Vector3(1.5f, 1.3f, 4.5f), 65);
        Move(new Vector3(1.75f, 0, 6.05f), new Vector3(2.6f, 1.2f, 7.2f)); yield return Wait(.5f);
        Check(dir.Stage == RedCycleStage.ContainmentRoomUnlocked, "director stage ContainmentRoomUnlocked");
        yield return Shot("s5_containment_ready", new Vector3(0.9f, 1.75f, 5.2f), new Vector3(2.7f, 1.3f, 7.6f), 62);
        // a short accidental tap does not start the release
        yield return TriggerHold(presenter.releaseHit, .45f);
        Check(!presenter.ReleaseRunning && presenter.ReleaseRuns == 0, "a short Trigger tap (< 1 s) does not start the release");
        // the real hold
        var vb = view.lockBolts.Select(b => b.localPosition).ToArray();
        Coroutine rec = null; if (recordRelease) rec = StartCoroutine(Record());
        HandAt(1, presenter.releaseHit.transform.position + Vector3.up * .03f, Upright); yield return null;
        Select(1, presenter.releaseHit); RedInput.EditorTrigger.Add(presenter.releaseHit);
        yield return Until(() => presenter.ReleaseRunning, 2, "Trigger held ~1 s on the local button → release sequence starts");
        RedInput.EditorTrigger.Remove(presenter.releaseHit); Deselect(1);
        Check(Mathf.Abs(presenter.holdSeconds - 1f) < .01f, "hold time 1 s");
        // sequence order
        var phases = new List<string>(); float maxSlideZ = 0; bool shardEarly = false; int retrig = presenter.DeniedPresses;
        float started = Time.time; string last = "";
        while (presenter.ReleaseRunning && Time.time - started < 12)
        {
            if (presenter.Phase != last) { phases.Add(presenter.Phase); last = presenter.Phase; }
            if (presenter.Phase == "slide") maxSlideZ = Mathf.Max(maxSlideZ, view.carriage.localPosition.z - view.closedCarriagePosition.z);
            if (shard.gameObject.activeInHierarchy) shardEarly = true;
            if (Time.time - started > 2 && Time.time - started < 2.2f) { Select(1, presenter.releaseHit); RedInput.EditorTrigger.Add(presenter.releaseHit); }
            if (Time.time - started > 3.4f && Time.time - started < 3.6f) { RedInput.EditorTrigger.Remove(presenter.releaseHit); Deselect(1); }
            yield return null;
        }
        RedInput.EditorTrigger.Remove(presenter.releaseHit); Deselect(1);
        Note("release phases: " + string.Join(" → ", phases) + $"; total {presenter.LastReleaseSeconds:F2} s; smoke peak {presenter.SmokeParticlePeak}");
        Check(phases.IndexOf("calm") >= 0 && phases.IndexOf("lock 1") > phases.IndexOf("calm") && phases.IndexOf("lock 2") > phases.IndexOf("lock 1") && phases.IndexOf("lock 3") > phases.IndexOf("lock 2")
            && phases.IndexOf("vent") > phases.IndexOf("lock 3") && phases.IndexOf("slide") > phases.IndexOf("vent") && phases.IndexOf("stabilise") > phases.IndexOf("slide"),
            "order: calm → lock 1 → lock 2 → lock 3 → vent → slide → stabilise");
        Check(presenter.LastReleaseSeconds >= 5.5f && presenter.LastReleaseSeconds <= 9f, $"release duration 6–8 s ({presenter.LastReleaseSeconds:F2} s)");
        Check(presenter.SmokeParticlePeak > 0 && presenter.SmokeParticlePeak <= 180, "vent smoke limited (≤180 particles)");
        Check(!shardEarly, "the shard is not accessible during the release");
        Check(presenter.ReleaseRuns == 1, "re-trigger during the sequence ignored (one run)");
        Check(capsule.CheckpointState == CapsuleState.Released && capsule.ReleaseCount == 1, "state machine: Released exactly once");
        var travel = view.carriage.localPosition - view.closedCarriagePosition;
        Check((travel - new Vector3(0, 0, 1.10f)).magnitude < .002f, $"whole outer shell travelled +Z 1.10 m (left from the window): {travel.z:F3}");
        Check(view.lockBolts.Select((b, i) => (b.localPosition - view.retractedBoltPositions[i]).magnitude < .001f).All(x => x), "all lock bolts retracted");
        // collision: moving shell vs fixed pedestal / shard
        var carriageCol = view.carriage.GetComponent<BoxCollider>();
        var pedestal = view.transform.GetComponentsInChildren<Transform>(true).First(t => t.name == "Pedestal_Column");
        Check(carriageCol && !carriageCol.bounds.Intersects(pedestal.GetComponent<Renderer>().bounds) && !carriageCol.bounds.Contains(presenter.shardAnchor.position), "open shell collider clear of the pedestal and the shard");
        yield return Until(() => shard.gameObject.activeInHierarchy && shard.State == PhaseShardSequence.ShardState.Available, 2, "shard becomes available only after the release ends");
        int before = presenter.ReleaseRuns;
        yield return TriggerHold(presenter.releaseHit, 1.4f);
        Check(presenter.ReleaseRuns == before && capsule.ReleaseCount == 1, "pressing again after the release does nothing (Locked feedback)");
        yield return Shot("s5_capsule_open", new Vector3(0.9f, 1.75f, 5.2f), new Vector3(2.7f, 1.3f, 8.0f), 62);
        yield return Shot("s5_shard_closeup", new Vector3(2.1f, 1.6f, 7.15f), presenter.shardAnchor.position + Vector3.up * .07f, 45);
        yield return Shot("s5_open_from_window", new Vector3(-1.2f, 1.62f, 7.95f), new Vector3(2.75f, 1.35f, 8.2f), 62);
        if (rec != null) StopCoroutine(rec);
    }
    CapsuleStateView view => capsule.view;

    IEnumerator TriggerHold(XRSimpleInteractable target, float seconds)
    {
        HandAt(1, target.transform.position + Vector3.up * .03f, Upright); yield return null;
        Select(1, target); RedInput.EditorTrigger.Add(target);
        yield return Wait(seconds);
        RedInput.EditorTrigger.Remove(target); Deselect(1); yield return Wait(.2f);
    }

    IEnumerator Record()
    {
        for (int i = 0; i < 70; i++)
        {
            yield return Shot("release_" + i.ToString("000"), new Vector3(0.75f, 1.8f, 5.0f), new Vector3(2.75f, 1.35f, 8.1f), 60, "ReleaseFrames");
            yield return Wait(.12f);
        }
    }

    // ================================================================ STAGE 6 — shard → portal 3/3
    IEnumerator RecordPortalArrival()
    {
        // Evidence only. Does not grant progress, modify timing, or replace the real arrival/reveal handlers.
        for (int i = 0; i < 90; i++)
        {
            yield return Shot("arrival_" + i.ToString("000"), new Vector3(-5.65f,1.7f,1.7f), new Vector3(-5.65f,1.6f,-1.5f), 55, "ArrivalFrames");
            yield return Wait(.12f);
        }
    }
    IEnumerator Stage6()
    {
        Status = runLabel + ": stage 6 (red shard → portal)";
        Check(dir.Stage == RedCycleStage.RedShardReady, "director stage RedShardReady");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Red) && portal.Count == 2, "red cannot be registered without a real arrival");
        Check(!shard.Grab.colliders.Any(c => c && !c.enabled) || shard.Grab.enabled, "shard grabbable");
        // early release
        HandAt(1, shard.VisualCenter, Upright); yield return null;
        Select(1, shard.Grab); yield return Wait(.8f);
        Check(shard.State == PhaseShardSequence.ShardState.Held && shard.HoldProgress > .3f && shard.HoldProgress < .6f, "Grip hold charges (≈40%)");
        Deselect(1);
        yield return Until(() => shard.State == PhaseShardSequence.ShardState.Available && !shard.IsInserted, 2, "early release (<2 s): shard returns to the pedestal, no flight");
        Check(portal.Count == 2, "no registration after early release");
        // full hold
        HandAt(1, shard.VisualCenter, Upright); yield return null;
        Select(1, shard.Grab);
        yield return Until(() => shard.State >= PhaseShardSequence.ShardState.Preparing, 3, "2 s Grip hold → flight sequence starts");
        Deselect(1);
        Check(dir.ShiftBlocked, "phase shift blocked during the shard flight");
        yield return Until(() => shard.State == PhaseShardSequence.ShardState.Flying, 3, "shard flying");
        var arrivalRecording = recordRelease && captureShots ? StartCoroutine(RecordPortalArrival()) : null;
        yield return Shot("s6_shard_flight", new Vector3(-1.4f, 1.9f, 4.6f), new Vector3(-.4f, 1.7f, 3.3f), 70);
        yield return Until(() => shard.IsInserted, 15, "shard inserted into the top socket");
        Check(shard.SnapPositionError < .01f && shard.SnapAngleError < 2f, "shard seated in the snap point");
        yield return Until(() => portal.Count == 3 && portal.RedRegistered, 3, "portal registers red exactly once → 3/3");
        yield return Until(() => portal.RedCrackVisible, 4, "red crack appears");
        yield return Until(() => portal.RedSettled, 6, "red crack settles");
        Check(portal.CrackVisible && portal.PurpleCrackVisible, "blue and purple cracks still visible");
        Check(!portal.TryRegisterShard(PortalProgressController.ShardId.Red) && portal.Count == 3, "duplicate red registration rejected");
        Check(!portal.IsActive, "portal NOT activated automatically (final pass is out of scope)");
        Check(dir.Stage == RedCycleStage.RedShardDelivered && monitor.Current == CapsuleMonitor.Screen.Delivered, "director stage RedShardDelivered; monitor shows sector restored");
        yield return Shot("s6_portal_3of3", new Vector3(-5.65f, 1.7f, 2.2f), new Vector3(-5.65f, 1.6f, -1.5f), 60);
        yield return Shot("s6_portal_top_socket", new Vector3(-5.2f, 2.2f, .3f), new Vector3(-5.65f, 2.5f, -1.4f), 45);
        if (arrivalRecording != null) yield return arrivalRecording;
    }

    IEnumerator Final()
    {
        Status = runLabel + ": final checks";
        Check(RedCycleSession.Workshop.spawnCount == 1, "workshop built once for the whole run");
        Check(FindObjectsByType<PhaseShardSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(s => s.Id == PortalProgressController.ShardId.Red) == 1, "exactly one red shard");
        Check(FindObjectsByType<XROrigin>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1, "still exactly one XR rig");
        Check(GameObject.Find("Sector3_BlockoutGuides (EditorOnly)") == null || !GameObject.Find("Sector3_BlockoutGuides (EditorOnly)").activeInHierarchy, "blockout guides / ghosts not visible in play");
        Note("monitor final title: " + monitor.TitleText);
        yield return null;
    }
}
#endif
