using System.Collections;
using UnityEngine;
using Unity.XR.CoreUtils;
using Meta.XR.MRUtilityKit;

/// <summary>
/// Cycle 2 — purple phase generator in Room_Laboratory_2. Orchestrates: sector gate (after 1/3),
/// purple Reality task (three branching symbol choices through the shared RealityShiftController), reflector
/// tuning, generator completion, materialization and the hand-over to the purple shard sequence.
/// Lives outside LabRoot so it keeps running while the laboratory is dissolved.
/// No static state: Stop→Play / scene reload restores the initial state.
/// </summary>
[DisallowMultipleComponent]
public sealed class GeneratorPuzzleController : MonoBehaviour, IRealityPhase
{
    public enum Stage { Dormant, RouteLost, Tuning, Charging, Materializing, ShardReady, Delivering, Delivered }

    [Header("Systems")]
    public GameProgress progress;
    public PortalProgressController portal;
    public RealityShiftController reality;
    public XROrigin origin;
    public PhaseAudio audioSet;
    [Header("Puzzle")]
    public ReflectorUnit[] reflectors = new ReflectorUnit[3];
    public BeamRouter beam;
    public GeneratorPresentation presentation;
    public GeneratorTerminal terminal;
    public PhaseTraceNetwork traces;
    public ShardMaterializer materializer;
    public PhaseShardSequence shard;
    public Transform generatorCenter;
    [Header("Reality task")]
    [ColorUsage(false, true)] public Color phaseColor = new Color(.62f, .24f, 1f);
    public Material phaseParticleMaterial;
    [Tooltip("World bounds of Room_Laboratory_2 interior.")] public Bounds roomBounds = new Bounds(new Vector3(-14.25f, 1.5f, 5.45f), new Vector3(5.7f, 3.4f, 7.2f));
    [Min(.5f)] public float availabilityRadius = 3.6f;
    [Header("Tuning")]
    [Min(.1f)] public float fillSeconds = 1.6f;
    [Min(.1f)] public float drainSeconds = .8f;
    [Range(0f, 1f)] public float unstableBeam = .35f;

    public Stage Current { get; private set; } = Stage.Dormant;
    public float Fill { get; private set; }
    public bool RouteApplied { get; private set; }
    public int CompletionCount { get; private set; }
    public int CorrectFeedbackCount { get; private set; }
    public int StageChangeCount { get; private set; }
    public int[] Sequence { get; private set; } = new int[0];
    public string PhaseName => "Purple generator route";
    public Color PhaseColor => phaseColor;
    public Material PhaseParticleMaterial => phaseParticleMaterial;

    AudioSource hum;
    bool dirty = true, subscribed, receiverAnnounced;
    float nextTrace;
    int lastPrefix;
    Coroutine completion;

    void Awake()
    {
        Sequence = new int[reflectors.Length];
        for (int i = 0; i < reflectors.Length; i++) Sequence[i] = reflectors[i] ? reflectors[i].glyph : i;
        if (traces) traces.sequence = (int[])Sequence.Clone();
    }

    void OnEnable()
    {
        RealityShiftController.RegisterPhase(this);
        if (subscribed) return; subscribed = true;
        foreach (var r in reflectors) if (r) { r.Rotated += OnRotated; r.LockedPressed += OnLockedPress; }
        if (materializer) materializer.Completed += OnMaterialized;
        if (traces) traces.TraceScanned += OnTraceScanned;
    }

    void OnDisable()
    {
        RealityShiftController.UnregisterPhase(this);
        if (!subscribed) return; subscribed = false;
        foreach (var r in reflectors) if (r) { r.Rotated -= OnRotated; r.LockedPressed -= OnLockedPress; }
        if (materializer) materializer.Completed -= OnMaterialized;
        if (traces) traces.TraceScanned -= OnTraceScanned;
    }

