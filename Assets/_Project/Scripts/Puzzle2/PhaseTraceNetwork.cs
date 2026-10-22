using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Purple MR route puzzle. A fractured central hub shows the target glyph. Three wall candidates
/// are visible at the same time; one matches and two are decoys. A wrong scan gives interference
/// feedback without erasing completed route sections. Three correct choices stabilize the network,
/// fold it into the core and leave a persistent, explicit return prompt.
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseTraceNetwork : MonoBehaviour
{
    public const int TraceCount = 3;
    public const int CandidatesPerRound = 3;
    public const int SlotCount = PhaseTracePlacement.SlotCount;

    // Each round reuses free slots, while its correct slot remains as a stable route node.
    // Slots are ordered left → right (PhaseTracePlacement). Round 1 uses the three slots nearest the
    // view centre (1, 2, 4) so all three choices are visible from the start pose; later rounds may need a
    // small head turn (slot 0). No two candidates of one round are adjacent closer than the placement rules.
    static readonly int[,] RoundSlots =
    {
        { 1, 2, 4 },
        { 0, 2, 3 },
        { 0, 2, 4 }
    };
    static readonly int[] CorrectCandidate = { 0, 2, 2 }; // correct slots: 1, 3, 4

    // Hub layout in metres, in the hub face plane (x = player's right, y = up). The face looks away from the
    // player (TextMeshPro and the phase glyphs are authored to read from their −Z side).
    public const float FrameRadius = .21f;        // triangle circumradius → visual diameter ≈ 0.42 m (was ≈ 0.52 m)
    public const float TargetGlyphSize = .085f;   // inside the frame's inscribed circle (≈ 0.105 m), so frame edges never cross it
    public const float CoreDiameter = .07f;       // was .095 (pulsing to .13)
    public const float TitleY = .30f;             // above the frame
    public const float ProgressY = -.275f;        // three indicators below the frame (were inside it at −.235)
    public const float ProgressSpacing = .065f;
    public const float StatusY = -.355f;          // below the indicators
    public const float PortRadius = .265f;        // branches/links start here, outside the frame and beside the text column
    public const float PortMaxY = .12f;           // ports stay between the title and the indicator row
    const float BranchWidth = .0045f, LinkWidth = .013f;
    const float CompletionHighlight = 1f, CompletionCollapse = .9f, CompletionPulse = .45f, CompletionReveal = .3f;
    const float PromptStart = CompletionHighlight + CompletionCollapse + CompletionPulse;
    const float CompletionDuration = PromptStart + CompletionReveal;

    enum SlotState { Hidden, Candidate, Locked, Fading }

    public Material energyMaterial;
    public Material particleMaterial;
    public Material glassMaterial;
    public TMP_FontAsset font;
    public PhaseAudio audioSet;
    [ColorUsage(false, true)] public Color color = new Color(.62f, .24f, 1f);
    [Min(.2f)] public float holdSeconds = 1f;
    [Min(.1f)] public float lineSeconds = .6f;
    [Tooltip("Target glyph for route section 1, 2, 3. Matches the reflector order in the laboratory.")]
    public int[] sequence = { 1, 2, 0 };

    public bool Spawned => root;
    public int Completed { get; private set; }
    public bool Complete => Completed >= TraceCount;
    public bool ReturnReady => Complete && completionFinished;
    public bool CompletionPromptVisible => completionPanel && completionPanel.gameObject.activeInHierarchy;
    public TextMeshPro ReturnPrompt => completionInstruction;
    public float Progress { get; private set; }
    public string Feedback { get; private set; } = "";
    public int SpawnCount { get; private set; }
    public int ScanCount { get; private set; }
    public int WrongSelections { get; private set; }
    public int RejectedRescans { get; private set; }
    public bool Visible => root && root.activeSelf;
    public Pose[] Poses => poses;
    public Pose HubPose => hubPose;
    public Transform HubRoot => hub;
    public Transform PanelRoot => hub;
    /// <summary>Readable side of the hub: text, target symbol and indicators (rotated 180° from HubRoot).</summary>
    public Transform HubFace => hubFace;
    public TextMeshPro HubTitle => hubTitle;
    public TextMeshPro HubStatus => hubStatus;
    public Renderer HubCore => hubCore;
    public Transform TargetGlyphRoot(int glyph) => hubGlyphRoots != null && glyph >= 0 && glyph < hubGlyphRoots.Length ? hubGlyphRoots[glyph] : null;
    public Transform CandidateGlyphRoot(int slot) => slotGlyphRoots != null && slot >= 0 && slot < SlotCount ? slotGlyphRoots[slot] : null;
    public Transform ProgressIndicator(int section) => hubProgress != null && section >= 0 && section < hubProgress.Length ? hubProgress[section].transform.parent : null;
    public LineRenderer BranchLine(int slot) => branches != null && slot >= 0 && slot < branches.Length ? branches[slot] : null;
    public LineRenderer LinkLine(int section) => links != null && section >= 0 && section < links.Length ? links[section] : null;
    /// <summary>Visual diameter of the rotating frame (world metres).</summary>
    public float FrameDiameter => hub ? FrameRadius * 2f * hub.lossyScale.x : 0;
    public int ExpectedGlyph => Complete ? -1 : SafeGlyph(sequence[Completed]);
    public int ActiveCandidateCount
    {
        get
        {
            int count = 0;
            if (states != null) for (int i = 0; i < states.Length; i++) if (states[i] == SlotState.Candidate) count++;
            return count;
        }
    }
    public int CurrentCorrectSlot => Complete ? -1 : RoundSlots[Completed, CorrectCandidate[Completed]];
    public event Action<int> TraceScanned;
    public event Action RouteRestored;

    GameObject root;
    Pose hubPose;
    Pose[] poses;
    PhaseCalibrationTarget[] targets;
    XRSimpleInteractable[] interactables;
    Transform[] slotRoots;
    LineRenderer[] bezels, charges, links, branches;
    LineRenderer[][][] glyphVariants;
    SlotState[] states;
    int[] slotGlyph, slotRound, lockedSlots;
    float[] revealed, fade, wrongFlash, linkGrowth;
    ParticleSystem particles;
    MaterialPropertyBlock block;
    AudioSource scanVoice;
    Transform hub, hubFace;
    Transform[] hubFrames, hubGlyphRoots, slotGlyphRoots;
    LineRenderer[] hubFrameLines;
    LineRenderer[][] hubGlyphs;
    Renderer hubCore;
    TextMeshPro hubTitle, hubStatus;
    LineRenderer[] hubProgress;
    Transform completionPanel;
    TextMeshPro completionTitle, completionInstruction;
    MeshRenderer completionPlate;
    LineRenderer completionBorder;
    readonly Quaternion[] completionFrameRotations = new Quaternion[3];
    float completionTime = -1;
    bool completionFinished, collapseStarted;
    float hubFlash, hubError, inputLock;
    bool accepting;
    Vector3 viewer;
    int scanSlot = -1;
    Coroutine transition;
    GameObject editorWalls;
    const int Segments = 40;

#if UNITY_EDITOR
    bool qaInput; int qaTarget = -1; bool qaHeld;
    public void EditorInput(int target, bool held) { qaInput = true; qaTarget = target; qaHeld = held; }
    public void EditorReleaseInput() { qaInput = false; qaTarget = -1; qaHeld = false; }
#endif

    /// <param name="viewer">Eye position at entry. Used to route lines around other traces as the player
    /// sees them; defaults to 1.35 m in front of the hub's forward axis (the side the hub faces).</param>
    public void Spawn(Pose centralHub, Pose[] placed, Vector3? viewer = null)
    {
        if (Spawned || placed == null || placed.Length != SlotCount) return;
        SpawnCount++;
        hubPose = centralHub; poses = placed; block = new MaterialPropertyBlock();
        this.viewer = viewer ?? centralHub.position + centralHub.rotation * Vector3.forward * PhaseTracePlacement.HubDistances[0] - Vector3.up * PhaseTracePlacement.HubRaise[0];
        root = new GameObject("Purple branching route (runtime)"); root.transform.SetParent(transform, false);

        targets = new PhaseCalibrationTarget[SlotCount]; interactables = new XRSimpleInteractable[SlotCount];
        slotRoots = new Transform[SlotCount]; slotGlyphRoots = new Transform[SlotCount]; bezels = new LineRenderer[SlotCount]; charges = new LineRenderer[SlotCount];
        glyphVariants = new LineRenderer[SlotCount][][]; states = new SlotState[SlotCount];
        slotGlyph = new int[SlotCount]; slotRound = new int[SlotCount];
        revealed = new float[SlotCount]; fade = new float[SlotCount]; wrongFlash = new float[SlotCount];
        lockedSlots = new[] { -1, -1, -1 };
        links = new LineRenderer[TraceCount]; linkGrowth = new float[TraceCount];
        branches = new LineRenderer[SlotCount];
        for (int i = 0; i < SlotCount; i++) BuildSlot(i);
        for (int i = 0; i < SlotCount; i++)
        {
            branches[i] = PhaseVisuals.Line("Unstable candidate branch " + (i + 1), root.transform, energyMaterial, BranchWidth);
            branches[i].useWorldSpace = true; branches[i].positionCount = 3; branches[i].enabled = false;
        }
        for (int i = 0; i < TraceCount; i++)
        {
            links[i] = PhaseVisuals.Line("Stable route section " + (i + 1), root.transform, energyMaterial, LinkWidth);
            links[i].useWorldSpace = true; links[i].positionCount = 3; links[i].enabled = false;
        }

        particles = PhaseVisuals.Particles(root.transform, particleMaterial, 72);
        scanVoice = audioSet ? audioSet.CreateLoop(PhaseAudio.Cue.TraceScan, root.transform, "Candidate scan voice") : null;
        if (scanVoice) scanVoice.loop = false;
        BuildHub();
        BuildCompletionPanel();

        Completed = 0; Progress = 0; accepting = true;
        ActivateRound(0);
        UpdateVisuals();
    }

    void BuildCompletionPanel()
    {
        // Same readable side as HubFace; a sibling so the old hub can be hidden entirely.
        completionPanel = PhaseVisuals.Child("Restored route - return to laboratory", root.transform).transform;
        completionPanel.SetPositionAndRotation(hubPose.position, hubPose.rotation * Quaternion.Euler(0, 180, 0));
        completionPlate = PhaseVisuals.Plate("Return panel glass", completionPanel, glassMaterial, .78f, .25f);
        completionBorder = PhaseVisuals.Line("Return panel border", completionPanel, energyMaterial, .003f,
            new Vector3(-.37f, .125f), new Vector3(.37f, .125f), new Vector3(.39f, .105f),
            new Vector3(.39f, -.105f), new Vector3(.37f, -.125f), new Vector3(-.37f, -.125f),
            new Vector3(-.39f, -.105f), new Vector3(-.39f, .105f), new Vector3(-.37f, .125f));
        completionBorder.transform.localPosition = new Vector3(0, 0, -.002f);
        completionTitle = PhaseVisuals.Text("Route restored", completionPanel, font,
            "МАРШРУТ ВОССТАНОВЛЕН", .34f, new Vector2(.72f, .055f));
        completionTitle.transform.localPosition = new Vector3(0, .058f, -.006f);
        completionInstruction = PhaseVisuals.Text("Hold X to return", completionPanel, font,
            "Удерживайте X, чтобы вернуться\nв лабораторию", .30f, new Vector2(.72f, .10f));
        completionInstruction.transform.localPosition = new Vector3(0, -.029f, -.006f);
        completionTitle.textWrappingMode = TextWrappingModes.NoWrap;
        completionInstruction.textWrappingMode = TextWrappingModes.NoWrap;
        completionPanel.gameObject.SetActive(false);
    }

    void BuildSlot(int index)
    {
        var go = new GameObject("Candidate slot " + (index + 1)); go.transform.SetParent(root.transform, false);
        go.transform.SetPositionAndRotation(poses[index].position, poses[index].rotation);
        var hit = go.AddComponent<SphereCollider>(); hit.radius = PhaseTracePlacement.TraceRadius;
        interactables[index] = go.AddComponent<XRSimpleInteractable>(); targets[index] = go.AddComponent<PhaseCalibrationTarget>();
        slotRoots[index] = go.transform;
        bezels[index] = PhaseVisuals.Line("Fractured trace boundary", go.transform, energyMaterial, .008f); SetArc(bezels[index], .15f, 1);
        charges[index] = PhaseVisuals.Line("Scan charge", go.transform, energyMaterial, .012f); SetArc(charges[index], .175f, 0);
        glyphVariants[index] = new LineRenderer[PhaseGlyphs.Count][];
        // Slot forward faces the player; the symbol root is turned 180° so its readable (−Z) side faces the player.
        var symbolFace = PhaseVisuals.Child("Candidate symbol face", go.transform).transform;
        symbolFace.localPosition = new Vector3(0, 0, .012f); symbolFace.localRotation = Quaternion.Euler(0, 180, 0);
        slotGlyphRoots[index] = symbolFace;
        for (int glyph = 0; glyph < PhaseGlyphs.Count; glyph++)
        {
            var glyphRoot = PhaseVisuals.Child("Candidate symbol " + PhaseGlyphs.Names[glyph], symbolFace).transform;
            glyphVariants[index][glyph] = PhaseGlyphs.Build(glyph, glyphRoot, energyMaterial, .085f, .0075f);
            SetGlyphVisible(glyphVariants[index][glyph], false);
        }
        states[index] = SlotState.Hidden; slotGlyph[index] = -1; slotRound[index] = -1;
        targets[index].SetInteractable(false); go.SetActive(false);
    }

    void BuildHub()
    {
        // HubRoot's forward points at the player's eye (PhaseTracePlacement.HubPose). The frames and core are
        // symmetric and stay on HubRoot. Everything that must read correctly (title, status, target symbol,
        // progress indicators) lives on HubFace, turned 180° about local Y: TextMeshPro and PhaseGlyphs read
        // from their −Z side, so without this turn they were mirrored from the player's start side.
        hub = PhaseVisuals.Child("Fractured purple route hub", root.transform).transform;
        hub.SetPositionAndRotation(hubPose.position, hubPose.rotation);
        hubFace = PhaseVisuals.Child("Hub readable face (toward player)", hub).transform;
        hubFace.localRotation = Quaternion.Euler(0, 180, 0);

        hubFrames = new Transform[3]; hubFrameLines = new LineRenderer[3];
        float sx = FrameRadius * .8660254f, sy = FrameRadius * .5f;
        for (int i = 0; i < hubFrames.Length; i++)
        {
            var frame = PhaseVisuals.Child("Broken triangular frame " + (i + 1), hub).transform;
            frame.localPosition = new Vector3(0, 0, (i - 1) * .028f);
            var line = PhaseVisuals.Line("Triangle", frame, energyMaterial, .006f,
                new Vector3(0, FrameRadius, 0), new Vector3(sx, -sy, 0), new Vector3(-sx, -sy, 0), new Vector3(0, FrameRadius, 0));
            PhaseGlyphs.Tint(line, block, color * (.35f + i * .15f));
            hubFrames[i] = frame; hubFrameLines[i] = line;
        }

        var core = GameObject.CreatePrimitive(PrimitiveType.Sphere); core.name = "Unstable route core";
        core.transform.SetParent(hub, false); core.transform.localScale = Vector3.one * CoreDiameter;
        Destroy(core.GetComponent<Collider>()); hubCore = core.GetComponent<Renderer>(); hubCore.sharedMaterial = energyMaterial;
        hubCore.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; hubCore.receiveShadows = false;

        hubGlyphs = new LineRenderer[PhaseGlyphs.Count][]; hubGlyphRoots = new Transform[PhaseGlyphs.Count];
        for (int glyph = 0; glyph < PhaseGlyphs.Count; glyph++)
        {
            var glyphRoot = PhaseVisuals.Child("Target symbol " + PhaseGlyphs.Names[glyph], hubFace).transform;
            glyphRoot.localPosition = new Vector3(0, 0, -.05f); // in front of the core, on the player's side
            hubGlyphRoots[glyph] = glyphRoot;
            hubGlyphs[glyph] = PhaseGlyphs.Build(glyph, glyphRoot, energyMaterial, TargetGlyphSize, .0075f);
            SetGlyphVisible(hubGlyphs[glyph], false);
        }

        hubTitle = PhaseVisuals.Text("Hub title", hubFace, font, "ФАЗОВЫЙ УЗЕЛ", .30f, new Vector2(.5f, .07f));
        hubTitle.transform.localPosition = new Vector3(0, TitleY, -.01f);
        hubStatus = PhaseVisuals.Text("Hub status", hubFace, font, "", .22f, new Vector2(.62f, .07f));
        hubStatus.transform.localPosition = new Vector3(0, StatusY, -.01f);
        hubTitle.textWrappingMode = TextWrappingModes.NoWrap; hubStatus.textWrappingMode = TextWrappingModes.NoWrap;
        hubProgress = new LineRenderer[TraceCount];
        for (int i = 0; i < TraceCount; i++)
        {
            var dot = PhaseVisuals.Child("Route progress " + (i + 1), hubFace).transform;
            dot.localPosition = new Vector3((i - 1) * ProgressSpacing, ProgressY, -.01f);
            hubProgress[i] = PhaseVisuals.Line("Diamond", dot, energyMaterial, .005f,
                new Vector3(0, .017f, 0), new Vector3(.017f, 0, 0), new Vector3(0, -.017f, 0), new Vector3(-.017f, 0, 0), new Vector3(0, .017f, 0));
        }
    }

    /// <summary>Start point of a branch/link: on the side of the hub facing the target, outside the frame and
    /// level with the core, so lines never cross the title, status, indicators, core or target symbol.</summary>
    Vector3 HubPort(Vector3 target, int slot)
    {
        var local = hubFace.InverseTransformPoint(target);
        float side = Mathf.Abs(local.x) > .02f ? Mathf.Sign(local.x) : (slot < SlotCount / 2 ? -1f : 1f);
        float y = Mathf.Clamp(local.y / Mathf.Max(.05f, Mathf.Abs(local.x)) * PortRadius, -PortMaxY, PortMaxY);
        return hubFace.TransformPoint(new Vector3(side * PortRadius, y, 0));
    }

    /// <summary>Middle point of a 3-point branch/link. A straight line that would pass over another visible
    /// trace (as seen from the entry eye position) bends around it: both sides are tried and the shorter
    /// clear detour wins, so every candidate stays visually separate. Results are cached per layout change
    /// (see routeVersion), so this runs only when traces appear, lock or vanish — not every frame.</summary>
    Vector3 RouteMid(Vector3 a, Vector3 b, int self, float lift)
    {
        Vector3 straight = Vector3.Lerp(a, b, .5f) + Vector3.up * lift;
        float worst = RouteMargin(a, straight, b, self, out int obstacle);
        if (worst >= 0 || obstacle < 0) return straight;
        Vector3 c = slotRoots[obstacle].position, toC = c - viewer;
        Vector3 closest = ClosestOnPath(a, straight, b, toC);
        Vector3 away = Vector3.ProjectOnPlane(closest - c, toC);
        if (away.sqrMagnitude < 1e-6f) away = Vector3.up;
        away = away.normalized * (PhaseTracePlacement.TraceRadius + .16f);
        Vector3 best = straight; float bestScore = float.MinValue;
        foreach (var side in new[] { c + away, c - away })
        {
            float margin = RouteMargin(a, side, b, self, out _);
            float score = (margin >= 0 ? 100f : margin) - (Vector3.Distance(a, side) + Vector3.Distance(side, b));
            if (score > bestScore) { bestScore = score; best = side; }
        }
        return best;
    }

    /// <summary>Smallest (angle − required clearance) in degrees over all other visible traces; ≥ 0 = clear.</summary>
    float RouteMargin(Vector3 a, Vector3 mid, Vector3 b, int self, out int obstacle)
    {
        float worst = float.MaxValue; obstacle = -1;
        for (int j = 0; j < SlotCount; j++)
        {
            if (j == self || states[j] == SlotState.Hidden || !slotRoots[j].gameObject.activeSelf) continue;
            Vector3 toC = slotRoots[j].position - viewer;
            float distance = toC.magnitude; if (distance < .05f) continue;
            float clearance = Mathf.Atan2(PhaseTracePlacement.TraceRadius * 1.15f, distance) * Mathf.Rad2Deg + 2.5f;
            for (int k = 0; k <= 16; k++)
            {
                Vector3 p = k <= 8 ? Vector3.Lerp(a, mid, k / 8f) : Vector3.Lerp(mid, b, (k - 8) / 8f);
                float margin = Vector3.Angle(p - viewer, toC) - clearance;
                if (margin < worst) { worst = margin; obstacle = j; }
            }
        }
        return worst == float.MaxValue ? 0 : worst;
    }

    Vector3 ClosestOnPath(Vector3 a, Vector3 mid, Vector3 b, Vector3 toC)
    {
        float best = 180f; Vector3 closest = a;
        for (int k = 0; k <= 16; k++)
        {
            Vector3 p = k <= 8 ? Vector3.Lerp(a, mid, k / 8f) : Vector3.Lerp(mid, b, (k - 8) / 8f);
            float angle = Vector3.Angle(p - viewer, toC);
            if (angle < best) { best = angle; closest = p; }
        }
        return closest;
    }

    // Cached line geometry; recomputed only when the visible layout changes.
    int routeVersion = 1, cachedRouteVersion;
    Vector3[] branchStart, branchMid, branchEnd, linkStart, linkMid, linkEnd;

    void RebuildRoutes()
    {
        if (branchStart == null)
        {
            branchStart = new Vector3[SlotCount]; branchMid = new Vector3[SlotCount]; branchEnd = new Vector3[SlotCount];
            linkStart = new Vector3[TraceCount]; linkMid = new Vector3[TraceCount]; linkEnd = new Vector3[TraceCount];
        }
        for (int i = 0; i < SlotCount; i++)
        {
            if (states[i] != SlotState.Candidate && states[i] != SlotState.Fading) continue;
            Vector3 target = slotRoots[i].position, source = HubPort(target, i);
            target -= (target - source).normalized * .18f;
            branchStart[i] = source; branchEnd[i] = target; branchMid[i] = RouteMid(source, target, i, .035f);
        }
        for (int i = 0; i < TraceCount; i++)
        {
            if (lockedSlots[i] < 0) continue;
            Vector3 b = slotRoots[lockedSlots[i]].position, a = HubPort(b, lockedSlots[i]);
            b -= (b - a).normalized * .18f;
            linkStart[i] = a; linkEnd[i] = b; linkMid[i] = RouteMid(a, b, lockedSlots[i], .03f + i * .02f);
        }
        cachedRouteVersion = routeVersion;
    }

    void ActivateRound(int round)
    {
        if (round < 0 || round >= TraceCount) return;
        int expected = SafeGlyph(sequence[round]);
        int decoyA = (expected + 1) % PhaseGlyphs.Count;
        int decoyB = (expected + 2) % PhaseGlyphs.Count;
        int decoy = 0;
        for (int candidate = 0; candidate < CandidatesPerRound; candidate++)
        {
            int slot = RoundSlots[round, candidate];
            states[slot] = SlotState.Candidate; slotRound[slot] = round;
            slotGlyph[slot] = candidate == CorrectCandidate[round] ? expected : (decoy++ == 0 ? decoyA : decoyB);
            revealed[slot] = 0; fade[slot] = 1; wrongFlash[slot] = 0;
            slotRoots[slot].gameObject.SetActive(true); targets[slot].SetInteractable(true); routeVersion++;
            ShowOnlyGlyph(slot, slotGlyph[slot]);
        }
        scanSlot = -1; Progress = 0; inputLock = 0; accepting = true;
        Feedback = "Участок " + (round + 1) + "/" + TraceCount + ": найдите след с символом центрального узла.";
        ShowHubGlyph(expected);
        if (audioSet) audioSet.Play(PhaseAudio.Cue.TraceLine, hub.position, 1f + round * .08f, .75f);
    }

    bool Held(int slot)
    {
        if (slot < 0 || slot >= SlotCount || states[slot] != SlotState.Candidate) return false;
#if UNITY_EDITOR
        if (qaInput) return qaHeld && qaTarget == slot;
#endif
        return targets[slot] && targets[slot].IsHeld;
    }

    int HeldSlot()
    {
        for (int i = 0; i < SlotCount; i++) if (Held(i)) return i;
#if UNITY_EDITOR
        if (qaInput && qaHeld && qaTarget >= 0 && qaTarget < SlotCount && states[qaTarget] == SlotState.Locked) RejectedRescans++;
#endif
        return -1;
    }

    XRBaseInputInteractor Hovering(int slot)
    {
        if (interactables == null || slot < 0 || slot >= interactables.Length || !interactables[slot]) return null;
        foreach (var h in interactables[slot].interactorsHovering) if (h is XRBaseInputInteractor input) return input;
        return null;
    }

    void Update()
    {
        if (!Spawned || !root.activeInHierarchy) return;
        float dt = Time.deltaTime;
        hubFlash = Mathf.Max(0, hubFlash - dt * 2.1f); hubError = Mathf.Max(0, hubError - dt * 2.8f);
        inputLock = Mathf.Max(0, inputLock - dt);
        for (int i = 0; i < SlotCount; i++)
        {
            wrongFlash[i] = Mathf.Max(0, wrongFlash[i] - dt * 2.2f);
            if (states[i] == SlotState.Candidate) revealed[i] = Mathf.MoveTowards(revealed[i], 1, dt / .42f);
            else if (states[i] == SlotState.Fading) fade[i] = Mathf.MoveTowards(fade[i], 0, dt / .34f);
        }

        if (accepting && !Complete && inputLock <= 0)
        {
            int held = HeldSlot();
            if (held != scanSlot)
            {
                scanSlot = held; Progress = 0;
                if (scanVoice && scanVoice.isPlaying) scanVoice.Stop();
            }
            if (held >= 0)
            {
                Progress = Mathf.MoveTowards(Progress, 1, dt / holdSeconds);
                if (scanVoice)
                {
                    if (!scanVoice.isPlaying && Progress < .9f)
                    { scanVoice.volume = audioSet.CueVolume(PhaseAudio.Cue.TraceScan); scanVoice.time = Progress * holdSeconds; scanVoice.Play(); }
                    scanVoice.transform.position = slotRoots[held].position;
                }
                if (Time.frameCount % 9 == 0) PhaseHaptics.Pulse(Hovering(held), .045f + Progress * .055f, .03f);
                if (Progress >= 1) ResolveSelection(held);
            }
            else
            {
                Progress = Mathf.MoveTowards(Progress, 0, dt / .55f);
                if (scanVoice && scanVoice.isPlaying) scanVoice.Stop();
            }
        }
        else if (scanVoice && scanVoice.isPlaying) scanVoice.Stop();

        for (int i = 0; i < links.Length; i++)
            if (i < Completed && linkGrowth[i] < 1) linkGrowth[i] = Mathf.MoveTowards(linkGrowth[i], 1, dt / lineSeconds);
        if (completionTime >= 0 && !completionFinished)
            completionTime = Mathf.Min(CompletionDuration, completionTime + dt);
        UpdateVisuals();
        if (!completionFinished && completionTime >= CompletionDuration)
        {
            completionFinished = true;
            Feedback = "Маршрут восстановлен. Удерживайте X, чтобы вернуться в лабораторию.";
            RouteRestored?.Invoke();
        }
    }

    void ResolveSelection(int slot)
    {
        if (!accepting || Complete || states[slot] != SlotState.Candidate) return;
        if (slotGlyph[slot] == ExpectedGlyph) CompleteRound(slot);
        else Reject(slot);
    }

    void Reject(int slot)
    {
        WrongSelections++; Progress = 0; scanSlot = -1; inputLock = .42f;
        wrongFlash[slot] = 1; hubError = 1;
        if (scanVoice) scanVoice.Stop();
        var interactor = Hovering(slot);
        PhaseVisuals.Burst(particles, slotRoots[slot].position, Color.Lerp(color, Color.white, .55f), 12);
        PhaseHaptics.Pulse(interactor, .13f, .07f);
        audioSet?.Play(PhaseAudio.Cue.Denied, slotRoots[slot].position, 1.05f, .9f);
        Feedback = "Сигнатура не совпадает. Выберите след с символом центрального узла.";
    }

    void CompleteRound(int slot)
    {
        int round = Completed;
        var interactor = Hovering(slot);
        lockedSlots[round] = slot; states[slot] = SlotState.Locked; targets[slot].SetInteractable(false); routeVersion++;
        for (int c = 0; c < CandidatesPerRound; c++)
        {
            int other = RoundSlots[round, c];
            if (other == slot) continue;
            states[other] = SlotState.Fading; targets[other].SetInteractable(false); fade[other] = 1;
        }
        Completed++; ScanCount++; Progress = 0; scanSlot = -1; accepting = false; hubFlash = 1;
        if (scanVoice) scanVoice.Stop();
        PhaseVisuals.Burst(particles, slotRoots[slot].position, color, 22);
        PhaseHaptics.Pulse(interactor, .2f, .08f);
        audioSet?.Play(PhaseAudio.Cue.ScanComplete, slotRoots[slot].position, 1f + round * .08f);
        TraceScanned?.Invoke(round);
        if (transition != null) StopCoroutine(transition);
        transition = StartCoroutine(AdvanceAfterSuccess(round));
    }

    IEnumerator AdvanceAfterSuccess(int finishedRound)
    {
        yield return new WaitForSeconds(.42f);
        for (int c = 0; c < CandidatesPerRound; c++)
        {
            int slot = RoundSlots[finishedRound, c];
            if (states[slot] != SlotState.Fading) continue;
            states[slot] = SlotState.Hidden; slotRound[slot] = -1; slotGlyph[slot] = -1;
            slotRoots[slot].gameObject.SetActive(false); routeVersion++;
        }
        if (Complete)
        {
            accepting = false;
            Feedback = "Маршрут восстановлен. Стабилизация…";
            ShowHubGlyph(-1);
            completionTime = 0;
        }
        else
        {
            Feedback = "Участок " + Completed + "/" + TraceCount + " восстановлен. Формируется следующая развилка…";
            yield return new WaitForSeconds(.28f);
            ActivateRound(Completed);
        }
        transition = null;
    }

    void UpdateVisuals()
    {
        // Never let the puzzle presenter re-enable lines or symbols once they have folded away.
        if (completionTime >= CompletionHighlight)
        {
            UpdateCompletion();
            return;
        }
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 3.2f);
        for (int i = 0; i < SlotCount; i++)
        {
            bool visible = states[i] != SlotState.Hidden && slotRoots[i].gameObject.activeSelf;
            if (!visible) continue;
            float alpha = states[i] == SlotState.Fading ? fade[i] : states[i] == SlotState.Candidate ? revealed[i] : 1;
            float interference = wrongFlash[i] * (.35f + .65f * Mathf.Abs(Mathf.Sin(Time.time * 42f)));
            float glow = states[i] == SlotState.Locked ? .78f + pulse * .16f : (.34f + pulse * .24f) * alpha;
            Color tint = Color.Lerp(color, Color.white, interference * .9f);
            PhaseGlyphs.Tint(bezels[i], block, tint * (glow + interference));
            SetArc(charges[i], .175f, states[i] == SlotState.Candidate && i == scanSlot ? Progress : 0);
            PhaseGlyphs.Tint(charges[i], block, Color.Lerp(color, Color.white, .35f) * 1.35f);
            if (slotGlyph[i] >= 0)
                foreach (var glyph in glyphVariants[i][slotGlyph[i]]) PhaseGlyphs.Tint(glyph, block, tint * (states[i] == SlotState.Locked ? 1.15f : .72f + pulse * .3f));
            float jitter = interference * Mathf.Sin(Time.time * 55f) * .045f;
            slotRoots[i].localScale = Vector3.one * Mathf.Max(.001f, Mathf.Lerp(.62f, 1f, Mathf.SmoothStep(0, 1, alpha)) + jitter);
        }

        for (int i = 0; i < links.Length; i++)
        {
            bool on = i < Completed && lockedSlots[i] >= 0 && linkGrowth[i] > 0;
            links[i].enabled = on;
            if (!on) continue;
            // Each restored section is a stable, thick line from the hub's side port to its locked trace.
            if (cachedRouteVersion != routeVersion) RebuildRoutes();
            Vector3 a = linkStart[i], b = linkEnd[i], mid = linkMid[i];
            float grow = Mathf.SmoothStep(0, 1, linkGrowth[i]);
            Vector3 firstHead = Vector3.Lerp(a, mid, Mathf.Clamp01(grow * 2));
            Vector3 secondHead = grow <= .5f ? firstHead : Vector3.Lerp(mid, b, (grow - .5f) * 2);
            links[i].SetPosition(0, a);
            links[i].SetPosition(1, firstHead);
            links[i].SetPosition(2, secondHead);
            PhaseGlyphs.Tint(links[i], block, Color.Lerp(color, Color.white, .18f) * (grow < 1 ? 1.7f : 1.25f + pulse * .25f));
        }

        // The three current options belong to one visible fork. These thin, unstable branches
        // disappear with the decoys, while the selected branch is replaced by a brighter stable link.
        for (int i = 0; i < branches.Length; i++)
        {
            bool on = states[i] == SlotState.Candidate || states[i] == SlotState.Fading;
            branches[i].enabled = on;
            if (!on) continue;
            // Thin unstable branch from the hub's side port to the candidate's rim.
            if (cachedRouteVersion != routeVersion) RebuildRoutes();
            Vector3 source = branchStart[i], target = branchEnd[i], mid = branchMid[i];
            branches[i].SetPosition(0, source);
            branches[i].SetPosition(1, mid);
            branches[i].SetPosition(2, target);
            float alpha = states[i] == SlotState.Fading ? fade[i] : revealed[i];
            float noise = .12f * Mathf.Abs(Mathf.Sin(Time.time * (7.5f + i * .7f)));
            PhaseGlyphs.Tint(branches[i], block, Color.Lerp(color, Color.white, wrongFlash[i] * .75f) * ((.5f + noise) * alpha));
        }

        UpdateHub(pulse);
        if (completionTime >= 0)
        {
            float glow = 1.45f + .3f * Mathf.Sin(Mathf.PI * completionTime / CompletionHighlight);
            foreach (var line in links) PhaseGlyphs.Tint(line, block, Color.Lerp(color, Color.white, .22f) * glow);
        }
    }

    void UpdateCompletion()
    {
        if (!collapseStarted)
        {
            collapseStarted = true;
            if (cachedRouteVersion != routeVersion) RebuildRoutes();
            for (int i = 0; i < hubFrames.Length; i++) completionFrameRotations[i] = hubFrames[i].localRotation;
            foreach (var line in branches) line.enabled = false;
        }

        float fold = Mathf.SmoothStep(0, 1, (completionTime - CompletionHighlight) / CompletionCollapse);
        if (completionTime < CompletionHighlight + CompletionCollapse)
        {
            Vector3 centre = hubPose.position;
            for (int i = 0; i < TraceCount; i++)
            {
                int slot = lockedSlots[i];
                slotRoots[slot].position = Vector3.Lerp(poses[slot].position, centre, fold);
                slotRoots[slot].localScale = Vector3.one * Mathf.Max(.001f, 1 - fold);
                bezels[slot].widthMultiplier = .008f * (1 - fold);
                foreach (var glyph in glyphVariants[slot][slotGlyph[slot]]) glyph.widthMultiplier = .0075f * (1 - fold);
                links[i].SetPosition(0, Vector3.Lerp(linkStart[i], centre, fold));
                links[i].SetPosition(1, Vector3.Lerp(linkMid[i], centre, fold));
                links[i].SetPosition(2, Vector3.Lerp(linkEnd[i], centre, fold));
                links[i].widthMultiplier = LinkWidth * (1 - fold * .8f);
                PhaseGlyphs.Tint(links[i], block, Color.Lerp(color, Color.white, .25f) * 1.5f);
            }
            for (int i = 0; i < hubFrames.Length; i++)
            {
                hubFrames[i].localScale = Vector3.one * Mathf.Max(.001f, 1 - fold);
                hubFrames[i].localRotation = Quaternion.Slerp(completionFrameRotations[i], Quaternion.identity, fold);
                hubFrameLines[i].widthMultiplier = .006f * (1 - fold);
                PhaseGlyphs.Tint(hubProgress[i], block, color * (1 - fold));
                hubProgress[i].widthMultiplier = .005f * (1 - fold);
            }
            hubTitle.alpha = hubStatus.alpha = 1 - fold;
            hubCore.transform.localScale = Vector3.one * CoreDiameter * Mathf.Lerp(1.35f, 1.8f, fold);
            return;
        }

        foreach (var slot in slotRoots) slot.gameObject.SetActive(false);
        foreach (var line in links) line.enabled = false;
        foreach (var frame in hubFrames) frame.gameObject.SetActive(false);
        hubFace.gameObject.SetActive(false);
        if (completionTime < PromptStart)
        {
            float t = Mathf.Clamp01((completionTime - CompletionHighlight - CompletionCollapse) / CompletionPulse);
            // A single small pulse, not a screen flash; the core dims and shrinks to nothing.
            float swell = 1.8f + .45f * Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 2));
            hubCore.transform.localScale = Vector3.one * CoreDiameter * swell * (1 - Mathf.SmoothStep(0, 1, t));
            PhaseGlyphs.Tint(hubCore, block, Color.Lerp(color, Color.white, .25f) * (1.4f * (1 - t)));
            return;
        }

        hub.gameObject.SetActive(false);
        completionPanel.gameObject.SetActive(true);
        float reveal = Mathf.SmoothStep(0, 1, (completionTime - PromptStart) / CompletionReveal);
        completionPanel.localScale = Vector3.one * Mathf.Lerp(.94f, 1, reveal);
        completionTitle.alpha = completionInstruction.alpha = reveal;
        PhaseVisuals.Tint(completionPlate, block, new Color(.10f, .045f, .18f, .85f), reveal);
        PhaseGlyphs.Tint(completionBorder, block, color * (.65f * reveal));
    }

    void UpdateHub(float pulse)
    {
        if (!hub) return;
        for (int i = 0; i < hubFrames.Length; i++)
        {
            float direction = i == 1 ? -1 : 1;
            hubFrames[i].localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * (.7f + i * .13f)) * (12 + i * 5), direction * Time.time * (7 + i * 3) + i * 32);
            var line = hubFrameLines[i];
            if (line) PhaseGlyphs.Tint(line, block, Color.Lerp(color, Color.white, hubError * .65f) * (.35f + i * .13f + pulse * .12f + hubFlash));
        }
        if (hubCore)
        {
            float scale = Complete ? CoreDiameter * 1.35f : CoreDiameter * (1f + pulse * .15f + hubFlash * .25f);
            hubCore.transform.localScale = Vector3.one * scale;
            PhaseGlyphs.Tint(hubCore, block, Color.Lerp(color, Color.white, .25f + hubError * .55f) * (Complete ? 1.4f : .75f + pulse * .35f));
        }
        for (int glyph = 0; glyph < hubGlyphs.Length; glyph++)
            foreach (var line in hubGlyphs[glyph]) if (line.enabled) PhaseGlyphs.Tint(line, block, Color.Lerp(color, Color.white, .3f) * (1.05f + pulse * .25f));
        for (int i = 0; i < hubProgress.Length; i++) PhaseGlyphs.Tint(hubProgress[i], block, i < Completed ? Color.Lerp(color, Color.white, .2f) * 1.5f : color * .22f);
        if (hubStatus)
        {
            string status = Complete ? "МАРШРУТ ВОССТАНОВЛЕН" : "УЧАСТОК " + (Completed + 1) + "/" + TraceCount + " · НАЙДИТЕ СИМВОЛ";
            if (hubStatus.text != status) hubStatus.text = status;
        }
    }

    void ShowOnlyGlyph(int slot, int glyph)
    {
        for (int i = 0; i < PhaseGlyphs.Count; i++) SetGlyphVisible(glyphVariants[slot][i], i == glyph);
    }

    void ShowHubGlyph(int glyph)
    {
        if (hubGlyphs == null) return;
        for (int i = 0; i < hubGlyphs.Length; i++) SetGlyphVisible(hubGlyphs[i], i == glyph);
    }

    static void SetGlyphVisible(LineRenderer[] glyph, bool visible)
    {
        if (glyph == null) return;
        foreach (var line in glyph) if (line) line.enabled = visible;
    }

    static int SafeGlyph(int glyph) => ((glyph % PhaseGlyphs.Count) + PhaseGlyphs.Count) % PhaseGlyphs.Count;

    public void SetVisible(bool value)
    {
        accepting = value && Spawned && !Complete && transition == null;
        if (root) root.SetActive(value);
        if (editorWalls) editorWalls.SetActive(value);
        if (!value)
        {
            Progress = 0; scanSlot = -1;
            if (scanVoice) scanVoice.Stop();
        }
    }

    public bool IsTraceVisible(int slot) => Spawned && slot >= 0 && slot < SlotCount && slotRoots[slot].gameObject.activeInHierarchy;
    public bool IsCandidateSlot(int slot) => states != null && slot >= 0 && slot < SlotCount && states[slot] == SlotState.Candidate;
    public bool IsLockedSlot(int slot) => states != null && slot >= 0 && slot < SlotCount && states[slot] == SlotState.Locked;
    public int SlotGlyph(int slot) => slotGlyph != null && slot >= 0 && slot < SlotCount ? slotGlyph[slot] : -1;
    public int CandidateSlot(int candidate) => !Complete && candidate >= 0 && candidate < CandidatesPerRound ? RoundSlots[Completed, candidate] : -1;
    public int LockedSlot(int round) => lockedSlots != null && round >= 0 && round < lockedSlots.Length ? lockedSlots[round] : -1;
    public Vector3 TracePosition(int slot) => slotRoots[slot].position;
    public PhaseCalibrationTarget Target(int slot) => targets[slot];
    public bool LinkVisible(int section) => links != null && section >= 0 && section < links.Length && links[section].enabled;
    public int OverlappingPairs
    {
        get
        {
            int count = 0; if (!Spawned) return 0;
            for (int i = 0; i < SlotCount; i++) for (int j = i + 1; j < SlotCount; j++)
                    if (Vector3.Distance(poses[i].position, poses[j].position) < PhaseTracePlacement.MinimumSeparation - .001f) count++;
            return count;
        }
    }

    /// <summary>Editor-only stand-in surfaces for the simulator (never included in a player build).</summary>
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
        var renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = energyMaterial;
        if (block == null) block = new MaterialPropertyBlock();
        block.Clear(); block.SetColor("_BaseColor", new Color(brightness * .85f, brightness * .8f, brightness));
        block.SetColor("_EmissionColor", new Color(brightness * .5f, brightness * .45f, brightness * .6f)); renderer.SetPropertyBlock(block);
    }
#endif

    void SetArc(LineRenderer line, float radius, float fraction)
    {
        line.enabled = fraction > .001f; int count = Mathf.Max(2, Mathf.CeilToInt(Segments * fraction) + 1);
        if (line.positionCount != count) line.positionCount = count;
        for (int i = 0; i < count; i++)
        { float angle = (float)i / (count - 1) * Mathf.PI * 2 * fraction; line.SetPosition(i, new Vector3(Mathf.Sin(angle) * radius, Mathf.Cos(angle) * radius, .01f)); }
    }
}
