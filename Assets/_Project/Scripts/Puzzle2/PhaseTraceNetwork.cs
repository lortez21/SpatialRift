using System;
using UnityEngine;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Purple MR stage: three wall traces revealed one after another. Ray + hold Trigger (~1 s)
/// scans the visible trace; a thin purple line then points to the next one. After the third
/// the reflector order is stored. Lives outside LabRoot. Spawned once per scene; re-entry only
/// toggles visibility and never resets the obtained data.
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseTraceNetwork : MonoBehaviour
{
    public const int TraceCount = 3;
    public Material energyMaterial;
    public Material particleMaterial;
    public Material glassMaterial;
    public TMP_FontAsset font;
    public PhaseAudio audioSet;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    [Min(.2f)] public float holdSeconds = 1f;
    [Min(.1f)] public float lineSeconds = .6f;
    [Tooltip("Glyph index shown by trace 1, 2, 3 = glyphs of the reflectors in beam order.")]
    public int[] sequence = { 1, 2, 0 };

    public bool Spawned => root;
    public int Completed { get; private set; }
    public bool Complete => Completed >= TraceCount;
    public float Progress { get; private set; }
    public string Feedback { get; private set; } = "";
    public int SpawnCount { get; private set; }
    public int ScanCount { get; private set; }
    public int RejectedRescans { get; private set; }
    public bool Visible => root && root.activeSelf;
    public Pose[] Poses => poses;
    public Transform PanelRoot => panel;
    public event Action<int> TraceScanned;
    public event Action RouteRestored;

    GameObject root;
    Pose[] poses;
    PhaseCalibrationTarget[] targets;
    XRSimpleInteractable[] interactables;
    Transform[] traceRoots;
    LineRenderer[] bezels, charges, links;
    LineRenderer[][] glyphs;
    float[] revealed, linkGrowth;
    ParticleSystem particles;
    MaterialPropertyBlock block;
    AudioSource scanVoice;
    Transform panel;
    TextMeshPro panelTitle, panelText;
    LineRenderer[][] panelGlyphs;
    LineRenderer panelFrame;
    float flash;
    bool accepting;
    GameObject editorWalls;
    const int Segments = 40;
#if UNITY_EDITOR
    bool qaInput; int qaTarget = -1; bool qaHeld;
    public void EditorInput(int target, bool held) { qaInput = true; qaTarget = target; qaHeld = held; }
    public void EditorReleaseInput() { qaInput = false; }
#endif

    public void Spawn(Pose[] placed)
    {
        if (Spawned || placed == null || placed.Length != TraceCount) return;
        SpawnCount++;
        poses = placed; block = new MaterialPropertyBlock();
        root = new GameObject("Purple phase traces (runtime)"); root.transform.SetParent(transform, false);
        targets = new PhaseCalibrationTarget[TraceCount]; interactables = new XRSimpleInteractable[TraceCount];
        traceRoots = new Transform[TraceCount]; bezels = new LineRenderer[TraceCount]; charges = new LineRenderer[TraceCount];
        links = new LineRenderer[TraceCount - 1]; glyphs = new LineRenderer[TraceCount][];
        revealed = new float[TraceCount]; linkGrowth = new float[TraceCount - 1];
        for (int i = 0; i < TraceCount; i++)
        {
            var go = new GameObject("Phase trace " + (i + 1)); go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(placed[i].position, placed[i].rotation);
            var hit = go.AddComponent<SphereCollider>(); hit.radius = PhaseTracePlacement.TraceRadius;
            interactables[i] = go.AddComponent<XRSimpleInteractable>(); targets[i] = go.AddComponent<PhaseCalibrationTarget>();
            traceRoots[i] = go.transform;
            bezels[i] = PhaseVisuals.Line("Trace boundary", go.transform, energyMaterial, .008f); SetArc(bezels[i], .15f, 1);
            charges[i] = PhaseVisuals.Line("Scan charge", go.transform, energyMaterial, .012f); SetArc(charges[i], .175f, 0);
            var glyphRoot = PhaseVisuals.Child("Symbol", go.transform); glyphRoot.transform.localPosition = new Vector3(0, 0, .012f); glyphRoot.transform.localRotation = Quaternion.Euler(0, 180, 0); // read from the room side
            glyphs[i] = PhaseGlyphs.Build(sequence[i], glyphRoot.transform, energyMaterial, .085f, .0075f);
            go.SetActive(i == 0);
        }
        for (int i = 0; i < TraceCount - 1; i++)
        {
            links[i] = PhaseVisuals.Line("Route line " + (i + 1) + "→" + (i + 2), root.transform, energyMaterial, .0045f);
            links[i].useWorldSpace = true; links[i].positionCount = 2; links[i].enabled = false;
        }
        particles = PhaseVisuals.Particles(root.transform, particleMaterial, 40);
        scanVoice = audioSet ? audioSet.CreateLoop(PhaseAudio.Cue.TraceScan, root.transform, "Trace scan voice") : null;
        if (scanVoice) scanVoice.loop = false;
        BuildPanel();
        Completed = 0; Progress = 0; revealed[0] = 0; accepting = true;
        Feedback = "Найдите фазовый след. Наведите луч и удерживайте Trigger.";
        UpdateVisuals();
    }

    void BuildPanel()
    {
        // Compact world-locked panel above the first trace (no large canvas, no head-locking).
        panel = PhaseVisuals.Child("Purple route panel", root.transform).transform;
        var anchor = poses[0];
        panel.SetPositionAndRotation(anchor.position + Vector3.up * .36f + anchor.rotation * new Vector3(0, 0, .02f), anchor.rotation * Quaternion.Euler(0, 180, 0));
        var plate = PhaseVisuals.Plate("Glass", panel, glassMaterial, .34f, .19f);
        PhaseVisuals.Tint(plate, block, new Color(.02f, .01f, .04f, .9f));
        panelFrame = PhaseVisuals.Line("Edge", panel, energyMaterial, .0012f, new Vector3(-.16f, .095f, -.002f), new Vector3(.16f, .095f, -.002f), new Vector3(.17f, .085f, -.002f), new Vector3(.17f, -.085f, -.002f), new Vector3(.16f, -.095f, -.002f), new Vector3(-.16f, -.095f, -.002f), new Vector3(-.17f, -.085f, -.002f), new Vector3(-.17f, .085f, -.002f), new Vector3(-.16f, .095f, -.002f));
        panelTitle = PhaseVisuals.Text("Title", panel, font, "ФАЗОВЫЙ МАРШРУТ", .16f, new Vector2(.32f, .04f));
        panelTitle.transform.localPosition = new Vector3(0, .066f, -.004f); panelTitle.color = new Color(.86f, .74f, 1f);
        panelText = PhaseVisuals.Text("Instruction", panel, font, "", .13f, new Vector2(.31f, .06f));
        panelText.transform.localPosition = new Vector3(0, -.058f, -.004f);
        panelGlyphs = new LineRenderer[TraceCount][];
        for (int i = 0; i < TraceCount; i++)
        {
            var slot = PhaseVisuals.Child("Slot " + (i + 1), panel).transform; slot.localPosition = new Vector3(-.09f + i * .09f, .008f, -.004f);
            panelGlyphs[i] = PhaseGlyphs.Build(sequence[i], slot, energyMaterial, .026f, .0028f);
        }
    }

    bool Held(int i)
    {
#if UNITY_EDITOR
        if (qaInput) return qaHeld && qaTarget == i;
#endif
        return targets[i] && targets[i].IsHeld;
    }

    XRBaseInputInteractor Hovering(int i)
    {
        if (interactables == null || !interactables[i]) return null;
        foreach (var h in interactables[i].interactorsHovering) if (h is XRBaseInputInteractor input) return input;
        return null;
    }

    void Update()
    {
        if (!Spawned || !root.activeInHierarchy) return;
        float dt = Time.deltaTime;
        flash = Mathf.Max(0, flash - dt);
        if (accepting && !Complete)
        {
            int current = Completed;
            revealed[current] = Mathf.MoveTowards(revealed[current], 1, dt / .45f);
            bool held = Held(current);
            for (int i = 0; i < current; i++) if (Held(i)) { RejectedRescans++; Feedback = "Этот след уже считан. Следуйте линии к следующему."; }
            Progress = Mathf.MoveTowards(Progress, held ? 1 : 0, dt / (held ? holdSeconds : .8f));
            if (scanVoice)
            {
                if (held && !scanVoice.isPlaying && Progress < .9f) { scanVoice.volume = audioSet.CueVolume(PhaseAudio.Cue.TraceScan); scanVoice.time = Progress * holdSeconds; scanVoice.Play(); }
                else if (!held && scanVoice.isPlaying) scanVoice.Stop();
                scanVoice.transform.position = traceRoots[current].position;
            }
            if (held && Time.frameCount % 9 == 0) PhaseHaptics.Pulse(Hovering(current), .05f + Progress * .05f, .03f);
            if (Progress >= 1) CompleteTrace(current);
        }
        for (int i = 0; i < links.Length; i++)
            if (i < Completed && linkGrowth[i] < 1) linkGrowth[i] = Mathf.MoveTowards(linkGrowth[i], 1, dt / lineSeconds);
        UpdateVisuals();
    }

    void CompleteTrace(int index)
    {
        if (index != Completed || Complete) return;
        Completed++; ScanCount++; Progress = 0; flash = .45f;
        if (scanVoice) scanVoice.Stop();
        targets[index].SetInteractable(false);
        PhaseVisuals.Burst(particles, traceRoots[index].position, color, 18);
        PhaseHaptics.Pulse(Hovering(index), .18f, .06f);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.ScanComplete, traceRoots[index].position);
        TraceScanned?.Invoke(index);
        if (Completed < TraceCount)
        {
            traceRoots[Completed].gameObject.SetActive(true); revealed[Completed] = 0;
            if (audioSet) audioSet.Play(PhaseAudio.Cue.TraceLine, Vector3.Lerp(traceRoots[index].position, traceRoots[Completed].position, .5f));
            Feedback = "След " + Completed + "/" + TraceCount + " считан. Следуйте линии к следующему.";
        }
        else
        {
            accepting = false;
            Feedback = "Маршрут восстановлен. Удерживайте X, чтобы вернуться.";
            RouteRestored?.Invoke();
        }
    }

    void UpdateVisuals()
    {
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 3f);
        for (int i = 0; i < TraceCount; i++)
        {
            if (!traceRoots[i].gameObject.activeSelf) continue;
            bool done = i < Completed, active = i == Completed;
            float appear = done ? 1 : revealed[i];
            float glow = done ? .55f : active ? (.35f + pulse * .25f) * appear : 0;
            PhaseGlyphs.Tint(bezels[i], block, color * glow);
            SetArc(charges[i], .175f, active ? Progress : 0);
            PhaseGlyphs.Tint(charges[i], block, color * 1.4f);
            float glyphGlow = done ? 1.1f + (i == Completed - 1 ? flash * 3 : 0) : active ? .25f * appear : 0;
            foreach (var g in glyphs[i]) PhaseGlyphs.Tint(g, block, Color.Lerp(color, Color.white, done ? .25f : 0) * glyphGlow);
            traceRoots[i].localScale = Vector3.one * Mathf.Lerp(.6f, 1f, Mathf.SmoothStep(0, 1, appear));
        }
        for (int i = 0; i < links.Length; i++)
        {
            bool on = i < Completed && linkGrowth[i] > 0;
            links[i].enabled = on;
            if (!on) continue;
            Vector3 a = traceRoots[i].position, b = traceRoots[i + 1].position;
            Vector3 dir = (b - a).normalized;
            a += dir * .19f; b -= dir * .19f;
            links[i].SetPosition(0, a); links[i].SetPosition(1, Vector3.Lerp(a, b, Mathf.SmoothStep(0, 1, linkGrowth[i])));
            PhaseGlyphs.Tint(links[i], block, color * (linkGrowth[i] < 1 ? 1.4f : .6f + pulse * .15f));
        }
        if (panel)
        {
            for (int i = 0; i < TraceCount; i++) foreach (var g in panelGlyphs[i]) PhaseGlyphs.Tint(g, block, i < Completed ? color * 1.2f : color * .08f);
            PhaseGlyphs.Tint(panelFrame, block, (Complete ? Color.Lerp(color, Color.white, .3f) : color) * (.45f + flash));
            string text = Complete ? "Маршрут восстановлен.\nУдерживайте X, чтобы вернуться." : "Следы: " + Completed + "/" + TraceCount + " · луч + удерживать Trigger";
            if (panelText.text != text) panelText.text = text;
        }
    }

    public void SetVisible(bool value)
    {
        accepting = value && Spawned && !Complete;
        if (root) root.SetActive(value);
        if (editorWalls) editorWalls.SetActive(value);
        if (!value) { Progress = 0; if (scanVoice) scanVoice.Stop(); }
    }

    public bool IsTraceVisible(int i) => Spawned && traceRoots[i].gameObject.activeInHierarchy;
    public Vector3 TracePosition(int i) => traceRoots[i].position;
    public PhaseCalibrationTarget Target(int i) => targets[i];
    public bool LinkVisible(int i) => links != null && links[i].enabled;
    public int OverlappingPairs
    {
        get
        {
            int n = 0; if (!Spawned) return 0;
            for (int i = 0; i < TraceCount; i++) for (int j = i + 1; j < TraceCount; j++)
                    if (Vector3.Distance(poses[i].position, poses[j].position) < PhaseTracePlacement.MinimumSeparation - .001f) n++;
            return n;
        }
    }

    /// <summary>Editor-only stand-in surfaces for the simulator (never in a player build).</summary>
    public void EditorCreateTestWalls(Transform eye, Vector3 forward, Vector3 floor)
    {
#if UNITY_EDITOR
        if (editorWalls) return;
        editorWalls = new GameObject("EditorOnly_PurpleTestSurfaces") { tag = "EditorOnly" };
        editorWalls.transform.SetParent(transform, false);
        var right = Vector3.Cross(Vector3.up, forward);
        Vector3 eyeFloor = new Vector3(eye.position.x, floor.y, eye.position.z);
        Wall("Front test wall", eyeFloor + forward * 2.43f + Vector3.up * 1.25f, -forward, new Vector2(4.9f, 2.5f), .05f);
        Wall("Right test wall", eyeFloor + right * 2.23f + Vector3.up * 1.25f, -right, new Vector2(4.9f, 2.5f), .042f);
        Wall("Left test wall", eyeFloor - right * 2.23f + Vector3.up * 1.25f, right, new Vector2(4.9f, 2.5f), .036f);
        Wall("Test floor", eyeFloor, Vector3.up, new Vector2(4.9f, 4.9f), .026f);
#endif
    }