    void Start()
    {
        if (audioSet && generatorCenter)
        {
            hum = audioSet.CreateLoop(PhaseAudio.Cue.GeneratorHum, transform, "Generator hum (spatial)");
            hum.transform.position = generatorCenter.position + Vector3.up * .3f; hum.maxDistance = 9f; hum.Play();
        }
        EnterDormant();
    }

    void EnterDormant()
    {
        Current = Stage.Dormant;
        foreach (var r in reflectors) if (r) r.SetUnlocked(false);
        if (presentation) presentation.SetMode(0, false);
        if (beam) beam.Hide();
        if (terminal)
        {
            terminal.ResetState();
            terminal.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Сектор обесточен.\nСначала восстановите предыдущий сектор.", true);
            terminal.SetStatus("Питание: нет");
        }
    }

    void SetStage(Stage next) { if (Current == next) return; Current = next; StageChangeCount++; Debug.Log("[Puzzle2] Stage → " + next); }

    void Update()
    {
        float dt = Time.deltaTime;
        if (Current == Stage.Dormant && progress && progress.SectorUnlocked(2)) WakeUp();
        if (Current == Stage.ShardReady && shard && shard.CriticalActive && shard.State != PhaseShardSequence.ShardState.Held && shard.State != PhaseShardSequence.ShardState.Returning) { SetStage(Stage.Delivering); terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Осколок передаётся в портал…"); }
        if (Current != Stage.Delivered && portal && portal.PurpleRegistered) Delivered();

        bool labVisible = reality && reality.Layer == RealityShiftController.RealityLayer.Laboratory && !reality.dissolve.Hidden && !reality.IsTransitioning;
        if (hum)
        {
            float target = !labVisible ? 0 : Current == Stage.Dormant ? 0 : Current == Stage.RouteLost ? .45f : Current == Stage.Charging ? 1f : .75f;
            hum.volume = Mathf.MoveTowards(hum.volume, target * audioSet.CueVolume(PhaseAudio.Cue.GeneratorHum), dt * .6f);
            hum.pitch = Mathf.MoveTowards(hum.pitch, Current == Stage.Charging ? 1.35f : Current == Stage.RouteLost ? .9f : 1f, dt * .4f);
        }
        if (!labVisible) return;
        presentation?.Tick(dt);
        terminal?.Tick(dt);
        UpdateBeam(dt);
    }

    void UpdateBeam(float dt)
    {
        if (!beam) return;
        float intensity = Current == Stage.Dormant ? 0 : Current == Stage.RouteLost ? unstableBeam : 1;
        if (intensity <= 0) { beam.Hide(); return; }
        bool rotating = false; foreach (var r in reflectors) rotating |= r && r.Rotating;
        if (dirty || rotating || Time.time >= nextTrace)
        {
            beam.Trace(); dirty = false; nextTrace = Time.time + .5f;
            if (!rotating) EvaluateBeam();
        }
        float flicker = Current == Stage.RouteLost ? .45f + .55f * Mathf.PerlinNoise(Time.time * 9f, 1.7f) : 1f;
        beam.Render(intensity, flicker, Time.time);
        if (Current == Stage.Tuning)
        {
            bool solved = beam.Solved && !rotating;
            Fill = Mathf.MoveTowards(Fill, solved ? 1 : 0, dt / (solved ? fillSeconds : drainSeconds));
            presentation?.SetReceiverFill(Fill);
            if (solved && !receiverAnnounced) { receiverAnnounced = true; audioSet?.Play(PhaseAudio.Cue.ReceiverHit, beam.receiver.position); }
            if (!solved) receiverAnnounced = false;
            if (Fill >= 1f && completion == null) completion = StartCoroutine(Complete());
        }
    }

    void EvaluateBeam()
    {
        if (Current != Stage.Tuning) { lastPrefix = beam.CorrectPrefix; return; }
        int prefix = beam.CorrectPrefix;
        if (prefix > lastPrefix)
        {
            for (int i = lastPrefix; i < prefix; i++)
            {
                var r = reflectors[i]; r.Flash(1f); CorrectFeedbackCount++;
                audioSet?.Play(PhaseAudio.Cue.CorrectReflection, r.Center, 1f + i * .08f);
                PhaseHaptics.Pulse(r.LastInteractor, .12f, .05f);
            }
        }
        lastPrefix = prefix;
        terminal?.SetSequenceProgress(prefix);
        terminal?.SetStatus("Отражатели в маршруте: " + prefix + "/" + reflectors.Length + (beam.Solved ? " · приёмник заряжается" : ""));
    }

    void WakeUp()
    {
        SetStage(Stage.RouteLost);
        presentation?.SetMode(.35f, true);
        foreach (var r in reflectors) r.SetUnlocked(false);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Маршрут энергетического потока рассеян между слоями реальности.\nУдерживайте X рядом с генератором, чтобы выполнить фазовый сдвиг.");
        terminal?.SetStatus("Отражатели заблокированы");
        dirty = true;
    }

    void OnRotated(ReflectorUnit r) => dirty = true;

    void OnLockedPress(ReflectorUnit r)
    {
        if (!terminal) return;
        terminal.FlashStatus(Current == Stage.Dormant ? "Нет питания: восстановите предыдущий сектор."
            : Current == Stage.RouteLost ? "Маршрут неизвестен: выполните фазовый сдвиг (X)."
            : "Отражатели зафиксированы.");
    }

    void OnTraceScanned(int index) { }

    void ApplyRoute()
    {
        if (RouteApplied) return;
        RouteApplied = true; SetStage(Stage.Tuning);
        presentation?.SetMode(1f, false);
        StartCoroutine(RevealSymbols());
        terminal?.ShowSequence(Sequence);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Маршрут восстановлен. Направьте поток через отражатели в показанном порядке.\nЛуч + Trigger — поворот на 45°.");
        dirty = true; lastPrefix = 0;
    }

    IEnumerator RevealSymbols()
    {
        for (int i = 0; i < reflectors.Length; i++)
        {
            reflectors[i].SetSymbolActive(true); reflectors[i].Flash(.6f); reflectors[i].SetUnlocked(true);
            audioSet?.Play(PhaseAudio.Cue.ScanComplete, reflectors[i].Center, .9f + i * .1f);
            yield return new WaitForSeconds(.35f);
        }
    }

    IEnumerator Complete()
    {
        if (CompletionCount > 0) yield break;
        CompletionCount++;
        // 1. Lock the reflectors.
        foreach (var r in reflectors) r.SetUnlocked(false);
        SetStage(Stage.Charging);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Поток стабилизирован. Генератор набирает мощность…");
        terminal?.SetStatus("Отражатели зафиксированы");
        // 2. Receiver full.
        Fill = 1; presentation?.SetReceiverFill(1);
        // 3. Purple pulse along reflectors and cables.
        presentation?.PlayPulse();
        for (int i = reflectors.Length - 1; i >= 0; i--) { reflectors[i].Flash(1.2f); yield return new WaitForSeconds(.12f); }
        // 4–5. Coils spin up, core glow increases.
        audioSet?.Play(PhaseAudio.Cue.GeneratorCharge, generatorCenter.position);
        for (float t = 0; t < 1.6f; t += Time.deltaTime)
        {
            presentation?.SetCharge(Mathf.SmoothStep(0, 1, t / 1.6f));
            if (t > 1.15f && presentation && presentation.Charge > .9f && !accentPlayed) { accentPlayed = true; presentation.PlayAccent(); }
            yield return null;
        }
        presentation?.SetCharge(1);
        // 6. Short room accent (not blinding).
        if (!accentPlayed) { accentPlayed = true; presentation?.PlayAccent(); }
        // 7. Success motif.
        audioSet?.Play(PhaseAudio.Cue.SuccessMotif, generatorCenter.position + Vector3.up * .8f);
        yield return new WaitForSeconds(.5f);
        // 8. Shard appearance.
        SetStage(Stage.Materializing);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Материализация фазового осколка над приёмником…");
        materializer?.Begin();
        for (float t = 0; t < 1.2f; t += Time.deltaTime) { presentation?.SetCharge(Mathf.Lerp(1, .35f, t / 1.2f)); yield return null; }
        completion = null;
    }
    bool accentPlayed;

    void OnMaterialized()
    {
        SetStage(Stage.ShardReady);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Фазовый осколок стабилизирован.\nВозьмите его (Grip) и удерживайте 2 секунды.");
        terminal?.SetStatus("Цель: правое гнездо портала");
    }

    void Delivered()
    {
        SetStage(Stage.Delivered);
        terminal?.Show("ФАЗОВЫЙ ГЕНЕРАТОР · СЕКТОР 2", "Сектор 2 восстановлен. Портал: 2/3.\nОжидается восстановление следующего сектора.");
        terminal?.SetStatus("Генератор: стабильно");
        presentation?.SetCharge(.25f);
    }

    // ---------- IRealityPhase ----------
    public bool IsAvailableAt(Vector3 eye)
    {
        if (Current != Stage.RouteLost && Current != Stage.Tuning) return false;
        if (!roomBounds.Contains(eye)) return false;
        var c = generatorCenter ? generatorCenter.position : transform.position;
        c.y = eye.y; return Vector3.Distance(c, eye) <= availabilityRadius;
    }
    public bool ShiftBlocked => Current == Stage.Charging || Current == Stage.Materializing || Current == Stage.Delivering
        || (shard && shard.CriticalActive) || (portal && portal.PurpleRegistered && !portal.PurpleSettled);
    public bool Ready => traces && traces.Spawned;
    public bool CanReturn => traces && traces.ReturnReady;
    public string ReturnBlockedReason => traces && traces.Complete
        ? "Маршрут стабилизируется… Подождите появления подсказки возврата."
        : "Сначала восстановите все три участка фазового маршрута.";
    public string Feedback => traces ? traces.Feedback : "";
    public void BeginReality(Transform eye) { if (beam) beam.Hide(); }
    public bool PlaceInRoom(MRUKRoom room, Transform eye)
    {
        if (!traces || traces.Spawned) return traces && traces.Spawned;
        if (!PhaseTracePlacement.TryPlace(room, eye, eye.forward, out var hub, out var poses)) { Debug.Log("[Puzzle2] Route placement failed: " + PhaseTracePlacement.LastPlacement); return false; }
        traces.Spawn(hub, poses, eye.position); LogComposition(eye, hub, "room");
        return true;
    }

    /// <summary>One log line per placement so the composition can be verified from a Quest log (logcat).</summary>
    static void LogComposition(Transform eye, Pose hub, string source)
    {
        Debug.Log($"[Puzzle2] Branching route placed ({source}): {PhaseTracePlacement.LastPlacement}; hub {Vector3.Distance(eye.position, hub.position):F2} m from the head, " +
            $"{hub.position.y - eye.position.y:+0.00;-0.00} m vs eye; text side toward the player");
    }
    public bool PlaceInDirection(MRUKRoom room, Transform eye, Vector3 direction)
    {
        if (!traces || traces.Spawned) return traces && traces.Spawned;
        if (!PhaseTracePlacement.TryDirection(room, eye, direction, out var hub, out var poses)) return false;
        traces.Spawn(hub, poses, eye.position); LogComposition(eye, hub, "look direction"); return true;
    }
    public void PlaceEditorPreview(Transform eye)
    {
        if (!traces) return;
        if (!traces.Spawned)
        {
            var poses = PhaseTracePlacement.EditorPoses(eye, out var hub, out var f, out var floor);
            traces.Spawn(hub, poses, eye.position); traces.EditorCreateTestWalls(eye, f, floor); LogComposition(eye, hub, "Editor preview");
        }
        else traces.SetVisible(true);
    }
    public void SetVisible(bool visible) { if (traces) traces.SetVisible(visible); }
    public void EndReality(bool cancelled)
    {
        if (traces) traces.SetVisible(false);
        if (traces && traces.Complete) ApplyRoute();
        dirty = true;
    }
}