#if UNITY_EDITOR
    void Wall(string name, Vector3 position, Vector3 normal, Vector2 size, float brightness)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = name; go.tag = "EditorOnly"; go.transform.SetParent(editorWalls.transform, false);
        go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-normal, Mathf.Abs(normal.y) > .8f ? Vector3.forward : Vector3.up));
        go.transform.localScale = new Vector3(size.x, size.y, 1);
        DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = energyMaterial;
        if (block == null) block = new MaterialPropertyBlock();
        block.Clear(); block.SetColor("_BaseColor", new Color(brightness * .85f, brightness * .8f, brightness)); block.SetColor("_EmissionColor", new Color(brightness * .5f, brightness * .45f, brightness * .6f)); r.SetPropertyBlock(block);
    }
#endif

    void SetArc(LineRenderer line, float radius, float fraction)
    {
        line.enabled = fraction > .001f; int count = Mathf.Max(2, Mathf.CeilToInt(Segments * fraction) + 1);
        if (line.positionCount != count) line.positionCount = count;
        for (int i = 0; i < count; i++) { float a = (float)i / (count - 1) * Mathf.PI * 2 * fraction; line.SetPosition(i, new Vector3(Mathf.Sin(a) * radius, Mathf.Cos(a) * radius, .01f)); }
    }
}
